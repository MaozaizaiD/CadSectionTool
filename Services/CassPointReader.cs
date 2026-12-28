using System;
using System.Collections.Generic;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;

namespace CadSectionTool.Services
{
    /// <summary>
    /// 图面 CASS 高程点只读识别器。
    ///
    /// 严格识别（默认，硬编码不配置化）：
    ///   S1 金标准：未打散块 GC200 + 图层 GCD + XData 应用 SOUTH 含 202101。
    ///   S2 打散有编码：点实体带 SOUTH/202101 且图层 GCD，注记带 SOUTH/202111。
    ///   S3 无编码兼容：默认拒绝，AllowUncoded=true 才收，置信度 Medium。
    ///
    /// 只读：全程 OpenMode.ForRead，不插块、不写 XData、不建图层、不改原图任何实体。
    /// 单实体异常隔离：try/catch 到每实体，失败只记异常计数不中断全图；累计超阈值触发中止。
    /// </summary>
    internal sealed class CassPointReader
    {
        /// <summary>严格识别配置（硬编码默认值，不做项目模板）。</summary>
        public sealed class Options
        {
            public string BlockName = "GC200";
            public string PointLayer = "GCD";
            public string XDataApp = "SOUTH";
            public string ElevCode = "202101";
            public string AnnotationCode = "202111";
            public bool AllowUncoded = false;      // S3 默认拒绝
            public double AnnotationRadiusMeters = 2.0;
            public double ZeroTolerance = CadSectionTool.Core.ZeroElevationPolicy.MissingValueTolerance;
            public int MaxEntities = 200000;
            public int MaxTextLength = 256;
            public int MaxAnomalyCount = 200;      // 累计异常中止阈值
        }

        /// <summary>一个识别出的 CASS 高程点候选（含注记与 Z 两路来源）。</summary>
        public sealed class RawPoint
        {
            public PlanarPoint Position;
            public double EntityZ;
            public bool HasZ;
            public bool HasText;
            public double TextValue;
            public string AnnotationText = "";
            public string Handle = "";
            public string AnnotationHandle = "";
            public string BlockName = "";
            public string Layer = "";
            public string XDataCode = "";
            public string Confidence = "High";   // High / Medium
            public string AuditCode = "";
            public int MatchLevel;               // 1=S1, 2=S2, 3=S3
        }

        private sealed class TextEntry
        {
            public PlanarPoint Position;
            public string Content;
            public string Handle;
            public bool SouthAnnotation;
        }

        private readonly Options _o;
        private readonly List<RawPoint> _points = new List<RawPoint>();
        private readonly HashSet<string> _handles = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<TextEntry> _textIndex = new List<TextEntry>();
        private int _anomalyCount;
        private readonly double _k; // 图面单位 → 米

        public CassPointReader(Options options, double lengthFactor)
        {
            _o = options ?? new Options();
            _k = lengthFactor > 0 ? lengthFactor : 1.0;
        }

        public List<RawPoint> Points { get { return _points; } }
        public int AnomalyCount { get { return _anomalyCount; } }

        /// <summary>扫描模型空间；corridor 为 WCS XY 包围盒（图面单位），null=全图。</summary>
        public List<RawPoint> Scan(Database db, CorridorCull.Box2? corridor)
        {
            _points.Clear();
            _handles.Clear();
            _textIndex.Clear();
            _anomalyCount = 0;
            if (db == null) return _points;

            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = OpenRead(tr, db.BlockTableId) as BlockTable;
                    if (bt == null) return _points;
                    BlockTableRecord ms = OpenRead(tr, bt[BlockTableRecord.ModelSpace]) as BlockTableRecord;
                    if (ms == null) return _points;

                    // 第一遍：文字索引 + 打散点识别（S2）。
                    foreach (ObjectId id in ms)
                    {
                        if (_points.Count >= _o.MaxEntities || _anomalyCount >= _o.MaxAnomalyCount) break;
                        Entity ent = SafeOpen(tr, id);
                        if (ent == null) continue;
                        IndexTextOrLoosePoint(ent, corridor);
                    }

                    // 第二遍：GC200 块引用（S1）。
                    foreach (ObjectId id in ms)
                    {
                        if (_points.Count >= _o.MaxEntities || _anomalyCount >= _o.MaxAnomalyCount) break;
                        BlockReference br = SafeOpen(tr, id) as BlockReference;
                        if (br == null) continue;
                        RecognizeBlock(br, corridor);
                    }

                    tr.Commit();
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("CASS 高程点扫描中止：" + ex.Message, ex);
            }
            return _points;
        }

