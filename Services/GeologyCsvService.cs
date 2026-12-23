using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CadSectionTool.Core;

namespace CadSectionTool.Services
{
    /// <summary>四类地质 CSV：产状 / 孔口 / 测斜 / 分层。</summary>
    public enum GeologyCsvKind
    {
        Attitude,
        Collar,
        Survey,
        Interval
    }

    /// <summary>一条未归并的测斜 / 分层 / 产状 / 孔口导入行。</summary>
    public sealed class GeologyCsvReport
    {
        public List<AttitudeRecord> Attitudes = new List<AttitudeRecord>();
        public List<Borehole> Collars = new List<Borehole>();
        public List<Tuple<string, SurveyStation>> SurveyRows = new List<Tuple<string, SurveyStation>>();
        public List<Tuple<string, LithologyInterval>> IntervalRows = new List<Tuple<string, LithologyInterval>>();
        public List<string> Errors = new List<string>();
        public int Skipped;
        public string ColumnMap = "";

        public int RowCount()
        {
            return Attitudes.Count + Collars.Count + SurveyRows.Count + IntervalRows.Count;
        }

        public string Summary()
        {
            return "导入 " + RowCount() + CsvImportText.RowsSkipped + Skipped +
                   CsvImportText.RowsError + Errors.Count + " 条；" + ColumnMap;
        }
    }

    /// <summary>
    /// V3.25.0 · 地质数据 CSV 导入 / 导出（列别名容错、纯字符串解析可单测）。
    /// 与 SampleCsvService 同风格但面向产状/钻孔/分层，不污染既有导入链路。
    /// 角度口径：方位角自正北顺时针；倾角自水平面向下（90=铅直）。
    /// </summary>
    public static class GeologyCsvService
    {
        private static readonly string[] IdNames = { "编号", "产状编号", "点号", "id", "no" };
        private static readonly string[] HoleNames = { "孔号", "钻孔编号", "钻孔号", "hole", "bh", "borehole", "id" };
        private static readonly string[] MileageNames = { "里程", "桩号", "距离", "mileage", "chainage", "s" };
        private static readonly string[] ElevationNames =
            { "高程", "标高", "孔口高程", "孔口标高", "elevation", "elev", "z", "h" };
        private static readonly string[] DipAzNames = { "倾向", "倾向方位角", "倾向方位", "dipdirection", "dipazimuth", "dd" };
        private static readonly string[] TrueDipNames = { "真倾角", "倾角", "dip", "truedip", "alpha" };
        private static readonly string[] LithNames = { "岩性", "岩性代号", "岩性名称", "lithology", "code", "litho" };
        // V3.28.3 · 真机实测修复：用户按界面列名导出的表头是「X(东)」「Y(北)」，
        // 旧别名表只有裸 x/东坐标/东，FindColumn 又是精确相等匹配，导致 X/Y 两列读成空。
        // 补入界面同款表头（括号全/半角由 FindColumn 归一化），并保留选填字样兼容。
        private static readonly string[] XNames =
            { "x", "x(东)", "x(东)选填", "x东", "东坐标", "东", "e", "easting" };
        private static readonly string[] YNames =
            { "y", "y(北)", "y(北)选填", "y北", "北坐标", "北", "n", "northing" };
        private static readonly string[] AzNames = { "方位角", "方位", "azimuth", "az" };
        private static readonly string[] IncNames = { "倾角", "孔斜", "井斜", "inclination", "inc", "dip" };
        private static readonly string[] DepthNames = { "孔深", "深度", "终孔深度", "depth", "md", "totaldepth" };
        private static readonly string[] FromNames = { "自", "从", "起始深度", "起深", "from", "top", "depthfrom" };
        private static readonly string[] ToNames = { "至", "到", "终止深度", "止深", "to", "bottom", "depthto" };
        private static readonly string[] GradeNames = { "品位", "grade", "au", "cu", "含量" };
        private static readonly string[] NameNames = { "岩性名称", "名称", "岩石名称", "name", "lithologyname" };
        // V3.28.2 · A 方案投影方式列（可选）：填 垂足/footprint/A/投影 时按坐标最近点垂足投影重算里程。
        private static readonly string[] ProjectionNames =
            { "投影方式", "投影", "垂足投影", "footprint", "projection", "a" };
        // R2/P0-3 · 分层续接列（可选）：填 否/no/false 时关闭自动续接，保留原始分层值。
        private static readonly string[] ContinuityNames =
            { "分层续接", "续接", "continuity", "forcecontinuity" };

