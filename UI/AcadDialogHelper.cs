using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using CadSectionTool.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace CadSectionTool.UI
{
    /// <summary>
    /// AutoCAD 托管的窗体显示与编辑器交互封装。
    ///
    /// 依据 Autodesk 官方 "Extend the AutoCAD User Interface (.NET)"：
    /// 自定义窗体不应调用 Form.ShowDialog，应使用 Application.ShowModalDialog /
    /// ShowModelessDialog，否则会出现窗口所有权、焦点与位置持久化异常。
    ///
    /// 窗口策略（2026-12-11 用户最终确认）：所有自定义工作窗口一律用 ShowModeless
    /// （ShowModelessDialog），打开期间 CAD 绘图区保持完全可操作；只有系统通用对话框
    /// （文件选择/颜色）走 ShowSystemDialog 的短暂系统模态。ShowModal 仅保留为兼容入口，
    /// 产品业务不再使用。
    ///
    /// StartUserInteraction 在不同 AutoCAD 版本中的重载不同（IntPtr / Control / 无参），
    /// 因此这里用反射按优先级探测，保证同一份源码可同时编给 2016 与 2026。
    /// </summary>
    internal static class AcadDialogHelper
    {
        /// <summary>
        /// 显示自定义模态窗体并取回 DialogResult。
        /// 模态交互改造（2026-12-11）：ShowModalDialog 以 AutoCAD 主窗口为 owner 显示时，
        /// 整个 AutoCAD 主框架（绘图区 / 命令行 / 菜单）在弹窗期间不可操作，关闭后自动恢复。
        /// 用反射调用以兼容 2016~2026 各版本的重载差异（2026 的 owner 重载签名与旧版不同）。
        /// 无论正常关闭 / 取消 / 异常，都 try/finally 归还焦点，杜绝焦点丢失。
        /// </summary>
        public static DialogResult ShowModal(Form form)
        {
            if (form == null || form.IsDisposed) return DialogResult.None;
            try
            {
                object result = InvokeShowModalDialog(form);
                return result is DialogResult dr ? dr : DialogResult.None;
            }
            finally
            {
                RestoreCadFocus();
            }
        }

        /// <summary>
        /// 反射调用 Application.ShowModalDialog：先试 (Form, IWin32Window) 两参重载，
        /// 再试 (Form) 单参重载。全部失败时回落到 WinForms 的 form.ShowDialog()（仍是模态）。
        /// </summary>
        private static object InvokeShowModalDialog(Form form)
        {
            MethodInfo[] methods = typeof(AcadApp).GetMethods(BindingFlags.Public | BindingFlags.Static);
            IWin32Window owner = GetCadMainWindow();

            // 模态交互修复 2026-12-11：AutoCAD 的 ShowModalDialog 有 5 个重载，其中
            // (IWin32Window, Form, bool) 与 (IntPtr, Form, bool) 两个三参重载会重置窗体位置/
            // 大小（persistSizeAndPosition=false），两参/单参重载则沿用上次关闭的位置。
            // 先探测三参（带 owner、显式不持久化），保证 owner 锁与位置确定性；再退两参、单参。
            // 实测 CAD 2016 与 CAD 2026 均具备 IWin32Window 三参重载，这是首选路径。
            foreach (MethodInfo m in methods)
            {
                if (m.Name != "ShowModalDialog") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 3 && typeof(IWin32Window).IsAssignableFrom(ps[0].ParameterType)
                    && typeof(Form).IsAssignableFrom(ps[1].ParameterType)
                    && ps[2].ParameterType == typeof(bool))
                {
                    if (owner == null) continue;
                    try
                    {
                        object r = m.Invoke(null, new object[] { owner, form, false });
                        CadSectionTool.Utils.Logger.Debug("模态入口=IWin32Window三参(owner+不持久化)");
                        return r;
                    }
                    catch (TargetInvocationException) { /* 落回两参 */ }
                }
            }
            // 两参（含 owner）。
            foreach (MethodInfo m in methods)
            {
                if (m.Name != "ShowModalDialog") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 2 && typeof(IWin32Window).IsAssignableFrom(ps[0].ParameterType)
                    && typeof(Form).IsAssignableFrom(ps[1].ParameterType))
                {
                    if (owner == null) continue;
                    try
                    {
                        object r = m.Invoke(null, new object[] { owner, form });
                        CadSectionTool.Utils.Logger.Debug("模态入口=IWin32Window两参(owner)");
                        return r;
                    }
                    catch (TargetInvocationException) { /* 落回单参 */ }
                }
            }
            // 单参（AutoCAD 内部以主窗口为 owner，同样走 acedEnableNonDwgWindows 锁绘图区）。
            foreach (MethodInfo m in methods)
            {
                if (m.Name != "ShowModalDialog") continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 1 && typeof(Form).IsAssignableFrom(ps[0].ParameterType))
                {
                    try
                    {
                        object r = m.Invoke(null, new object[] { form });
                        CadSectionTool.Utils.Logger.Debug("模态入口=单参(AutoCAD默认owner)");
                        return r;
                    }
                    catch (TargetInvocationException) { /* 落回原生 */ }
                }
            }
            // 全部失败才用 WinForms 原生模态，并显式告警——原生 ShowDialog 不经过 AutoCAD 的
            // acedEnableNonDwgWindows，绘图区锁定行为不确定，必须留痕便于诊断。
            CadSectionTool.Utils.Logger.Warning("警告：AutoCAD 托管 ShowModalDialog 全部重载不可用，回退 WinForms ShowDialog，绘图区锁定不保证。");
            return form.ShowDialog();
        }

        /// <summary>
        /// 显示"带工作窗 owner"的同步决策对话框（V3.61.0 / F01）。
        /// 与 Confirm 同源的 owner 策略：显式以当前活动插件工作窗口为 owner，
        /// Win32 模态只禁用该子窗口，AutoCAD 绘图区仍可操作；不存在活动工作窗时
        /// 才回落到 CAD 主窗口，保证对话框不会丢失在任务栏后。
        /// 用于需要把窗体自身按钮的 DialogResult 直接作为业务决策（不再二次弹 Confirm）的场景。
        /// </summary>
        public static DialogResult ShowWorkingDialog(Form form)
        {
            if (form == null || form.IsDisposed) return DialogResult.None;
            IWin32Window owner = Form.ActiveForm as IWin32Window;
            if (owner == null) owner = GetCadMainWindow();
            try
            {
                return owner != null ? form.ShowDialog(owner) : form.ShowDialog();
            }
            finally
            {
                RestoreCadFocus();
            }
        }

        /// <summary>
        /// 显示系统通用对话框（Open/SaveFileDialog 等 CommonDialog）。
        /// 模态交互改造（2026-12-11）：必须显式传 AutoCAD 主窗口作为 owner；
        /// 否则 WinForms 默认以当前活动子窗口为 owner，只锁子窗口而锁不住 CAD 绘图区。
        /// CommonDialog.ShowDialog(IWin32Window) 是 Win32 模态，期间绘图区不可操作，关闭即恢复。
        /// </summary>
        public static DialogResult ShowSystemDialog(CommonDialog dialog, Form fallbackOwner)
        {
            if (dialog == null) return DialogResult.None;
            try
            {
                IWin32Window owner = GetCadMainWindow();
                if (owner == null && fallbackOwner != null && !fallbackOwner.IsDisposed) owner = fallbackOwner;
                return owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
            }
            finally
            {
                RestoreCadFocus();
            }
        }

        /// <summary>
        /// 以 AutoCAD 托管非模态方式显示工作窗口：窗口以 CAD 主窗口为 owner，但绘图区保持
        /// 完全可操作（选择/编辑/输入/命令），与停靠主面板一致。这是所有自定义业务窗口的
        /// 统一入口（2026-12-11 用户确认：所有窗口打开期间 CAD 都要能操作）。
        ///
        /// onClosed 可选：窗体关闭（含 X / Esc / 确定 / 取消）后触发一次，业务可在此读取
        /// 窗体的 DialogResult / Confirmed / ResultData 等属性——闭包捕获窗体对象即可，
        /// 非模态下窗体对象在关闭后依然可读，无需为每个窗体单独加事件。
        /// </summary>
        // H5 · 工作窗按类型缓存存活实例。ShowModeless 原有的 form.Visible 去重只对同一实例
        // 有效，各命令每次 new 会绕过它，导致 QPEDIT 等同类窗无限多开、关闭回调互相覆盖数据。
        private static readonly object _onceLock = new object();
        // V365 / P0-4 · 单例注册表按 (DocId, 窗体类型) 分区，消除跨文档激活旧文档实例。
        private static readonly System.Collections.Generic.Dictionary<string, Form> _onceForms =
            new System.Collections.Generic.Dictionary<string, Form>();

        private static string SingletonKey(Type formType)
        {
            string docId = "<none>";
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc != null && !doc.IsDisposed)
                    docId = CadSectionTool.Commands.SectionToolCommand.ActiveDocId();
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("读取单例窗体文档身份失败：" + ex.Message);
            }
            return CadSectionTool.Core.ModelessKeyPolicy.Build(docId, formType.FullName);
        }

        /// <summary>
        /// 显示非模态自定义工作窗体（推荐入口）：打开期间 CAD 绘图区保持完全可操作。
        /// </summary>
        public static void ShowModeless(Form form, Action onClosed = null)
        {
            // V369 / U-S3 · 编辑/选项类子窗统一按 (DocId, 窗体类型) 单例去重，
            // 防止重复打开与关闭回调互相覆盖；预览/报告类保持每次新建。
            bool singleton = ModelessFormPolicy.IsSingleton(form == null ? "" : form.GetType().Name);
            ShowModelessCore(form, onClosed, singleton);
        }

        /// <summary>
        /// H5 · 按窗体类型去重的非模态入口：同类型已有存活实例时激活它、丢弃本次新建实例，
        /// 只有首次实例挂 onClosed 回调，避免命令多次 new 造成多开与回调互相覆盖。
        /// </summary>
        public static void ShowModelessSingleton(Form form, Action onClosed = null)
        {
            ShowModelessCore(form, onClosed, true);
        }

        private static void ShowModelessCore(Form form, Action onClosed, bool singleton)
        {
            if (form == null || form.IsDisposed) return;

            string singletonKey = singleton ? SingletonKey(form.GetType()) : null;
            if (singleton)
            {
                lock (_onceLock)
                {
                    Form alive;
                    if (_onceForms.TryGetValue(singletonKey, out alive) &&
                        alive != null && !alive.IsDisposed && !ReferenceEquals(alive, form))
                    {
                        // 同一文档同类型已有存活实例：释放本次新建实例并激活旧实例；
                        // 不挂本次 onClosed（旧实例的回调仍在，读的是旧实例属性）。
                        form.Dispose();
                        Activate(alive);
                        return;
                    }
                    _onceForms[singletonKey] = form;
                }
            }

            if (onClosed != null)
            {
                FormClosedEventHandler handler = null;
                handler = (s, e) =>
                {
                    form.FormClosed -= handler;
                    if (singleton)
                    {
                        lock (_onceLock)
                        {
                            Form cur;
                            if (_onceForms.TryGetValue(singletonKey, out cur) &&
                                ReferenceEquals(cur, form))
                                _onceForms.Remove(singletonKey);
                        }
                    }
                    onClosed();
                };
                form.FormClosed += handler;
            }
            if (form.Visible)
            {
                Activate(form);
                return;
            }
            AcadApp.ShowModelessDialog(form);
        }

        /// <summary>关闭并清空类型注册表（卸载时调用，避免静态字典持有已释放窗体）。</summary>
        public static void ClearModelessRegistry()
        {
            lock (_onceLock) { _onceForms.Clear(); }
        }

        /// <summary>
        /// 线程安全地关闭并释放非模态窗体。非模态窗体不能靠 using 立即销毁，
        /// 需在业务结束点显式 Close + Dispose；本方法幂等，重复调用无副作用。
        /// </summary>
        public static void SafeClose(Form form)
        {
            if (form == null || form.IsDisposed) return;
            try
            {
                if (form.InvokeRequired) { form.BeginInvoke(new Action(() => SafeClose(form))); return; }
                form.Close();
                form.Dispose();
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("关闭非模态窗体失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 获取 AutoCAD 主窗口的 IWin32Window 包装。
        /// 用反射读 Application.MainWindow.Handle，避免 2026 里 MainWindow 在 WPF/WinForms 间的类型歧义。
        /// 读不到时返回 null，由调用方回落到单参 ShowModalDialog（其本身即以主窗口为 owner）。
        /// </summary>
        private static IWin32Window GetCadMainWindow()
        {
            try
            {
                PropertyInfo mwProp = typeof(AcadApp).GetProperty("MainWindow",
                    BindingFlags.Public | BindingFlags.Static);
                if (mwProp == null) return null;
                object mainWindow = mwProp.GetValue(null, null);
                if (mainWindow == null) return null;
                PropertyInfo handleProp = mainWindow.GetType().GetProperty("Handle",
                    BindingFlags.Public | BindingFlags.Instance);
                if (handleProp == null) return null;
                object handleValue = handleProp.GetValue(mainWindow, null);
                if (!(handleValue is IntPtr)) return null;
                return new HandleWindow((IntPtr)handleValue);
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("获取 AutoCAD 主窗口失败，改用默认 owner：" + ex.Message);
                return null;
            }
        }

        /// <summary>把 IntPtr 句柄包装成 IWin32Window，用于 ShowDialog(owner) 指定 AutoCAD 主窗口。</summary>
        private sealed class HandleWindow : IWin32Window
        {
            private readonly IntPtr _handle;
            public HandleWindow(IntPtr handle) { _handle = handle; }
            public IntPtr Handle { get { return _handle; } }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private const int SW_RESTORE = 9;

        /// <summary>
        /// 把焦点归还绘图区。
        /// 模态交互修复 2026-12-11：原实现反射调用 Document.Activate()，但 Autodesk 托管
        /// Document 类根本没有 Activate 方法（该方法只存在于 COM 接口 AcadDocument），
        /// 反射恒返回 null——这是一段从未生效的死代码。
        /// 现改为直接激活 AutoCAD 主窗口句柄（GetCadMainWindow 已验证 accoremgd 的
        /// Application.MainWindow 是带 Handle 属性的 Autodesk.AutoCAD.Windows.Window），
        /// 这是关闭弹窗后让绘图区立即可操作的有效手段。
        /// 仅在弹窗关闭后的 finally 中调用，不会与弹窗抢焦点。失败只写 Debug，不影响关闭流程。
        /// </summary>
        private static void RestoreCadFocus()
        {
            try
            {
                IWin32Window cad = GetCadMainWindow();
                if (cad == null || cad.Handle == IntPtr.Zero)
                {
                    CadSectionTool.Utils.Logger.Debug("归还绘图区焦点：未取得 CAD 主窗口句柄，跳过。");
                    return;
                }
                IntPtr h = cad.Handle;
                if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
                bool ok = SetForegroundWindow(h);
                CadSectionTool.Utils.Logger.Debug("归还绘图区焦点：SetForegroundWindow=" + ok);
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("归还绘图区焦点失败：" + ex.Message);
            }
        }

        /// <summary>
        /// R1 · 把设计 token 套到控件树的“未显式着色”控件：
        /// 只替换系统默认灰底与纯黑前景，不覆盖用户明确设置的强调色/只读色。
        /// </summary>
        public static void ApplyUiTokens(Control root)
        {
            if (root == null || root.IsDisposed) return;
            // TabControl/TabPage 的视觉样式背景读回是透明色，但绘制出来仍是系统灰；
            // 必须按类型显式落 token，否则产品态基线会残留 F0F0F0。
            if (root is TabControl || root is TabPage ||
                root.BackColor.ToArgb() == System.Drawing.SystemColors.Control.ToArgb())
                root.BackColor = CadSectionTool.Core.UiDesignTokens.Surface;
            if (root.ForeColor.ToArgb() == System.Drawing.Color.Black.ToArgb())
                root.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            foreach (Control child in root.Controls) ApplyUiTokens(child);
        }

        public static void Activate(Form form)
        {
            if (form == null || form.IsDisposed || !form.Visible) return;
            try
            {
                if (form.WindowState == FormWindowState.Minimized)
                    form.WindowState = FormWindowState.Normal;
                form.BringToFront();
                form.Activate();
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
        }

        /// <summary>
        /// 兼容旧代码里 Hide / Show 成对切换的兜底恢复：
        /// 幂等地恢复可见性与窗口状态，并显式把焦点交还窗体。
        /// </summary>
        public static void RestoreAfterEditor(Form form)
        {
            if (form == null || form.IsDisposed) return;
            if (!form.Visible)
            {
                try { form.Show(); } catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            }
            if (form.WindowState == FormWindowState.Minimized)
                form.WindowState = FormWindowState.Normal;
            Activate(form);
        }

        // V367 / C-P1-2 · 焦点交接回落一次性命令行提示，避免用户只看到"点了没反应"。
        private static bool _interactionFallbackNotified;

        private static void NotifyInteractionFallback(string reason)
        {
            Utils.Logger.Warning("编辑器焦点交接回落：" + reason +
                "；取点时请手动点击 CAD 命令行响应。");
            if (_interactionFallbackNotified) return;
            _interactionFallbackNotified = true;
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc != null && doc.Editor != null)
                    doc.Editor.WriteMessage("\n[剖面工具] 焦点交接不可用，请在 CAD 命令行手动响应拾取。");
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("焦点交接提示写入命令行失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 开始一次编辑器交互。返回值必须用 using 释放，释放时焦点自动回到窗体。
        /// 找不到可用重载或无活动文档时返回空实现，调用方逻辑不受影响。
        /// </summary>
        public static IDisposable StartEditorInteraction(Form form)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null || form == null || form.IsDisposed || !form.IsHandleCreated)
                    return NullInteraction.Instance;

                Editor ed = doc.Editor;
                Type type = ed.GetType();

                MethodInfo byHandle = type.GetMethod("StartUserInteraction", new Type[] { typeof(IntPtr) });
                if (byHandle != null)
                {
                    object result = byHandle.Invoke(ed, new object[] { form.Handle });
                    if (result is IDisposable d1) return d1;
                }

                MethodInfo byControl = type.GetMethod("StartUserInteraction", new Type[] { typeof(Control) });
                if (byControl != null)
                {
                    object result = byControl.Invoke(ed, new object[] { form });
                    if (result is IDisposable d2) return d2;
                }

                MethodInfo noArgs = type.GetMethod("StartUserInteraction", Type.EmptyTypes);
                if (noArgs != null)
                {
                    object result = noArgs.Invoke(ed, null);
                    if (result is IDisposable d3) return d3;
                }
                NotifyInteractionFallback("当前 CAD 版本未提供匹配的 StartUserInteraction 重载");
            }
            catch (TargetInvocationException tiex)
            {
                NotifyInteractionFallback("反射调用异常（Inner=" +
                    (tiex.InnerException == null ? tiex.Message : tiex.InnerException.GetType().Name + ": " + tiex.InnerException.Message) + "）");
            }
            catch (System.Exception ex)
            {
                NotifyInteractionFallback("反射探测异常：" + ex.Message);
            }
            return NullInteraction.Instance;
        }

        /// <summary>把一次拾取/选择包进编辑器交互，窗体保持可见、焦点自动往返。</summary>
        public static T RunEditorPrompt<T>(Form form, Func<T> prompt)
        {
            if (prompt == null) return default(T);
            using (StartEditorInteraction(form))
            {
                return prompt();
            }
        }

        /// <summary>
        /// 线程安全的控件访问。已释放或句柄未创建的控件直接跳过，
        /// 避免后台线程回调打到已关闭窗体造成二次异常。
        /// </summary>
        public static void SafeInvoke(Control control, Action action)
        {
            if (action == null || control == null) return;
            if (control.IsDisposed || !control.IsHandleCreated) return;
            try
            {
                // V368 / U-X2 · BeginInvoke 委托体自身要防异常并复查 IsDisposed，
                // 外层 try 无法捕获异步回调中的异常。
                if (control.InvokeRequired)
                {
                    Control target = control;
                    control.BeginInvoke(new Action(() =>
                    {
                        if (target == null || target.IsDisposed || !target.IsHandleCreated) return;
                        try { action(); }
                        catch (System.Exception ex)
                        { Utils.Logger.Debug("UI 异步回调异常：" + ex.Message); }
                    }));
                }
                else action();
            }
            catch (ObjectDisposedException) { /* 该异常为预期状态，忽略 */ }
            catch (InvalidOperationException) { /* 该异常为预期状态，忽略 */ }
        }

        /// <summary>统一设置 Enter / Esc 行为，避免「按回车没反应、按 Esc 关不掉」。</summary>
        public static void ConfigureKeys(Form form, Button accept, Button cancel)
        {
            if (form == null) return;
            if (accept != null) form.AcceptButton = accept;
            if (cancel != null) form.CancelButton = cancel;
            form.KeyPreview = true;
        }

        /// <summary>统一字体缩放基准，避免各窗体在 125%/150% DPI 下各自漂移。</summary>
        public static void EnableFontScaling(Form form)
        {
            if (form == null) return;
            form.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            form.AutoScaleMode = AutoScaleMode.Font;
        }

        /// <summary>
        /// V3.47.0 · 停靠态字体锁定到 96 DPI 基准像素（GraphicsUnit.Pixel）。
        /// 主面板停靠态为 AutoScaleMode=None + 固定像素布局，控件坐标/尺寸不随系统 DPI 放大；
        /// 若字体仍是 Point 单位，150% 下字高被 GDI 放大 1.5 倍撑破固定像素容器 →
        /// 标题被裁、按钮压盖、NumericUpDown 箭头错位、表格列头挤压。
        /// 把整棵控件树的字体换算为 96 DPI 等效像素字号后，字高与布局恒定同尺度，
        /// 100% 下与原来逐像素一致（9pt→12px），任意 DPI 下都不裁切、不压盖。
        /// 仅用于停靠态；独立窗体保留 AutoScaleMode.Font 的等比放大。
        ///
        /// V3.48.0 举一反三加固（H2/H3/H5）：
        /// - H2 补 DataGridView 单元格/列头/行头样式字体与独立菜单带字体（均不随 Control.Font 继承）；
        /// - H3 订阅 ControlAdded，运行期动态加入的控件同样按基准像素锁定；
        /// - H5 仅释放被替换且不再被任何控件引用的旧 Font，避免误释放共享字体。
        /// </summary>
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> _dpiLockHooked =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Control, object>();

        public static void LockFontsToBaselinePixels(Control root)
        {
            if (root == null || root.IsDisposed) return;
            var retired = new System.Collections.Generic.HashSet<System.Drawing.Font>();
            LockFontRecursive(root, retired);
            ReleaseRetiredFonts(root, retired);
            HookControlAdded(root);
        }

        private static void LockFontRecursive(Control c, System.Collections.Generic.HashSet<System.Drawing.Font> retired)
        {
            if (c == null || c.IsDisposed) return;
            System.Drawing.Font f = c.Font;
            if (f != null && f.Unit == System.Drawing.GraphicsUnit.Point)
            {
                float px = CadSectionTool.Core.DpiFontPolicy.PointToBaselinePixel(f.Size);
                c.Font = new System.Drawing.Font(f.FontFamily, px, f.Style,
                    System.Drawing.GraphicsUnit.Pixel);
                retired.Add(f);
            }
            // ToolStrip / StatusStrip 的 ToolStripItem 字体不会随 Control.Font 自动继承更改，
            // 需显式锁定未单独设字体的项（显式设置的项也一并按 Point→Pixel 换算）。
            System.Windows.Forms.ToolStrip strip = c as System.Windows.Forms.ToolStrip;
            if (strip != null) LockToolStripFonts(strip, retired);
            // H2 · DataGridView 的单元格/列头/行头样式字体独立于 Control.Font，需逐个换算。
            System.Windows.Forms.DataGridView grid = c as System.Windows.Forms.DataGridView;
            if (grid != null) LockGridFonts(grid, retired);
            // H2 · 控件的快捷菜单不带入 Controls 树，单独锁定。
            System.Windows.Forms.ContextMenuStrip ctx = c.ContextMenuStrip;
            if (ctx != null) LockToolStripFonts(ctx, retired);
            foreach (Control child in c.Controls) LockFontRecursive(child, retired);
        }

        private static void LockToolStripFonts(System.Windows.Forms.ToolStrip strip,
            System.Collections.Generic.HashSet<System.Drawing.Font> retired)
        {
            foreach (System.Windows.Forms.ToolStripItem item in strip.Items)
            {
                System.Drawing.Font iff = item.Font;
                if (iff != null && iff.Unit == System.Drawing.GraphicsUnit.Point)
                {
                    float ipx = CadSectionTool.Core.DpiFontPolicy.PointToBaselinePixel(iff.Size);
                    item.Font = new System.Drawing.Font(iff.FontFamily, ipx, iff.Style,
                        System.Drawing.GraphicsUnit.Pixel);
                    retired.Add(iff);
                }
                // 子菜单项的下拉容器也要锁定。
                System.Windows.Forms.ToolStripDropDownItem ddi = item as System.Windows.Forms.ToolStripDropDownItem;
                if (ddi != null && ddi.DropDown != null) LockToolStripFonts(ddi.DropDown, retired);
            }
        }

        private static void LockGridFonts(System.Windows.Forms.DataGridView grid,
            System.Collections.Generic.HashSet<System.Drawing.Font> retired)
        {
            LockCellStyleFont(grid.DefaultCellStyle, retired);
            LockCellStyleFont(grid.ColumnHeadersDefaultCellStyle, retired);
            LockCellStyleFont(grid.RowHeadersDefaultCellStyle, retired);
            foreach (System.Windows.Forms.DataGridViewColumn col in grid.Columns)
                LockCellStyleFont(col.DefaultCellStyle, retired);
            foreach (System.Windows.Forms.DataGridViewRow row in grid.Rows)
                LockCellStyleFont(row.DefaultCellStyle, retired);
        }

        private static void LockCellStyleFont(System.Windows.Forms.DataGridViewCellStyle style,
            System.Collections.Generic.HashSet<System.Drawing.Font> retired)
        {
            if (style == null) return;
            System.Drawing.Font f = style.Font;
            if (f != null && f.Unit == System.Drawing.GraphicsUnit.Point)
            {
                float px = CadSectionTool.Core.DpiFontPolicy.PointToBaselinePixel(f.Size);
                style.Font = new System.Drawing.Font(f.FontFamily, px, f.Style,
                    System.Drawing.GraphicsUnit.Pixel);
                retired.Add(f);
            }
        }

        /// <summary>H5 · 仅释放被替换且不再被整棵控件树任何位置引用的旧 Font，防止误释放共享字体。</summary>
        private static void ReleaseRetiredFonts(Control root,
            System.Collections.Generic.HashSet<System.Drawing.Font> retired)
        {
            if (retired.Count == 0) return;
            var stillUsed = new System.Collections.Generic.HashSet<System.Drawing.Font>();
            CollectReferencedFonts(root, stillUsed);
            foreach (System.Drawing.Font f in retired)
            {
                if (stillUsed.Contains(f)) continue;
                try { f.Dispose(); } catch (System.Exception) { /* 字体已释放或由系统持有，忽略 */ }
            }
        }

        private static void CollectReferencedFonts(Control c,
            System.Collections.Generic.HashSet<System.Drawing.Font> used)
        {
            if (c == null || c.IsDisposed) return;
            if (c.Font != null) used.Add(c.Font);
            System.Windows.Forms.ToolStrip strip = c as System.Windows.Forms.ToolStrip;
            if (strip != null) CollectToolStripFonts(strip, used);
            System.Windows.Forms.DataGridView grid = c as System.Windows.Forms.DataGridView;
            if (grid != null) CollectGridFonts(grid, used);
            System.Windows.Forms.ContextMenuStrip ctx = c.ContextMenuStrip;
            if (ctx != null) CollectToolStripFonts(ctx, used);
            foreach (Control child in c.Controls) CollectReferencedFonts(child, used);
        }

        private static void CollectToolStripFonts(System.Windows.Forms.ToolStrip strip,
            System.Collections.Generic.HashSet<System.Drawing.Font> used)
        {
            foreach (System.Windows.Forms.ToolStripItem item in strip.Items)
            {
                if (item.Font != null) used.Add(item.Font);
                System.Windows.Forms.ToolStripDropDownItem ddi = item as System.Windows.Forms.ToolStripDropDownItem;
                if (ddi != null && ddi.DropDown != null) CollectToolStripFonts(ddi.DropDown, used);
            }
        }

        private static void CollectGridFonts(System.Windows.Forms.DataGridView grid,
            System.Collections.Generic.HashSet<System.Drawing.Font> used)
        {
            AddStyleFont(grid.DefaultCellStyle, used);
            AddStyleFont(grid.ColumnHeadersDefaultCellStyle, used);
            AddStyleFont(grid.RowHeadersDefaultCellStyle, used);
            foreach (System.Windows.Forms.DataGridViewColumn col in grid.Columns)
                AddStyleFont(col.DefaultCellStyle, used);
            foreach (System.Windows.Forms.DataGridViewRow row in grid.Rows)
                AddStyleFont(row.DefaultCellStyle, used);
        }

        private static void AddStyleFont(System.Windows.Forms.DataGridViewCellStyle style,
            System.Collections.Generic.HashSet<System.Drawing.Font> used)
        {
            if (style != null && style.Font != null) used.Add(style.Font);
        }

        /// <summary>H3 · 运行期动态加入的控件同样锁定，用弱表防重复挂接。</summary>
        private static void HookControlAdded(Control root)
        {
            if (root == null || root.IsDisposed) return;
            lock (_dpiLockHooked)
            {
                if (_dpiLockHooked.TryGetValue(root, out _)) return;
                _dpiLockHooked.Add(root, new object());
            }
            root.ControlAdded += (s, e) =>
            {
                if (e.Control == null || e.Control.IsDisposed) return;
                var r = new System.Collections.Generic.HashSet<System.Drawing.Font>();
                LockFontRecursive(e.Control, r);
                // 共享字体可能被父树其他控件引用，引用检查必须上升到最顶层根。
                Control top = e.Control;
                while (top.Parent != null) top = top.Parent;
                ReleaseRetiredFonts(top, r);
                HookControlAdded(e.Control);
            };
        }

        /// <summary>
        /// 未设置 CancelButton 的窗体补上 Esc 关闭行为。
        /// 已有 CancelButton 时交给 WinForms 默认处理，避免重复关闭。
        ///
        /// V3.42.7 · 停靠宿主保护：MainPaletteForm 被挂进 PaletteSet 时是
        /// TopLevel=false 的子控件，Close() 会销毁整个控件树，让面板客户区变白、
        /// 宿主实例失活；再次执行命令又会创建第二个 PaletteSet。这类宿主下
        /// Esc 必须交回 AutoCAD 取消当前命令，绝不能关闭子窗体。
        /// </summary>
        public static void EnableEscapeToClose(Form form)
        {
            if (form == null) return;
            form.KeyPreview = true;
            form.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;
                if (form.IsDisposed || !form.TopLevel) return;
                if (form.CancelButton != null) return;
                form.DialogResult = DialogResult.Cancel;
                form.Close();
            };
        }

        /// <summary>
        /// 统一的信息提示（2026-12-12 底层修复 · 所有窗口期间 CAD 绘图区保持可操作）。
        ///
        /// 根因：原实现优先调用 AutoCAD 的 Application.ShowAlertDialog——这是 AutoCAD 的
        /// 模态警告框，内部走 acedEnableNonDwgWindows 锁机制，弹出期间整个绘图区/命令行
        /// 都不可操作。工作窗口里每一次 Info/Error 反馈（保存/导入/校验/删除等按钮）都会
        /// 走这里，于是"窗口打开后点任何按钮 CAD 就卡死"。
        ///
        /// 修复：提示类信息一律写 AutoCAD 命令行（Editor.WriteMessage），完全不建窗口、
        /// 不进任何模态消息循环，绘图区全程可操作。用户仍能在命令行看到反馈，不留静默。
        /// 命令行不可用时退回写日志，绝不退回任何模态框。
        /// </summary>
        public static void Info(string text)
        {
            WriteToCommandLine("[剖面工具] " + text);
        }

        public static void Error(string text)
        {
            WriteToCommandLine("[剖面工具] 错误：" + text);
        }

        /// <summary>无活动文档时的提示同样只写命令行，绝不弹模态框锁 CAD。</summary>
        public static void WarnNoDocument()
        {
            WriteToCommandLine(UiNoticeText.CommandPrefix + UiNoticeText.NoDocument);
        }

        /// <summary>
        /// 把反馈写入 AutoCAD 命令行。这是唯一"不创建任何窗口、不阻塞、不锁绘图区"的输出通道。
        /// 无活动文档或命令行不可用时写日志，保证信息不丢。
        /// </summary>
        private static void WriteToCommandLine(string text)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc != null && doc.Editor != null)
                {
                    doc.Editor.WriteMessage("\n" + text);
                    return;
                }
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("命令行输出不可用：" + ex.Message);
            }
            CadSectionTool.Utils.Logger.Info(text);
        }

        /// <summary>
        /// 二选一确认（2026-12-12 底层修复）。
        /// 关键：显式以"当前活动的插件工作窗口"为 owner，而不是 CAD 主窗口。
        /// Win32 模态框以子窗口为 owner 时只禁用该子窗口，AutoCAD 绘图区仍可操作；
        /// 无 owner 的 MessageBox 才会以 CAD 主窗口为 owner 并锁住绘图区。
        /// 优先用本进程的活动 Form；找不到时用 CAD 主窗口兜底（保证模态框不丢失在任务栏后）。
        /// </summary>
        public static DialogResult Confirm(string text)
        {
            IWin32Window owner = Form.ActiveForm as IWin32Window;
            if (owner == null) owner = GetCadMainWindow();
            return owner != null
                ? MessageBox.Show(owner, text, UiNoticeText.DialogTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question)
                : MessageBox.Show(text, UiNoticeText.DialogTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        }

        public static DialogResult ConfirmYesNoCancel(string text)
        {
            IWin32Window owner = Form.ActiveForm as IWin32Window;
            if (owner == null) owner = GetCadMainWindow();
            return owner != null
                ? MessageBox.Show(owner, text, UiNoticeText.DialogTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question)
                : MessageBox.Show(text, UiNoticeText.DialogTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        }

        public static bool TryGetActiveDocument(out Document doc)
        {
            doc = null;
            try { doc = AcadApp.DocumentManager.MdiActiveDocument; }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            return doc != null;
        }

        private sealed class NullInteraction : IDisposable
        {
            public static readonly NullInteraction Instance = new NullInteraction();
            public void Dispose() { }
        }
    }
}