        /// <summary>顶层文字建索引；打散点实体（带 SOUTH/202101 且在 GCD 层）识别为 S2。</summary>
        private void IndexTextOrLoosePoint(Entity ent, CorridorCull.Box2? corridor)
        {
            try
            {
                string layer = SafeLayer(ent);
                bool codeHit = HasXDataCode(ent, _o.XDataApp, _o.ElevCode);

                DBText dbText = ent as DBText;
                if (dbText != null)
                {
                    string content = TrimText(dbText.TextString);
                    if (content.Length > 0 && (IsLayerGcd(layer) || HasXDataCode(ent, _o.XDataApp, _o.AnnotationCode)))
                        AddText(ToPlanar(dbText.Position), content, SafeHandle(ent),
                            HasXDataCode(ent, _o.XDataApp, _o.AnnotationCode));
                    return;
                }
                MText mtext = ent as MText;
                if (mtext != null)
                {
                    string content = TrimText(mtext.Text);
                    if (content.Length > 0 && (IsLayerGcd(layer) || HasXDataCode(ent, _o.XDataApp, _o.AnnotationCode)))
                        AddText(ToPlanar(mtext.Location), content, SafeHandle(ent),
                            HasXDataCode(ent, _o.XDataApp, _o.AnnotationCode));
                    return;
                }

                // V3.41.0 / G-03：第一遍只处理合法散点实体（DBPoint 等），
                // 明确跳过 BlockReference —— 块参照的高程点由第二遍 RecognizeBlock（S1）识别，
                // 否则第一遍会用空的 BlockName/MatchLevel=2 错误记录抢占 Handle，吞掉正确的 S1。
                if (ent is BlockReference) return;

                // 打散点：带 SOUTH/202101 编码的点实体（严格）；无编码需开关。
                if (!codeHit && !_o.AllowUncoded) return;
                Point3d pos;
                if (!TryPointPosition(ent, out pos)) return;
                if (corridor.HasValue && !InCorridor(ToPlanar(pos), corridor.Value)) return;

                RawPoint rp = new RawPoint
                {
                    Position = ToPlanar(pos),
                    EntityZ = pos.Z,
                    // V3.41.0 / G-10：读到了有限 Z 即为有效实测，Z=0 不再丢弃。
                    // 与 |z| 零值阈值分开：零值语义由 CassElevationResolver 的 zComparable 处理。
                    HasZ = IsFinite(pos.Z),
                    Handle = SafeHex(SafeHandle(ent)),
                    Layer = layer,
                    BlockName = "",
                    XDataCode = codeHit ? _o.ElevCode : "",
                    MatchLevel = codeHit && IsLayerGcd(layer) ? 2 : 3,
                    Confidence = codeHit && IsLayerGcd(layer) ? "High" : "Medium"
                };
                if (!codeHit && !_o.AllowUncoded) return;
                AssociateAnnotation(rp, pos);
                AddPoint(rp);
            }
            catch (System.Exception ex)
            {
                RecordAnomaly(ex);
            }
        }

        /// <summary>未打散 GC200 块：块名 + GCD 图层 + SOUTH/202101 三项全满足（S1）。</summary>
        private void RecognizeBlock(BlockReference br, CorridorCull.Box2? corridor)
        {
            try
            {
                string effName = br.Name; // CASS 高程点块名即 GC200，无需动态块展开。
                if (!string.Equals(effName, _o.BlockName, StringComparison.OrdinalIgnoreCase)) return;
                string layer = SafeLayer(br);
                if (!IsLayerGcd(layer)) return;

                string codes = ReadXDataCodes(br, _o.XDataApp);
                bool strictCode = ContainsCode(codes, _o.ElevCode);
                if (!strictCode && !_o.AllowUncoded) return;

                Point3d pos = br.Position;
                if (corridor.HasValue && !InCorridor(ToPlanar(pos), corridor.Value)) return;

                RawPoint rp = new RawPoint
                {
                    Position = ToPlanar(pos),
                    EntityZ = pos.Z,
                    // V3.41.0 / G-10：读到了有限 Z 即为有效实测，Z=0 不再丢弃。
                    // 与 |z| 零值阈值分开：零值语义由 CassElevationResolver 的 zComparable 处理。
                    HasZ = IsFinite(pos.Z),
                    Handle = SafeHex(SafeHandle(br)),
                    Layer = layer,
                    BlockName = effName,
                    XDataCode = codes,
                    MatchLevel = strictCode ? 1 : 3,
                    Confidence = strictCode ? "High" : "Medium",
                    AuditCode = strictCode ? "" : "UncodedAllowed"
                };
                AssociateAnnotation(rp, pos);
                AddPoint(rp);
            }
            catch (System.Exception ex)
            {
                RecordAnomaly(ex);
            }
        }

