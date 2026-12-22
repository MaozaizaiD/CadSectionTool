using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// CASS 高程点溯源审计元数据（独立记录，不进主 CSV 7 列）。
    /// 每个写入正式剖面的 CASS 点对应一条；被合并/淘汰的点不写本表，
    /// 其数量只在混合采集回执的「同里程合并去点」中统计（V3.41.3 澄清契约）。
    /// </summary>
    public sealed class CassPointMeta
    {
        public int PointIndex;             // 对应 SectionPoint.Index
        public int StationIndex;           // 站位序号
        public double StationMeters;       // 站位里程 s
        public double IntervalMeters;      // Δ
        public string IntervalSource = ""; // Auto / Cass20m / Manual
        public string SourceHandle = "";   // 块/点 Handle（脱敏导出时哈希化）
        public string AnnotationHandle = "";
        public string BlockName = "";      // GC200
        public string Layer = "";          // GCD
        public string XDataCode = "";      // 202101 / 202111
        public double OriginalX, OriginalY;// 原始图面点 WCS XY
        public double EntityZ;             // 原始 Z
        public string AnnotationText = ""; // 原始注记文字
        public double ChosenElevation;     // 裁决值
        public CassElevationCombineMode CombineMode;
        public string ChosenSource = "";   // Text / Z / Idw
        public double ConflictDelta;       // |Et-Ez|
        public double OffsetMeters;        // 垂距
        public int ProjectionSegmentIndex;
        public string AuditCode = "";      // Consistent/Conflict/Merged/Suspicious/...
        public bool SuspiciousElevation;   // MAD 可疑标记（只标记不删除）

        /// <summary>审计 CSV 表头（19 列 + 可疑标记 1 列 = 20 列）。</summary>
        public const string CsvHeader =
            "站位序号,站位里程m,间距m,间距来源,源Handle,注记Handle,块名,图层,编码,原始X,原始Y,实体Z,注记文字,采用值,采用来源,冲突差m,垂距m,投影段号,审计码,可疑标记";

        public string ToCsvRow(bool desensitized) { return ToCsvRow(desensitized, null); }

        /// <summary>A4 · 带盐脱敏导出：同一原文在不同批次产生不同哈希，避免有限值域暴力反推。</summary>
        public string ToCsvRow(bool desensitized, string salt)
        {
            string handle = desensitized ? CassCsvText.SafeHashSalted(SourceHandle, salt) : CassCsvText.Sanitize(SourceHandle);
            string annHandle = desensitized ? CassCsvText.SafeHashSalted(AnnotationHandle, salt) : CassCsvText.Sanitize(AnnotationHandle);
            string annText = desensitized ? CassCsvText.NumericOnly(AnnotationText) : CassCsvText.Sanitize(AnnotationText);
            string ox = desensitized ? CassCsvText.RoundGrid(OriginalX) : CassCsvText.F4(OriginalX);
            string oy = desensitized ? CassCsvText.RoundGrid(OriginalY) : CassCsvText.F4(OriginalY);
            return string.Join(",", new[]
            {
                StationIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                F3(StationMeters), F3(IntervalMeters), CassCsvText.Sanitize(IntervalSource),
                handle, annHandle,
                CassCsvText.Sanitize(BlockName), CassCsvText.Sanitize(Layer), CassCsvText.Sanitize(XDataCode),
                ox, oy, F3(EntityZ), annText,
                F3(ChosenElevation), CassCsvText.Sanitize(ChosenSource),
                F3(ConflictDelta), F3(OffsetMeters),
                ProjectionSegmentIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                CassCsvText.Sanitize(AuditCode),
                SuspiciousElevation ? "是" : "否"
            });
        }

        private static string F3(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "";
            return v.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
