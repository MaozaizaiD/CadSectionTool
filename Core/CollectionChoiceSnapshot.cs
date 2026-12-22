using System;
using System.Globalization;
using CadSectionTool.Utils;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.7.1：一次批量出图的「采集选择权」快照口径。
    ///
    /// 背景：Services/BatchProcessor.cs 的 GenerateProfiles 在 foreach 内部逐条调用
    /// QpProfileOptions.FromSettings(SettingsService.Instance.Current)。批量运行中若
    /// 设置被主面板 / 采集选项对话框 / QP 命令行任一入口写盘，前半批与后半批会用不同的
    /// 0 高程模式、图层或钻孔参数，同一批图面却不一致。修法是在循环外取一次快照，
    /// 循环内复用同一个对象；本文件负责把这份快照变成可比对、可回显、可写进报告的形态。
    ///
    /// 摘要只写「图层是否已配置」的状态、模式名与钻孔开关，不把图层名原文写进交付报告，
    /// 避免业务资料出现在台账里；用户在本机软件界面里仍可通过「采集选项…」看到并修改原名。
    ///
    /// 本文件只依赖 Utils/UiInteractionRules.cs（同样是纯函数文件），
    /// 不引用 AutoCAD / WinForms 类型，可直接链接进纯逻辑单元测试实跑。
    /// </summary>
    public static class CollectionChoiceSnapshot
    {
        private static string Flag(string layerNames)
        {
            return string.IsNullOrWhiteSpace(layerNames) ? "空" : "有";
        }

        /// <summary>
        /// 8 项采集选择的规范化键。两次快照的键相同即表示本批参数未被中途改动。
        /// 钻孔关闭时忽略图块名与半径，避免无关字段造成假不一致。
        /// </summary>
        public static string Key(QpProfileOptions o)
        {
            if (o == null) return "NULL";
            return string.Join("|", new string[]
            {
                // V3.41.1 · 采集源属于本批参数：中途改模式必须让快照不一致，
                // 否则同一批剖面前半用等高线、后半用 CASS 点却报"全批统一"。
                ((int)CassEnumGuard.SourceModeForUi(o.SourceMode)).ToString(CultureInfo.InvariantCulture),
                ZeroElevationChoice.Normalize(o.ZeroElevationMode).ToString(CultureInfo.InvariantCulture),
                o.ByLayer ? "L" : "M",
                Flag(o.TerrainLayers),
                Flag(o.GeologyLayers),
                Flag(o.AditLayers),
                o.BoreholeEnabled ? "Y" : "N",
                o.BoreholeEnabled ? (o.BoreholeBlockName ?? "") : "",
                o.BoreholeEnabled
                    ? o.BoreholeSearchRadius.ToString("F3", CultureInfo.InvariantCulture)
                    : "0"
            });
        }

        /// <summary>两份参数快照是否等价（用于批量一致性断言）。</summary>
        public static bool Same(QpProfileOptions a, QpProfileOptions b)
        {
            return Key(a) == Key(b);
        }

        /// <summary>一行中文摘要：模式 / 采集方式 / 三类图层配置状态 / 钻孔开关。</summary>
        public static string Describe(QpProfileOptions o)
        {
            if (o == null) return "采集参数快照：无（使用出厂默认）";
            int configured = 0;
            if (!string.IsNullOrWhiteSpace(o.TerrainLayers)) configured++;
            if (!string.IsNullOrWhiteSpace(o.GeologyLayers)) configured++;
            if (!string.IsNullOrWhiteSpace(o.AditLayers)) configured++;

            // V3.41.2 · 三态回显：Hybrid 不能再被二值判断说成等高线交点。
            SectionSourceMode source = CassEnumGuard.SourceModeForUi(o.SourceMode);
            string sourceName = source == SectionSourceMode.Hybrid ? "混合(等高线+CASS)" :
                                source == SectionSourceMode.CassElevationPoints ? "CASS高程点" :
                                "等高线交点";
            return "采集参数快照：源=" + sourceName +
                   "，0高程=" +
                   ZeroElevationChoice.ShortName(o.ZeroElevationMode) +
                   "，方式=" + (o.ByLayer ? "按图层分别采集" : "一次选全部交点") +
                   "（三类图层 " + configured.ToString(CultureInfo.InvariantCulture) + "/3 已配置）" +
                   "，钻孔=" + (o.BoreholeEnabled
                       ? "启用（范围 " + o.BoreholeSearchRadius.ToString("F2", CultureInfo.InvariantCulture) + "）"
                       : "不采集");
        }

        /// <summary>批量报告的采集参数行（位于完成摘要之后）：明确「全批统一」，便于事后追溯。</summary>
        public static string Header(QpProfileOptions o)
        {
            return "本批采集参数（全批统一）：" + Describe(o);
        }
    }
}
