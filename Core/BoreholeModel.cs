using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.25.0 · 钻孔轨迹与分层投影（CAD-free，可脱离 AutoCAD 单测）。
    ///
    /// 口径（务必与 CSV 表头说明一致）：
    /// - 方位角：自正北顺时针 0~360°；
    /// - 倾角：自水平面向下量取，90° = 铅直向下，0° = 水平（与常见钻孔「孔斜/倾角」口径一致）；
    /// - 深度：自孔口沿孔轴累计的孔深（米），向下为正；
    /// - 测斜序列按「两站之间取角度平均」的折线法积分，不引入最小曲率近似，保证确定性。
    ///
    /// 投影复用 <see cref="ProfileSpine"/>：里程由 ArcLengthAt 反算（兼容折线剖面线），
    /// 偏距用脊线上最近点的左法向带符号距离表示（正=剖线左侧），供「孔偏离剖面」提示。
    /// </summary>

    /// <summary>单个测斜站：孔深 + 方位角 + 倾角。</summary>
    public sealed class SurveyStation
    {
        public double Depth { get; set; }
        public double Azimuth { get; set; }
        public double Inclination { get; set; }

        public SurveyStation Clone()
        {
            return new SurveyStation { Depth = Depth, Azimuth = Azimuth, Inclination = Inclination };
        }
    }

    /// <summary>单段岩性 / 矿层区间（孔深区间，半开 [FromDepth, ToDepth)）。</summary>
    public sealed class LithologyInterval
    {
        public double FromDepth { get; set; }
        public double ToDepth { get; set; }

        /// <summary>岩性代号（如 Q、D2l、γ5）。</summary>
        public string Code { get; set; }

        /// <summary>岩性名称（如 第四系、灰岩、花岗岩）。</summary>
        public string Name { get; set; }

        /// <summary>平均品位，可空。</summary>
        public double? Grade { get; set; }

        public LithologyInterval()
        {
            Code = "";
            Name = "";
        }

        public LithologyInterval Clone()
        {
            return new LithologyInterval
            {
                FromDepth = FromDepth, ToDepth = ToDepth,
                Code = Code ?? "", Name = Name ?? "", Grade = Grade
            };
        }
    }

    /// <summary>一个钻孔的源数据。</summary>
    public sealed class Borehole
    {
        public string HoleId { get; set; }

        /// <summary>
        /// V3.26.0 · 主定位键：孔口沿剖线的里程（米）。钻孔默认就在剖面线上，
        /// 只需填里程，不必填 X/Y。留空且给了世界 X/Y 时由脊线反算里程。
        /// </summary>
        public double? CollarMileage { get; set; }

        /// <summary>
        /// V3.26.0 · 孔口高程是否吸附地形线。true = 高程可留空，按该里程处地形高程自动取值；
        /// false = 采用显式填写的 <see cref="CollarZ"/>。
        /// </summary>
        public bool AutoCollarElevation { get; set; }

        /// <summary>V3.26.0 · X/Y 是否为用户显式填写；false 时忽略 X/Y，孔口恒在剖线上（偏距 0）。</summary>
        public bool HasWorldXY { get; set; }

        /// <summary>
        /// V3.28.2 · A 方案「坐标垂足投影」开关。true = 带世界 X/Y 的孔口即使填了显式里程，
        /// 也强制把 (X,Y) 按最近点垂足投影到剖面脊线重算里程（见 ResolveCollarMileage）。
        /// false（默认）= 保持 V3.26.0 起的「显式里程优先、X/Y 仅兜底」口径，老数据逐位不变。
        /// 用于「钻孔带坐标但坐标基本不在剖面线上」时，把孔位归算到剖面线上出图。
        /// </summary>
        public bool FootprintProjection { get; set; }

        /// <summary>
        /// R2/P0-3 · 分层强制续接开关（上轮已定方案，默认 true 维持现状）。
        /// true = 录入分层按 V3.28.0 规则归并：关闭间隙 / 重叠、末段延展至总孔深；
        /// false = 保留原始 From/To 值，仅过滤非法段并排序，不填平间隙、不拉长末段。
        /// </summary>
        public bool ForceIntervalContinuity { get; set; } = true;

        /// <summary>孔口世界坐标 X（东）、Y（北）、Z（高程）。仅在 HasWorldXY 时 X/Y 参与定位。</summary>
        public double CollarX { get; set; }
        public double CollarY { get; set; }
        public double CollarZ { get; set; }

        /// <summary>总孔深（米）。测斜序列末站深度超过它时以测斜为准。</summary>
        public double TotalDepth { get; set; }

        /// <summary>直线孔口径：孔口方位角。测斜序列为空时使用。</summary>
        public double? CollarAzimuth { get; set; }

        /// <summary>直线孔口径：孔口倾角（自水平面向下，90=铅直）。测斜序列为空时使用，缺省 90。</summary>
        public double? CollarInclination { get; set; }

        public List<SurveyStation> Survey { get; set; } = new List<SurveyStation>();
        public List<LithologyInterval> Intervals { get; set; } = new List<LithologyInterval>();

        /// <summary>
        /// V3.42.0/I-04 · 本条孔口记录从 CSV 实际读到的列键（如 mileage / x / depth / az）。
        /// 仅用于 Apply 合并时判断「哪些列显式出现」；缺列不得清空已有钻孔的可选字段。
        /// 不参与持久化与出图。
        /// </summary>
        public HashSet<string> ImportedColumns { get; set; } = new HashSet<string>(StringComparer.Ordinal);

        public Borehole()
        {
            HoleId = "";
        }

        public Borehole Clone()
        {
            var b = new Borehole
            {
                HoleId = this.HoleId ?? "",
                CollarMileage = CollarMileage,
                AutoCollarElevation = AutoCollarElevation,
                HasWorldXY = HasWorldXY,
                FootprintProjection = FootprintProjection,
                ForceIntervalContinuity = ForceIntervalContinuity,
                CollarX = CollarX, CollarY = CollarY, CollarZ = CollarZ,
                TotalDepth = TotalDepth,
                CollarAzimuth = CollarAzimuth, CollarInclination = CollarInclination
            };
            if (ImportedColumns != null) b.ImportedColumns = new HashSet<string>(ImportedColumns, StringComparer.Ordinal);
            if (Survey != null) foreach (var s in Survey) b.Survey.Add(s.Clone());
            if (Intervals != null) foreach (var i in Intervals) b.Intervals.Add(i.Clone());
            return b;
        }
    }

    /// <summary>三维轨迹点（世界坐标 + 孔深）。</summary>
    public sealed class TrackPoint
    {
        public double Depth { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
    }

    /// <summary>投影后的轨迹点：剖面坐标 (里程, 高程) + 偏离剖线距离。</summary>
    public sealed class ProjectedTrackPoint
    {
        public double Depth { get; set; }
        public double Mileage { get; set; }
        public double Elevation { get; set; }
        public double Offset { get; set; }
        public bool WithinExtent { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
    }

    /// <summary>投影后的分层段：剖面图上的一条 (s1,e1)-(s2,e2) 线段。</summary>
    public sealed class ProjectedInterval
    {
        public double FromDepth { get; set; }
        public double ToDepth { get; set; }
        public double MileageStart { get; set; }
        public double ElevationStart { get; set; }
        public double MileageEnd { get; set; }
        public double ElevationEnd { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public double? Grade { get; set; }
        public double MaxOffset { get; set; }
    }

    /// <summary>一个钻孔的完整投影结果。</summary>
    public sealed class ProjectedBorehole
    {
        public string HoleId { get; set; }
        public List<ProjectedTrackPoint> Track { get; set; } = new List<ProjectedTrackPoint>();
        public List<ProjectedInterval> Intervals { get; set; } = new List<ProjectedInterval>();

        /// <summary>轨迹上最大绝对偏距（米），供质量控制提示。</summary>
        public double MaxAbsOffset { get; set; }

        /// <summary>孔深终点是否有效落在剖面里程范围内。</summary>
        public bool CollarWithinExtent { get; set; }

        /// <summary>
        /// V3.28.2 · A 方案 QC：孔口按最近点垂足投影到脊线的带符号偏距（左正右负）。
        /// 未开启投影方式时为 null。只进成果表 QC 列，不生成图面标签，保持 26/10 渲染基线。
        /// </summary>
        public double? CollarFootprintOffset { get; set; }
    }

    /// <summary>钻孔几何与投影的纯函数集合。</summary>
    public static class BoreholeGeometry
    {
        private const double Deg2Rad = Math.PI / 180.0;
        private const double Eps = 1e-9;

        /// <summary>
        /// 由测斜序列积分出三维轨迹折线（孔深升序，首点必为孔口 depth=0）。
        /// 无测斜序列时按 CollarAzimuth / CollarInclination 构造直线孔；缺省为铅直孔（90°）。
        /// </summary>
        public static List<TrackPoint> BuildTrack(Borehole bh)
        {
            var track = new List<TrackPoint>();
            if (bh == null) return track;

            double depthMax;
            var stations = BuildStations(bh, out depthMax);

            double x = bh.CollarX, y = bh.CollarY, z = bh.CollarZ;
            track.Add(new TrackPoint { Depth = 0, X = x, Y = y, Z = z });

            for (int i = 0; i < stations.Count - 1; i++)
            {
                var a = stations[i];
                var b = stations[i + 1];
                double dL = b.Depth - a.Depth;
                if (dL <= Eps) continue;

                double azAvg = AverageAzimuth(a.Azimuth, b.Azimuth);
                double incAvg = (a.Inclination + b.Inclination) * 0.5 * Deg2Rad;
                double horizontal = dL * Math.Cos(incAvg);
                double dz = -dL * Math.Sin(incAvg);
                double east = horizontal * Math.Sin(azAvg * Deg2Rad);
                double north = horizontal * Math.Cos(azAvg * Deg2Rad);

                x += east; y += north; z += dz;
                track.Add(new TrackPoint { Depth = b.Depth, X = x, Y = y, Z = z });
            }

            if (track.Count == 1 && depthMax > Eps)
            {
                // 只有孔口（总孔深 0 或测斜退化）：补一个铅直终孔点，保证可绘制。
                track.Add(new TrackPoint { Depth = depthMax, X = x, Y = y, Z = z - depthMax });
            }
            return track;
        }

        /// <summary>
        /// 构造规范化的测斜站序列（孔深升序、首站 depth=0、末站覆盖总孔深）。
        /// <see cref="BuildTrack"/> 与 <see cref="ProjectOnSection"/> 共用，
        /// 保证「世界坐标积分」与「剖面坐标积分」两条路径的口径逐位一致。
        /// </summary>
        private static List<SurveyStation> BuildStations(Borehole bh, out double depthMax)
        {
            depthMax = bh == null ? 0 : bh.TotalDepth;
            if (double.IsNaN(depthMax) || double.IsInfinity(depthMax) || depthMax < 0) depthMax = 0;
            var stations = new List<SurveyStation>();
            if (bh == null) return stations;

            if (bh.Survey != null)
                foreach (var s in bh.Survey)
                    if (s != null && !double.IsNaN(s.Depth) && !double.IsInfinity(s.Depth) && s.Depth >= 0)
                        stations.Add(new SurveyStation
                        {
                            Depth = s.Depth,
                            Azimuth = ApparentDip.NormalizeAzimuth(s.Azimuth),
                            Inclination = ApparentDip.Clamp(s.Inclination, 0, 90)
                        });
            stations.Sort((a, b) => a.Depth.CompareTo(b.Depth));

            if (stations.Count == 0)
            {
                double az = ApparentDip.NormalizeAzimuth(bh.CollarAzimuth.HasValue ? bh.CollarAzimuth.Value : 0);
                double inc = ApparentDip.Clamp(bh.CollarInclination.HasValue ? bh.CollarInclination.Value : 90, 0, 90);
                stations.Add(new SurveyStation { Depth = 0, Azimuth = az, Inclination = inc });
                stations.Add(new SurveyStation { Depth = depthMax, Azimuth = az, Inclination = inc });
            }
            else
            {
                if (stations[0].Depth > Eps)
                    stations.Insert(0, new SurveyStation
                    {
                        Depth = 0, Azimuth = stations[0].Azimuth, Inclination = stations[0].Inclination
                    });
                else
                    stations[0].Depth = 0;

                if (depthMax > stations[stations.Count - 1].Depth + Eps)
                {
                    var last = stations[stations.Count - 1];
                    stations.Add(new SurveyStation
                    {
                        Depth = depthMax, Azimuth = last.Azimuth, Inclination = last.Inclination
                    });
                }
                else if (depthMax > Eps)
                {
                    depthMax = stations[stations.Count - 1].Depth;
                }
            }
            return stations;
        }

        /// <summary>
        /// V3.26.0 · 孔口里程解析：显式里程优先；否则仅当显式给了世界 X/Y 时才用脊线反算；否则 0。
        /// 「钻孔默认在剖面线上」由此成立——不填 X/Y 不需要任何坐标换算。
        /// </summary>
        public static double ResolveCollarMileage(ProfileSpine spine, Borehole bh)
        {
            if (bh == null) return 0;
            // V3.28.2 · A 方案：显式开启且带世界坐标时，强制按最近点垂足投影重算里程，
            // 但其先于「显式里程优先」分支；不开开关时行为与 V3.28.1 逐位一致。
            if (bh.FootprintProjection && bh.HasWorldXY && spine != null && spine.VertexCount >= 2)
            {
                double m, off;
                bool ok;
                spine.FootprintAt(new Point3d(bh.CollarX, bh.CollarY, 0), out m, out off, out ok);
                if (ok) return m;
            }
            if (bh.CollarMileage.HasValue && !double.IsNaN(bh.CollarMileage.Value) &&
                !double.IsInfinity(bh.CollarMileage.Value))
                return bh.CollarMileage.Value;
            // V3.25.0 旧数据只有世界 X/Y 没有里程：只要坐标非零仍兼容反算。
            // 新数据若已填里程，上一分支已返回，X/Y 完全不参与。
            bool hasCoord = bh.HasWorldXY || Math.Abs(bh.CollarX) > Eps || Math.Abs(bh.CollarY) > Eps;
            if (hasCoord && spine != null && spine.VertexCount >= 2)
                return spine.ArcLengthAt(new Point3d(bh.CollarX, bh.CollarY, 0));
            return 0;
        }

        /// <summary>
        /// V3.28.2 · A 方案 QC：返回孔口按最近点垂足投影到脊线的带符号偏距（左正右负）。
        /// 未开启开关 / 无世界坐标 / 无脊线时返回 null。用于成果表「孔口偏距」列与质量提示，
        /// 不改变图面标签数量与 26/10 渲染基线。
        /// </summary>
        public static double? CollarFootprintOffset(ProfileSpine spine, Borehole bh)
        {
            if (bh == null || !bh.FootprintProjection || !bh.HasWorldXY ||
                spine == null || spine.VertexCount < 2) return null;
            double m, off;
            bool ok;
            spine.FootprintAt(new Point3d(bh.CollarX, bh.CollarY, 0), out m, out off, out ok);
            return ok ? (double?)off : null;
        }

        /// <summary>
        /// V3.28.0 · 分层数据归并：把用户表格里可能留空 / 重叠 / 倒置 / 不连续的录入，
        /// 归并为「连续 + 末段对应总孔深」的标准分层序列。录入窗体提交与渲染投影共用本函数，
        /// 是「上下分层自动续接、最终数据对应总孔深」的唯一数据基础。
        ///
        /// 规则：
        /// ① 过滤无效段（自≥至、任一边 NaN/∞、自或至 &lt;0）；
        /// ② 按自深度升序排序；
        /// ③ 关闭间隙/重叠：每段自 = 上一段至（首段自夹到 0）；
        /// ④ 末段至 = 总孔深（TotalDepth&gt;0 时），保证「分层累加 = 总孔深」；
        /// ⑤ 归并过程中发生的修正写入 notes，便于界面提示。
        /// 返回新列表，绝不修改入参。
        /// </summary>
        /// <param name="continuity">
        /// R2/P0-3 · 是否强制续接。true（默认）= V3.28.0 原行为；false = 保留录入值。
        /// 调用方统一传 <see cref="Borehole.ForceIntervalContinuity"/>，显式 false 时仅过滤非法段并排序。
        /// </param>
        public static List<LithologyInterval> NormalizeIntervals(Borehole bh, out List<string> notes, bool continuity = true)
        {
            notes = new List<string>();
            var result = new List<LithologyInterval>();
            if (bh == null) return result;

            double total = bh.TotalDepth;
            if (double.IsNaN(total) || double.IsInfinity(total) || total < 0) total = 0;

            var valid = new List<LithologyInterval>();
            if (bh.Intervals != null)
            {
                foreach (var iv in bh.Intervals)
                {
                    if (iv == null) continue;
                    double f = iv.FromDepth, t = iv.ToDepth;
                    if (double.IsNaN(f) || double.IsInfinity(f) ||
                        double.IsNaN(t) || double.IsInfinity(t)) continue;
                    if (f < 0) f = 0;
                    if (t < 0) continue;                 // 至 <0 视为无效
                    if (t <= f + Eps) continue;          // 自≥至 视为无效段
                    valid.Add(new LithologyInterval
                    {
                        FromDepth = f, ToDepth = t, Code = iv.Code ?? "", Name = iv.Name ?? "", Grade = iv.Grade
                    });
                }
            }
            valid.Sort((a, b) => a.FromDepth.CompareTo(b.FromDepth));

            // R2/P0-3 · 关闭强制续接：只过滤非法段 + 排序，原样返回录入的 From/To，
            // 不关闭间隙/重叠、不截断到总孔深、不延展末段。保证录入值可追溯。
            if (!continuity)
            {
                foreach (var iv in valid)
                    result.Add(new LithologyInterval
                    {
                        FromDepth = iv.FromDepth, ToDepth = iv.ToDepth,
                        Code = iv.Code, Name = iv.Name, Grade = iv.Grade
                    });
                return result;
            }

            if (total <= Eps)
            {
                // 没有有效总孔深：仅做排序 + 去重叠，不强行延展到未知深度。
                double cursor = 0;
                foreach (var iv in valid)
                {
                    double f = cursor > iv.FromDepth ? cursor : iv.FromDepth;
                    double t = iv.ToDepth > f ? iv.ToDepth : f;
                    if (t - f > Eps)
                    {
                        result.Add(new LithologyInterval
                        {
                            FromDepth = f, ToDepth = t, Code = iv.Code, Name = iv.Name, Grade = iv.Grade
                        });
                        cursor = t;
                    }
                }
                return result;
            }

            double cur = 0;
            for (int i = 0; i < valid.Count; i++)
            {
                var iv = valid[i];
                double f = cur;                          // 自动接续上一层「至」（关闭间隙/重叠）
                double t = iv.ToDepth;
                if (t <= f + Eps) continue;              // 重叠导致厚度≤0：丢弃本段
                if (t > total) t = total;                // 超出总孔深：截断
                if (t - f > Eps)
                {
                    if (Math.Abs(iv.FromDepth - f) > Eps)
                        notes.Add("分层「" + (string.IsNullOrWhiteSpace(iv.Code) ? iv.Name : iv.Code) +
                            "」自 " + iv.FromDepth.ToString("F1", CultureInfo.InvariantCulture) +
                            "m 修正为 " + f.ToString("F1", CultureInfo.InvariantCulture) + "m（接续上层至）");
                    if (iv.ToDepth > total + Eps)
                        notes.Add("分层「" + (string.IsNullOrWhiteSpace(iv.Code) ? iv.Name : iv.Code) +
                            "」至 " + iv.ToDepth.ToString("F1", CultureInfo.InvariantCulture) +
                            "m 超出总孔深，截断至 " + total.ToString("F1", CultureInfo.InvariantCulture) + "m");
                    result.Add(new LithologyInterval
                    {
                        FromDepth = f, ToDepth = t, Code = iv.Code, Name = iv.Name, Grade = iv.Grade
                    });
                    cur = t;
                }
                if (cur >= total - Eps) break;
            }

            // 末段延展至总孔深，保证「分层累加 = 总孔深」。
            if (result.Count > 0 && total - cur > Eps)
            {
                var last = result[result.Count - 1];
                double newTo = total;
                if (Math.Abs(last.ToDepth - newTo) > Eps)
                    notes.Add("末段延展至总孔深 " + total.ToString("F1", CultureInfo.InvariantCulture) +
                        "m（原至 " + last.ToDepth.ToString("F1", CultureInfo.InvariantCulture) + "m）");
                last.ToDepth = newTo;
                cur = newTo;
            }
            return result;
        }

        /// <summary>
        /// V3.26.0 主投影路径：直接按剖线方位把孔轴积分成剖面坐标
        /// (里程 s, 高程 z, 带符号偏距 d)，不再绕世界坐标往返反算。
        /// 每测斜段：水平位移 horiz = dL·cos(倾角)；
        ///   沿剖线分量 ds = horiz·cos(孔方位 − 剖线方位)；
        ///   左法向偏距 dOff = −horiz·sin(孔方位 − 剖线方位)；
        ///   垂向 dz = −dL·sin(倾角)。
        /// 孔口高程留空（AutoCollarElevation）时由 <see cref="TerrainProfile"/> 吸附地形线。
        /// </summary>
        public static ProjectedBorehole ProjectOnSection(double sectionAzimuth,
            IList<TerrainNode> terrain, Borehole bh, double fallbackElevation,
            double sectionLength, double collarMileage)
        {
            var result = new ProjectedBorehole { HoleId = bh == null ? "" : (bh.HoleId ?? "") };
            if (bh == null) return result;

            double depthMax;
            var stations = BuildStations(bh, out depthMax);

            // P0/A7 · 显式孔口高程（含真实 0.0）必须原样使用；只有 AutoCollarElevation
            // 为真、即用户明确留空时，才允许用 Z≈0 判定缺测并回落地形/兜底。
            double zRef = bh.AutoCollarElevation
                ? (Math.Abs(bh.CollarZ) > Eps ? bh.CollarZ : fallbackElevation)
                : bh.CollarZ;
            double s = collarMileage;
            double z = bh.AutoCollarElevation
                ? TerrainProfile.ElevationAt(terrain, s, zRef) : zRef;
            double off = 0;
            double azSec = ApparentDip.NormalizeAzimuth(sectionAzimuth) * Deg2Rad;

            result.Track.Add(new ProjectedTrackPoint
            {
                Depth = 0, Mileage = s, Elevation = z, Offset = off,
                WithinExtent = InExtent(s, sectionLength), X = bh.CollarX, Y = bh.CollarY
            });
            double maxAbs = Math.Abs(off);

            for (int i = 0; i < stations.Count - 1; i++)
            {
                var a = stations[i];
                var b = stations[i + 1];
                double dL = b.Depth - a.Depth;
                if (dL <= Eps) continue;

                double inc = (a.Inclination + b.Inclination) * 0.5 * Deg2Rad;
                double az = AverageAzimuth(a.Azimuth, b.Azimuth) * Deg2Rad;
                double horiz = dL * Math.Cos(inc);
                double delta = az - azSec;
                s += horiz * Math.Cos(delta);
                off += -horiz * Math.Sin(delta);
                z += -dL * Math.Sin(inc);

                var pt = new ProjectedTrackPoint
                {
                    Depth = b.Depth, Mileage = s, Elevation = z, Offset = off,
                    WithinExtent = InExtent(s, sectionLength)
                };
                result.Track.Add(pt);
                if (Math.Abs(off) > maxAbs) maxAbs = Math.Abs(off);
            }

            result.MaxAbsOffset = maxAbs;
            result.CollarWithinExtent = result.Track.Count > 0 && result.Track[0].WithinExtent;

            if (bh.Intervals != null)
            {
                // V3.28.0 · 投影前先归并：分层连续 + 末段对应总孔深（与录入窗体提交共用同一纯函数）。
                List<string> _notes;
                var intervals = NormalizeIntervals(bh, out _notes, bh.ForceIntervalContinuity);
                foreach (var iv in intervals)
                {
                    if (iv == null) continue;
                    var p1 = InterpolateAtDepth(result.Track, iv.FromDepth);
                    var p2 = InterpolateAtDepth(result.Track, iv.ToDepth);
                    result.Intervals.Add(new ProjectedInterval
                    {
                        FromDepth = iv.FromDepth, ToDepth = iv.ToDepth,
                        MileageStart = p1.Mileage, ElevationStart = p1.Elevation,
                        MileageEnd = p2.Mileage, ElevationEnd = p2.Elevation,
                        Code = iv.Code ?? "", Name = iv.Name ?? "", Grade = iv.Grade,
                        MaxOffset = Math.Max(Math.Abs(p1.Offset), Math.Abs(p2.Offset))
                    });
                }
            }
            return result;
        }

        private static bool InExtent(double s, double sectionLength)
        {
            if (sectionLength <= Eps) return true;
            return s >= -Eps && s <= sectionLength + Eps;
        }

        /// <summary>按孔深在已投影轨迹上线性插值（越界夹到端点）。绘制层与导出层共用。</summary>
        public static ProjectedTrackPoint InterpolateAtDepth(IList<ProjectedTrackPoint> track, double depth)
        {
            if (track == null || track.Count == 0)
                return new ProjectedTrackPoint { Depth = depth };
            if (track.Count == 1 || depth <= track[0].Depth) return track[0];
            if (depth >= track[track.Count - 1].Depth) return track[track.Count - 1];

            for (int i = 0; i < track.Count - 1; i++)
            {
                var a = track[i];
                var b = track[i + 1];
                if (depth > b.Depth) continue;
                double span = b.Depth - a.Depth;
                double t = span > Eps ? (depth - a.Depth) / span : 0;
                return new ProjectedTrackPoint
                {
                    Depth = depth,
                    Mileage = a.Mileage + t * (b.Mileage - a.Mileage),
                    Elevation = a.Elevation + t * (b.Elevation - a.Elevation),
                    Offset = a.Offset + t * (b.Offset - a.Offset),
                    WithinExtent = a.WithinExtent
                };
            }
            return track[track.Count - 1];
        }

        /// <summary>圆周角平均（向量平均），避免 359°→1° 被算成 180°。</summary>
        public static double AverageAzimuth(double aDeg, double bDeg)
        {
            double a = ApparentDip.NormalizeAzimuth(aDeg) * Deg2Rad;
            double b = ApparentDip.NormalizeAzimuth(bDeg) * Deg2Rad;
            double sx = Math.Sin(a) + Math.Sin(b);
            double sy = Math.Cos(a) + Math.Cos(b);
            if (Math.Abs(sx) < Eps && Math.Abs(sy) < Eps) return ApparentDip.NormalizeAzimuth(aDeg);
            return ApparentDip.NormalizeAzimuth(Math.Atan2(sx, sy) / Deg2Rad);
        }

        /// <summary>轨迹上按孔深线性插值出三维点；越界夹到端点。</summary>
        public static TrackPoint PointAtDepth(IList<TrackPoint> track, double depth)
        {
            if (track == null || track.Count == 0)
                return new TrackPoint { Depth = depth, X = 0, Y = 0, Z = 0 };
            if (track.Count == 1) return track[0];
            if (depth <= track[0].Depth) return track[0];
            if (depth >= track[track.Count - 1].Depth) return track[track.Count - 1];

            for (int i = 0; i < track.Count - 1; i++)
            {
                var a = track[i];
                var b = track[i + 1];
                if (depth > b.Depth) continue;
                double span = b.Depth - a.Depth;
                double t = span > Eps ? (depth - a.Depth) / span : 0;
                return new TrackPoint
                {
                    Depth = depth,
                    X = a.X + t * (b.X - a.X),
                    Y = a.Y + t * (b.Y - a.Y),
                    Z = a.Z + t * (b.Z - a.Z)
                };
            }
            return track[track.Count - 1];
        }

        /// <summary>把单个三维点投到剖面脊线，返回里程 / 高程 / 带符号偏距。</summary>
        private static ProjectedTrackPoint ProjectPoint(ProfileSpine spine, TrackPoint tp)
        {
            var p = new Point3d(tp.X, tp.Y, 0);
            double s = spine == null ? 0 : spine.ArcLengthAt(p);
            double total = spine == null ? 0 : spine.TotalLength;

            double signedOffset = 0;
            if (spine != null && spine.VertexCount >= 2)
            {
                Point3d q = spine.PointAtMileage(s);
                double eps = Math.Max(1e-3, total * 1e-4);
                Point3d a = spine.PointAtMileage(Math.Max(0, s - eps));
                Point3d b = spine.PointAtMileage(Math.Min(total, s + eps));
                double ux = b.X - a.X, uy = b.Y - a.Y;
                double len = Math.Sqrt(ux * ux + uy * uy);
                if (len > Eps)
                {
                    double nx = -uy / len, ny = ux / len; // 左法向
                    signedOffset = (p.X - q.X) * nx + (p.Y - q.Y) * ny;
                }
                else
                {
                    signedOffset = Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));
                }
            }

            return new ProjectedTrackPoint
            {
                Depth = tp.Depth,
                Mileage = s,
                Elevation = tp.Z,
                Offset = signedOffset,
                WithinExtent = s >= -Eps && s <= total + Eps,
                X = tp.X,
                Y = tp.Y
            };
        }

        /// <summary>完整投影：轨迹折线 + 分层段 + 偏距统计。</summary>
        public static ProjectedBorehole Project(ProfileSpine spine, Borehole bh)
        {
            var result = new ProjectedBorehole { HoleId = bh == null ? "" : (bh.HoleId ?? "") };
            if (bh == null) return result;

            var track = BuildTrack(bh);
            double maxAbs = 0;
            foreach (var tp in track)
            {
                var pp = ProjectPoint(spine, tp);
                result.Track.Add(pp);
                if (Math.Abs(pp.Offset) > maxAbs) maxAbs = Math.Abs(pp.Offset);
            }
            result.MaxAbsOffset = maxAbs;
            result.CollarWithinExtent = result.Track.Count > 0 && result.Track[0].WithinExtent;

            if (bh.Intervals != null)
            {
                // V3.28.0 · 与 ProjectOnSection 同口径：投影前先归并分层。
                List<string> _notes;
                var intervals = NormalizeIntervals(bh, out _notes, bh.ForceIntervalContinuity);
                foreach (var iv in intervals)
                {
                    if (iv == null) continue;
                    var p1 = ProjectPoint(spine, PointAtDepth(track, iv.FromDepth));
                    var p2 = ProjectPoint(spine, PointAtDepth(track, iv.ToDepth));
                    result.Intervals.Add(new ProjectedInterval
                    {
                        FromDepth = iv.FromDepth,
                        ToDepth = iv.ToDepth,
                        MileageStart = p1.Mileage,
                        ElevationStart = p1.Elevation,
                        MileageEnd = p2.Mileage,
                        ElevationEnd = p2.Elevation,
                        Code = iv.Code ?? "",
                        Name = iv.Name ?? "",
                        Grade = iv.Grade,
                        MaxOffset = Math.Max(Math.Abs(p1.Offset), Math.Abs(p2.Offset))
                    });
                }
            }
            return result;
        }

        /// <summary>批量投影，按孔号稳定排序。</summary>
        public static List<ProjectedBorehole> ProjectAll(ProfileSpine spine, IEnumerable<Borehole> boreholes)
        {
            var list = new List<ProjectedBorehole>();
            if (boreholes == null) return list;
            foreach (var bh in boreholes)
                if (bh != null) list.Add(Project(spine, bh));
            list.Sort((a, b) => string.CompareOrdinal(a.HoleId ?? "", b.HoleId ?? ""));
            return list;
        }

        /// <summary>偏距提示文字：超过阈值时给出「离剖面 XX m」质量控制提示。</summary>
        public static string FormatOffset(double offset, double tolerance)
        {
            if (Math.Abs(offset) <= tolerance) return "";
            return "离剖面 " + Math.Abs(offset).ToString("F1", CultureInfo.InvariantCulture) + "m";
        }
    }
}