        /// <summary>关联注记：在半径内找最近的可解析数值文字；点号/桩号不当高程。</summary>
        private void AssociateAnnotation(RawPoint rp, Point3d pos)
        {
            double radiusDrawing = _o.AnnotationRadiusMeters / _k;
            double bestD = double.MaxValue;
            double? bestValue = null;
            string bestHandle = "";
            bool ambiguous = false;

            for (int i = 0; i < _textIndex.Count; i++)
            {
                TextEntry te = _textIndex[i];
                double d = Math.Sqrt((te.Position.X - pos.X) * (te.Position.X - pos.X) +
                                     (te.Position.Y - pos.Y) * (te.Position.Y - pos.Y));
                if (d > radiusDrawing) continue;
                double? v = ParseAnnotationValue(te.Content);
                if (!v.HasValue) continue; // 点号/桩号/非数值跳过
                if (d < bestD - 1e-9)
                {
                    bestD = d;
                    bestValue = v;
                    bestHandle = te.Handle;
                    ambiguous = false;
                }
                else if (Math.Abs(d - bestD) <= 0.01 && bestValue.HasValue)
                {
                    ambiguous = true; // 两个注记距离差<0.01m → 歧义
                }
            }

            if (ambiguous)
            {
                rp.AuditCode = CassAuditCodes.AmbiguousAnnotation;
                rp.HasText = false;
                return;
            }
            if (bestValue.HasValue)
            {
                rp.HasText = true;
                rp.TextValue = bestValue.Value;
                rp.AnnotationHandle = bestHandle;
            }
        }

        /// <summary>注记数值解析：纯数字或 H=/高程= 形式；6 位以上纯整数视为点号拒绝。</summary>
        internal static double? ParseAnnotationValue(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = text.Trim();
            if (text.Length > 256) return null;
            string num = text;
            int eq = text.IndexOfAny(new[] { '=', ':', '：' });
            if (eq >= 0) num = text.Substring(eq + 1).Trim();
            else if (text.Length > 1 && (text[0] == 'H' || text[0] == 'h')) num = text.Substring(1).Trim();
            else if (text.StartsWith("高程", StringComparison.Ordinal)) num = text.Substring(2).Trim();

            double v;
            if (!double.TryParse(num, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v)) return null;
            if (double.IsNaN(v) || double.IsInfinity(v)) return null;
            if (num.IndexOf('.') < 0 && Math.Abs(v) >= 100000) return null; // 点号哨兵
            return v;
        }

        private void AddPoint(RawPoint rp)
        {
            if (rp.AuditCode == CassAuditCodes.AmbiguousAnnotation) return; // 歧义点不自动入剖面
            string key = string.IsNullOrEmpty(rp.Handle) ? Guid.NewGuid().ToString("N") : rp.Handle;
            if (!_handles.Add(key))
            {
                // V3.41.0 / G-03：Handle 已存在时不简单丢弃——保留信息更完整/优先级更高的记录。
                // MatchLevel 1=S1(GC200块) 优于 2=S2(散点) 优于 3=S3。S1 到达时替换先到的 S2/S3。
                for (int i = 0; i < _points.Count; i++)
                {
                    if (!string.Equals(_points[i].Handle, rp.Handle, StringComparison.Ordinal)) continue;
                    if (rp.MatchLevel < _points[i].MatchLevel)
                        _points[i] = rp;
                    break;
                }
                return;
            }
            _points.Add(rp);
        }

