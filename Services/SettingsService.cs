using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using CadSectionTool.Models;

namespace CadSectionTool.Services
{
    /// <summary>
    /// 配置管理服务
    /// 负责配置的加载、保存、导入导出
    /// 使用JSON格式存储，支持参数记忆
    /// </summary>
    public class SettingsService
    {
        /// <summary>
        /// 当设置更改并保存时触发，订阅方可刷新预览或应用新设置
        /// </summary>
        public event EventHandler SettingsChanged;

        // B1 · 设置版本：任何一次落盘 / 内存更新 / 重置都会单调递增。
        // 会话把「最后一次出图时的版本」记下来，之后只要版本变了，
        // 状态栏就明确提示图面仍是旧设置，而不是悄悄沿用旧图。
        private int _settingsVersion;
        // V3.56.0 · 坏文件告警去重（不更新有效配置签名，用户修复文件后仍能自动重载）。
        private string _lastBadFileSignature;

        public int Version { get { lock (_lockObj) { return _settingsVersion; } } }

        /// <summary>
        /// H3 · 错误报告钩子（CAD-free）：Save 失败时把消息交给宿主显示到 AutoCAD 命令行。
        /// 服务层不引用任何 UI/CAD 类型；宿主在初始化时挂接，
        /// 未挂接（如单测环境）时仅写日志，不抛异常。
        /// </summary>
        public static Action<string> ErrorReporter { get; set; }

        public int BumpVersion()
        {
            lock (_lockObj) { _settingsVersion++; return _settingsVersion; }
        }

        /// <summary>
        /// H3 · 广播「设置已变更」给订阅者（预览刷新），但不递增版本。
        /// 版本只在真正落盘（Save 成功）或内存重置（Reset）时递增。
        /// </summary>
        private void RaiseSettingsChanged()
        {
            EventHandler handlers = SettingsChanged;
            if (handlers == null) return;
            // 多播委托里某个订阅者抛异常会中断后续订阅者；逐个调用并单独记录。
            foreach (EventHandler handler in handlers.GetInvocationList())
            {
                try { handler(this, EventArgs.Empty); }
                catch (System.Exception ex) { Utils.Logger.Error("设置变更通知订阅者异常", ex); }
            }
        }

        private void OnSettingsChanged()
        {
            // 即使当前没有订阅者也必须递增，保证版本只与「设置是否被改过」相关。
            BumpVersion();
            RaiseSettingsChanged();
        }

        #region 单例

        private static SettingsService _instance;
        private static readonly object _lockObj = new object();

