using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 「0 高程点（Z≈0、无高程值）处理」的唯一口径。
    ///
    /// 原 VBA ufmPM.frm:208-214 / 265-271 / 644-651 的四个选项：
    ///   optZIngore -> SZIA=0 忽略；optZAllPM -> SZIA=1 全按平峒（写 pmN）；
    ///   optZAllDZ  -> SZIA=2 全按地质；optZAllDX -> 全按地形（保留高程数值）。
    /// DZPM.bas:35 出厂取 SZIA=0。V3.6.1 把这四个去向恢复到了 QP 命令行，
    /// 但用户日常使用的 QPPAL 主面板既没有控件也不读设置，选择权等于不存在。
    /// V3.7.0 用这组纯函数把「界面标签 / 下拉索引 / 设置值 / 标注资格 / 来源标记」
    /// 统一到一处，面板、采集选项对话框与单元测试共用，不再各写一套字符串。
    ///
    /// 本文件不引用 AutoCAD / WinForms 类型，可直接链接进纯逻辑单元测试实跑。
    /// </summary>
    public static class ZeroElevationChoice
    {
        public const int Ignore = 0;
        public const int AllGeology = 1;
        public const int AllTerrain = 2;
        public const int AllAdit = 3;
        // V3.28.2-p1 / V3.28.3：用户真机指定出厂默认改为「全部作为地质点（DZ）」。
        // 原 VBA DZPM.bas:35 的 SZIA=0（忽略）保留为合法选项，但不再是出厂默认。
        public const int DefaultMode = AllGeology;

        /// <summary>下拉框与日志用的完整文案，索引与模式数值一一对应。</summary>
        public static readonly string[] Labels =
        {
            "忽略（不标注）",
            "全部作为地质点（DZ）",
            "全部作为地形点（保留高程值）",
            "全部作为平峒点（标注 PM）"
        };

        /// <summary>命令行与短提示用的简称。</summary>
        public static readonly string[] ShortLabels = { "忽略", "地质点", "地形点", "平峒点" };

        public static bool IsValid(int mode)
        {
            return mode >= Ignore && mode <= AllAdit;
        }

        /// <summary>非法设置值一律回落到出厂默认「全部作为地质点（DZ）」，绝不产生越界索引。</summary>
        public static int Normalize(int mode)
        {
            return IsValid(mode) ? mode : DefaultMode;
        }

        public static int ModeToIndex(int mode)
        {
            return Normalize(mode);
        }

        public static int IndexToMode(int index)
        {
            return IsValid(index) ? index : DefaultMode;
        }

        public static string Describe(int mode)
        {
            return Labels[Normalize(mode)];
        }

        public static string ShortName(int mode)
        {
            return ShortLabels[Normalize(mode)];
        }

        /// <summary>只有「全部作为平峒点」会让 0 值点写出 pmN 标注。</summary>
        public static bool ProducesPmLabel(int mode)
        {
            return Normalize(mode) == AllAdit;
        }

        /// <summary>与 Core/VbaInterpreter.cs 的 ipElmnt[8] 来源标记一一对应。</summary>
        public static string SourceTag(int mode)
        {
            switch (Normalize(mode))
            {
                case AllGeology: return "ZERO_GEOLOGY";
                case AllTerrain: return "ZERO_TERRAIN";
                case AllAdit: return "ZERO_ADIT";
                default: return "ZERO_IGNORED";
            }
        }

        /// <summary>与 Core/PointLabelPolicy.ResolveZero 的语义一致，供单测交叉验证。</summary>
        public static PointSemantic Semantic(int mode)
        {
            return PointLabelPolicy.ResolveZero(Normalize(mode));
        }

        /// <summary>面板日志回显：把选择结果和它对图面的影响一次说清。</summary>
        public static string LoggingText(int mode)
        {
            int m = Normalize(mode);
            return "0高程点处理：" + Labels[m] +
                   (ProducesPmLabel(m) ? "（无高程值点将标注 pmN）" : "（不写 pmN）");
        }

        /// <summary>采集前提示：当前模式 + 本刀 0 值点数量，用户不必等出图才知道结果。</summary>
        public static string CollectHint(int mode, int zeroPointCount)
        {
            int n = zeroPointCount < 0 ? 0 : zeroPointCount;
            return "本次采集 " + LoggingText(mode) + "；已知 0 值高程点 " +
                   n.ToString(CultureInfo.InvariantCulture) + " 个。";
        }

        /// <summary>点类数值（PointClassType）的中文名，表格与统计共用。</summary>
        public static string ClassText(int pointClass)
        {
            switch (pointClass)
            {
                case 0: return "地形";
                case 1: return "地质";
                case 2: return "平峒";
                case 4: return "钻孔";
                default: return "忽略";
            }
        }

        /// <summary>
        /// 数据预览「高程状态」列：把「真实 0 高程」与「没有高程值的 0 值点」分开，
        /// 并带上来源标记，避免只看 0.00 无法区分两者。
        /// </summary>
        public static string PointStateText(bool hasElevationValue, string labelSource)
        {
            string src = string.IsNullOrEmpty(labelSource) ? "无来源" : labelSource;
            return (hasElevationValue ? "有高程值·" : "0值高程·") + src;
        }

        /// <summary>
        /// 采集选项对话框的钻孔参数校验。纯函数：非法半径 / 空图块名不会写进设置，
        /// 避免「面板保存了、QP 链的 Validate 才在采集时拒绝」。
        /// </summary>
        public static bool ValidateBorehole(bool enabled, string blockName, string radiusText,
            out double radius, out string error)
        {
            radius = 0.0;
            error = "";
            if (!enabled) return true;
            if (string.IsNullOrWhiteSpace(blockName))
            {
                error = "启用钻孔采集时必须填写钻孔图块名";
                return false;
            }
            if (!CadSectionTool.Utils.UiInteractionRules.TryParsePositive(radiusText, 0.0,
                    CadSectionTool.Utils.UiInteractionRules.MaxScaleValue, out radius, out error))
            {
                error = "钻孔搜索范围：" + error;
                return false;
            }
            // TryParsePositive 成功时把 error 置为 null；这里统一成空串，
            // 调用方可用同一个字段判断「有无错误」，不必处理 null 与 "" 两种成功态。
            error = "";
            return true;
        }

        /// <summary>按图层模式下的图层名提示；空名合法（由 LayerSelectionPolicy 判 EmptyByLayer），不作为错误。</summary>
        public static string LayerHint(bool byLayer, string terrain, string geology, string adit)
        {
            if (!byLayer) return "一次选全部交点模式：0 高程去向由上方选项决定。";
            bool anyEmpty = string.IsNullOrWhiteSpace(terrain) ||
                            string.IsNullOrWhiteSpace(geology) ||
                            string.IsNullOrWhiteSpace(adit);
            return anyEmpty
                ? "按图层模式：有图层名留空时，该类线不会被单独采集，也不会退化成全选。"
                : "按图层模式：三类线分别采集，地质界线产生地质点，平峒线才产生 pmN。";
        }
    }
}
