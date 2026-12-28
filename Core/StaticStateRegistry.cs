using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V369 / P2-2 · 静态可变状态登记表（CAD-free 纯函数真源）。
    /// 新增任何非 readonly/static 字段、自动属性或静态事件都必须同步登记于此，
    /// 并由 Tests/Program.cs 用 PE 元数据扫描全量比对（防漏登、防漏清，
    /// 杜绝 S2/S3 跨文档串数据复发）。格式：Namespace.Type:MemberName；
    /// 自动属性 <Prop>k__BackingField 在扫描时规范化为 Prop。
    /// MustClearOnShutdown 标识文档/卸载路径必须回到出厂值的成员；
    /// 用户显示偏好、进程级配置与日志属于进程态，不随文档切换清空。
    /// </summary>
    public static class StaticStateRegistry
    {
        public static readonly string[] Fields = new string[]
        {
            // 命令与文档作用域（必须清）
            "CadSectionTool.Commands.SectionToolCommand:_activeGeologyKey",
            "CadSectionTool.Commands.SectionToolCommand:_bootFingerprintLogged",
            "CadSectionTool.Commands.SectionToolCommand:_mainPalette",
            "CadSectionTool.Commands.SectionToolCommand:_sectionDataCache",
            "CadSectionTool.Core.QpRuntime:LastScan",

            // 地质 / 样品静态存储：数据类必须清，显示偏好属进程态
            "CadSectionTool.Core.GeologyDocumentScope:IsolationEnabled",
            "CadSectionTool.Core.GeologyStore:Attitudes",
            "CadSectionTool.Core.GeologyStore:BoreholeLabelColorIndex",
            "CadSectionTool.Core.GeologyStore:Boreholes",
            "CadSectionTool.Core.GeologyStore:ClearUndoChanged",
            "CadSectionTool.Core.GeologyStore:DetailedBorehole",
            "CadSectionTool.Core.GeologyStore:LegendPosition",
            "CadSectionTool.Core.GeologyStore:OffsetTolerance",
            "CadSectionTool.Core.GeologyStore:ProfileVertices",
            "CadSectionTool.Core.GeologyStore:SectionAzimuth",
            "CadSectionTool.Core.GeologyStore:ShowAttitudes",
            "CadSectionTool.Core.GeologyStore:ShowBoreholes",
            "CadSectionTool.Core.GeologyStore:ShowStrata",
            "CadSectionTool.Core.GeologyStore:StrataDipAzimuth",
            "CadSectionTool.Core.GeologyStore:StrataTrueDip",
            "CadSectionTool.Core.GeologyStore:SymbolPixels",
            "CadSectionTool.Core.GeologyStore:Terrain",
            "CadSectionTool.Core.GeologyStore:_clearUndo",
            "CadSectionTool.Core.GeologyStore:_clearUndoAzimuth",
            "CadSectionTool.Core.GeologyStore:_clearUndoStrataDip",
            "CadSectionTool.Core.GeologyStore:_clearUndoStrataTrueDip",
            "CadSectionTool.Core.GeologyStore:_clearUndoTerrain",
            "CadSectionTool.Core.GeologyStore:_clearUndoVertices",
            "CadSectionTool.Core.SampleStore:Samples",
            "CadSectionTool.Core.SampleStore:ShowMarkers",

            // 宿主初始化 / 调色板生命周期（幂等守卫与退订标志）
            "CadSectionTool.Core.Commands:_crashHandlersAttached",
            "CadSectionTool.Core.Commands:_docDestroyedAttached",
            "CadSectionTool.Core.Commands:_initializeGuard",
            "CadSectionTool.Core.Commands:_palette",
            "CadSectionTool.Core.RibbonIntegration:_idleHandler",
            "CadSectionTool.Core.RibbonIntegration:_installGuard",
            "CadSectionTool.UI.MainPaletteHost:DockableEnabled",
            "CadSectionTool.UI.MainPaletteHost:_createdDpi",
            "CadSectionTool.UI.MainPaletteHost:_creationFailed",
            "CadSectionTool.UI.MainPaletteHost:_creationFailures",
            "CadSectionTool.UI.MainPaletteHost:_dpiSubscribed",
            "CadSectionTool.UI.MainPaletteHost:_host",
            "CadSectionTool.UI.MainPaletteHost:_lastCreationFailureTicks",
            "CadSectionTool.UI.MainPaletteHost:_lastDpiRebuildTicks",
            "CadSectionTool.UI.MainPaletteHost:_lastKnownVisible",
            "CadSectionTool.UI.MainPaletteHost:_paletteSet",
            "CadSectionTool.UI.MainPaletteHost:_subscribed",
            "CadSectionTool.UI.MainPaletteHost:_userClosed",
            "CadSectionTool.UI.MainPaletteHost:_view",
            "CadSectionTool.UI.MainPaletteHost:_wasVisible",

            // 进程级配置、日志与 UI 瞬态保护
            "CadSectionTool.Core.AnnotationTuning:TitleLiftFactor",
            "CadSectionTool.Core.UiOptionCoverage:GlobalBridgeEnabled",
            "CadSectionTool.Core.UiOptionCoverage:GlobalScaleTitleEnabled",
            "CadSectionTool.Services.CassPointReader:_xDataErrorCount",
            "CadSectionTool.Services.SettingsService:ErrorReporter",
            "CadSectionTool.Services.SettingsService:_instance",
            "CadSectionTool.UI.AcadDialogHelper:_interactionFallbackNotified",
            "CadSectionTool.UI.GridColumnPolicyWinForms:_clamping",
            "CadSectionTool.Utils.CsvTextDecoder:_providerRegistered",
            "CadSectionTool.Utils.Logger:_currentLevel",
            "CadSectionTool.Utils.Logger:_initialized",
            "CadSectionTool.Utils.Logger:_linesSinceRotationCheck",
            "CadSectionTool.Utils.Logger:_logFilePath",
            "CadSectionTool.Utils.Logger:_outputToCommandLine",
            "CadSectionTool.Utils.Logger:_phaseTimingEnabled"
        };

        private static readonly HashSet<string> _keys =
            new HashSet<string>(Fields, StringComparer.Ordinal);

        public static int Count
        {
            get { return Fields.Length; }
        }

        public static bool IsRegistered(string fullTypeName, string fieldName)
        {
            if (string.IsNullOrEmpty(fullTypeName) || string.IsNullOrEmpty(fieldName)) return false;
            return _keys.Contains(fullTypeName + ":" + fieldName);
        }

        public static bool IsRegisteredKey(string key)
        {
            return !string.IsNullOrEmpty(key) && _keys.Contains(key);
        }

        /// <summary>文档/卸载路径必须清零或回出厂值的成员；用户显示偏好不在其中。</summary>
        public static bool MustClearOnShutdown(string fullTypeName, string fieldName)
        {
            if (string.IsNullOrEmpty(fullTypeName) || string.IsNullOrEmpty(fieldName)) return false;
            if (fullTypeName == "CadSectionTool.Core.GeologyStore")
                return fieldName.StartsWith("_clearUndo", StringComparison.Ordinal) ||
                       fieldName == "Attitudes" || fieldName == "Boreholes" ||
                       fieldName == "ProfileVertices" || fieldName == "SectionAzimuth" ||
                       fieldName == "Terrain" || fieldName == "ClearUndoChanged";
            if (fullTypeName == "CadSectionTool.Core.SampleStore") return fieldName == "Samples";
            if (fullTypeName == "CadSectionTool.Core.QpRuntime") return fieldName == "LastScan";
            if (fullTypeName == "CadSectionTool.Commands.SectionToolCommand")
                return fieldName == "_activeGeologyKey" || fieldName == "_mainPalette" ||
                       fieldName == "_sectionDataCache";
            return false;
        }
    }
}