        /// <summary>
        /// 单例实例
        /// </summary>
        public static SettingsService Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lockObj)
                    {
                        if (_instance == null)
                        {
                            _instance = new SettingsService();
                        }
                    }
                }
                return _instance;
            }
        }

        #endregion

        #region 字段

        private ProfileStyleSettings _currentSettings;
        private string _configFilePath;

        // A3 · 外部手改 settings.json 的签名（UTC 写盘时间 + 字节数）。
        // 只在「确实变了」时重载，避免每次命令都读盘；保存路径同步刷新签名，
        // 防止把插件自己的写入误判为外部变更。
        private long _signatureTicks;
        private long _signatureLength;
        private bool _signatureValid;

        #endregion

        #region 属性

        /// <summary>
        /// 当前设置
        /// </summary>
        public ProfileStyleSettings Current
        {
            get { return _currentSettings; }
        }

        /// <summary>
        /// 配置文件路径
        /// 默认在用户AppData目录下
        /// </summary>
        public string ConfigFilePath
        {
            get { return _configFilePath; }
            set { _configFilePath = value; }
        }

        #endregion

        #region 构造函数

        private SettingsService()
        {
            // 默认配置文件路径
            string appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string configDir = Path.Combine(appDataPath, "CadSectionTool");
            _configFilePath = Path.Combine(configDir, "settings.json");

            // 初始化默认设置
            _currentSettings = new ProfileStyleSettings();

            // 尝试加载配置
            Load();
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 加载配置
        /// 如果配置文件不存在，则使用默认值
        /// </summary>
        public bool Load()
        {
            try
            {
                if (!File.Exists(_configFilePath))
                {
                    Utils.Logger.Info("配置文件不存在，使用默认设置。");
                    return false;
                }

                string json = File.ReadAllText(_configFilePath);
                // A3 · 记录本次读到的文件签名，作为后续外部变更比对基线。
                CaptureSignature();
                if (string.IsNullOrWhiteSpace(json))
                {
                    // F-08 · 可读降级提示：空/损坏配置不阻断插件，明确告知已回落默认值。
                    Utils.Logger.Warning("配置文件为空或损坏，已使用默认设置：" + _configFilePath);
                    _currentSettings = new ProfileStyleSettings();
                    return false;
                }

                // 使用JSON反序列化
                // 这里使用System.Web.Script.Serialization或Newtonsoft.Json
                // 为减少依赖，暂时用简单的键值对方式存储
                // 实际项目建议使用Newtonsoft.Json

                bool needMigrate331 = json.IndexOf("\"BlockScanMigrated331\"",
                    StringComparison.Ordinal) < 0;
                ProfileStyleSettings loaded = DeserializeFromJson(json);
                if (loaded != null)
                {
                    _currentSettings = loaded;
                    Utils.Logger.Info("配置加载成功。");
                    // V3.31.0 · 迁移结果必须落盘，否则每次启动都会重新覆盖用户关闭块扫描的选择。
                    if (needMigrate331 && Save())
                        Utils.Logger.Info("已一次性迁移：块内相交线默认参与采集。");
                    return true;
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"加载配置失败：{ex.Message}", ex);
            }

            return false;
        }

        /// <summary>
        /// A3 · 记录当前配置文件的签名（UTC 写盘时间 + 字节数）。
        /// </summary>
        private void CaptureSignature()
        {
            try
            {
                FileInfo fi = new FileInfo(_configFilePath);
                fi.Refresh();
                if (!fi.Exists) { _signatureValid = false; return; }
                _signatureTicks = fi.LastWriteTimeUtc.Ticks;
                _signatureLength = fi.Length;
                _signatureValid = true;
            }
            catch (Exception ex)
            {
                _signatureValid = false;
                Utils.Logger.Debug("读取配置签名失败：" + ex.Message);
            }
        }

        /// <summary>
        /// A3 · 检测外部手改 settings.json 并就地重载。
        /// 用 CopyFrom 保持 Current 实例不变，已缓存引用的窗体不会被"换对象"架空；
        /// 解析失败时保留当前内存设置，绝不把损坏文件当成有效配置。
        /// 返回 true 表示确实发生了重载。
        /// </summary>
        public bool ReloadIfChanged()
        {
            try
            {
                FileInfo fi = new FileInfo(_configFilePath);
                fi.Refresh();
                if (!fi.Exists) return false;
                long ticks = fi.LastWriteTimeUtc.Ticks;
                long length = fi.Length;
                if (_signatureValid && ticks == _signatureTicks && length == _signatureLength) return false;

                ProfileStyleSettings draft;
                if (!TryLoadDraft(_configFilePath, out draft) || draft == null)
                {
                    string badSig = ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + length;
                    if (_lastBadFileSignature != badSig)
                    {
                        _lastBadFileSignature = badSig;
                        Utils.Logger.Warning("外部配置变更未能解析，保留当前内存设置：" + _configFilePath);
                    }
                    return false;
                }

                _currentSettings.CopyFrom(draft);
                _signatureTicks = ticks;
                _signatureLength = length;
                _signatureValid = true;
                _lastBadFileSignature = null;
                Utils.Logger.Info("检测到外部配置变更，已就地重载设置。");
                OnSettingsChanged();
                return true;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("检查外部配置变更失败", ex);
                return false;
            }
        }

        /// <summary>
        /// 保存当前配置
        /// </summary>
        public bool Save()
        {
            try
            {
                // 确保目录存在
                string dir = Path.GetDirectoryName(_configFilePath);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = SerializeToJson(_currentSettings);

                // F-08 · 原子写：先写同目录临时文件，再用 File.Replace 原子替换目标，
                // 避免异常中断留下半写 JSON。File.Replace 在部分文件系统/无目标文件时
                // 不可用，故保留 backup 路径并回退到 Move 覆盖；任何一步失败都保留原文件。
                string tmpPath = _configFilePath + ".tmp";
                string bakPath = _configFilePath + ".bak";
                try
                {
                    if (File.Exists(tmpPath)) File.Delete(tmpPath);
                    File.WriteAllText(tmpPath, json);

                    if (File.Exists(_configFilePath))
                    {
                        if (File.Exists(bakPath)) File.Delete(bakPath);
                        try
                        {
                            File.Replace(tmpPath, _configFilePath, bakPath);
                        }
                        catch (PlatformNotSupportedException)
                        {
                            File.Copy(tmpPath, _configFilePath, true);
                            File.Delete(tmpPath);
                        }
                        catch (IOException)
                        {
                            // 目标存在但被占用/跨卷等：尽力以覆盖复制完成，仍失败则抛出由外层记录。
                            File.Copy(tmpPath, _configFilePath, true);
                            File.Delete(tmpPath);
                        }
                    }
                    else
                    {
                        // 首次保存：临时文件原子移动到正式路径。
                        File.Move(tmpPath, _configFilePath);
                    }
                }
                catch
                {
                    // 清理临时文件，绝不让它冒充正式配置；原配置保持不动。
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); }
                    catch (Exception cleanEx) { Utils.Logger.Debug("清理配置临时文件失败：" + cleanEx.Message); }
                    throw;
                }

                Utils.Logger.Info($"配置已保存到：{_configFilePath}");
                // A3 · 自己的写入不算外部变更，先刷新签名再广播。
                CaptureSignature();
                // 通知订阅者
                OnSettingsChanged();
                return true;
            }
            catch (Exception ex)
            {
                // H3 · 保存失败不再静默吞掉：命令行明确告知用户「未落盘」，
                // 避免界面照常提示「已保存」而重启后设置丢失。所有调用方无需改动。
                Utils.Logger.Error($"保存配置失败：{ex.Message}", ex);
                // H3 · 通过宿主注入的报告器把失败显示到命令行；服务层保持 CAD-free。
                Action<string> reporter = ErrorReporter;
                if (reporter != null)
                {
                    try { reporter("设置未能保存到磁盘：" + ex.Message + "。请检查磁盘空间/权限，本次修改仅在当前会话有效。"); }
                    catch (System.Exception noticeEx) { Utils.Logger.Debug("保存失败命令行提示异常：" + noticeEx.Message); }
                }
                return false;
            }
        }

        /// <summary>
        /// 重置为默认设置
        /// </summary>
        public void Reset()
        {
            // 就地重置，保持 Current 实例不变，已缓存引用的窗体仍能写入。
            _currentSettings.CopyFrom(new ProfileStyleSettings());
            Utils.Logger.Info("配置已重置为默认值。");
            OnSettingsChanged();
        }

        /// <summary>
        /// 导出配置到指定文件
        /// </summary>
        public bool ExportToFile(string filePath)
        {
            try
            {
                string json = SerializeToJson(_currentSettings);
                File.WriteAllText(filePath, json);
                return true;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"导出配置失败：{ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// 只把文件解析成草稿，不改全局设置、不广播。
        /// 供设置窗体「导入」时先填进草稿，点确定才真正提交。
        /// </summary>
        public bool TryLoadDraft(string filePath, out ProfileStyleSettings draft)
        {
            draft = null;
            try
            {
                if (!File.Exists(filePath)) return false;
                draft = DeserializeFromJson(File.ReadAllText(filePath));
                return draft != null;
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("读取配置草稿失败", ex);
                return false;
            }
        }

        /// <summary>
        /// 从指定文件导入配置
        /// </summary>
        public bool ImportFromFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath))
                    return false;

                string json = File.ReadAllText(filePath);
                ProfileStyleSettings loaded = DeserializeFromJson(json);

                if (loaded != null)
                {
                    // 就地导入，保持 Current 实例不变。
                    _currentSettings.CopyFrom(loaded);
                    OnSettingsChanged();
                    return true;
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"导入配置失败：{ex.Message}", ex);
            }

            return false;
        }

        /// <summary>
        /// 更新等高线图层列表
        /// </summary>
        public void SetContourLayers(List<string> layers)
        {
            if (_currentSettings != null)
            {
                _currentSettings.ContourLayers = layers ?? new List<string>();
            }
        }

        // 使用Settings中的配置替代临时存储
        public List<string> ContourLayers
        {
            get { return _currentSettings?.ContourLayers ?? new List<string>(); }
            set { if (_currentSettings != null) _currentSettings.ContourLayers = value; }
        }

        public List<string> ElevationTextLayers
        {
            get { return _currentSettings?.ElevationTextLayers ?? new List<string>(); }
            set { if (_currentSettings != null) _currentSettings.ElevationTextLayers = value; }
        }

        /// <summary>
        /// 外部调用以通知设置已在内存中更新（但未必已保存到文件），仅用于界面实时刷新。
        /// H3 · 不再递增版本：Save() 成功时已 bump 一次，这里再 bump 会让一次保存虚增两次，
        /// 导致 SectionSession.Stale 误报「设置已变更请重出图」。预览联动仍通过事件广播实现。
        /// </summary>
        public void NotifySettingsUpdated()
        {
            RaiseSettingsChanged();
        }

        #endregion

        #region 序列化方法

        /// <summary>
        /// 简单的JSON序列化
        /// 不依赖第三方库，使用System.Web或手写JSON
        /// 实际项目建议使用Newtonsoft.Json
        /// </summary>
        private string SerializeToJson(ProfileStyleSettings s)
        {
            // 手写JSON序列化（简单版，能读写就行）
            using (StringWriter sw = new StringWriter())
            {
                sw.WriteLine("{");
                sw.WriteLine($"  \"MapScale\": {s.MapScale.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"HorizontalScale\": {s.HorizontalScale.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"VerticalScale\": {s.VerticalScale.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ProfileLineLayer\": \"{EscapeJson(s.ProfileLineLayer)}\",");
                sw.WriteLine($"  \"AxisLayer\": \"{EscapeJson(s.AxisLayer)}\",");
                sw.WriteLine($"  \"GridLayer\": \"{EscapeJson(s.GridLayer)}\",");
                sw.WriteLine($"  \"TextLayer\": \"{EscapeJson(s.TextLayer)}\",");
                sw.WriteLine($"  \"TitleLayer\": \"{EscapeJson(s.TitleLayer)}\",");
                sw.WriteLine($"  \"ProfileLineColor\": {s.ProfileLineColor.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"AxisColor\": {s.AxisColor.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"GridColor\": {s.GridColor.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"TextColor\": {s.TextColor.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ProfileLineWidth\": {s.ProfileLineWidth.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"AxisLineWidth\": {s.AxisLineWidth.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"GridLineWidth\": {s.GridLineWidth.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"TextStyleName\": \"{EscapeJson(s.TextStyleName)}\",");
                sw.WriteLine($"  \"TitleHeight\": {s.TitleHeight.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"AnnotationHeight\": {s.AnnotationHeight.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"TickLabelHeight\": {s.TickLabelHeight.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ShowGridLines\": {s.ShowGridLines.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowKeyPointNumbers\": {s.ShowKeyPointNumbers.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowScaleBar\": {s.ShowScaleBar.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowDirection\": {s.ShowDirection.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowFill\": {s.ShowFill.ToString().ToLower()},");
                sw.WriteLine($"  \"LeftMargin\": {s.LeftMargin.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"RightMargin\": {s.RightMargin.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"BottomMargin\": {s.BottomMargin.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"TopMargin\": {s.TopMargin.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"DistancePrecision\": {s.DistancePrecision.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ElevationPrecision\": {s.ElevationPrecision.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"CoordinatePrecision\": {s.CoordinatePrecision.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"DefaultTitle\": \"{EscapeJson(s.DefaultTitle)}\",");
                sw.WriteLine($"  \"ContourLayers\": [{string.Join(",", s.ContourLayers.Select(l => $"\"{EscapeJson(l)}\""))}],");
                sw.WriteLine($"  \"ElevationTextLayers\": [{string.Join(",", s.ElevationTextLayers.Select(l => $"\"{EscapeJson(l)}\""))}],");
                sw.WriteLine($"  \"ElevationTextSearchRadius\": {s.ElevationTextSearchRadius.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ExtendEnabled\": {s.ExtendEnabled.ToString().ToLower()},");
                sw.WriteLine($"  \"ExtendDistance\": {s.ExtendDistance.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ElevationZoom\": {s.ElevationZoom.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"BoreholeEnabled\": {s.BoreholeEnabled.ToString().ToLower()},");
                sw.WriteLine($"  \"BoreholeBlockName\": \"{EscapeJson(s.BoreholeBlockName)}\",");
                sw.WriteLine($"  \"BoreholeSearchRadius\": {s.BoreholeSearchRadius.ToString(CultureInfo.InvariantCulture)},");
                // 这 5 项直接影响 ProfileWorkflow 的扫描范围与曲线采样密度，
                // 早期手写序列化漏掉它们，导致「保存为默认」后重开 AutoCAD 静默回落默认值。
                sw.WriteLine($"  \"BufferAsPercent\": {s.BufferAsPercent.ToString().ToLower()},");
                sw.WriteLine($"  \"BufferPercent\": {s.BufferPercent.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ScanBufferUnits\": {s.ScanBufferUnits.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"SamplePointsPerCurve\": {s.SamplePointsPerCurve.ToString(CultureInfo.InvariantCulture)},");
                // V3.1 新开关：任何一项漏写都会导致"保存后重开 AutoCAD 静默回落默认值"，
                // 表现为用户在界面里改的设置不生效，比不提供开关更糟。
                sw.WriteLine($"  \"DrawingUnitMode\": {s.DrawingUnitMode.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"UseElevationPoints\": {s.UseElevationPoints.ToString().ToLower()},");
                sw.WriteLine($"  \"PointSearchWidth\": {s.PointSearchWidth.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ZeroElevationStrategy\": {s.ZeroElevationStrategy.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"IncludeBlocks\": {s.IncludeBlocks.ToString().ToLower()},");
                // V3.31.0 · 迁移标记：只标识「这份配置已被新版本读过一次」，
                // 值本身不参与往返比较，因此写成常量 true。
                sw.WriteLine("  \"BlockScanMigrated331\": true,");
                sw.WriteLine($"  \"IncludeXrefs\": {s.IncludeXrefs.ToString().ToLower()},");
                sw.WriteLine($"  \"IncludeFrozenLayers\": {s.IncludeFrozenLayers.ToString().ToLower()},");
                sw.WriteLine($"  \"NestedEntityLimit\": {s.NestedEntityLimit.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"UsePreflight\": {s.UsePreflight.ToString().ToLower()},");
                sw.WriteLine($"  \"PreflightGapFactor\": {s.PreflightGapFactor.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"PreflightAutoCsv\": {s.PreflightAutoCsv.ToString().ToLower()},");
                sw.WriteLine($"  \"UseCecsCheck\": {s.UseCecsCheck.ToString().ToLower()},");
                sw.WriteLine($"  \"UsePreviewConfirm\": {s.UsePreviewConfirm.ToString().ToLower()},");
                sw.WriteLine($"  \"InsertPointMode\": {s.InsertPointMode.ToString(CultureInfo.InvariantCulture)},");
                // V3.5.0 数据层纠偏开关：漏写会让"保存后重开 AutoCAD 静默回落默认值"。
                sw.WriteLine($"  \"UseLegacyLayerFallback\": {s.UseLegacyLayerFallback.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowAditAuxLabel\": {s.ShowAditAuxLabel.ToString().ToLower()},");
                sw.WriteLine($"  \"RequireZeroElevationForPmLabel\": {s.RequireZeroElevationForPmLabel.ToString().ToLower()},");
                sw.WriteLine($"  \"UseLegacyRulerRange\": {s.UseLegacyRulerRange.ToString().ToLower()},");
                sw.WriteLine($"  \"AutoTickInterval\": {s.AutoTickInterval.ToString().ToLower()},");
                sw.WriteLine($"  \"UseStructuredLabelLane\": {s.UseStructuredLabelLane.ToString().ToLower()},");
                // V3.6.1 采集选择权：漏写会让用户在 QP 命令里选的 0 值去向 / 图层 / 钻孔
                // 重开 AutoCAD 后静默回落出厂默认，表现为「选择没有了」。
                sw.WriteLine($"  \"ZeroElevationMode\": {s.ZeroElevationMode.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ByLayer\": {s.ByLayer.ToString().ToLower()},");
                sw.WriteLine($"  \"TerrainLayers\": \"{EscapeJson(s.TerrainLayers)}\",");
                sw.WriteLine($"  \"GeologyLayers\": \"{EscapeJson(s.GeologyLayers)}\",");
                sw.WriteLine($"  \"AditLayers\": \"{EscapeJson(s.AditLayers)}\",");
                // V3.2 图式字典：写成单行 JSON 对象，沿用本文件逐行反序列化的约定。
                sw.WriteLine($"  \"TextHeights\": {SerializeDoubleMap(s.TextHeights)},");
                sw.WriteLine($"  \"LayerMap\": {SerializeStringMap(s.LayerMap)},");
                sw.WriteLine($"  \"LayerColors\": {SerializeIntMap(s.LayerColors)},");
                sw.WriteLine($"  \"UseShxTextStyle\": {s.UseShxTextStyle.ToString().ToLower()},");
                sw.WriteLine($"  \"UnitLabel\": \"{EscapeJson(s.UnitLabel)}\",");
                sw.WriteLine($"  \"TemplateName\": \"{EscapeJson(s.TemplateName)}\",");
                // V3.16.0 图名与比例尺注记：漏写任何一项都会导致「保存后重开 AutoCAD 静默回落默认值」，
                // 表现为用户勾选了却没有图名 / 比例尺，因此 16 项逐项落盘、逐项容错读取。
                sw.WriteLine($"  \"AnnotationEnabled\": {s.AnnotationEnabled.ToString().ToLower()},");
                sw.WriteLine($"  \"AnnotationPreset\": {s.AnnotationPreset.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ChartTitle\": \"{EscapeJson(s.ChartTitle)}\",");
                sw.WriteLine($"  \"ChartTitleHeight\": {s.ChartTitleHeight.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ScaleNoteHeightStep\": {s.ScaleNoteHeightStep.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ChartTitleUnderline\": {s.ChartTitleUnderline.ToString().ToLower()},");
                sw.WriteLine($"  \"ProfileNumber\": \"{EscapeJson(s.ProfileNumber)}\",");
                sw.WriteLine($"  \"ElevationDatum\": \"{EscapeJson(s.ElevationDatum)}\",");
                sw.WriteLine($"  \"ElevationDatumEnabled\": {s.ElevationDatumEnabled.ToString().ToLower()},");
                // V3.60.0 · 补齐 UseLegacySegmentScan 持久化（CFG-002 往返保真暴露的旧缺口）。
                sw.WriteLine($"  \"UseLegacySegmentScan\": {s.UseLegacySegmentScan.ToString().ToLower()},");
                sw.WriteLine($"  \"ChartTitlePosition\": {s.ChartTitlePosition.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ScaleSpecPosition\": {s.ScaleSpecPosition.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ScaleSpecStyle\": {s.ScaleSpecStyle.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ScaleNumberFormat\": {s.ScaleNumberFormat.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ForceSeparate\": {s.ForceSeparate.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowExaggeration\": {s.ShowExaggeration.ToString().ToLower()},");
                sw.WriteLine($"  \"StabilitySection\": {s.StabilitySection.ToString().ToLower()},");
                sw.WriteLine($"  \"ScaleSpecLayer\": \"{EscapeJson(s.ScaleSpecLayer)}\",");
                sw.WriteLine($"  \"RulerRangeAuto\": {s.RulerRangeAuto.ToString().ToLower()},");
                sw.WriteLine($"  \"RulerAutoMigrated\": {s.RulerAutoMigrated.ToString().ToLower()},");
                sw.WriteLine($"  \"RulerMinElevationText\": \"{EscapeJson(s.RulerMinElevationText)}\",");
                sw.WriteLine($"  \"RulerMaxElevationText\": \"{EscapeJson(s.RulerMaxElevationText)}\",");
                // V3.21.0：标尺精度三项——作用于图面刻度，漏写会让「保存后重开 AutoCAD 静默回落 10 m」。
                sw.WriteLine($"  \"RulerTickY\": {s.RulerTickY.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"RulerTickX\": {s.RulerTickX.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"RulerTickDigits\": {s.RulerTickDigits.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"ProfileLineLinetype\": \"{EscapeJson(s.ProfileLineLinetype)}\",");
                // V3.41.0 · CASS 高程点采集模式：持久化供下次启动读取。
                sw.WriteLine($"  \"SourceMode\": {s.SourceMode.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"CassCombineMode\": {s.CassCombineMode.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"CassPickRule\": {s.CassPickRule.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"CassDensityPreset\": {s.CassDensityPreset.ToString(CultureInfo.InvariantCulture)},");
                sw.WriteLine($"  \"CassManualDeltaText\": \"{EscapeJson(s.CassManualDeltaText ?? "")}\",");
                sw.WriteLine($"  \"CassAllowUncoded\": {s.CassAllowUncoded.ToString().ToLower()},");
                sw.WriteLine($"  \"CassUseMerge\": {s.CassUseMerge.ToString().ToLower()},");
                sw.WriteLine($"  \"CassDesensitizeExport\": {s.CassDesensitizeExport.ToString().ToLower()}");
                sw.WriteLine("}");
                return sw.ToString();
            }
        }

        /// <summary>
        /// 简单的JSON反序列化
        /// 容错性较差，仅用于简单配置
        /// </summary>
        /// <summary>
        /// V3.56.0 · 手写 JSON 结构完整性校验（括号配平 + 字符串引号闭合）。
        /// 逐字段容错的前提是文件结构合法：截断文件不得被当作有效配置解析。
        /// </summary>
        private static bool IsWellFormedJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return false;
            var stack = new System.Collections.Generic.Stack<char>();
            bool inString = false, escaped = false, started = false, closedRoot = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped) { escaped = false; continue; }
                    if (c == '\\') { escaped = true; continue; }
                    if (c == '"') inString = false;
                    continue;
                }
                if (char.IsWhiteSpace(c)) continue;
                if (!started)
                {
                    if (c != '{') return false;
                    started = true;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '{' || c == '[') { stack.Push(c); continue; }
                if (c == '}' || c == ']')
                {
                    char want = c == '}' ? '{' : '[';
                    if (stack.Count == 0 || stack.Peek() != want) return false;
                    stack.Pop();
                    if (stack.Count == 0) closedRoot = true;
                    continue;
                }
                if (closedRoot) return false;
            }
            return started && closedRoot && !inString && !escaped && stack.Count == 0;
        }

        private ProfileStyleSettings DeserializeFromJson(string json)
        {
            // V3.56.0 · 先做结构校验，截断/未闭合 JSON 一律拒绝，绝不让半截值覆盖用户设置。
            if (!IsWellFormedJson(json))
            {
                Utils.Logger.Error("配置文件 JSON 结构不完整或引号未闭合，已拒绝解析（保留当前内存设置）。");
                return null;
            }
            // 逐字段容错：某个字段坏了只保留该项默认值，不再让整份配置回退、
            // 也不会因一个手改过的数字把用户全部设置丢掉。
            ProfileStyleSettings s = new ProfileStyleSettings();
            try
            {
                StringReader sr = new StringReader(json);
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    line = line.Trim().TrimEnd(',');
                    if (line.StartsWith("{") || line.StartsWith("}")) continue;

                    int colonIdx = line.IndexOf(':');
                    if (colonIdx < 0) continue;

                    string key = line.Substring(0, colonIdx).Trim().Trim('"');
                    string val = line.Substring(colonIdx + 1).Trim().Trim(',');

                    switch (key)
                    {
                        case "MapScale": s.MapScale = ParseInt(val, s.MapScale); break;
                        case "HorizontalScale": s.HorizontalScale = ParseInt(val, s.HorizontalScale); break;
                        case "VerticalScale": s.VerticalScale = ParseInt(val, s.VerticalScale); break;
                        case "ProfileLineLayer": s.ProfileLineLayer = ParseString(val, s.ProfileLineLayer); break;
                        case "AxisLayer": s.AxisLayer = ParseString(val, s.AxisLayer); break;
                        case "GridLayer": s.GridLayer = ParseString(val, s.GridLayer); break;
                        case "TextLayer": s.TextLayer = ParseString(val, s.TextLayer); break;
                        case "TitleLayer": s.TitleLayer = ParseString(val, s.TitleLayer); break;
                        case "ProfileLineColor": s.ProfileLineColor = ParseInt(val, s.ProfileLineColor); break;
                        case "AxisColor": s.AxisColor = ParseInt(val, s.AxisColor); break;
                        case "GridColor": s.GridColor = ParseInt(val, s.GridColor); break;
                        case "TextColor": s.TextColor = ParseInt(val, s.TextColor); break;
                        case "ProfileLineWidth": s.ProfileLineWidth = ParseDouble(val, s.ProfileLineWidth); break;
                        case "AxisLineWidth": s.AxisLineWidth = ParseDouble(val, s.AxisLineWidth); break;
                        case "GridLineWidth": s.GridLineWidth = ParseDouble(val, s.GridLineWidth); break;
                        case "TextStyleName": s.TextStyleName = ParseString(val, s.TextStyleName); break;
                        case "TitleHeight": s.TitleHeight = ParseDouble(val, s.TitleHeight); break;
                        case "AnnotationHeight": s.AnnotationHeight = ParseDouble(val, s.AnnotationHeight); break;
                        case "TickLabelHeight": s.TickLabelHeight = ParseDouble(val, s.TickLabelHeight); break;
                        case "ShowGridLines": s.ShowGridLines = ParseBool(val, s.ShowGridLines); break;
                        case "ShowKeyPointNumbers": s.ShowKeyPointNumbers = ParseBool(val, s.ShowKeyPointNumbers); break;
                        case "ShowScaleBar": s.ShowScaleBar = ParseBool(val, s.ShowScaleBar); break;
                        case "ShowDirection": s.ShowDirection = ParseBool(val, s.ShowDirection); break;
                        case "ShowFill": s.ShowFill = ParseBool(val, s.ShowFill); break;
                        case "LeftMargin": s.LeftMargin = ParseDouble(val, s.LeftMargin); break;
                        case "RightMargin": s.RightMargin = ParseDouble(val, s.RightMargin); break;
                        case "BottomMargin": s.BottomMargin = ParseDouble(val, s.BottomMargin); break;
                        case "TopMargin": s.TopMargin = ParseDouble(val, s.TopMargin); break;
                        case "DistancePrecision": s.DistancePrecision = ParseInt(val, s.DistancePrecision); break;
                        case "ElevationPrecision": s.ElevationPrecision = ParseInt(val, s.ElevationPrecision); break;
                        case "CoordinatePrecision": s.CoordinatePrecision = ParseInt(val, s.CoordinatePrecision); break;
                        case "DefaultTitle": s.DefaultTitle = ParseString(val, s.DefaultTitle); break;
                        case "ContourLayers": s.ContourLayers = ParseStringList(val); break;
                        case "ElevationTextLayers": s.ElevationTextLayers = ParseStringList(val); break;
                        case "ElevationTextSearchRadius": s.ElevationTextSearchRadius = ParseDouble(val, s.ElevationTextSearchRadius); break;
                        case "ExtendEnabled": s.ExtendEnabled = ParseBool(val, s.ExtendEnabled); break;
                        case "ExtendDistance": s.ExtendDistance = ParseDouble(val, s.ExtendDistance); break;
                        case "ElevationZoom": s.ElevationZoom = ParseDouble(val, s.ElevationZoom); break;
                        case "BoreholeEnabled": s.BoreholeEnabled = ParseBool(val, s.BoreholeEnabled); break;
                        case "BoreholeBlockName": s.BoreholeBlockName = ParseString(val, s.BoreholeBlockName); break;
                        case "BoreholeSearchRadius": s.BoreholeSearchRadius = ParseDouble(val, s.BoreholeSearchRadius); break;
                        case "BufferAsPercent": s.BufferAsPercent = ParseBool(val, s.BufferAsPercent); break;
                        case "BufferPercent": s.BufferPercent = ParseDouble(val, s.BufferPercent); break;
                        case "ScanBufferUnits": s.ScanBufferUnits = ParseDouble(val, s.ScanBufferUnits); break;
                        case "SamplePointsPerCurve": s.SamplePointsPerCurve = ParseInt(val, s.SamplePointsPerCurve); break;
                        case "ProfileLineLinetype": s.ProfileLineLinetype = ParseString(val, s.ProfileLineLinetype); break;
                        case "TextHeights": s.TextHeights = ParseDoubleMap(val); break;
                        case "LayerMap": s.LayerMap = ParseStringMap(val); break;
                        case "LayerColors": s.LayerColors = ParseIntMap(val); break;
                        case "UseShxTextStyle": s.UseShxTextStyle = ParseBool(val, s.UseShxTextStyle); break;
                        case "UnitLabel": s.UnitLabel = ParseString(val, s.UnitLabel); break;
                        case "TemplateName": s.TemplateName = ParseString(val, s.TemplateName); break;
                        case "DrawingUnitMode": s.DrawingUnitMode = ParseInt(val, s.DrawingUnitMode); break;
                        case "UseElevationPoints": s.UseElevationPoints = ParseBool(val, s.UseElevationPoints); break;
                        case "PointSearchWidth": s.PointSearchWidth = ParseDouble(val, s.PointSearchWidth); break;
                        case "ZeroElevationStrategy": s.ZeroElevationStrategy = ParseInt(val, s.ZeroElevationStrategy); break;
                        case "IncludeBlocks": s.IncludeBlocks = ParseBool(val, s.IncludeBlocks); break;
                        case "BlockScanMigrated331": break; // 迁移标记，无对应设置字段
                        case "IncludeXrefs": s.IncludeXrefs = ParseBool(val, s.IncludeXrefs); break;
                        case "IncludeFrozenLayers": s.IncludeFrozenLayers = ParseBool(val, s.IncludeFrozenLayers); break;
                        case "NestedEntityLimit": s.NestedEntityLimit = ParseInt(val, s.NestedEntityLimit); break;
                        case "UsePreflight": s.UsePreflight = ParseBool(val, s.UsePreflight); break;
                        case "PreflightGapFactor": s.PreflightGapFactor = ParseDouble(val, s.PreflightGapFactor); break;
                        case "PreflightAutoCsv": s.PreflightAutoCsv = ParseBool(val, s.PreflightAutoCsv); break;
                        case "UseCecsCheck": s.UseCecsCheck = ParseBool(val, s.UseCecsCheck); break;
                        case "UsePreviewConfirm": s.UsePreviewConfirm = ParseBool(val, s.UsePreviewConfirm); break;
                        case "InsertPointMode": s.InsertPointMode = ParseInt(val, s.InsertPointMode); break;
                        case "UseLegacyLayerFallback": s.UseLegacyLayerFallback = ParseBool(val, s.UseLegacyLayerFallback); break;
                        case "ShowAditAuxLabel": s.ShowAditAuxLabel = ParseBool(val, s.ShowAditAuxLabel); break;
                        case "RequireZeroElevationForPmLabel": s.RequireZeroElevationForPmLabel = ParseBool(val, s.RequireZeroElevationForPmLabel); break;
                        case "UseLegacyRulerRange": s.UseLegacyRulerRange = ParseBool(val, s.UseLegacyRulerRange); break;
                        case "AutoTickInterval": s.AutoTickInterval = ParseBool(val, s.AutoTickInterval); break;
                        case "UseStructuredLabelLane": s.UseStructuredLabelLane = ParseBool(val, s.UseStructuredLabelLane); break;
                        case "ZeroElevationMode": s.ZeroElevationMode = ParseInt(val, s.ZeroElevationMode); break;
                        case "ByLayer": s.ByLayer = ParseBool(val, s.ByLayer); break;
                        case "TerrainLayers": s.TerrainLayers = ParseString(val, s.TerrainLayers); break;
                        case "GeologyLayers": s.GeologyLayers = ParseString(val, s.GeologyLayers); break;
                        case "AditLayers": s.AditLayers = ParseString(val, s.AditLayers); break;
                        // V3.16.0：旧 settings.json 缺这些字段时，ProfileStyleSettings 构造函数的
                        // 出厂默认值已经就位，ParseXxx 的 fallback 也只是取当前值，保证不勾选仍零新增实体。
                        case "AnnotationEnabled": s.AnnotationEnabled = ParseBool(val, s.AnnotationEnabled); break;
                        case "AnnotationPreset": s.AnnotationPreset = ParseInt(val, s.AnnotationPreset); break;
                        case "ChartTitle": s.ChartTitle = ParseString(val, s.ChartTitle); break;
                        case "ChartTitleHeight": s.ChartTitleHeight = ParseDouble(val, s.ChartTitleHeight); break;
                        case "ScaleNoteHeightStep": s.ScaleNoteHeightStep = ParseInt(val, s.ScaleNoteHeightStep); break;
                        case "ChartTitleUnderline": s.ChartTitleUnderline = ParseBool(val, s.ChartTitleUnderline); break;
                        case "ProfileNumber": s.ProfileNumber = ParseString(val, s.ProfileNumber); break;
                        case "ElevationDatum": s.ElevationDatum = ParseString(val, s.ElevationDatum); break;
                        case "ElevationDatumEnabled": s.ElevationDatumEnabled = ParseBool(val, s.ElevationDatumEnabled); break;
                        case "UseLegacySegmentScan": s.UseLegacySegmentScan = ParseBool(val, s.UseLegacySegmentScan); break;
                        case "ChartTitlePosition": s.ChartTitlePosition = ParseInt(val, s.ChartTitlePosition); break;
                        case "ScaleSpecPosition": s.ScaleSpecPosition = ParseInt(val, s.ScaleSpecPosition); break;
                        case "ScaleSpecStyle": s.ScaleSpecStyle = ParseInt(val, s.ScaleSpecStyle); break;
                        case "ScaleNumberFormat": s.ScaleNumberFormat = ParseInt(val, s.ScaleNumberFormat); break;
                        case "ForceSeparate": s.ForceSeparate = ParseBool(val, s.ForceSeparate); break;
                        case "ShowExaggeration": s.ShowExaggeration = ParseBool(val, s.ShowExaggeration); break;
                        case "StabilitySection": s.StabilitySection = ParseBool(val, s.StabilitySection); break;
                        case "ScaleSpecLayer": s.ScaleSpecLayer = ParseString(val, s.ScaleSpecLayer); break;
                        case "RulerRangeAuto": s.RulerRangeAuto = ParseBool(val, s.RulerRangeAuto); break;
                        case "RulerAutoMigrated": s.RulerAutoMigrated = ParseBool(val, s.RulerAutoMigrated); break;
                        case "RulerMinElevationText": s.RulerMinElevationText = ParseString(val, s.RulerMinElevationText); break;
                        case "RulerMaxElevationText": s.RulerMaxElevationText = ParseString(val, s.RulerMaxElevationText); break;
                        // V3.21.0：标尺精度三项容错读取，缺字段时回落出厂 10 / 整数。
                        case "RulerTickY": s.RulerTickY = ParseDouble(val, s.RulerTickY); break;
                        case "RulerTickX": s.RulerTickX = ParseDouble(val, s.RulerTickX); break;
                        case "RulerTickDigits": s.RulerTickDigits = ParseInt(val, s.RulerTickDigits); break;
                        // V3.41.0 · CASS 高程点采集模式：缺键回落出厂 0（原模式），旧配置不改也能启动。
                        case "SourceMode": s.SourceMode = ParseInt(val, s.SourceMode); break;
                        case "CassCombineMode": s.CassCombineMode = ParseInt(val, s.CassCombineMode); break;
                        case "CassPickRule": s.CassPickRule = ParseInt(val, s.CassPickRule); break;
                        case "CassDensityPreset": s.CassDensityPreset = ParseInt(val, s.CassDensityPreset); break;
                        case "CassManualDeltaText": s.CassManualDeltaText = ParseString(val, s.CassManualDeltaText); break;
                        case "CassAllowUncoded": s.CassAllowUncoded = ParseBool(val, s.CassAllowUncoded); break;
                        case "CassUseMerge": s.CassUseMerge = ParseBool(val, s.CassUseMerge); break;
                        case "CassDesensitizeExport": s.CassDesensitizeExport = ParseBool(val, s.CassDesensitizeExport); break;
                    }
                }
                // V3.16.2：旧配置里的图名占位值（CS / 空 / 地形剖面图）迁移为出厂模板，
                // 让「图名文字」在界面、日志、导出的模板与最终出图里逐字一致；
                // 用户真正自定义的图名原样保留，迁移不覆盖任何有效输入。
                s.ChartTitle = CadSectionTool.Core.AnnotationDefaults.NormalizeChartTitle(s.ChartTitle);
                s.ElevationDatum = CadSectionTool.Core.AnnotationDefaults.EffectiveDatum(s.ElevationDatum);
                // V3.31.0 · 一次性迁移：老配置里显式写死的 IncludeBlocks=false 会让
                // 「块内相交线默认采集」永远不生效；仅迁移一次，之后完全尊重用户勾选。
                bool migrated331 = json.IndexOf("\"BlockScanMigrated331\"",
                    StringComparison.Ordinal) >= 0;
                if (!migrated331) s.IncludeBlocks = true;
                return s;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"反序列化配置失败：{ex.Message}", ex);
                // V3.56.0 · 异常时返回 null，不把部分填充对象冒充有效配置。
                return null;
            }
        }

        // 模板服务复用同一份手写 JSON：这层公共包装让 .qptpl 与 settings.json 格式天然一致。
        public string SerializePublic(ProfileStyleSettings settings)
        {
            return SerializeToJson(settings);
        }

        public ProfileStyleSettings ParsePublic(string json)
        {
            return DeserializeFromJson(json);
        }

        private static string SerializeDoubleMap(Dictionary<string, double> map)
        {
            if (map == null) return "{}";
            return "{" + string.Join(",", map.Select(kv =>
                "\"" + EscapeJsonStatic(kv.Key) + "\":" + kv.Value.ToString(CultureInfo.InvariantCulture))) + "}";
        }

        private static string SerializeStringMap(Dictionary<string, string> map)
        {
            if (map == null) return "{}";
            return "{" + string.Join(",", map.Select(kv =>
                "\"" + EscapeJsonStatic(kv.Key) + "\":\"" + EscapeJsonStatic(kv.Value) + "\"")) + "}";
        }

        private static string SerializeIntMap(Dictionary<string, int> map)
        {
            if (map == null) return "{}";
            return "{" + string.Join(",", map.Select(kv =>
                "\"" + EscapeJsonStatic(kv.Key) + "\":" + kv.Value.ToString(CultureInfo.InvariantCulture))) + "}";
        }

        /// <summary>
        /// R2/P0-5 · 按 JSON 字符串字面量切分对象，而不是裸逗号切分。
        /// AutoCAD 图层名允许含逗号（禁用字符不含 ','），旧实现会把 "土层,粉质黏土"
        /// 截成两段并静默丢配置。状态机与 ParseStringList 同口径：处理 \" 与 \\ 转义。
        /// </summary>
        private static IEnumerable<KeyValuePair<string, string>> MapPairs(string val)
        {
            string body = (val ?? "").Trim();
            if (body.StartsWith("{") && body.EndsWith("}")) body = body.Substring(1, body.Length - 2);

            int i = 0;
            while (i < body.Length)
            {
                // key：跳到下一个带引号的字符串
                while (i < body.Length && body[i] != '"') i++;
                if (i >= body.Length) break;
                var keySb = new System.Text.StringBuilder();
                i++;
                while (i < body.Length)
                {
                    char c = body[i];
                    if (c == '\\' && i + 1 < body.Length) { keySb.Append(c); keySb.Append(body[i + 1]); i += 2; continue; }
                    if (c == '"') { i++; break; }
                    keySb.Append(c); i++;
                }

                // 冒号
                while (i < body.Length && body[i] != ':') i++;
                if (i >= body.Length) break;
                i++;

                // value：两种形态都要支持——
                // ① 带引号字符串（LayerMap，可含逗号）："土层,粉质黏土"
                // ② 裸数值（TextHeights / LayerColors 经 ParseDoubleMap 复用本方法）：3、2.5
                // 旧实现只认引号会漏掉全部数字条目，导致 V3.2 往返测试丢 TickLabel 键。
                while (i < body.Length && (body[i] == ',' || char.IsWhiteSpace(body[i]))) i++;
                if (i >= body.Length) break;
                string valueText;
                if (body[i] == '"')
                {
                    var valSb = new System.Text.StringBuilder();
                    i++;
                    while (i < body.Length)
                    {
                        char c = body[i];
                        if (c == '\\' && i + 1 < body.Length) { valSb.Append(c); valSb.Append(body[i + 1]); i += 2; continue; }
                        if (c == '"') { i++; break; }
                        valSb.Append(c); i++;
                    }
                    valueText = UnescapeJsonStatic(valSb.ToString());
                }
                else
                {
                    int vs = i;
                    while (i < body.Length && body[i] != ',') i++;
                    valueText = body.Substring(vs, i - vs).Trim();
                }

                string key = UnescapeJsonStatic(keySb.ToString());
                if (key.Length > 0)
                    yield return new KeyValuePair<string, string>(key, valueText);
            }
        }

        private static Dictionary<string, double> ParseDoubleMap(string val)
        {
            Dictionary<string, double> r = new Dictionary<string, double>();
            foreach (KeyValuePair<string, string> kv in MapPairs(val))
            {
                double v;
                if (double.TryParse(kv.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) &&
                    !double.IsNaN(v) && !double.IsInfinity(v)) r[kv.Key] = v;
            }
            return r;
        }

        private static Dictionary<string, string> ParseStringMap(string val)
        {
            Dictionary<string, string> r = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in MapPairs(val)) r[kv.Key] = kv.Value;
            return r;
        }

        private static Dictionary<string, int> ParseIntMap(string val)
        {
            Dictionary<string, int> r = new Dictionary<string, int>();
            foreach (KeyValuePair<string, string> kv in MapPairs(val))
            {
                int v;
                if (int.TryParse(kv.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) r[kv.Key] = v;
            }
            return r;
        }

        private static int ParseInt(string val, int fallback)
        {
            return int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int r)
                ? r : fallback;
        }

        private static double ParseDouble(string val, double fallback)
        {
            return double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double r)
                   && !double.IsNaN(r) && !double.IsInfinity(r)
                ? r : fallback;
        }

        private static bool ParseBool(string val, bool fallback)
        {
            return bool.TryParse(val.Trim().Trim('"'), out bool r) ? r : fallback;
        }

        private static string ParseString(string val, string fallback)
        {
            string raw = val.Trim();
            if (raw.Length >= 2 && raw[0] == '"' && raw[raw.Length - 1] == '"')
                return UnescapeJsonStatic(raw.Substring(1, raw.Length - 2));
            return string.IsNullOrEmpty(raw) ? fallback : raw;
        }