        /// <summary>解析一张 CSV 文本。表头缺失时按该类别的默认列序兜底。</summary>
        public static GeologyCsvReport Parse(string text, GeologyCsvKind kind)
        {
            var report = new GeologyCsvReport();
            if (string.IsNullOrWhiteSpace(text))
            {
                report.Errors.Add("文件为空或只有空白");
                return report;
            }

            // V3.42.0/I-01 · 统一 RFC4180 状态机，引号内换行不拆行。
            List<string> codecErrors;
            List<CsvRecord> records = CsvCodec.Parse(text, out codecErrors);
            for (int e = 0; e < codecErrors.Count; e++) report.Errors.Add(codecErrors[e]);
            if (records.Count == 0) return report;

            string[] header = records[0].Fields;
            Dictionary<string, int> map = MapColumns(header, kind);
            bool hasHeader = map.Count > 0;
            int startRow = hasHeader ? 1 : 0;
            if (!hasHeader)
            {
                map = DefaultMap(kind);
                report.ColumnMap = "无表头·按默认列序";
            }
            else
            {
                var parts = new List<string>();
                foreach (var kv in map) parts.Add(kv.Key + "=" + kv.Value);
                parts.Sort(StringComparer.Ordinal);
                report.ColumnMap = string.Join(", ", parts.ToArray());
            }

            if (!RequiredColumnsPresent(map, kind))
            {
                report.Errors.Add("缺少必需列（" + RequiredHint(kind) + "）");
                return report;
            }

            for (int i = startRow; i < records.Count; i++)
            {
                string[] cells = records[i].Fields;
                if (!ParseRow(cells, map, kind, report, records[i].StartLine))
                    report.Skipped++;
            }
            return report;
        }

        public static bool TryLoad(string path, GeologyCsvKind kind,
            out GeologyCsvReport report, out string message)
        {
            report = new GeologyCsvReport();
            message = "";
            try
            {
                if (!File.Exists(path)) { message = CsvImportText.FileNotFound + path; return false; }
                // V3.28.3 · 真机实测：连续导入同一个 CSV 时，若 Excel/WPS/杀软正瞬时扫描该文件，
                // File.ReadAllBytes 会抛 IOException「正由另一进程使用」。此前直接失败，用户被迫
                // 手工关 Excel 再重试。改为短暂重试（3 次 × 200ms），覆盖绝大多数瞬时占用。
                byte[] raw = ReadWithRetry(path, 3, 200);
                report = Parse(Decode(raw), kind);
                message = report.Summary();
                return report.RowCount() > 0;
            }
            catch (IOException ioEx)
            {
                message = "读取失败：文件正被其它程序占用，请关闭 Excel/WPS 后重试。" +
                          Environment.NewLine + "技术信息：" + ioEx.Message;
                return false;
            }
            catch (Exception ex)
            {
                message = CsvImportText.ReadFailed + ex.Message;
                return false;
            }
        }

        /// <summary>读文件字节，遇到瞬时占用重试。所有 CSV 导入共用，避免外部程序短暂锁文件导致失败。</summary>
        private static byte[] ReadWithRetry(string path, int retries, int delayMs)
        {
            IOException last = null;
            for (int i = 0; i <= retries; i++)
            {
                try { return File.ReadAllBytes(path); }
                catch (IOException ex)
                {
                    last = ex;
                    if (i < retries) System.Threading.Thread.Sleep(delayMs);
                }
            }
            throw last;
        }