        private void AddText(PlanarPoint pos, string content, string handle, bool southAnnotation)
        {
            _textIndex.Add(new TextEntry
            {
                Position = pos,
                Content = content,
                Handle = handle,
                SouthAnnotation = southAnnotation
            });
        }

        private void RecordAnomaly(System.Exception ex)
        {
            _anomalyCount++;
            Utils.Logger.Debug("CASS 识别单实体异常已隔离：" + ex.Message);
        }

        private bool IsLayerGcd(string layer)
        {
            return string.Equals(layer, _o.PointLayer, StringComparison.OrdinalIgnoreCase);
        }

        private bool InCorridor(PlanarPoint p, CorridorCull.Box2 b)
        {
            return p.X >= b.MinX && p.X <= b.MaxX && p.Y >= b.MinY && p.Y <= b.MaxY;
        }

        private static PlanarPoint ToPlanar(Point3d p) { return new PlanarPoint(p.X, p.Y); }

        private static bool TryPointPosition(Entity ent, out Point3d pos)
        {
            pos = Point3d.Origin;
            try
            {
                DBPoint dp = ent as DBPoint;
                if (dp != null) { pos = dp.Position; return true; }
                BlockReference br = ent as BlockReference;
                if (br != null) { pos = br.Position; return true; }
                return false;
            }
            catch { return false; }
        }

        private static string SafeLayer(Entity e)
        {
            try { return e.Layer ?? ""; }
            catch { return ""; }
        }

        private static string SafeHandle(Entity e)
        {
            try { return e.Handle.ToString(); }
            catch { return ""; }
        }

        private static string SafeHex(string h)
        {
            if (string.IsNullOrEmpty(h)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < h.Length; i++)
                if (Uri.IsHexDigit(h[i])) sb.Append(h[i]);
            return sb.ToString();
        }

        private static string TrimText(string s)
        {
            return s == null ? "" : s.Trim();
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static DBObject OpenRead(Transaction tr, ObjectId id)
        {
            if (id.IsNull || id.IsErased) return null;
            try { return tr.GetObject(id, OpenMode.ForRead, false, true); }
            catch { return null; }
        }

        private static Entity SafeOpen(Transaction tr, ObjectId id)
        {
            return OpenRead(tr, id) as Entity;
        }

        private static bool HasXDataCode(Entity e, string appName, string code)
        {
            string codes = ReadXDataCodes(e, appName);
            return ContainsCode(codes, code);
        }

        // V367 / C-P1-1 · XData 异常计数与用户可见告警，不再把损坏 XData 静默判为非 CASS 点。
        private static int _xDataErrorCount;

        public static int XDataErrorCount
        {
            get { return System.Threading.Volatile.Read(ref _xDataErrorCount); }
        }

        public static void ResetXDataErrorCount()
        {
            System.Threading.Interlocked.Exchange(ref _xDataErrorCount, 0);
        }

        private static string ReadXDataCodes(Entity e, string appName)
        {
            try
            {
                using (ResultBuffer rb = e.GetXDataForApplication(appName))
                {
                    if (rb == null) return "";
                    StringBuilder sb = new StringBuilder();
                    foreach (TypedValue tv in rb)
                    {
                        if (tv.TypeCode == 1000 && tv.Value != null)
                            sb.Append(tv.Value.ToString()).Append('|');
                    }
                    return sb.ToString();
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                System.Threading.Interlocked.Increment(ref _xDataErrorCount);
                string handle = "<unknown>";
                try { handle = e.Handle.ToString(); }
                catch (System.Exception ignoredEx)
                { Utils.Logger.Debug(Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                Utils.Logger.Warning("CASS XData 读取异常已跳过 Handle=" + handle +
                    " App=" + appName + " ErrorStatus=" + ex.ErrorStatus + "：" + ex.Message);
                return "";
            }
            catch (System.Exception ex)
            {
                System.Threading.Interlocked.Increment(ref _xDataErrorCount);
                Utils.Logger.Warning("CASS XData 读取异常已跳过：" + ex.Message);
                return "";
            }
        }

        private static bool ContainsCode(string codesCsv, string code)
        {
            if (string.IsNullOrEmpty(codesCsv)) return false;
            string[] parts = codesCsv.Split('|');
            for (int i = 0; i < parts.Length; i++)
                if (string.Equals(parts[i].Trim(), code, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
