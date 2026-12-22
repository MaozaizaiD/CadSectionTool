using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// N9 · 面板选项的显示决策（CAD-free 纯函数层）。
    /// V3.13.0 的 11 项「看得见、改了没反应」设置里，10 项只被旧生成器或未编译文件读取；
    /// 本类把这些设置解析成定稿成图器可消费的一组显式决策，并提供「默认外观不变」的
    /// 可断言契约：全部取出厂默认值时，成图器逐位走 V3.13.0 原路径。
    /// </summary>
    public sealed class UiDisplayOptions
    {
        /// <summary>总开关：false 时成图器按 V3.13.0 行为出图，不读任何桥接项。</summary>
        public bool BridgeEnabled { get; set; }
        public bool ShowGridLines { get; set; }
        public bool ShowKeyPointNumbers { get; set; }
        public bool ShowScaleBar { get; set; }
        public bool ShowDirection { get; set; }
        /// <summary>图名标题开关。V3.13.0 图面没有独立图名，默认关以免改变定稿外观。</summary>
        public bool ShowTitle { get; set; }
        public string DefaultTitle { get; set; }
        public string ProfileLineLayer { get; set; }
        public string AxisLayer { get; set; }
        public string GridLayer { get; set; }
        public string TextLayer { get; set; }
        public string TitleLayer { get; set; }

        /// <summary>
        /// V3.16.0 · 图名与比例尺注记布局配置。默认 Enabled=false；
        /// 由 QpProfileOptions.FromSettings 经 ApplyAnnotation 注入，成图器只读这一份。
        /// </summary>
        public AnnotationConfig Annotation { get; set; }

        public UiDisplayOptions()
        {
            BridgeEnabled = true;
            ShowGridLines = false;
            ShowKeyPointNumbers = true;
            ShowScaleBar = true;
            ShowDirection = true;
            ShowTitle = false;
            DefaultTitle = "";
            ProfileLineLayer = "";
            AxisLayer = "";
            GridLayer = "";
            TextLayer = "";
            TitleLayer = "";
            Annotation = new AnnotationConfig();
        }

        /// <summary>五项输出图层按固定顺序取值，顺序与 LayerRoles 一一对应。</summary>
        public string[] LayerNames()
        {
            return new string[] { ProfileLineLayer, AxisLayer, GridLayer, TextLayer, TitleLayer };
        }
    }

    /// <summary>N9 显式规则：桥接项清单、默认外观判定、图层覆盖判定、界面明示文案。</summary>
    public static class UiOptionCoverage
    {
        /// <summary>V3.13.0 审计台账中的 10 项死选项（ExtendEnabled 随孤儿归档退役）。</summary>
        public static readonly string[] DeadOptionProperties =
        {
            "AxisLayer", "DefaultTitle", "GridLayer", "ProfileLineLayer",
            "ShowDirection", "ShowGridLines", "ShowKeyPointNumbers", "ShowScaleBar",
            "TextLayer", "TitleLayer"
        };

        /// <summary>五项输出图层在成图器中的角色名，顺序与 UiDisplayOptions.LayerNames 一致。</summary>
        public static readonly string[] LayerRoles =
        {
            "ProfileLine", "Axis", "Grid", "Text", "Title"
        };

        /// <summary>出厂默认图层名（与 ProfileStyleSettings 构造函数一致）。</summary>
        public static readonly string[] FactoryLayerNames =
        {
            "剖面-地形线", "剖面-坐标轴", "剖面-网格线", "剖面-标注文字", "剖面-标题"
        };

        /// <summary>按设计明示只读 / 限定生效范围的选项；界面有对应显示项的需显示说明文案。
        /// R2/P2-2 · 线宽控件已随 V3.13 从界面移除，该条说明仅作为历史口径保留，不再要求新增控件。</summary>
        public static readonly string[] ByDesignNotes =
        {
            "距离/高程/坐标精度：仅导出 TXT/CSV 生效，不改图面数字",
            "轴线/网格线宽：由图式模板统一控制，此组数值仅作参考（控件已下线）",
            "默认标题：保持出厂文字「地形剖面图」时不绘制图名；改成自定义文字后显示在图面"
        };

        /// <summary>出厂默认标题文字；等于它时不画标题，以保持 V3.13.0 图面逐位不变。</summary>
        public const string FactoryTitle = "地形剖面图";

        /// <summary>N9 全局回退阀门：置 false 重编译即回到 V3.13.0 选项行为。</summary>
        public static bool GlobalBridgeEnabled = true;

        /// <summary>
        /// V3.16.0 全局回退阀门：置 false 重编译即回到 V3.15.1 的「无图名 / 无比例尺注记」显示行为，
        /// 不需要用户逐个去取消勾选，也不触碰 settings.json。
        /// </summary>
        public static bool GlobalScaleTitleEnabled = true;

        /// <summary>把设置构造出来的注记配置挂到显示决策上；非法值由 Normalized 统一回落。</summary>
        public static UiDisplayOptions ApplyAnnotation(UiDisplayOptions o, AnnotationConfig cfg)
        {
            if (o == null) return o;
            AnnotationConfig clean = (cfg ?? new AnnotationConfig()).Normalized();
            if (!GlobalScaleTitleEnabled || !GlobalBridgeEnabled) clean.Enabled = false;
            o.Annotation = clean;
            return o;
        }

        /// <summary>成图器唯一的总开关判定：未注入 / 桥接关闭 / 总勾选未开，一律零新增实体。</summary>
        public static bool AnnotationVisible(UiDisplayOptions o)
        {
            if (o == null || !o.BridgeEnabled || !GlobalBridgeEnabled || !GlobalScaleTitleEnabled) return false;
            return o.Annotation != null && o.Annotation.Enabled;
        }

        /// <summary>
        /// 图名标题的生效规则：用户把「默认标题」改成任意非出厂文字即显示图名。
        /// 不另设开关，避免新增设置字段却又漏接持久化的老问题。
        /// </summary>
        public static bool ShouldShowTitle(UiDisplayOptions o)
        {
            if (o == null || !o.BridgeEnabled) return false;
            string t = (o.DefaultTitle ?? "").Trim();
            return t.Length > 0 && t != FactoryTitle;
        }

        /// <summary>
        /// 从设置值构造显示决策。所有参数都是基本类型，便于在不引用 WinForms / AutoCAD
        /// 的单元测试里穷举组合。layers 长度不足时按空串补齐，不抛异常。
        /// </summary>
        public static UiDisplayOptions FromSettings(bool bridgeEnabled,
            bool showGridLines, bool showKeyPointNumbers, bool showScaleBar, bool showDirection,
            string defaultTitle, string[] layers)
        {
            UiDisplayOptions o = new UiDisplayOptions();
            o.BridgeEnabled = bridgeEnabled && GlobalBridgeEnabled;
            o.ShowGridLines = showGridLines;
            o.ShowKeyPointNumbers = showKeyPointNumbers;
            o.ShowScaleBar = showScaleBar;
            o.ShowDirection = showDirection;
            o.DefaultTitle = defaultTitle ?? "";
            o.ShowTitle = ShouldShowTitle(o);
            string[] src = layers ?? new string[0];
            string[] dst = o.LayerNames();
            for (int i = 0; i < dst.Length; i++) dst[i] = i < src.Length ? (src[i] ?? "") : "";
            o.ProfileLineLayer = dst[0];
            o.AxisLayer = dst[1];
            o.GridLayer = dst[2];
            o.TextLayer = dst[3];
            o.TitleLayer = dst[4];
            return o;
        }

        /// <summary>
        /// 默认外观契约：全部取出厂默认时返回 true，成图器逐位走 V3.13.0 原路径。
        /// 任一视觉项偏离默认值即为 false，此时才可能改变图面。
        /// </summary>
        public static bool IsDefaultAppearance(UiDisplayOptions o)
        {
            if (o == null || !o.BridgeEnabled) return true;
            if (o.ShowGridLines || !o.ShowKeyPointNumbers || !o.ShowScaleBar ||
                !o.ShowDirection || o.ShowTitle) return false;
            // V3.16.0：总勾选一旦打开，图面必然新增注记组，不再属于「默认外观」。
            if (AnnotationVisible(o)) return false;
            string[] names = o.LayerNames();
            for (int i = 0; i < names.Length; i++)
            {
                string cur = (names[i] ?? "").Trim();
                if (cur.Length > 0 && cur != FactoryLayerNames[i]) return false;
            }
            return true;
        }

        /// <summary>
        /// 图层覆盖解析：只把「非空且与出厂默认不同」的名字作为覆盖返回。
        /// 默认参数下返回空字典，成图器 L(role) 的取值与 V3.13.0 完全一致。
        /// </summary>
        public static Dictionary<string, string> ResolveLayerOverrides(UiDisplayOptions o)
        {
            Dictionary<string, string> map = new Dictionary<string, string>();
            if (o == null || !o.BridgeEnabled) return map;
            string[] names = o.LayerNames();
            for (int i = 0; i < names.Length; i++)
            {
                string cur = (names[i] ?? "").Trim();
                if (cur.Length == 0 || cur == FactoryLayerNames[i]) continue;
                map[LayerRoles[i]] = cur;
            }
            return map;
        }

        /// <summary>
        /// V3.15.1 · 关键点标注组的统一可见性。
        ///
        /// 真机反馈：取消「显示关键点编号」后，编号文字消失了，但每个点配套的
        /// 短竖线 / 箭头 / 小框 / 钻孔符号仍然留在图面上。根因是旧实现只把
        /// label 置空，几何绘制完全不看这个开关。
        ///
        /// 这里把「文字 + 配套几何」收敛成同一个决策：成图器里编号文字、
        /// DZ 短竖线、PM 箭头与下方小框、ZK 竖线与符号全部读它，
        /// 不允许再出现只关一半的分支。默认值 true，与定稿图面一致。
        /// </summary>
        public static bool KeyPointMarksVisible(UiDisplayOptions o)
        {
            return Read(o, "ShowKeyPointNumbers");
        }

        /// <summary>成图器读取单个显示开关的兜底规则：未注入决策时一律沿用定稿默认值。</summary>
        public static bool Read(UiDisplayOptions o, string key)
        {
            if (o == null || !o.BridgeEnabled) return Factory(key);
            switch (key)
            {
                case "ShowGridLines": return o.ShowGridLines;
                case "ShowKeyPointNumbers": return o.ShowKeyPointNumbers;
                case "ShowScaleBar": return o.ShowScaleBar;
                case "ShowDirection": return o.ShowDirection;
                case "ShowTitle": return ShouldShowTitle(o);
                default: return Factory(key);
            }
        }

        /// <summary>定稿默认：网格关、编号开、标尺开、方向开、标题关。</summary>
        public static bool Factory(string key)
        {
            switch (key)
            {
                case "ShowGridLines": return false;
                case "ShowKeyPointNumbers": return true;
                case "ShowScaleBar": return true;
                case "ShowDirection": return true;
                case "ShowTitle": return false;
                default: return false;
            }
        }

        /// <summary>整改分类：bridged（真正接线）/ by_design（界面明示限定范围）/ retired（随孤儿退役）。</summary>
        public static string Category(string property)
        {
            if (Array.IndexOf(DeadOptionProperties, property) >= 0) return "bridged";
            if (property == "ExtendEnabled") return "retired";
            return "by_design";
        }
    }
}