        /// <summary>
        /// 把导入结果按孔号归并进会话态。返回新增/更新的钻孔数。
        /// V3.42.0/I-08 · 事务化：先深拷贝工作副本，全部处理成功后再一次性替换静态列表；
        /// 报告含错误（Errors.Count&gt;0）时整批不落库，避免中途失败留下部分修改。
        /// </summary>
        public static int Apply(GeologyCsvReport report)
        {
            if (report == null) return 0;
            // I-08 · 有解析错误的报告整批拒绝，不落任何部分修改。
            if (report.Errors != null && report.Errors.Count > 0) return 0;

            var workAttitudes = GeologyStore.Attitudes == null
                ? new List<AttitudeRecord>()
                : new List<AttitudeRecord>(GeologyStore.Attitudes);
            var workBoreholes = new List<Borehole>();
            if (GeologyStore.Boreholes != null)
                foreach (var b in GeologyStore.Boreholes)
                    workBoreholes.Add(b == null ? null : b.Clone());

            try
            {
                // P0/A2 · 幂等：同一份 CSV 再次导入不得重复追加产状。
                // 按内容去重（里程+倾向+倾角+岩性），保留首次录入顺序。
                foreach (var a in report.Attitudes)
                {
                    if (a == null) continue;
                    bool dup = false;
                    for (int i = 0; i < workAttitudes.Count; i++)
                    {
                        var e = workAttitudes[i];
                        if (e != null && Math.Abs(e.Mileage - a.Mileage) < 1e-6 &&
                            Math.Abs(e.DipAzimuth - a.DipAzimuth) < 1e-6 &&
                            Math.Abs(e.TrueDip - a.TrueDip) < 1e-6 &&
                            string.Equals(e.Lithology ?? "", a.Lithology ?? "", StringComparison.Ordinal))
                        { dup = true; break; }
                    }
                    if (!dup) workAttitudes.Add(a);
                }

                var index = new Dictionary<string, Borehole>(StringComparer.OrdinalIgnoreCase);
                foreach (var b in workBoreholes)
                    if (b != null && !index.ContainsKey(b.HoleId ?? "")) index.Add(b.HoleId ?? "", b);

                foreach (var c in report.Collars)
                {
                    if (c == null) continue;
                    Borehole target;
                    if (index.TryGetValue(c.HoleId ?? "", out target))
                    {
                        // V3.42.0/I-04 · 只在源 CSV 显式出现的列上覆盖，缺列保留已有值。
                        MergeCollar(target, c);
                    }
                    else
                    {
                        workBoreholes.Add(c);
                        index[c.HoleId ?? ""] = c;
                    }
                }

                foreach (var row in report.SurveyRows)
                {
                    var bh = EnsureBorehole(index, row.Item1, workBoreholes);
                    bool dup = false;
                    foreach (var s in bh.Survey)
                    {
                        if (s != null && Math.Abs(s.Depth - row.Item2.Depth) < 1e-6 &&
                            Math.Abs(s.Azimuth - row.Item2.Azimuth) < 1e-6 &&
                            Math.Abs(s.Inclination - row.Item2.Inclination) < 1e-6)
                        { dup = true; break; }
                    }
                    if (!dup) bh.Survey.Add(row.Item2);
                }
                foreach (var row in report.IntervalRows)
                {
                    var bh = EnsureBorehole(index, row.Item1, workBoreholes);
                    bool dup = false;
                    foreach (var it in bh.Intervals)
                    {
                        if (it != null && Math.Abs(it.FromDepth - row.Item2.FromDepth) < 1e-6 &&
                            Math.Abs(it.ToDepth - row.Item2.ToDepth) < 1e-6 &&
                            string.Equals(it.Code ?? "", row.Item2.Code ?? "", StringComparison.Ordinal) &&
                            string.Equals(it.Name ?? "", row.Item2.Name ?? "", StringComparison.Ordinal))
                        {
                            // V3.42.0/I-05 · 同深度同岩性但品位不同 = 修正品位，更新全字段而非丢弃。
                            bool sameGrade = (!it.Grade.HasValue && !row.Item2.Grade.HasValue) ||
                                (it.Grade.HasValue && row.Item2.Grade.HasValue &&
                                 Math.Abs(it.Grade.Value - row.Item2.Grade.Value) < 1e-6);
                            if (sameGrade) { dup = true; break; }
                            it.Grade = row.Item2.Grade;
                            dup = true;
                            break;
                        }
                    }
                    if (!dup) bh.Intervals.Add(row.Item2);
                }

                // 全部成功，一次性提交。
                GeologyStore.Attitudes = workAttitudes;
                GeologyStore.Boreholes = workBoreholes;
                return GeologyStore.Boreholes.Count;
            }
            catch
            {
                // 任何异常都不改动会话态。
                return 0;
            }
        }