/// <summary>
        /// JSON字符串转义
        /// </summary>
        private string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return EscapeJsonStatic(s);
        }

        private static string EscapeJsonStatic(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        private static string UnescapeJsonStatic(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length)
                {
                    sb.Append(c);
                    continue;
                }
                char n = s[++i];
                switch (n)
                {
                    case '\\': sb.Append('\\'); break;
                    case '"': sb.Append('"'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 < s.Length &&
                            int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber,
                                CultureInfo.InvariantCulture, out int code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        else sb.Append(n);
                        break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// 按 JSON 字符串字面量切分数组，而不是简单按逗号 Split：
        /// 图层名允许含逗号、转义引号和反斜杠。
        /// </summary>
        private static List<string> ParseStringList(string jsonArray)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(jsonArray)) return result;

            int i = 0;
            while (i < jsonArray.Length)
            {
                while (i < jsonArray.Length && jsonArray[i] != '"') i++;
                if (i >= jsonArray.Length) break;
                i++;

                var sb = new System.Text.StringBuilder();
                while (i < jsonArray.Length)
                {
                    char c = jsonArray[i];
                    if (c == '\\' && i + 1 < jsonArray.Length)
                    {
                        sb.Append(c);
                        sb.Append(jsonArray[i + 1]);
                        i += 2;
                        continue;
                    }
                    if (c == '"')
                    {
                        i++;
                        break;
                    }
                    sb.Append(c);
                    i++;
                }
                result.Add(UnescapeJsonStatic(sb.ToString()));
            }
            return result;
        }

#endregion
    }
}
