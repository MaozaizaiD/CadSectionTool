using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;

namespace CadSectionTool.Services
{
    /// <summary>
    /// CASS 高程点采集编排：识别器 → 采样器 → VbaPointData + 审计元数据。
    /// 产出的 VbaPointData 与现有交点链结构一致（地形点 / LabelSource=DXD），
    /// 因此预览 / 编辑 / 出图全部复用现有链路，出图外观零改动。
    /// </summary>
    internal static class CassProfileCollector
    {
        public sealed class Result
        {
            public List<VbaPointData> Points = new List<VbaPointData>();
            public List<CassPointMeta> Audit = new List<CassPointMeta>();
            public CassProfileSampler.Stats Stats;
            public string Message = "";
            public bool Ok;
            /// <summary>V369 / C-P1-1 · XData 读取异常累计，参与采集完整性决策。</summary>
            public int XDataErrorCount;
        }

        /// <summary>
        /// 从图上 CASS 高程点采集剖面点。options.SourceMode 必须为 CassElevationPoints。
        /// 只读图纸，不写任何实体；审计数据单独在 Result.Audit，主 CSV 不受影响。
        /// </summary>
        public static Result Collect(Document doc, List<Point3d> vertices, Utils.QpProfileOptions options)
        {
            Result result = new Result();
            if (doc == null) { result.Message = "未检测到活动文档。"; return result; }
            if (vertices == null || vertices.Count < 2) { result.Message = "剖面线顶点不足 2 个。"; return result; }

            try
            {
                UnitScaleResult unit = QpRuntime.ResolveUnit(options);
                double k = unit.LengthFactor;

                // 1) 识别 CASS 高程点（走廊包围盒预筛）
                // V3.41.0 / G-01 · 前筛 pad 与采样器共用统一有效半径，删除 60m 硬编码，
                // 避免手动范围 >60m 时候选在进入采样器前就被裁掉。
                double[] coords = ToCoords(vertices);
                CorridorCull.Box2 corridorRaw = CorridorCull.ProfileBBox(coords);
                double autoDelta = CassStationPolicy.DefaultDeltaForPlanScale(options.PlanScale);
                double delta = ResolveCollectorDelta(options, autoDelta);
                double effRadius = EffectiveCollectorRadius(options, delta, autoDelta);
                double pad = (effRadius + 1.0) / k;
                CorridorCull.Box2 corridor = CorridorCull.Expand(corridorRaw, pad);

                CassPointReader.Options ro = new CassPointReader.Options
                {
                    AllowUncoded = options.CassAllowUncoded
                };
                // V369 / C-P1-1 · 每次采集独立累计 XData 异常，避免上次残留污染完整性决策。
                CassPointReader.ResetXDataErrorCount();
                CassPointReader reader = new CassPointReader(ro, k);
                List<CassPointReader.RawPoint> raw = reader.Scan(doc.Database, corridor);
                result.XDataErrorCount = CassPointReader.XDataErrorCount;

                // 2) 映射成采样器输入；同时留一份按 Handle 索引的原始识别结果，
                //    供审计 CSV 回填块名/编码/原始坐标/实体 Z/注记文字等溯源字段。
                Dictionary<string, CassPointReader.RawPoint> byHandle =
                    new Dictionary<string, CassPointReader.RawPoint>(System.StringComparer.Ordinal);
                List<CassProfileSampler.InputPoint> inputs = new List<CassProfileSampler.InputPoint>(raw.Count);
                foreach (CassPointReader.RawPoint rp in raw)
                {
                    if (!string.IsNullOrEmpty(rp.Handle) && !byHandle.ContainsKey(rp.Handle))
                        byHandle.Add(rp.Handle, rp);
                    inputs.Add(new CassProfileSampler.InputPoint
                    {
                        Position = rp.Position,
                        EntityZ = rp.EntityZ,
                        HasZ = rp.HasZ,
                        HasText = rp.HasText,
                        TextValue = rp.TextValue,
                        Handle = rp.Handle ?? "",
                        Layer = rp.Layer ?? "",
                        Excluded = false,
                        AuditCode = rp.AuditCode ?? ""
                    });
                }

                // 3) 采样
                CassProfileSampler.Options so = new CassProfileSampler.Options
                {
                    DensityPreset = (CassDensityPreset)options.CassDensityPreset,
                    PlanScale = options.PlanScale,
                    ManualDeltaText = options.CassManualDeltaText ?? "",
                    // V3.41.0 / G-01 · 规则 C 手动米数框解释为「范围米数」；
                    // 留空/非法传真正的 0 哨兵，由 sampler 统一派生 clamp(4Δ,20,100)。
                    // 旧代码 ResolveManualOrAuto(...,0) 把非正数回落成 5，导致自动范围=5m 漏点。
                    RangeMeters = (CassPickRule)options.CassPickRule == CassPickRule.WithinRange
                        ? ParsePositiveOrZero(options.CassManualDeltaText)
                        : 0.0,
                    PickRule = (CassPickRule)options.CassPickRule,
                    CombineMode = (CassElevationCombineMode)options.CassCombineMode,
                    ForceVertices = true,
                    UseMerge = options.CassUseMerge
                };
                CassProfileSampler sampler = new CassProfileSampler(so, k);
                List<CassProfileSampler.SamplePoint> samples = sampler.Sample(
                    ToPlanar(vertices), inputs, System.Threading.CancellationToken.None, null);
                result.Stats = sampler.LastStats;

                // 4) 生成 VbaPointData（出图外观不变量：DXD / 无标注 / 颜色 0）
                foreach (CassProfileSampler.SamplePoint sp in samples)
                {
                    string chosenSource = sp.ElevationSource == 1 ? "Text" :
                                          sp.ElevationSource == 3 ? "Idw" : "Z";
                    CassPointReader.RawPoint origin = null;
                    if (!string.IsNullOrEmpty(sp.Handle))
                    {
                        CassPointReader.RawPoint found;
                        if (byHandle.TryGetValue(sp.Handle, out found)) origin = found;
                    }
                    int pointIndex = result.Points.Count;
                    result.Points.Add(new VbaPointData
                    {
                        X = sp.Foot.X,
                        Y = sp.Foot.Y,
                        Distance = sp.MileageMeters,
                        Handle = sp.Handle ?? "",
                        Classification = PointClassification.DXD,
                        Label = "",
                        Elevation = sp.Elevation,
                        ColorIndex = 0,
                        Lor = 0,
                        HasElevationValue = true,
                        MeasuredElevation = true, // V3.41.5：注记/实体 Z 是实测值，0.00 m 也是合法高程
                        LabelSource = PointLabelPolicy.DescribeSource(PointSemantic.Terrain) // "DXD"
                    });

                    result.Audit.Add(new CassPointMeta
                    {
                        PointIndex = pointIndex,
                        StationIndex = sp.StationIndex,
                        StationMeters = sp.StationMeters,
                        IntervalMeters = result.Stats.DeltaMeters,
                        IntervalSource = IntervalSourceName((CassDensityPreset)options.CassDensityPreset),
                        SourceHandle = sp.Handle ?? "",
                        AnnotationHandle = origin == null ? "" : origin.AnnotationHandle ?? "",
                        BlockName = origin == null ? "" : origin.BlockName ?? "",
                        Layer = sp.Layer,
                        XDataCode = origin == null ? "" : origin.XDataCode ?? "",
                        OriginalX = origin == null ? 0.0 : origin.Position.X,
                        OriginalY = origin == null ? 0.0 : origin.Position.Y,
                        EntityZ = origin == null ? 0.0 : origin.EntityZ,
                        AnnotationText = origin == null ? "" : origin.AnnotationText ?? "",
                        ChosenElevation = sp.Elevation,
                        CombineMode = (CassElevationCombineMode)options.CassCombineMode,
                        ChosenSource = chosenSource,
                        ConflictDelta = sp.ConflictDelta,
                        OffsetMeters = sp.OffsetMeters,
                        ProjectionSegmentIndex = sp.ProjectionSegmentIndex,
                        AuditCode = sp.AuditCode ?? ""
                    });
                }

                // 5) MAD 可疑高程只标记不删除
                CassAuditCsv.MarkSuspicious(result.Audit, 3.0);

                result.Ok = true;
                result.Message = string.Format(
                    "CASS 采集：识别 {0} / 接受 {1}；间距 {2:F1} m（{3}），命中率 {4:P0}，平均点间距 {5:F1} m{6}{7}。",
                    raw.Count, result.Points.Count, result.Stats.DeltaMeters,
                    IntervalSourceName((CassDensityPreset)options.CassDensityPreset),
                    result.Stats.HitRate, result.Stats.AvgPointSpacingMeters,
                    result.Stats.DeltaTooDense ? "（点密度偏稀，建议加大间距）" : "",
                    result.XDataErrorCount > 0
                        ? "（XData 读取异常 " + result.XDataErrorCount.ToString() + " 处，结果不完整）"
                        : "");
            }
            catch (System.Exception ex)
            {
                result.XDataErrorCount = CassPointReader.XDataErrorCount;
                result.Message = "CASS 采集失败：" + ex.Message;
                Utils.Logger.Error("CASS 采集异常", ex);
            }
            return result;
        }