        /// <summary>V3.42.0/I-04 · 只覆盖源 CSV 显式出现的列；缺列保留目标已有值。</summary>
        private static void MergeCollar(Borehole target, Borehole src)
        {
            var cols = src.ImportedColumns;
            // 旧调用方（手工构造 report）没有列标志时，保持旧行为：全字段覆盖。
            if (cols == null || cols.Count == 0)
            {
                target.CollarMileage = src.CollarMileage;
                target.HasWorldXY = src.HasWorldXY;
                target.FootprintProjection = src.FootprintProjection;
                target.AutoCollarElevation = src.AutoCollarElevation;
                target.CollarX = src.CollarX; target.CollarY = src.CollarY; target.CollarZ = src.CollarZ;
                target.TotalDepth = src.TotalDepth;
                target.CollarAzimuth = src.CollarAzimuth; target.CollarInclination = src.CollarInclination;
                return;
            }
            if (cols.Contains("mileage")) target.CollarMileage = src.CollarMileage;
            if (cols.Contains("x") || cols.Contains("y")) { target.HasWorldXY = src.HasWorldXY; target.CollarX = src.CollarX; target.CollarY = src.CollarY; }
            if (cols.Contains("z")) { target.CollarZ = src.CollarZ; target.AutoCollarElevation = src.AutoCollarElevation; }
            if (cols.Contains("depth")) target.TotalDepth = src.TotalDepth;
            if (cols.Contains("az")) target.CollarAzimuth = src.CollarAzimuth;
            if (cols.Contains("inc")) target.CollarInclination = src.CollarInclination;
            if (cols.Contains("projection")) target.FootprintProjection = src.FootprintProjection;
            if (cols.Contains("continuity")) target.ForceIntervalContinuity = src.ForceIntervalContinuity;
        }

        private static Borehole EnsureBorehole(Dictionary<string, Borehole> index, string holeId,
            List<Borehole> workBoreholes)
        {
            string key = holeId ?? "";
            Borehole bh;
            if (!index.TryGetValue(key, out bh))
            {
                bh = new Borehole { HoleId = key };
                workBoreholes.Add(bh);
                index[key] = bh;
            }
            return bh;
        }

