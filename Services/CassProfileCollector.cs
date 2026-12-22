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
                double[] coords = ToCoords(vertices);
                CorridorCull.Box2 corridorRaw = CorridorCull.ProfileBBox(coords);
                double pad = 60.0 / k; // 最大规则 C 范围 100m 的一半 + 余量
                CorridorCull.Box2 corridor = CorridorCull.Expand(corridorRaw, pad);

                CassPointReader.Options ro = new CassPointReader.Options
                {
                    AllowUncoded = options.CassAllowUncoded
                };
                CassPointReader reader = new CassPointReader(ro, k);
                List<CassPointReader.RawPoint> raw = reader.Scan(doc.Database, corridor);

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
                    // 规则 C：手动米数框解释为「范围米数」；留空/非法则按 clamp(4Δ,20,100) 派生。
                    RangeMeters = (CassPickRule)options.CassPickRule == CassPickRule.WithinRange
                        ? CassStationPolicy.ResolveManualOrAuto(options.CassManualDeltaText ?? "", 0.0)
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
                    "CASS 采集：识别 {0} / 接受 {1}；间距 {2:F1} m（{3}），命中率 {4:P0}，平均点间距 {5:F1} m{6}。",
                    raw.Count, result.Points.Count, result.Stats.DeltaMeters,
                    IntervalSourceName((CassDensityPreset)options.CassDensityPreset),
                    result.Stats.HitRate, result.Stats.AvgPointSpacingMeters,
                    result.Stats.DeltaTooDense ? "（点密度偏稀，建议加大间距）" : "");
            }
            catch (System.Exception ex)
            {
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