        /// <summary>把审计 CSV 写到指定路径（由调用方决定位置/文件名；脱敏按选项）。</summary>
        public static bool WriteAuditCsv(Result result, string path, bool desensitized)
        {
            if (result == null || string.IsNullOrEmpty(path)) return false;
            try
            {
                string dir = System.IO.Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
                    System.IO.Directory.CreateDirectory(dir);
                // A4 · 每次导出一个新盐，脱敏 Handle 不再可被有限值域彩虹表反推。
                string salt = desensitized ? CassCsvText.NewSalt() : null;
                System.IO.File.WriteAllText(path, CassAuditCsv.Build(result.Audit, desensitized, salt),
                    new System.Text.UTF8Encoding(true));
                return true;
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("写 CASS 审计 CSV 失败", ex);
                return false;
            }
        }

        /// <summary>V3.41.0 / G-01：手动米数框只接受有效正数，否则返回 0 哨兵（自动派生）。</summary>
        private static double ParsePositiveOrZero(string text)
        {
            double v;
            if (double.TryParse(text, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v) &&
                !double.IsNaN(v) && !double.IsInfinity(v) && v > 0.0)
                return v;
            return 0.0;
        }

        /// <summary>V3.41.0 / G-13：采集器侧 Δ 解析统一走 CassStationPolicy 唯一入口。</summary>
        private static double ResolveCollectorDelta(Utils.QpProfileOptions options, double autoDelta)
        {
            return CassStationPolicy.ResolveDeltaForOptions(
                options.PlanScale,
                (CassDensityPreset)options.CassDensityPreset,
                options.CassManualDeltaText ?? "");
        }