        /// <summary>导出四张表：视倾角对照 / 钻孔投影明细 / 分层 / 外推界线 / 图例。</summary>
        public static string ToCsv(GeologySnapshot snapshot, GeologyPlotResult plot)
        {
            var sb = new StringBuilder();
            sb.Append("视倾角对照表（剖线方位角 ").Append(
                (snapshot == null ? 0 : snapshot.SectionAzimuth).ToString("F2", CultureInfo.InvariantCulture))
                .Append("°）\r\n");
            sb.Append("编号,里程,高程,倾向方位角,真倾角,视倾角,倾没方向,夹角,换算系数\r\n");
            if (snapshot != null && plot != null && snapshot.Attitudes != null)
            {
                int n = Math.Min(snapshot.Attitudes.Count, plot.AttitudeResults.Count);
                for (int i = 0; i < n; i++)
                {
                    var a = snapshot.Attitudes[i];
                    var d = plot.AttitudeResults[i];
                    // V3.26.0 · 高程留空吸附的产状点，输出吸附后的实际出图高程而非源值 0。
                    double shownElev = (plot.AttitudePlotElevations != null &&
                                        i < plot.AttitudePlotElevations.Count)
                        ? plot.AttitudePlotElevations[i] : a.Elevation;
                    sb.Append(Csv(a.Id ?? "")).Append(',')
                      .Append(N(a.Mileage)).Append(',').Append(N(shownElev)).Append(',')
                      .Append(N(a.DipAzimuth)).Append(',').Append(N(a.TrueDip)).Append(',')
                      .Append(N(d.Degrees)).Append(',')
                      .Append(d.DipsTowardIncreasingMileage ? "里程增大" : "里程减小").Append(',')
                      .Append(N(d.ThetaDegrees)).Append(',').Append(N(d.Coefficient, 6)).Append("\r\n");
                }
            }
            sb.Append("\r\n钻孔投影明细\r\n");
            sb.Append("孔号,孔深,里程,高程,偏距,在剖面范围内\r\n");
            if (plot != null)
                foreach (var bh in plot.Boreholes)
                    foreach (var p in bh.Track)
                        sb.Append(Csv(bh.HoleId ?? "")).Append(',')
                          .Append(N(p.Depth)).Append(',').Append(N(p.Mileage)).Append(',')
                          .Append(N(p.Elevation)).Append(',').Append(N(p.Offset)).Append(',')
                          .Append(p.WithinExtent ? "是" : "否").Append("\r\n");

            sb.Append("\r\n钻孔分层表\r\n");
            sb.Append("孔号,自,至,层厚,起点里程,起点高程,终点里程,终点高程,岩性代号,岩性名称,品位,最大偏距,孔口标高\r\n");
            if (plot != null)
                foreach (var bh in plot.Boreholes)
                {
                    double collarE = bh.Track.Count > 0 ? bh.Track[0].Elevation : 0;
                    foreach (var iv in bh.Intervals)
                        sb.Append(Csv(bh.HoleId ?? "")).Append(',')
                          .Append(N(iv.FromDepth)).Append(',').Append(N(iv.ToDepth)).Append(',')
                          .Append(N(iv.ToDepth - iv.FromDepth)).Append(',')
                          .Append(N(iv.MileageStart)).Append(',').Append(N(iv.ElevationStart)).Append(',')
                          .Append(N(iv.MileageEnd)).Append(',').Append(N(iv.ElevationEnd)).Append(',')
                          .Append(Csv(iv.Code ?? "")).Append(',').Append(Csv(iv.Name ?? "")).Append(',')
                          .Append(iv.Grade.HasValue ? N(iv.Grade.Value, 3) : "").Append(',')
                          .Append(N(iv.MaxOffset)).Append(',').Append(N(collarE)).Append("\r\n");
                }

            // V3.28.0 · 钻孔孔口表：孔号 / 孔口里程 / 孔口标高（未填时吸附地形线）/ 总孔深。
            // V3.28.2 · 追加「孔口垂足偏距」QC 列：A 方案开启时有值，否则留空（追加列不影响旧列序）。
            sb.Append("\r\n钻孔孔口表\r\n");
            sb.Append("孔号,孔口里程,孔口标高,总孔深,孔口垂足偏距\r\n");
            if (plot != null)
                foreach (var bh in plot.Boreholes)
                {
                    double collarS = bh.Track.Count > 0 ? bh.Track[0].Mileage : 0;
                    double collarE = bh.Track.Count > 0 ? bh.Track[0].Elevation : 0;
                    double total = bh.Track.Count > 0 ? bh.Track[bh.Track.Count - 1].Depth : 0;
                    sb.Append(Csv(bh.HoleId ?? "")).Append(',')
                      .Append(N(collarS)).Append(',').Append(N(collarE)).Append(',').Append(N(total)).Append(',')
                      .Append(bh.CollarFootprintOffset.HasValue ? N(bh.CollarFootprintOffset.Value) : "").Append("\r\n");
                }

            sb.Append("\r\n分层外推界线\r\n");
            sb.Append("岩性代号,岩性名称,起点里程,起点高程,终点里程,终点高程,视倾角,斜率dz/ds\r\n");
            if (plot != null)
                foreach (var bd in plot.Boundaries)
                    sb.Append(Csv(bd.Code ?? "")).Append(',').Append(Csv(bd.Name ?? "")).Append(',')
                      .Append(N(bd.MileageStart)).Append(',').Append(N(bd.ElevationStart)).Append(',')
                      .Append(N(bd.MileageEnd)).Append(',').Append(N(bd.ElevationEnd)).Append(',')
                      .Append(N(bd.SignedDipDegrees)).Append(',').Append(N(bd.SlopeTan, 6)).Append("\r\n");

            sb.Append("\r\n岩性图例\r\n代号,名称,颜色索引\r\n");
            if (plot != null)
                foreach (var it in plot.Legend)
                    sb.Append(Csv(it.Code ?? "")).Append(',').Append(Csv(it.Name ?? "")).Append(',')
                      .Append(it.ColorIndex).Append("\r\n");

            // V3.26.0 · 样品并入地质成果表，与产状/钻孔/分层一次导出。
            sb.Append("\r\n样品品位表\r\n孔号,里程,高程,高程来源,品位,岩性,备注\r\n");
            if (snapshot != null && snapshot.Samples != null)
                foreach (var s in snapshot.Samples)
                    sb.Append(Csv(s.HoleId ?? "")).Append(',')
                      .Append(s.Mileage.HasValue ? N(s.Mileage.Value) : "").Append(',')
                      .Append(N(s.Elevation)).Append(',')
                      .Append(s.AutoElevation ? "吸附地形" : "手填").Append(',')
                      .Append(s.Grade.HasValue ? N(s.Grade.Value, 3) : "").Append(',')
                      .Append(Csv(s.Lithology ?? "")).Append(',')
                      .Append(Csv(s.Comment ?? "")).Append("\r\n");
            return sb.ToString();
        }

