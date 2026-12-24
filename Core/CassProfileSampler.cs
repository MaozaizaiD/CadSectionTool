using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// CASS 高程点取点引擎（CAD-free，可 headless 单测与性能验收）。
    ///
    /// 输入：识别器给出的几何候选点 + 剖面折线 + 采样选项 + 单位换算系数。
    /// 输出：采样点（里程/高程/来源/审计）+ 统计（点密度/命中率）。
    ///
    /// 性能：走廊包围盒预筛 + 均匀网格索引（cell≈2Δ），避免 O(点数×站位数)。
    /// 取消：CancellationToken 每 CheckCancelEvery 个点检查一次；进度以 fraction 回调。
    /// </summary>
    public sealed class CassProfileSampler
    {
        /// <summary>采样选项（全部来自 V0.2 定稿值）。</summary>
        public sealed class Options
        {
            public CassDensityPreset DensityPreset = CassDensityPreset.Auto;
            public double PlanScale = 1000;
            public string ManualDeltaText = "";
            /// <summary>规则 C 的自定义范围米数；≤0 表示按 clamp(4Δ,20,100) 派生。</summary>
            public double RangeMeters = 0.0;
            public CassPickRule PickRule = CassPickRule.StationNearest;
            public CassElevationCombineMode CombineMode = CassElevationCombineMode.CombinedTextFirst;
            public CassArbitration Arbitration = CassArbitration.UseText; // 硬冲突批量默认：采用注记
            public bool ForceVertices = true;
            public double OnLineTolMeters = 0.05;
            // B-V362-05：与「有没有高程值」的唯一真源同源。
            public double ZeroTolerance = ZeroElevationPolicy.MissingValueTolerance;
            public double ConsistentTol = 0.01;
            public double MinorTol = 0.05;
            public bool UseMerge = false;
            public CassMergeStrategy MergeKind = CassMergeStrategy.NearestOffset;
            public int CheckCancelEvery = 256;
        }

        /// <summary>输入候选点（CAD-free，识别器 RawPoint 映射到这里）。</summary>
        public sealed class InputPoint
        {
            public PlanarPoint Position;
            public double EntityZ;
            public bool HasZ;
            public bool HasText;
            public double TextValue;
            public string Handle = "";
            public string Layer = "";
            public bool Excluded;
            public string AuditCode = "";
        }

        /// <summary>一个采样输出点。</summary>
        public sealed class SamplePoint
        {
            public int StationIndex;
            public double StationMeters;
            public double MileageMeters;
            public double Elevation;
            public int ElevationSource;
            public PlanarPoint Foot;
            public double OffsetMeters;
            public int ProjectionSegmentIndex;
            public string Handle = "";
            public string Layer = "";
            public bool PendingArbitration;
            public double ConflictDelta;
            public string AuditCode = "";
            public CassElevationDecision Decision;
        }

        /// <summary>采样统计（点密度/命中率/派生值）。</summary>
        public sealed class Stats
        {
            public double DeltaMeters;
            public double StationRadiusMeters;
            public double MileageBucketMeters;
            /// <summary>规则 C 的范围口径（与 UI 回显一致）：clamp(4Δ,20,100) 或手动值。</summary>
            public double RangeMeters;
            /// <summary>V3.41.0 / G-01 · 当前规则实际取点半径；走廊/网格/过滤/去重共用。</summary>
            public double EffectiveRadiusMeters;
            public double PointCountInCorridor;
            public double CorridorLengthMeters;
            public double AvgPointSpacingMeters;   // 平均点间距 = 走廊长 / 点数
            public bool DeltaTooDense;
            public int TotalStations;
            public int HitStations;
            public double HitRate;
        }

        private readonly Options _o;
        private readonly double _k; // 图面单位 → 米
        private Stats _stats;
        private System.Threading.CancellationToken _ct;
        private Action<double> _progress;

        public CassProfileSampler(Options options, double lengthFactor)
        {
            _o = options ?? new Options();
            _k = lengthFactor > 0 ? lengthFactor : 1.0;
        }

        public Stats LastStats { get { return _stats; } }

        /// <summary>
        /// 主采样入口。line 为剖面折线（图面单位），points 为候选点（图面单位 XY）。
        /// 里程、半径、密度等以米表示；内部用 k 换算到图面单位比较。
        /// </summary>
        public List<SamplePoint> Sample(
            IList<PlanarPoint> line,
            IList<InputPoint> points,
            System.Threading.CancellationToken ct,
            Action<double> progress)
        {
            _ct = ct;
            _progress = progress;
            _stats = new Stats();
            _lineCache = line;
            List<SamplePoint> result = new List<SamplePoint>();
            if (line == null || line.Count < 2) return result;

            // 1) 解析 Δ 与派生值
            double autoDelta = CassStationPolicy.DefaultDeltaForPlanScale(_o.PlanScale);
            double delta = ResolveDelta(autoDelta);
            _stats.DeltaMeters = delta;
            _stats.StationRadiusMeters = CassStationPolicy.StationNearestRadius(delta);
            _stats.MileageBucketMeters = CassStationPolicy.MileageBucket(delta);
            // V3.41.0 / G-01 · 规则 C 手动范围只在 WithinRange 生效；留空/非法走真正 0 哨兵，
            // 由 ResolveEffectiveRadiusMeters 派生 clamp(4Δ,20,100)，不再回落到 CassStationPolicy.RangeMeters(0)=5。
            double manualRange = _o.PickRule == CassPickRule.WithinRange && _o.RangeMeters > 0.0
                ? _o.RangeMeters : 0.0;
            double effectiveRadius = EffectiveRadius(delta, autoDelta, manualRange);
            // RangeMeters 保持旧契约（规则 C 范围口径，UI 回显用）：手动值或 clamp(4Δ,20,100)。
            _stats.RangeMeters = manualRange > 0.0
                ? manualRange
                : CassStationPolicy.RangeMeters(delta);
            _stats.EffectiveRadiusMeters = effectiveRadius;

            // 2) 走廊长度（米）与顶点里程
            double lengthDrawing = PolylineLength(line);
            double L = lengthDrawing * _k;
            _stats.CorridorLengthMeters = L;
            List<double> vertices = VertexMileageMeters(line, _k);

            // 3) 走廊包围盒（图面单位）预筛 + 网格索引
            // V3.41.0 / G-01 · 走廊外扩用统一有效半径（+数值安全余量），不再用
            // StationNearestRadius+1（Δ=5 时仅 16m，会裁掉规则 C 范围 20m 内的点）。
            CorridorCull.Box2 corridor = CorridorBBox(line, _k, effectiveRadius);
            List<InputPoint> inCorridor = CullToCorridor(points, corridor);
            _stats.PointCountInCorridor = inCorridor.Count;
            _stats.AvgPointSpacingMeters = inCorridor.Count > 0 && L > 0 ? L / inCorridor.Count : 0;
            _stats.DeltaTooDense = CassStationPolicy.IsDeltaTooDense(delta, _stats.AvgPointSpacingMeters);

            GridIndex grid = new GridIndex(inCorridor, Math.Max(2.0 * delta / _k, 1e-6));

            // 4) 站位生成
            List<double> stations = CassStationPolicy.BuildStations(L, delta, _o.ForceVertices, vertices);
            _stats.TotalStations = stations.Count;

            // 5) 每站取点
            // V3.41.0 / G-01 · 网格查询半径与走廊/过滤统一用有效半径。
            double radiusDrawing = effectiveRadius / _k;
            // V3.41.0 / G-02 · 物理点跨站位唯一：同一个输入点对象只允许命中一次。
            // 用引用相等（InputPoint 是 class，Query 返回同一引用），空 Handle 也有稳定身份，
            // 绝不因站位重叠把同一物理点重复输出给多个站位。UseMerge 只负责不同源同里程取舍。
            System.Collections.Generic.HashSet<InputPoint> usedPoints =
                new System.Collections.Generic.HashSet<InputPoint>();
            int hit = 0;
            for (int si = 0; si < stations.Count; si++)
            {
                if (_ct.IsCancellationRequested) break;
                double s = stations[si];
                PlanarPoint station = PointAtMeters(line, s, _k);

                List<InputPoint> nearby = grid.Query(station, radiusDrawing);
                // 剔除已使用的物理点，再交给取点逻辑。
                List<InputPoint> fresh = new List<InputPoint>(nearby.Count);
                for (int ni = 0; ni < nearby.Count; ni++)
                {
                    if (usedPoints.Contains(nearby[ni])) continue;
                    fresh.Add(nearby[ni]);
                }
                InputPoint chosenPoint;
                SamplePoint sp = PickAtStation(si, s, station, fresh, radiusDrawing, out chosenPoint);
                if (sp != null)
                {
                    // 回填实际选中的输入点对象，登记为已使用（引用相等，空 Handle 也稳定）。
                    if (chosenPoint != null) usedPoints.Add(chosenPoint);
                    hit++;
                    result.Add(sp);
                }
                if (_progress != null && stations.Count > 0)
                    _progress((double)(si + 1) / stations.Count);
            }
            _stats.HitStations = hit;
            _stats.HitRate = CassStationPolicy.HitRate(hit, stations.Count);

            // 6) 同里程合并（可选）
            if (_o.UseMerge)
                result = MergeSameMileage(result);

            return result;
        }

        private double ResolveDelta(double autoDelta)
        {
            // V3.41.0 / G-13 · 统一走 CassStationPolicy 的唯一 Δ 解析入口，
            // 与 collector 前筛、混合模式里程桶共用同一口径。
            return CassStationPolicy.ResolveDeltaForOptions(
                _o.PlanScale, _o.DensityPreset, _o.ManualDeltaText);
        }

        /// <summary>
        /// V3.41.0 / G-01 · 有效半径单一入口。规则 A 用线上容差（可能 &gt; 0.05），
        /// 其余交给 CassStationPolicy 的唯一解析函数。
        /// </summary>
        private double EffectiveRadius(double delta, double autoDelta, double manualRange)
        {
            if (_o.PickRule == CassPickRule.OnLine)
                return Math.Max(_o.OnLineTolMeters, 0.05);
            return CassStationPolicy.ResolveEffectiveRadiusMeters(
                _o.PickRule, delta, autoDelta, manualRange);
        }

        private double RadiusForRule(double delta)
        {
            // V3.41.0 / G-01 · 与 Sample 内统一口径：当前规则的实际取点半径。
            if (_stats != null && _stats.EffectiveRadiusMeters > 0.0) return _stats.EffectiveRadiusMeters;
            return CassStationPolicy.StationNearestRadius(delta);
        }

        private SamplePoint PickAtStation(int stationIndex, double s, PlanarPoint station,
            List<InputPoint> nearby, double radiusDrawing, out InputPoint chosenOut)
        {
            chosenOut = null;
            // 构造几何候选
            List<CassCandidate> cands = new List<CassCandidate>(nearby.Count);
            for (int i = 0; i < nearby.Count; i++)
            {
                InputPoint p = nearby[i];
                if (p.Excluded) continue;
                CassProjection pr = CassGeometry.ProjectToPolyline(p.Position, _lineCache);
                if (!pr.Valid) continue;
                double alongMeters = pr.DistanceAlong * _k;
                double offsetMeters = pr.Offset * _k;

                if (_o.PickRule == CassPickRule.OnLine)
                {
                    if (offsetMeters > _o.OnLineTolMeters) continue;
                }
                else if (_o.PickRule == CassPickRule.WithinRange)
                {
                    // V3.41.0 / G-01 · 过滤半径与走廊/网格统一用有效半径。
                    if (offsetMeters > _stats.EffectiveRadiusMeters) continue;
                }
                cands.Add(new CassCandidate
                {
                    X = p.Position.X, Y = p.Position.Y,
                    Mileage = alongMeters,
                    Handle = p.Handle ?? "",
                    SourceIndex = i
                });
            }
            if (cands.Count == 0) return null;

            CassNearestResult near = CassGeometry.NearestToStation(
                cands, station, s, radiusDrawing);
            if (near.Point == null) return null;

            // 找到原始 InputPoint 以取高程两路来源。
            // V3.41.0 / G-02 · 优先按 SourceIndex 精确定位（空 Handle 也稳定）；
            // 旧路径按 Handle 查找仅作兼容回退。
            InputPoint chosen = null;
            if (near.Point.SourceIndex >= 0 && near.Point.SourceIndex < nearby.Count)
                chosen = nearby[near.Point.SourceIndex];
            if (chosen == null) chosen = FindByHandle(nearby, near.Point.Handle);
            if (chosen == null) return null;
            chosenOut = chosen;

            CassProjection proj = CassGeometry.ProjectToPolyline(chosen.Position, _lineCache);
            double elevM = proj.DistanceAlong * _k;
            double offM = proj.Offset * _k;

            CassElevationDecision dec = CassElevationResolver.Resolve(
                _o.CombineMode,
                chosen.HasText, chosen.TextValue,
                chosen.HasZ, chosen.EntityZ, 0.0);
            // C4：硬冲突批量默认采用注记（逐点裁决由审计窗扩展；本期默认批量）。
            if (dec.PendingArbitration)
                dec = CassElevationResolver.ApplyArbitration(dec, _o.Arbitration);
            if (!dec.HasValue) return null; // 无高程值交现有策略，采样器不造点

            return new SamplePoint
            {
                StationIndex = stationIndex,
                StationMeters = s,
                MileageMeters = elevM,
                Elevation = dec.ChosenElevation,
                ElevationSource = dec.ElevationSource,
                Foot = proj.Foot,
                OffsetMeters = offM,
                ProjectionSegmentIndex = proj.SegmentIndex,
                Handle = chosen.Handle,
                Layer = chosen.Layer ?? "",
                PendingArbitration = dec.PendingArbitration,
                ConflictDelta = dec.ConflictDelta,
                AuditCode = dec.AuditCode,
                Decision = dec
            };
        }

        private List<SamplePoint> MergeSameMileage(List<SamplePoint> src)
        {
            List<CassMergePolicy.Item> items = new List<CassMergePolicy.Item>(src.Count);
            for (int i = 0; i < src.Count; i++)
            {
                SamplePoint p = src[i];
                items.Add(new CassMergePolicy.Item
                {
                    Mileage = p.MileageMeters,
                    Elevation = p.Elevation,
                    Offset = p.OffsetMeters,
                    ElevationSource = p.ElevationSource,
                    Handle = p.Handle,
                    TextPreferred = p.ElevationSource == 1
                });
            }
            List<CassMergePolicy.Merged> merged = CassMergePolicy.Merge(items, _stats.MileageBucketMeters, _o.MergeKind);
            List<SamplePoint> outList = new List<SamplePoint>(merged.Count);
            foreach (CassMergePolicy.Merged m in merged)
            {
                SamplePoint seed = FindByHandle(src, m.WinningHandle);
                if (seed == null) continue;
                seed.Elevation = m.Elevation;
                seed.ElevationSource = m.ElevationSource;
                seed.AuditCode = m.AuditCode;
                outList.Add(seed);
            }
            outList.Sort((a, b) => a.MileageMeters.CompareTo(b.MileageMeters));
            return outList;
        }

        private IList<PlanarPoint> _lineCache; // Sample 期间缓存的折线引用

        private static InputPoint FindByHandle(IList<InputPoint> list, string handle)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Handle, handle, StringComparison.Ordinal)) return list[i];
            return null;
        }

        private static SamplePoint FindByHandle(IList<SamplePoint> list, string handle)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Handle, handle, StringComparison.Ordinal)) return list[i];
            return null;
        }

        /// <summary>
        /// V3.41.0 / G-01 · 走廊包围盒外扩：用统一有效半径（米）+1m 数值余量。
        /// 参数 radiusMeters 为 EffectiveRadius 的结果，不再是 StationNearestRadius。
        /// </summary>
        private CorridorCull.Box2 CorridorBBox(IList<PlanarPoint> line, double k, double radiusMeters)
        {
            double pad = (radiusMeters + 1.0) / k;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            for (int i = 0; i < line.Count; i++)
            {
                PlanarPoint p = line[i];
                if (p.X < minX) minX = p.X; if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y;
            }
            return new CorridorCull.Box2(minX - pad, minY - pad, maxX + pad, maxY + pad);
        }

        private List<InputPoint> CullToCorridor(IList<InputPoint> points, CorridorCull.Box2 b)
        {
            List<InputPoint> outList = new List<InputPoint>();
            if (points == null) return outList;
            for (int i = 0; i < points.Count; i++)
            {
                PlanarPoint p = points[i].Position;
                if (p.X >= b.MinX && p.X <= b.MaxX && p.Y >= b.MinY && p.Y <= b.MaxY)
                    outList.Add(points[i]);
            }
            return outList;
        }

        private static double PolylineLength(IList<PlanarPoint> line)
        {
            double total = 0;
            for (int i = 0; i + 1 < line.Count; i++) total += CassGeometry.Distance(line[i], line[i + 1]);
            return total;
        }

        private static List<double> VertexMileageMeters(IList<PlanarPoint> line, double k)
        {
            List<double> result = new List<double>();
            double acc = 0;
            for (int i = 1; i + 1 < line.Count; i++)
            {
                acc += CassGeometry.Distance(line[i - 1], line[i]);
                result.Add(acc * k);
            }
            return result;
        }

        /// <summary>按里程（米）在折线上插值求图面坐标。</summary>
        private static PlanarPoint PointAtMeters(IList<PlanarPoint> line, double meters, double k)
        {
            if (line.Count == 0) return new PlanarPoint(0, 0);
            if (line.Count == 1) return line[0];
            double targetDrawing = meters / k;
            double acc = 0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                double seg = CassGeometry.Distance(line[i], line[i + 1]);
                if (acc + seg >= targetDrawing || i == line.Count - 2)
                {
                    double t = seg > 1e-12 ? (targetDrawing - acc) / seg : 0;
                    if (t < 0) t = 0; if (t > 1) t = 1;
                    return new PlanarPoint(
                        line[i].X + (line[i + 1].X - line[i].X) * t,
                        line[i].Y + (line[i + 1].Y - line[i].Y) * t);
                }
                acc += seg;
            }
            return line[line.Count - 1];
        }

        /// <summary>均匀网格空间索引：把走廊内点按 cell 分桶，查询只扫邻近桶。</summary>
        private sealed class GridIndex
        {
            private readonly Dictionary<long, List<InputPoint>> _cells = new Dictionary<long, List<InputPoint>>();
            private readonly double _cell;

            public GridIndex(IList<InputPoint> points, double cell)
            {
                _cell = cell > 0 ? cell : 1;
                for (int i = 0; i < points.Count; i++)
                {
                    long key = Key(points[i].Position);
                    List<InputPoint> bucket;
                    if (!_cells.TryGetValue(key, out bucket))
                    {
                        bucket = new List<InputPoint>();
                        _cells[key] = bucket;
                    }
                    bucket.Add(points[i]);
                }
            }

            private long Key(PlanarPoint p)
            {
                long cx = (long)Math.Floor(p.X / _cell);
                long cy = (long)Math.Floor(p.Y / _cell);
                // 交织编码：高 32 位 cx，低 32 位 cy（坐标量级 3.6e7/cell 远小于 2^31）。
                return (cx << 32) ^ (cy & 0xFFFFFFFFL);
            }

            public List<InputPoint> Query(PlanarPoint center, double radius)
            {
                List<InputPoint> outList = new List<InputPoint>();
                long cx = (long)Math.Floor(center.X / _cell);
                long cy = (long)Math.Floor(center.Y / _cell);
                int span = (int)Math.Ceiling(radius / _cell);
                if (span < 0) span = 0;
                for (int dx = -span; dx <= span; dx++)
                for (int dy = -span; dy <= span; dy++)
                {
                    List<InputPoint> bucket;
                    if (_cells.TryGetValue(((cx + dx) << 32) ^ ((cy + dy) & 0xFFFFFFFFL), out bucket))
                        outList.AddRange(bucket);
                }
                return outList;
            }
        }
    }
}