        /// <summary>V3.41.0 / G-01：采集器前筛半径，与 sampler 共用同一有效半径解析。</summary>
        private static double EffectiveCollectorRadius(Utils.QpProfileOptions options, double delta, double autoDelta)
        {
            CassPickRule rule = (CassPickRule)options.CassPickRule;
            double manualRange = rule == CassPickRule.WithinRange
                ? ParsePositiveOrZero(options.CassManualDeltaText) : 0.0;
            return CassStationPolicy.ResolveEffectiveRadiusMeters(rule, delta, autoDelta, manualRange);
        }

        private static string IntervalSourceName(CassDensityPreset p)
        {
            switch (p)
            {
                case CassDensityPreset.Cass20m: return "CASS20m";
                case CassDensityPreset.Manual: return "Manual";
                default: return "Auto";
            }
        }

        private static double[] ToCoords(List<Point3d> vertices)
        {
            double[] c = new double[vertices.Count * 2];
            for (int i = 0; i < vertices.Count; i++)
            {
                c[i * 2] = vertices[i].X;
                c[i * 2 + 1] = vertices[i].Y;
            }
            return c;
        }

        private static List<PlanarPoint> ToPlanar(List<Point3d> vertices)
        {
            List<PlanarPoint> pts = new List<PlanarPoint>(vertices.Count);
            foreach (Point3d p in vertices) pts.Add(new PlanarPoint(p.X, p.Y));
            return pts;
        }
    }
}