        /// <summary>
        /// V3.26.0 · 分层表导出（与「导入分层CSV」的列别名完全兼容，可反复导入导出）。
        /// </summary>
        public static string ToIntervalCsv(IEnumerable<Tuple<string, LithologyInterval>> rows)
        {
            var sb = new StringBuilder();
            sb.Append("孔号,自,至,层厚(m),岩性代号,岩性名称,品位\r\n");
            if (rows == null) return sb.ToString();
            foreach (var row in rows)
            {
                if (row == null || row.Item2 == null) continue;
                var iv = row.Item2;
                sb.Append(Csv(row.Item1 ?? "")).Append(',')
                  .Append(N(iv.FromDepth)).Append(',').Append(N(iv.ToDepth)).Append(',')
                  .Append(N(iv.ToDepth - iv.FromDepth)).Append(',')
                  .Append(Csv(iv.Code ?? "")).Append(',').Append(Csv(iv.Name ?? "")).Append(',')
                  .Append(iv.Grade.HasValue ? N(iv.Grade.Value, 3) : "").Append("\r\n");
            }
            return sb.ToString();
        }

        private static Dictionary<string, int> MapColumns(string[] header, GeologyCsvKind kind)
        {
            var map = new Dictionary<string, int>(StringComparer.Ordinal);
            switch (kind)
            {
                case GeologyCsvKind.Attitude:
                    Put(map, header, "id", IdNames); Put(map, header, "mileage", MileageNames);
                    Put(map, header, "elevation", ElevationNames); Put(map, header, "dipAz", DipAzNames);
                    Put(map, header, "trueDip", TrueDipNames); Put(map, header, "lith", LithNames);
                    break;
                case GeologyCsvKind.Collar:
                    // V3.26.0 · 里程成为主定位键，X/Y 与孔口高程都改为可选列。
                    Put(map, header, "hole", HoleNames); Put(map, header, "mileage", MileageNames);
                    Put(map, header, "x", XNames); Put(map, header, "y", YNames);
                    Put(map, header, "z", ElevationNames);
                    Put(map, header, "az", AzNames); Put(map, header, "inc", IncNames);
                    Put(map, header, "depth", DepthNames);
                    Put(map, header, "projection", ProjectionNames);
                    Put(map, header, "continuity", ContinuityNames);
                    break;
                case GeologyCsvKind.Survey:
                    Put(map, header, "hole", HoleNames); Put(map, header, "depth", DepthNames);
                    Put(map, header, "az", AzNames); Put(map, header, "inc", IncNames);
                    break;
                case GeologyCsvKind.Interval:
                    Put(map, header, "hole", HoleNames); Put(map, header, "from", FromNames);
                    Put(map, header, "to", ToNames); Put(map, header, "code", LithNames);
                    Put(map, header, "name", NameNames); Put(map, header, "grade", GradeNames);
                    break;
            }
            return map;
        }

        private static Dictionary<string, int> DefaultMap(GeologyCsvKind kind)
        {
            var m = new Dictionary<string, int>(StringComparer.Ordinal);
            switch (kind)
            {
                case GeologyCsvKind.Attitude:
                    m["id"] = 0; m["mileage"] = 1; m["elevation"] = 2;
                    m["dipAz"] = 3; m["trueDip"] = 4; m["lith"] = 5; break;
                case GeologyCsvKind.Collar:
                    // V3.26.0 默认列序：孔号 / 里程 / 孔口高程 / 方位 / 倾角 / 孔深 / X / Y
                    // V3.28.2 可选第 9 列「投影方式」（垂足/A）：不填时默认关，老 8 列格式逐位兼容。
                    m["hole"] = 0; m["mileage"] = 1; m["z"] = 2;
                    m["az"] = 3; m["inc"] = 4; m["depth"] = 5;
                    m["x"] = 6; m["y"] = 7; m["projection"] = 8; break;
                case GeologyCsvKind.Survey:
                    m["hole"] = 0; m["depth"] = 1; m["az"] = 2; m["inc"] = 3; break;
                case GeologyCsvKind.Interval:
                    m["hole"] = 0; m["from"] = 1; m["to"] = 2;
                    m["code"] = 3; m["name"] = 4; m["grade"] = 5; break;
            }
            return m;
        }

