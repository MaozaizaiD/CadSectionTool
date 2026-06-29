using System;
using System.IO;
using System.Collections.Generic;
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

        private void OnSettingsChanged()
        {
            try { SettingsChanged?.Invoke(this, EventArgs.Empty); } catch { }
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
                if (string.IsNullOrEmpty(json))
                {
                    return false;
                }

                // 使用JSON反序列化
                // 这里使用System.Web.Script.Serialization或Newtonsoft.Json
                // 为减少依赖，暂时用简单的键值对方式存储
                // 实际项目建议使用Newtonsoft.Json

                ProfileStyleSettings loaded = DeserializeFromJson(json);
                if (loaded != null)
                {
                    _currentSettings = loaded;
                    Utils.Logger.Info("配置加载成功。");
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
                File.WriteAllText(_configFilePath, json);

                Utils.Logger.Info($"配置已保存到：{_configFilePath}");
                // 通知订阅者
                OnSettingsChanged();
                return true;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"保存配置失败：{ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// 重置为默认设置
        /// </summary>
        public void Reset()
        {
            _currentSettings = new ProfileStyleSettings();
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
                    _currentSettings = loaded;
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
            // 等高线图层列表存储在单独的配置中
            // 这里简化处理，放在Settings中
            // 实际项目可以分开存储
            _contourLayers = layers ?? new List<string>();
        }

        // 临时存储等高线图层列表
        private List<string> _contourLayers = new List<string>();
        public List<string> ContourLayers
        {
            get { return _contourLayers; }
        }

        /// <summary>
        /// 外部调用以通知设置已在内存中更新（但未必已保存到文件）
        /// 用于在设置界面实时预览参数变更
        /// </summary>
        public void NotifySettingsUpdated()
        {
            OnSettingsChanged();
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
                sw.WriteLine($"  \"MapScale\": {s.MapScale},");
                sw.WriteLine($"  \"HorizontalScale\": {s.HorizontalScale},");
                sw.WriteLine($"  \"VerticalScale\": {s.VerticalScale},");
                sw.WriteLine($"  \"ProfileLineLayer\": \"{EscapeJson(s.ProfileLineLayer)}\",");
                sw.WriteLine($"  \"AxisLayer\": \"{EscapeJson(s.AxisLayer)}\",");
                sw.WriteLine($"  \"GridLayer\": \"{EscapeJson(s.GridLayer)}\",");
                sw.WriteLine($"  \"TextLayer\": \"{EscapeJson(s.TextLayer)}\",");
                sw.WriteLine($"  \"TitleLayer\": \"{EscapeJson(s.TitleLayer)}\",");
                sw.WriteLine($"  \"ProfileLineColor\": {s.ProfileLineColor},");
                sw.WriteLine($"  \"AxisColor\": {s.AxisColor},");
                sw.WriteLine($"  \"GridColor\": {s.GridColor},");
                sw.WriteLine($"  \"TextColor\": {s.TextColor},");
                sw.WriteLine($"  \"ProfileLineWidth\": {s.ProfileLineWidth},");
                sw.WriteLine($"  \"AxisLineWidth\": {s.AxisLineWidth},");
                sw.WriteLine($"  \"GridLineWidth\": {s.GridLineWidth},");
                sw.WriteLine($"  \"TextStyleName\": \"{EscapeJson(s.TextStyleName)}\",");
                sw.WriteLine($"  \"TitleHeight\": {s.TitleHeight},");
                sw.WriteLine($"  \"AnnotationHeight\": {s.AnnotationHeight},");
                sw.WriteLine($"  \"TickLabelHeight\": {s.TickLabelHeight},");
                sw.WriteLine($"  \"ShowGridLines\": {s.ShowGridLines.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowKeyPointNumbers\": {s.ShowKeyPointNumbers.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowScaleBar\": {s.ShowScaleBar.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowDirection\": {s.ShowDirection.ToString().ToLower()},");
                sw.WriteLine($"  \"ShowFill\": {s.ShowFill.ToString().ToLower()},");
                sw.WriteLine($"  \"LeftMargin\": {s.LeftMargin},");
                sw.WriteLine($"  \"RightMargin\": {s.RightMargin},");
                sw.WriteLine($"  \"BottomMargin\": {s.BottomMargin},");
                sw.WriteLine($"  \"TopMargin\": {s.TopMargin},");
                sw.WriteLine($"  \"DistancePrecision\": {s.DistancePrecision},");
                sw.WriteLine($"  \"ElevationPrecision\": {s.ElevationPrecision},");
                sw.WriteLine($"  \"CoordinatePrecision\": {s.CoordinatePrecision},");
                sw.WriteLine($"  \"DefaultTitle\": \"{EscapeJson(s.DefaultTitle)}\"");
                sw.WriteLine("}");
                return sw.ToString();
            }
        }

        /// <summary>
        /// 简单的JSON反序列化
        /// 容错性较差，仅用于简单配置
        /// </summary>
        private ProfileStyleSettings DeserializeFromJson(string json)
        {
            try
            {
                ProfileStyleSettings s = new ProfileStyleSettings();

                // 逐行解析（简单实现，仅用于本项目内部格式）
                StringReader sr = new StringReader(json);
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    line = line.Trim().TrimEnd(',');
                    if (line.StartsWith("{") || line.StartsWith("}"))
                        continue;

                    int colonIdx = line.IndexOf(':');
                    if (colonIdx < 0) continue;

                    string key = line.Substring(0, colonIdx).Trim().Trim('"');
                    string val = line.Substring(colonIdx + 1).Trim().Trim(',');

                    switch (key)
                    {
                        case "MapScale": s.MapScale = int.Parse(val); break;
                        case "HorizontalScale": s.HorizontalScale = int.Parse(val); break;
                        case "VerticalScale": s.VerticalScale = int.Parse(val); break;
                        case "ProfileLineLayer": s.ProfileLineLayer = val.Trim('"'); break;
                        case "AxisLayer": s.AxisLayer = val.Trim('"'); break;
                        case "GridLayer": s.GridLayer = val.Trim('"'); break;
                        case "TextLayer": s.TextLayer = val.Trim('"'); break;
                        case "TitleLayer": s.TitleLayer = val.Trim('"'); break;
                        case "ProfileLineColor": s.ProfileLineColor = int.Parse(val); break;
                        case "AxisColor": s.AxisColor = int.Parse(val); break;
                        case "GridColor": s.GridColor = int.Parse(val); break;
                        case "TextColor": s.TextColor = int.Parse(val); break;
                        case "ProfileLineWidth": s.ProfileLineWidth = double.Parse(val); break;
                        case "AxisLineWidth": s.AxisLineWidth = double.Parse(val); break;
                        case "GridLineWidth": s.GridLineWidth = double.Parse(val); break;
                        case "TextStyleName": s.TextStyleName = val.Trim('"'); break;
                        case "TitleHeight": s.TitleHeight = double.Parse(val); break;
                        case "AnnotationHeight": s.AnnotationHeight = double.Parse(val); break;
                        case "TickLabelHeight": s.TickLabelHeight = double.Parse(val); break;
                        case "ShowGridLines": s.ShowGridLines = bool.Parse(val); break;
                        case "ShowKeyPointNumbers": s.ShowKeyPointNumbers = bool.Parse(val); break;
                        case "ShowScaleBar": s.ShowScaleBar = bool.Parse(val); break;
                        case "ShowDirection": s.ShowDirection = bool.Parse(val); break;
                        case "ShowFill": s.ShowFill = bool.Parse(val); break;
                        case "LeftMargin": s.LeftMargin = double.Parse(val); break;
                        case "RightMargin": s.RightMargin = double.Parse(val); break;
                        case "BottomMargin": s.BottomMargin = double.Parse(val); break;
                        case "TopMargin": s.TopMargin = double.Parse(val); break;
                        case "DistancePrecision": s.DistancePrecision = int.Parse(val); break;
                        case "ElevationPrecision": s.ElevationPrecision = int.Parse(val); break;
                        case "CoordinatePrecision": s.CoordinatePrecision = int.Parse(val); break;
                        case "DefaultTitle": s.DefaultTitle = val.Trim('"'); break;
                    }
                }

                return s;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"反序列化配置失败：{ex.Message}", ex);
                return null;
            }
        }

        /// <summary>
        /// JSON字符串转义
        /// </summary>
        private string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r");
        }

        #endregion
    }
}
