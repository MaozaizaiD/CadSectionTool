using System;
using System.Reflection;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace CadSectionTool.UI
{
    /// <summary>
    /// AutoCAD 托管的窗体显示与编辑器交互封装。
    ///
    /// 依据 Autodesk 官方 "Extend the AutoCAD User Interface (.NET)"：
    /// 自定义窗体不应调用 Form.ShowDialog，应使用 Application.ShowModalDialog /
    /// ShowModelessDialog，否则会出现窗口所有权、焦点与位置持久化异常。
    /// 模态窗体需要临时到绘图区拾取时，应使用 Editor.StartUserInteraction，
    /// 拾取结束后焦点会自动回到窗体，不需要手工 Hide/Show + Application.DoEvents。
    ///
    /// StartUserInteraction 在不同 AutoCAD 版本中的重载不同（IntPtr / Control / 无参），
    /// 因此这里用反射按优先级探测，保证同一份源码可同时编给 2016 与 2026。
    /// </summary>
    internal static class AcadDialogHelper
    {
        /// <summary>显示自定义模态窗体并取回 DialogResult。</summary>
        public static DialogResult ShowModal(Form form)
        {
            if (form == null || form.IsDisposed) return DialogResult.None;
            return AcadApp.ShowModalDialog(form);
        }

        /// <summary>显示非模态窗体；已显示时只激活，不重复 Show 造成多重实例状态。</summary>
        public static void ShowModeless(Form form)
        {
            if (form == null || form.IsDisposed) return;
            if (form.Visible)
            {
                Activate(form);
                return;
            }
            AcadApp.ShowModelessDialog(form);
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
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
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
                try { form.Show(); } catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
            }
            if (form.WindowState == FormWindowState.Minimized)
                form.WindowState = FormWindowState.Normal;
            Activate(form);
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
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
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
                if (control.InvokeRequired) control.BeginInvoke(action);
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
        /// 未设置 CancelButton 的窗体补上 Esc 关闭行为。
        /// 已有 CancelButton 时交给 WinForms 默认处理，避免重复关闭。
        /// </summary>
        public static void EnableEscapeToClose(Form form)
        {
            if (form == null) return;
            form.KeyPreview = true;
            form.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;
                if (form.CancelButton != null) return;
                form.DialogResult = DialogResult.Cancel;
                form.Close();
            };
        }

        /// <summary>
        /// 统一的信息提示：优先使用 AutoCAD 托管的警告框，保证窗口所有权与 DPI 一致；
        /// 托管 API 不可用时退回 WinForms，并留 Debug 级说明，不做静默吞异常。
        /// </summary>
        public static void Info(string text)
        {
            try
            {
                AcadApp.ShowAlertDialog(text);
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("托管提示框不可用，改用 WinForms：" + ex.Message);
                MessageBox.Show(text, "剖面工具", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static void Error(string text)
        {
            Info("错误：" + text);
        }

        /// <summary>二选一确认；ShowAlertDialog 只有确定按钮，因此使用托管 WinForms 对话框。</summary>
        public static DialogResult Confirm(string text)
        {
            return MessageBox.Show(text, "剖面工具", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        }

        public static DialogResult ConfirmYesNoCancel(string text)
        {
            return MessageBox.Show(text, "剖面工具", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        }

        public static bool TryGetActiveDocument(out Document doc)
        {
            doc = null;
            try { doc = AcadApp.DocumentManager.MdiActiveDocument; }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
            return doc != null;
        }

        /// <summary>无活动文档时也必须给用户可见反馈，不能只写临时日志。</summary>
        public static void WarnNoDocument()
        {
            try
            {
                AcadApp.ShowAlertDialog("当前没有打开的图形，请先新建或打开一张图纸。");
            }
            catch
            {
                MessageBox.Show("当前没有打开的图形，请先新建或打开一张图纸。", "剖面工具",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private sealed class NullInteraction : IDisposable
        {
            public static readonly NullInteraction Instance = new NullInteraction();
            public void Dispose() { }
        }
    }
}