        private static bool RequiredColumnsPresent(Dictionary<string, int> m, GeologyCsvKind kind)
        {
            switch (kind)
            {
                case GeologyCsvKind.Attitude:
                    // V3.26.0 · 高程改为可选：缺失或单元留空时由地形线吸附，不再整行丢弃。
                    return m.ContainsKey("mileage") &&
                           m.ContainsKey("dipAz") && m.ContainsKey("trueDip");
                case GeologyCsvKind.Collar:
                    // 有里程即可；旧格式给 X/Y 也兼容。孔口高程不再必需（留空吸附地形）。
                    return m.ContainsKey("hole") &&
                           (m.ContainsKey("mileage") ||
                            (m.ContainsKey("x") && m.ContainsKey("y")));
                case GeologyCsvKind.Survey:
                    return m.ContainsKey("hole") && m.ContainsKey("depth");
                case GeologyCsvKind.Interval:
                    return m.ContainsKey("hole") && m.ContainsKey("from") && m.ContainsKey("to");
            }
            return false;
        }

        private static string RequiredHint(GeologyCsvKind kind)
        {
            switch (kind)
            {
                case GeologyCsvKind.Attitude: return "里程/倾向/真倾角（高程可留空吸附地形）";
                case GeologyCsvKind.Collar: return "孔号/里程（或 X/Y）";
                case GeologyCsvKind.Survey: return "孔号/深度";
                case GeologyCsvKind.Interval: return "孔号/自/至";
            }
            return "";
        }

        private static bool ParseRow(string[] cells, Dictionary<string, int> m, GeologyCsvKind kind,
            GeologyCsvReport report, int lineNo)
        {
            switch (kind)
            {
                case GeologyCsvKind.Attitude:
                {
                    double mileage, dipAz, trueDip;
                    if (!Num(cells, m, "mileage", out mileage) ||
                        !Num(cells, m, "dipAz", out dipAz) || !Num(cells, m, "trueDip", out trueDip))
                    { report.Errors.Add("第 " + lineNo + " 行数值列解析失败"); return false; }
                    // V3.26.0 · 高程列缺失 / 留空 → 吸附地形线；填了但非数值 → 坏行跳过。
                    string rawElev = Str(cells, m, "elevation");
                    double elev = 0;
                    bool autoElev = rawElev.Length == 0;
                    if (!autoElev && !TryNumber(rawElev, out elev))
                    { report.Errors.Add("第 " + lineNo + " 行高程不是数值且非空"); return false; }
                    report.Attitudes.Add(new AttitudeRecord
                    {
                        Id = Str(cells, m, "id"),
                        Mileage = mileage,
                        Elevation = autoElev ? 0 : elev,
                        AutoElevation = autoElev,
                        DipAzimuth = dipAz, TrueDip = trueDip,
                        Lithology = Str(cells, m, "lith")
                    });
                    return true;
                }
                case GeologyCsvKind.Collar:
                {
                    // V3.26.0 · 「不填 XY」：只给里程即可；X/Y 都给了才算显式世界坐标；
                    // 孔口高程留空则标记吸附地形线，不再整行丢弃。
                    double? mileage = OptNullable(cells, m, "mileage");
                    double tx = 0, ty = 0;
                    bool hasXY = TryNumber(Str(cells, m, "x"), out tx) &&
                                 TryNumber(Str(cells, m, "y"), out ty);
                    if (!mileage.HasValue && !hasXY)
                    { report.Errors.Add("第 " + lineNo + " 行里程与 X/Y 均缺失"); return false; }
                    double tz;
                    bool autoZ = !TryNumber(Str(cells, m, "z"), out tz);
                    var collar = new Borehole
                    {
                        HoleId = Str(cells, m, "hole"),
                        CollarMileage = mileage,
                        HasWorldXY = hasXY,
                        CollarX = hasXY ? tx : 0, CollarY = hasXY ? ty : 0,
                        CollarZ = autoZ ? 0 : tz,
                        AutoCollarElevation = autoZ,
                        FootprintProjection = IsFootprint(Str(cells, m, "projection")),
                        ForceIntervalContinuity = !IsNoContinuity(Str(cells, m, "continuity")),
                        TotalDepth = OptNum(cells, m, "depth", 0),
                        CollarAzimuth = OptNullable(cells, m, "az"),
                        CollarInclination = OptNullable(cells, m, "inc")
                    };
                    // V3.42.0/I-04 · 记录本行实际出现的列键，供 Apply 只覆盖出现的列。
                    foreach (var kv in m)
                    {
                        if (kv.Key == "hole") continue;
                        if (kv.Value >= 0 && kv.Value < cells.Length &&
                            (cells[kv.Value] ?? "").Trim().Length > 0)
                            collar.ImportedColumns.Add(kv.Key);
                    }
                    report.Collars.Add(collar);
                    return true;
                }
                case GeologyCsvKind.Survey:
                {
                    double depth;
                    if (!Num(cells, m, "depth", out depth))
                    { report.Errors.Add("第 " + lineNo + " 行孔深解析失败"); return false; }
                    report.SurveyRows.Add(new Tuple<string, SurveyStation>(
                        Str(cells, m, "hole"),
                        new SurveyStation
                        {
                            Depth = depth,
                            Azimuth = OptNum(cells, m, "az", 0),
                            Inclination = OptNum(cells, m, "inc", 90)
                        }));
                    return true;
                }
                case GeologyCsvKind.Interval:
                {
                    double from, to;
                    if (!Num(cells, m, "from", out from) || !Num(cells, m, "to", out to))
                    { report.Errors.Add("第 " + lineNo + " 行分层深度解析失败"); return false; }
                    report.IntervalRows.Add(new Tuple<string, LithologyInterval>(
                        Str(cells, m, "hole"),
                        new LithologyInterval
                        {
                            FromDepth = from, ToDepth = to,
                            Code = Str(cells, m, "code"),
                            Name = Str(cells, m, "name"),
                            Grade = OptNullable(cells, m, "grade")
                        }));
                    return true;
                }
            }
            return false;
        }

        /// <summary>V3.28.2 · 投影方式列取值判定：垂足 / footprint / projection / A / 投影 → 开启 A 方案。</summary>
        private static bool IsFootprint(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            return s == "垂足" || s == "垂足投影" || s == "投影" ||
                   s == "a" || s == "footprint" || s == "projection";
        }

        /// <summary>R2/P0-3 · 留空视为默认续接；否/no/false/0 关闭。</summary>
        private static bool IsNoContinuity(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            return s == "否" || s == "不续接" || s == "no" || s == "false" || s == "0";
        }

        private static void Put(Dictionary<string, int> map, string[] header, string key, string[] names)
        {
            int c = FindColumn(header, names);
            if (c >= 0) map[key] = c;
        }

        private static int FindColumn(string[] header, string[] names)
        {
            for (int c = 0; c < header.Length; c++)
            {
                string cell = (header[c] ?? "").Trim().Trim('"')
                    .Replace(" ", "").Replace("（", "(").Replace("）", ")")
                    .ToLowerInvariant();
                for (int n = 0; n < names.Length; n++)
                    if (cell == names[n].Replace(" ", "").ToLowerInvariant()) return c;
            }
            return -1;
        }

        private static string Str(string[] cells, Dictionary<string, int> m, string key)
        {
            int i;
            if (!m.TryGetValue(key, out i) || i < 0 || i >= cells.Length) return "";
            // V3.42.0/I-02 · 去导出端的公式防护前导制表符。
            return CsvCodec.Unescape(cells[i]).Trim();
        }

        private static bool Num(string[] cells, Dictionary<string, int> m, string key, out double v)
        {
            v = 0;
            return TryNumber(Str(cells, m, key), out v);
        }

        private static double OptNum(string[] cells, Dictionary<string, int> m, string key, double def)
        {
            double v;
            return TryNumber(Str(cells, m, key), out v) ? v : def;
        }

        private static double? OptNullable(string[] cells, Dictionary<string, int> m, string key)
        {
            double v;
            return TryNumber(Str(cells, m, key), out v) ? (double?)v : null;
        }

        private static bool TryNumber(string raw, out double value)
        {
            return double.TryParse((raw ?? "").Trim(), NumberStyles.Float,
                       CultureInfo.InvariantCulture, out value) &&
                   !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string N(double v, int decimals = 3)
        {
            return CsvCodec.Num(v, decimals);
        }

        private static string Csv(string s)
        {
            return CsvCodec.Escape(s);
        }

        private static string Decode(byte[] raw)
        {
            // R2/P1-14 · 编码识别收敛到单一真源（UTF-16 / UTF-8 BOM / GBK）。
            return CadSectionTool.Utils.CsvTextDecoder.Decode(raw);
        }

    }
}
