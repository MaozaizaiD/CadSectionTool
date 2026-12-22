using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    public class VbaProfileGenerator
    {
        private Document _doc;
        private Database _db;

        /// <summary>图面单位识别结果；null 或 Legacy 时与定稿版 planScale/1000.0 完全一致。</summary>
        public UnitScaleResult Unit { get; set; }

        /// <summary>图式配置。null 时取全局设置；旧配置缺字段时 H/L/C 自动回退定稿默认值。</summary>
        public Models.ProfileStyleSettings Style { get; set; }
        private Models.ProfileStyleSettings _style;

        /// <summary>
        /// V3.5.0：是否在平峒引线下方小框里写第二处 pm 文字。
        /// 默认 false —— 同一个 PM 点只保留引线上方一处主标，小框几何仍画出。
        /// 由 QpProfileOptions.ShowAditAuxLabel 单点控制。
        /// </summary>
        public bool ShowAditAuxLabel { get; set; }

        /// <summary>
        /// N9 · 面板显示选项桥接决策。null 时全部按 V3.13.0 定稿行为出图，
        /// 任何开关都不生效，保证旧调用方与默认参数逐位不变。
        /// 由 QpProfileOptions.Display 单点注入（见 SectionToolCommand.GenerateProfileDirect）。
        /// </summary>
        public UiDisplayOptions DisplayOptions { get; set; }
        private Dictionary<string, string> _layerOverrides = new Dictionary<string, string>();
        /// <summary>
        /// V3.28.8 · 本次成图所有文字统一使用的宋体 TrueType 样式。
        /// 由 CreateTextStyle 在入口一次创建/纠正，CreateText 内统一挂接，
        /// 消除「部分文字跟模板 HZ/SHX、部分文字宋体」的双轨。
        /// </summary>
        private ObjectId _profileTextStyleId = ObjectId.Null;
        private ObjectId _textLayerId = ObjectId.Null;
        private ObjectId _profileLineLayerId = ObjectId.Null;
        private ObjectId _axisLayerId = ObjectId.Null;
        private ObjectId _titleLayerId = ObjectId.Null;
        /// <summary>V3.16.0：比例注记 / 剖面编号 / 高程系统 / 图解尺的图层；空配置时复用 TextLayer。</summary>
        private ObjectId _scaleSpecLayerId = ObjectId.Null;

        /// <summary>读一个显示开关；未注入决策时一律返回 V3.13.0 定稿默认值。</summary>
        private bool Opt(string key) { return UiOptionCoverage.Read(DisplayOptions, key); }

        /// <summary>
        /// V3.15.1：关键点标注组（文字 + 配套线段 + 符号）的唯一可见性开关。
        /// 默认 true；关闭时整组取消，地形折线与坐标轴不受影响。
        /// </summary>
        private bool MarksVisible { get { return UiOptionCoverage.KeyPointMarksVisible(DisplayOptions); } }

        /// <summary>按覆盖规则创建（或复用）角色图层；无覆盖时返回 ObjectId.Null。</summary>
        private ObjectId OverrideLayer(LayerTable lt, Transaction tr, string role)
        {
            string name;
            if (!_layerOverrides.TryGetValue(role, out name) || string.IsNullOrWhiteSpace(name))
                return ObjectId.Null;
            return CreateLayer(lt, tr, name, 7);
        }

        /// <summary>
        /// V3.5.1：由 QP 引擎按「只有高程值的地形点」算出的自动标尺区间。
        /// null / 无效时回退到 V3.5.0 的 Min/MaxElevation 旧行为（UseLegacyRulerRange）。
        /// </summary>
        public RulerRangeResult Ruler { get; set; }

        /// <summary>
        /// V3.23.0 · 待投影到剖面的样品集（孔号/里程/高程/品位/岩性）。
        /// 由调用方（QP 定稿链）从 <see cref="CadSectionTool.Core.SampleStore"/> 注入；
        /// null 或空时成图器不画任何样品实体，默认外观逐位不变。
        /// </summary>
        public List<SamplePoint> Samples { get; set; }

        /// <summary>
        /// V3.25.0 · 地质图层快照（产状 / 钻孔 / 分层 / 显示开关）。
        /// 由 QP 定稿链从 <see cref="GeologyStore"/> 注入；null 或空时成图器不新增任何地质实体。
        /// 绘制指令由 <see cref="GeologyPlot"/> 统一编译，与预览窗共用同一份几何。
        /// </summary>
        public GeologySnapshot Geology { get; set; }

        /// <summary>
        /// V3.20.4：仅「全部作为地形点（保留高程值）」档置 true。
        /// 该档的 0 值点按保留的原高程 0 作为 DXD 折线点真实入图，
        /// 因此 V3.12.0 的「0 值点绝不进 dxCol」最后一道防线在此档放行；
        /// 调用方同时把 0 计入标尺区间，不会出现端点直坠出图框。默认 false，旁路入口一律不受影响。
        /// </summary>
        public bool KeepZeroTerrainElevation { get; set; }

        /// <summary>
        /// V3.6.0 / N2：PM 与 DZ 共用同一个标注栏版面池，统一避让后再写 DBText。
        /// 默认开启；关闭则回到 V3.5.1 的「点的 X + 固定偏移」旧路径，仅供对照。
        /// </summary>
        private bool _useStructuredLabelLane = true;
        public bool UseStructuredLabelLane
        {
            get { return _useStructuredLabelLane; }
            set { _useStructuredLabelLane = value; }
        }

        private List<LabelRequest> _laneRequests;
        private LabelLaneResult _laneResult;

        /// <summary>
        /// V3.13.0：本次剖面折线的 X/Y 顶点缓存（由 DrawProfileLine 一次性构造）。
        /// 各标注点用它做纯函数插值求 Y，不再为每个点往模型空间写一条临时竖线再求交、再 Erase。
        /// </summary>
        private double[] _profileXs = new double[0];
        private double[] _profileYs = new double[0];

        /// <summary>本次成图的标注栏重叠对数；-1 表示未启用标注栏。</summary>
        public int LastLaneOverlapCount
        {
            get { return _laneResult == null ? -1 : _laneResult.OverlapCount; }
        }

        private static readonly Dictionary<string, double> FallbackHeights = new Dictionary<string, double>
        {
            { "BoreholeDepth", 2 * 0.8 }, { "BoreholeLabel", 3 * 0.8 },
            { "GeologyLabel", 3 * 0.8 }, { "AditLabel", 6 * 0.8 },
            { "AditAuxLabel", 2 * 0.8 }, { "TickLabel", 2.5 },
            { "ElevationTickLabel", 2.5 }, { "AxisTitle", 2.5 },
            { "DirectionAngle", 3.5 }
        };

        private static readonly Dictionary<string, string> FallbackLayers = new Dictionary<string, string>
        {
            { "Borehole", "ZK" }, { "Adit", "PM" }, { "Geology", "DZ" }, { "Grid", "PM_GRID" },
            { "Sample", "YP" }
        };

        private static readonly Dictionary<string, int> FallbackColors = new Dictionary<string, int>
        {
            { "Borehole", 1 }, { "Adit", 7 }, { "Geology", 3 }, { "Grid", 8 }, { "Sample", 6 }
        };

        /// <summary>字高按角色取值；任何非法或缺项都回退定稿值，绝不把 0 字高写进图纸。</summary>
        private double H(string role)
        {
            double v;
            if (_style != null && _style.TextHeights != null &&
                _style.TextHeights.TryGetValue(role, out v) &&
                !double.IsNaN(v) && !double.IsInfinity(v) && v > 0) return v;
            return FallbackHeights.TryGetValue(role, out v) ? v : 2.5;
        }

        private string L(string role)
        {
            string v;
            // N9：用户改过「输出图层」页的图层名时优先生效；默认参数下字典为空，
            // 下面仍取 LayerMap / FallbackLayers，与 V3.13.0 逐位一致。
            if (_layerOverrides.TryGetValue(role, out v) && !string.IsNullOrWhiteSpace(v)) return v;
            if (_style != null && _style.LayerMap != null &&
                _style.LayerMap.TryGetValue(role, out v) && !string.IsNullOrWhiteSpace(v)) return v;
            return FallbackLayers.TryGetValue(role, out v) ? v : role;
        }

        private int C(string role)
        {
            int v;
            if (_style != null && _style.LayerColors != null &&
                _style.LayerColors.TryGetValue(role, out v) && v >= 1 && v <= 255) return v;
            return FallbackColors.TryGetValue(role, out v) ? v : 7;
        }

        private string U()
        {
            string u = _style == null ? null : _style.UnitLabel;
            return string.IsNullOrWhiteSpace(u) ? "m" : u;
        }

        public VbaProfileGenerator(Document doc)
        {
            _doc = doc;
            _db = doc.Database;
        }

        /// <summary>P0/A9 · 返回是否真正落笔；空点集/非法比例早退时返回 false，
        /// 调用方不得再向用户报告"成图完成"。</summary>
        public bool DrawDWG(List<VbaPointData> points, double[] profileCoords,
            double planScale, double sectionScaleX, double sectionScaleY,
            double minElev, double maxElev, double leftEndElev, double rightEndElev,
            double tickX, double tickY, bool labelCoords, bool noRuler,
            List<object[]> zkCol, Point3d insertPt, double extendDistance = 0,
            int tickDigits = 0)
        {
            _style = Style ?? CadSectionTool.Services.SettingsService.Instance.Current;
            if (points == null || points.Count == 0)
            {
                Utils.Logger.Warning("DrawDWG: 没有交点数据，无法生成剖面图");
                return false;
            }

            if (sectionScaleX <= 0 || sectionScaleY <= 0)
            {
                Utils.Logger.Error($"DrawDWG: 比例参数无效 - X={sectionScaleX}, Y={sectionScaleY}");
                return false;
            }

            if (maxElev <= minElev)
            {
                Utils.Logger.Warning($"DrawDWG: 高程范围无效 ({minElev}~{maxElev})，自动调整");
                maxElev = minElev + 10;
            }

            if (insertPt == Point3d.Origin)
            {
                Utils.Logger.Warning("DrawDWG: 插入点为原点，可能需要检查坐标设置");
            }

            double ell = minElev;
            double emt = maxElev;
            double ssx = 1000.0 / sectionScaleX;
            double ssy = 1000.0 / sectionScaleY;
            double tx = tickX <= 0 ? 10 : tickX;
            double ty = tickY <= 0 ? 10 : tickY;
            double offsetX = insertPt.X;
            double offsetY = insertPt.Y;

            RulerRangeResult ruler = Ruler;
            if (ruler != null && ruler.Valid)
            {
                // V3.5.1：区间已由纯函数按 DXD 外扩对齐，成图器不再二次圆整，
                // 也不让零高程的 PM / INO 点把最低高程拉到 0。
                ell = ruler.Ell;
                emt = ruler.Emt;
                ty = RulerRange.NormalizeTick(ruler.Tick);
                if (ruler.AutoTickUsed) tx = ty;
            }
            else
            {
                if ((emt - ell) % ty > 0)
                {
                    emt = ell + ((emt - ell) / ty + 1) * ty;
                }

                if (((emt - ell) * ssy) % 10 > 0)
                {
                    emt = ell + ((((emt - ell) * ssy) / 10 + 1) * 10) / ssy;
                }
            }

            // N2：本次成图重置标注栏；null 表示走旧固定偏移路径。
            _laneRequests = _useStructuredLabelLane ? new List<LabelRequest>() : null;
            _laneResult = null;
            // N9：默认参数下这里得到空字典，L(role) 与 V3.13.0 取值逐位相同。
            _layerOverrides = UiOptionCoverage.ResolveLayerOverrides(DisplayOptions);

            using (DocumentLock dl = _doc.LockDocument())
            {
                using (Transaction tr = _db.TransactionManager.StartTransaction())
                {
                    TextStyleTable tst = tr.GetObject(_db.TextStyleTableId, OpenMode.ForWrite) as TextStyleTable;
                    ObjectId textStyleId = CreateTextStyle(tst, tr);
                    _profileTextStyleId = textStyleId;   // V3.28.8 · 全剖面文字唯一字体来源

                    LayerTable lt = tr.GetObject(_db.LayerTableId, OpenMode.ForWrite) as LayerTable;
                    ObjectId zkLayerId = CreateLayer(lt, tr, L("Borehole"), C("Borehole"));
                    ObjectId pmLayerId = CreateLayer(lt, tr, L("Adit"), C("Adit"));
                    ObjectId dzLayerId = CreateLayer(lt, tr, L("Geology"), C("Geology"));
                    ObjectId pmGridId = CreateLayer(lt, tr, L("Grid"), C("Grid"));
                    // N9：五项「输出图层」只在用户改过名字时创建对应图层，默认不创建任何新实体。
                    _textLayerId = OverrideLayer(lt, tr, "Text");
                    _profileLineLayerId = OverrideLayer(lt, tr, "ProfileLine");
                    _axisLayerId = OverrideLayer(lt, tr, "Axis");
                    _titleLayerId = OverrideLayer(lt, tr, "Title");
                    // V3.16.0：只有总勾选打开且用户填了注记图层名时才创建图层；
                    // 默认不勾选时连 LayerTableRecord 都不新增，保持默认外观逐位一致。
                    _scaleSpecLayerId = ObjectId.Null;
                    if (UiOptionCoverage.AnnotationVisible(DisplayOptions) &&
                        !string.IsNullOrWhiteSpace((DisplayOptions.Annotation.ScaleSpecLayer ?? "").Trim()))
                    {
                        _scaleSpecLayerId = CreateLayer(lt, tr,
                            DisplayOptions.Annotation.ScaleSpecLayer.Trim(), 7);
                    }

                    BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;

                    // V3.33.0 · 成果长度硬约束：先算真实剖面长度，所有点按 [0, L] 过滤。
                    // 缓冲带点即使从旁路（预览 / 批量 / 旧调用）传入，也不进任何图层与标尺。
                    double totalLen = 0;
                    double ps = DrawingUnitScale.PlanScaleFactor(planScale, Unit);
                    if (profileCoords != null && profileCoords.Length >= 4)
                    {
                        // R2/P1-12 · 与 ProfileRangePolicy.RealLength 同口径：奇数长度不越界。
                        for (int i = 0; i <= profileCoords.Length / 2 - 2; i++)
                        {
                            double x1 = profileCoords[2 * i];
                            double y1 = profileCoords[2 * i + 1];
                            double x2 = profileCoords[2 * i + 2];
                            double y2 = profileCoords[2 * i + 3];
                            totalLen += Math.Sqrt(Math.Pow(x2 - x1, 2) + Math.Pow(y2 - y1, 2)) * ps;
                        }
                    }
                    int outOfRange = 0;
                    foreach (var pt in points)
                        if (pt != null && !ProfileRangePolicy.IsInside(pt.Distance, totalLen))
                            outOfRange++;
                    if (outOfRange > 0)
                        Utils.Logger.Info("成图端忽略缓冲带交点：" + outOfRange +
                            " 个（成果里程 0~" + totalLen.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "）");

                    List<object[]> dxCol = new List<object[]>();
                    List<object[]> dzCol = new List<object[]>();
                    List<object[]> pmCol = new List<object[]>();

                    foreach (var pt in points)
                    {
                        if (pt == null || !ProfileRangePolicy.IsInside(pt.Distance, totalLen)) continue;
                        switch (pt.Classification)
                        {
                            case PointClassification.DXD:
                                // V3.12.0 最后一道防线：数值 0 / 无高程值点绝不进地形折线。
                                // 成图链入口已按 ZeroElevationProfile 重分类，这里再挡一次，
                                // 防止 DrawProfileForm / 批量等旁路传入旧点集又把线画到 y=0。
                                // V3.20.4 唯一例外：地形档把 0 值点按保留原值真实入折线。
                                if (!KeepZeroTerrainElevation &&
                                    ZeroElevationProfile.IsZeroValue(pt.Elevation, pt.HasElevationValue))
                                    break;
                                dxCol.Add(new object[] { pt.Distance,
                                    ZeroElevationProfile.RetainedElevation(pt.Elevation), pt.X, pt.Y });
                                break;
                            case PointClassification.PMD:
                                // V3.5.0：PM 文字的数据资格由 HasElevationValue 决定，
                                // 成图器不再靠 label 字符串猜语义。带真实高程值的点
                                // 仍画引线几何，但不写 pm 文字。
                                string pmLabel = pt.HasElevationValue ? "" : (pt.Label ?? "");
                                pmCol.Add(new object[] { pt.Distance, pmLabel, pt.Lor });
                                break;
                            case PointClassification.DZD:
                                dzCol.Add(new object[] { pt.Distance, pt.Label, pt.ColorIndex });
                                break;
                            case PointClassification.ZKD:
                                dzCol.Add(new object[] { pt.Distance, pt.Label, pt.ColorIndex });
                                break;
                            case PointClassification.INO:
                                break;
                        }
                    }

                    // V3.33.0 · 成图窗口固定为真实剖面区间 [0, L]，缓冲不再扩张图框、标尺与地形补线。
                    // 100 米剖面线出图跨度恒为 100 米，刻度 0~100。
                    // 第1轮修复 S1（V3.39.0.6）· 空图闸门：
                    // 旧实现即使 dxCol/dzCol/pmCol 全空（如 profileCoords 缺失导致 totalLen=0、
                    // 所有点被 [0,L] 过滤），仍照常 Commit 并 return true，命令行报"成图成功"。
                    // 这是静默数据丢失 + 假成功。这里在开事务后、写任何实体前判定：
                    // 若本次确实没有任何可出图实体（含钻孔/平峒/地质标注），直接 Abort 并 return false，
                    // 保证"失败则图纸零新增实体"，与体检/预览取消的契约一致。
                    if (dxCol.Count == 0 && dzCol.Count == 0 && pmCol.Count == 0 &&
                        (zkCol == null || zkCol.Count == 0))
                    {
                        Utils.Logger.Warning("DrawDWG: 过滤后没有任何可出图实体（成果长度 " +
                            totalLen.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "，输入点 " + points.Count +
                            "），放弃成图，图纸零新增实体。");
                        return false;
                    }

                    double minDist = 0;
                    double maxDist = totalLen;
                    double actualTotalLen = maxDist - minDist;

                    Polyline dxxl = null;
                    if (dxCol.Count > 0)
                    {
                        // V3.33.0 · 缓冲带交点的高程一律不参与出图：既不进折线，也不补正端点、
                        // 更不影响标尺。地形线端点仍由真实区间内首末有效点高程兜底。
                        // V3.12.0：端点高程兜底。旧调用方直接把首末点原始高程传进来，
                        // 若首末点是无高程值的 0 值点，折线端点会被画到标尺区间之外，
                        // 形成用户截图里那条冲出图框的超长竖线 / 斜线。这里用相邻有效
                        // 折线点高程替换越界端点，任何入口都不会再出现该异常。
                        double firstLineElev = Convert.ToDouble(dxCol[0][1]);
                        double lastLineElev = Convert.ToDouble(dxCol[dxCol.Count - 1][1]);
                        leftEndElev = ZeroElevationProfile.ClampEndElevation(
                            leftEndElev, firstLineElev, ell, emt, ty);
                        rightEndElev = ZeroElevationProfile.ClampEndElevation(
                            rightEndElev, lastLineElev, ell, emt, ty);
                        // R2/P1-17 · 端点与中间点同口径裁剪：手工标尺（rulerOverride）直接用用户
                        // 上下界替换 Ruler，不走 dxdElevations 自动窗口，中间点高程可能落在 [ell,emt]
                        // 之外，原样写入会冲出图框。把标尺上下界与刻度传进折线绘制，逐点防御。
                        dxxl = DrawProfileLine(ms, tr, dxCol, totalLen, leftEndElev, rightEndElev, ell, ssx, ssy, offsetX, offsetY, minDist, maxDist, emt, ty);
                        // N9：用户改过「剖面线图层」时把地形折线放到该图层；默认不创建也不改。
                        if (dxxl != null && _profileLineLayerId != ObjectId.Null)
                            dxxl.LayerId = _profileLineLayerId;

                        if (dxxl == null)
                        {
                            Utils.Logger.Warning("DrawDWG: 地形线绘制失败");
                        }
                        else
                        {
                            // V3.15.1：取消关键点编号时，配套线段 / 箭头 / 小框 / 钻孔符号
                            // 一并取消；三者共用 MarksVisible 决策，不再只把文字置空。
                            if (MarksVisible)
                            {
                                if (zkCol != null && zkCol.Count > 0)
                                {
                                    DrawZKLayer(ms, tr, zkCol, dxxl, ssx, ssy, zkLayerId, ell, offsetX, offsetY, minDist);
                                }

                                DrawDZLayers(ms, tr, dzCol, dxxl, ssx, ssy, dzLayerId, offsetX, offsetY, minDist, _laneRequests);
                                DrawPMLayers(ms, tr, pmCol, dxxl, actualTotalLen, ell, ssx, ssy, pmLayerId, offsetX, offsetY, minDist, _laneRequests);
                            }
                        }
                    }

                    // N2：PM/DZ 的标签全部注册完后一次性求解并写出，保证两类共用占位。
                    if (_laneRequests != null)
                        DrawLaneLabels(ms, tr, pmLayerId, dzLayerId);

                    if (!noRuler)
                    {
                        DrawRFrame(ms, tr, textStyleId, profileCoords, planScale, ell, emt,
                            sectionScaleX, sectionScaleY, tx, ty, actualTotalLen, ssx, ssy, pmGridId,
                            offsetX, offsetY, minDist, maxDist, ruler, tickDigits);
                    }

                    // N9 可选图面元素：两项默认都不触发，默认参数下零新增实体。
                    // V3.15.1：把距离刻度 tx 一并传给网格，纵网格与底部 X 刻度同源。
                    DrawOptionalGrid(ms, tr, pmGridId, offsetX, offsetY,
                        actualTotalLen, ssx, ell, emt, ssy, ty, tx);
                    // V3.16.0：把真实成图实参传进注记组，比例文字与 ssx/ssy 同源，
                    // 不再另读一份设置值，避免「图面几何一套比例、标注另一套比例」。
                    DrawOptionalTitle(ms, tr, textStyleId, offsetX, offsetY,
                        actualTotalLen, ssx, ell, emt, ssy,
                        sectionScaleX, sectionScaleY);

                    // V3.23.0 · 样品/品位投影叠加层（在剖面线之上，确保可见）。
                    if (Samples != null && Samples.Count > 0 && profileCoords != null && profileCoords.Length >= 4)
                    {
                        ProfileSpine spine = BuildSpineFromCoords(profileCoords);
                        List<ProjectedSample> projected = SampleProjection.ProjectAll(spine, Samples);
                        if (projected.Count > 0)
                            DrawSampleLayer(ms, tr, lt, textStyleId, projected,
                                ssx, ssy, ell, emt, offsetX, offsetY, minDist);
                    }

                    // V3.26.0 · 地质图层（产状 / 钻孔 / 分层 / 样品 / 图例）。
                    // 符号尺寸按「文字高×5 / ssx」反算成剖面坐标单位：垂直夸大时仍清晰可见，
                    // 这是修复「视倾角在 CAD 图面上看不见」的关键，与预览窗同一套指令。
                    if (Geology != null && Geology.HasContent() && profileCoords != null && profileCoords.Length >= 4)
                    {
                        ProfileSpine geoSpine = BuildSpineFromCoords(profileCoords);
                        double geoLabelH = H("GeologyLabel");
                        if (geoLabelH <= 0) geoLabelH = 2.5;
                        double geoSym = ssx > 1e-9
                            ? geoLabelH * 5.0 * (Geology.SymbolPixels / 34.0) / ssx
                            : geoSpine.TotalLength * 0.025;
                        var geoCtx = new GeologyPlotContext
                        {
                            SMin = 0, SMax = geoSpine.TotalLength,
                            MinE = ell, MaxE = emt,
                            SymbolMeters = geoSym, Spine = geoSpine,
                            SectionLength = geoSpine.TotalLength,
                            LegendPosition = Geology.LegendPosition,
                            DetailedBorehole = Geology.DetailedBorehole
                        };
                        GeologyPlotResult geoPlot = GeologyPlot.Build(Geology, geoCtx);
                        if (!geoPlot.IsEmpty())
                            DrawGeologyLayer(ms, tr, lt, textStyleId, geoPlot,
                                geoSym, geoLabelH, (geoSpine.TotalLength - minDist) * ssx,
                                ssx, ssy, ell, emt, offsetX, offsetY, minDist);
                    }

                    tr.Commit();
                }
            }
            return true;
        }

        private Polyline DrawProfileLine(BlockTableRecord ms, Transaction tr, List<object[]> dxCol,
            double totalLen, double leftEndElev, double rightEndElev, double minElev,
            double ssx, double ssy, double offsetX, double offsetY,
            double minDist, double maxDist,
            double maxElev, double tickY)
        {
            int count = dxCol.Count;
            double[] ptl = new double[2 * count + 4];

            ptl[0] = offsetX;
            ptl[1] = offsetY + (leftEndElev - minElev) * ssy;
            ptl[2 * count + 2] = offsetX + (maxDist - minDist) * ssx;
            ptl[2 * count + 3] = offsetY + (rightEndElev - minElev) * ssy;

            // R2/P1-17 · 中间点也按标尺 [ell, emt] ± 一档刻度裁剪，与端点 ClampEndElevation
            // 同口径。手工标尺由用户指定上下界时不走 dxdElevations 自动窗口，越界点原样写入
            // 会冲出图框。越界时回落到已裁剪的相邻点：非首点取前一点，首点取后一点原始值。
            double prevClampedElev = double.NaN;
            int idx = 0;
            for (int i = 0; i < dxCol.Count; i++)
            {
                var tpv = dxCol[i];
                idx++;
                double rawElev = Convert.ToDouble(tpv[1]);
                double neighbour = !double.IsNaN(prevClampedElev)
                    ? prevClampedElev
                    : (dxCol.Count > 1 ? Convert.ToDouble(dxCol[1][1]) : rawElev);
                double clamped = ZeroElevationProfile.ClampEndElevation(rawElev, neighbour, minElev, maxElev, tickY);
                prevClampedElev = clamped;
                ptl[2 * idx] = offsetX + (Convert.ToDouble(tpv[0]) - minDist) * ssx;
                ptl[2 * idx + 1] = offsetY + (clamped - minElev) * ssy;
            }

            int nodeCount = ptl.Length / 2;
            _profileXs = new double[nodeCount];
            _profileYs = new double[nodeCount];
            for (int i = 0; i < nodeCount; i++)
            {
                _profileXs[i] = ptl[2 * i];
                _profileYs[i] = ptl[2 * i + 1];
            }

            Polyline dxxl = new Polyline();
            for (int i = 0; i < ptl.Length; i += 2)
            {
                dxxl.AddVertexAt(i / 2, new Point2d(ptl[i], ptl[i + 1]), 0, 0, 0);
            }
            ms.AppendEntity(dxxl);
            tr.AddNewlyCreatedDBObject(dxxl, true);

            return dxxl;
        }

        private void DrawZKLayer(BlockTableRecord ms, Transaction tr, List<object[]> zkCol,
            Polyline dxxl, double ssx, double ssy, ObjectId zkLayerId, double ell,
            double offsetX, double offsetY, double minDist = 0)
        {
            if (!MarksVisible) return;   // V3.15.1：与编号文字同源
            foreach (var tpv in zkCol)
            {
                double x = offsetX + (Convert.ToDouble(tpv[0]) - minDist) * ssx;
                double y = offsetY + (Convert.ToDouble(tpv[1]) - ell) * ssy;

                Circle circle = new Circle(new Point3d(x, y, 0), Vector3d.ZAxis, 1);
                circle.LayerId = zkLayerId;
                ms.AppendEntity(circle);
                tr.AddNewlyCreatedDBObject(circle, true);

                // V3.13.0：竖线与折线交点改为纯函数插值；旧实现为每个钻孔点
                // 往模型空间 AppendEntity 一条临时线、求交后再 Erase，纯属多余数据库操作。
                double intersectY = ProfileLineGeometry.EvaluateY(_profileXs, _profileYs, x);
                if (!double.IsNaN(intersectY))
                {

                    Polyline sptlLine = new Polyline();
                    sptlLine.AddVertexAt(0, new Point2d(x, intersectY + 20), 0, 0, 0);
                    sptlLine.AddVertexAt(1, new Point2d(x, intersectY + 35), 0, 0, 0);
                    sptlLine.AddVertexAt(2, new Point2d(x + 12, intersectY + 35), 0, 0, 0);
                    sptlLine.LayerId = zkLayerId;
                    ms.AppendEntity(sptlLine);
                    tr.AddNewlyCreatedDBObject(sptlLine, true);

                    double depth = Convert.ToDouble(tpv[3]);
                    Point3d circleCenter = new Point3d(x, offsetY - 15 + (3.5 * depth / 10), 0);
                    Circle depthCircle = new Circle(circleCenter, Vector3d.ZAxis, 1.5);
                    depthCircle.LayerId = zkLayerId;
                    ms.AppendEntity(depthCircle);
                    tr.AddNewlyCreatedDBObject(depthCircle, true);

                    string depthText = Math.Abs(depth).ToString("####0.0#");
                    DBText depthDbText = CreateText(tr, depthText, new Point3d(x + 2, circleCenter.Y, 0), 2,
                        TextHorizontalMode.TextLeft,
                        depth > 0 ? TextVerticalMode.TextBottom : TextVerticalMode.TextTop);
                    depthDbText.LayerId = zkLayerId;
                    depthDbText.Height = H("BoreholeDepth");
                    ms.AppendEntity(depthDbText);
                    tr.AddNewlyCreatedDBObject(depthDbText, true);

                    string text2 = tpv[2].ToString().Trim();
                    if (!string.IsNullOrEmpty(text2))
                    {
                        DBText textDbText = CreateText(tr, text2, new Point3d(x + 6, intersectY + 35.5, 0), 3,
                            TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        textDbText.LayerId = zkLayerId;
                        textDbText.Height = H("BoreholeLabel");
                        ms.AppendEntity(textDbText);
                        tr.AddNewlyCreatedDBObject(textDbText, true);
                    }

                    string text1 = tpv[1].ToString();
                    if (!string.IsNullOrEmpty(text1))
                    {
                        DBText text1DbText = CreateText(tr, text1, new Point3d(x + 6, intersectY + 34.5, 0), 3,
                            TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                        text1DbText.LayerId = zkLayerId;
                        text1DbText.Height = H("BoreholeLabel");
                        ms.AppendEntity(text1DbText);
                        tr.AddNewlyCreatedDBObject(text1DbText, true);
                    }

                    Polyline tpLine2 = new Polyline();
                    tpLine2.AddVertexAt(0, new Point2d(x, y), 0, 0, 0);
                    tpLine2.AddVertexAt(1, new Point2d(x, offsetY), 0, 0, 0);
                    tpLine2.LayerId = zkLayerId;
                    if (Math.Abs(depth) > 1)
                    {
                        tpLine2.Linetype = "DASHED";
                        tpLine2.LinetypeScale = 10;
                    }
                    ms.AppendEntity(tpLine2);
                    tr.AddNewlyCreatedDBObject(tpLine2, true);
                }
            }
        }

        private void DrawDZLayers(BlockTableRecord ms, Transaction tr, List<object[]> dzCol,
            Polyline dxxl, double ssx, double ssy, ObjectId dzLayerId,
            double offsetX, double offsetY, double minDist = 0,
            IList<LabelRequest> lane = null)
        {
            if (!MarksVisible) return;   // V3.15.1：与编号文字同源
            int laneIndex = 0;
            foreach (var tpv in dzCol)
            {
                double x = offsetX + (Convert.ToDouble(tpv[0]) - minDist) * ssx;
                int colorIndex = Convert.ToInt32(tpv[2]);
                laneIndex++;

                // V3.13.0：同钻孔点，交点 Y 由折线顶点插值得到，不再写临时实体。
                double intersectY = ProfileLineGeometry.EvaluateY(_profileXs, _profileYs, x);
                if (!double.IsNaN(intersectY))
                {

                    // V3.28.5 · dz 避让：原竖线自地形交点直起，会穿过 v8 孔号
                    // （孔口上方约 7.75 图面单位）造成压盖。改从 +9 起、+12 止。
                    // V3.28.7 · 恢复地层分类配色：颜色取原始 tpv[2]（StratigraphyPlot 按岩性代号
                    // 稳定哈希的 ACI 色），与岩性图例/色带同源；避让几何保持不变，只去掉灰色覆盖。
                    Polyline line = new Polyline();
                    line.AddVertexAt(0, new Point2d(x, intersectY + 9), 0, 0, 0);
                    line.AddVertexAt(1, new Point2d(x, intersectY + 12), 0, 0, 0);
                    line.LayerId = dzLayerId;
                    line.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)colorIndex);
                    ms.AppendEntity(line);
                    tr.AddNewlyCreatedDBObject(line, true);

                    string label = tpv[1].ToString();
                    // V3.15.1：整组可见性由 MarksVisible 在方法入口统一裁决；
                    // 不再单独清空 label，避免又出现「文字关了、配套线段还在」。
                    if (!string.IsNullOrEmpty(label))
                    {
                        if (lane != null)
                        {
                            LabelRequest req = new LabelRequest();
                            req.Key = "DZ" + laneIndex.ToString(CultureInfo.InvariantCulture);
                            req.Text = label;
                            req.Role = LabelRole.Geology;
                            req.AnchorX = x;
                            req.AnchorY = intersectY + 12;
                            req.Height = H("GeologyLabel") * 0.8;      // V3.28.5 · dz 缩小
                            req.ColorIndex = colorIndex;               // V3.28.7 · 恢复地层分类色
                            lane.Add(req);
                        }
                        else
                        {
                            DBText text = CreateText(tr, label, new Point3d(x, intersectY + 12, 0), 3,
                                TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                            text.LayerId = dzLayerId;
                            text.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)colorIndex); // V3.28.7 · 恢复分类色
                            text.Height = H("GeologyLabel") * 0.8;
                            ms.AppendEntity(text);
                            tr.AddNewlyCreatedDBObject(text, true);
                        }
                    }
                }
            }
        }

        private void DrawPMLayers(BlockTableRecord ms, Transaction tr, List<object[]> pmCol,
            Polyline dxxl, double totalLen, double ell, double ssx, double ssy, ObjectId pmLayerId,
            double offsetX, double offsetY, double minDist = 0,
            IList<LabelRequest> lane = null)
        {
            if (!MarksVisible) return;   // V3.15.1：与编号文字同源
            int laneIndex = 0;
            foreach (var tpv in pmCol)
            {
                double x = offsetX + (Convert.ToDouble(tpv[0]) - minDist) * ssx;
                int lor = Convert.ToInt32(tpv[2]);
                laneIndex++;

                // V3.13.0：同钻孔点，交点 Y 由折线顶点插值得到，不再写临时实体。
                double intersectY = ProfileLineGeometry.EvaluateY(_profileXs, _profileYs, x);
                if (!double.IsNaN(intersectY))
                {

                    Polyline arrowLine = new Polyline();
                    arrowLine.AddVertexAt(0, new Point2d(x, intersectY + 30), 0, 0, 0);
                    arrowLine.AddVertexAt(1, new Point2d(x, intersectY + 45), 0, 0, 0);
                    arrowLine.AddVertexAt(2, new Point2d(lor == 0 ? x - 12 : x + 12, intersectY + 45), 0, 0, 0);
                    arrowLine.LayerId = pmLayerId;
                    ms.AppendEntity(arrowLine);
                    tr.AddNewlyCreatedDBObject(arrowLine, true);

                    string label = tpv[1].ToString();
                    // V3.15.1：整组可见性由 MarksVisible 在方法入口统一裁决；
                    // 不再单独清空 label，避免又出现「文字关了、配套线段还在」。
                    if (!string.IsNullOrEmpty(label))
                    {
                        if (lane != null)
                        {
                            LabelRequest req = new LabelRequest();
                            req.Key = "PM" + laneIndex.ToString(CultureInfo.InvariantCulture);
                            req.Text = label;
                            req.Role = LabelRole.Adit;
                            req.AnchorX = lor == 0 ? x - 6 : x + 6;
                            req.AnchorY = intersectY + 45.5;
                            req.Height = H("AditLabel");
                            req.ColorIndex = 7;
                            lane.Add(req);
                        }
                        else
                        {
                            DBText text = CreateText(tr, label, new Point3d(lor == 0 ? x - 6 : x + 6, intersectY + 45.5, 0), 6,
                                TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                            text.LayerId = pmLayerId;
                            text.Height = H("AditLabel");
                            ms.AppendEntity(text);
                            tr.AddNewlyCreatedDBObject(text, true);
                        }
                    }

                    Polyline zklppLine = new Polyline();
                    zklppLine.AddVertexAt(0, new Point2d(lor == 0 ? x - 2 : x + 2, offsetY - 11), 0, 0, 0);
                    zklppLine.AddVertexAt(1, new Point2d(x, offsetY - 11), 0, 0, 0);
                    zklppLine.AddVertexAt(2, new Point2d(x, offsetY - 19), 0, 0, 0);
                    zklppLine.AddVertexAt(3, new Point2d(lor == 0 ? x - 2 : x + 2, offsetY - 19), 0, 0, 0);
                    zklppLine.LayerId = pmLayerId;
                    ms.AppendEntity(zklppLine);
                    tr.AddNewlyCreatedDBObject(zklppLine, true);

                    // V3.5.0：下方小框的第二处 pm 文字默认关闭，避免同一编号写两遍。
                    if (!string.IsNullOrEmpty(label) && ShowAditAuxLabel)
                    {
                        if (lane != null)
                        {
                            LabelRequest aux = new LabelRequest();
                            aux.Key = "PMAUX" + laneIndex.ToString(CultureInfo.InvariantCulture);
                            aux.Text = label;
                            aux.Role = LabelRole.Adit;
                            aux.AnchorX = lor == 0 ? x - 3 : x + 3;
                            aux.AnchorY = offsetY - 19;
                            aux.Height = H("AditAuxLabel");
                            aux.ColorIndex = 7;
                            lane.Add(aux);
                        }
                        else
                        {
                            DBText labelText = CreateText(tr, label, new Point3d(lor == 0 ? x - 3 : x + 3, offsetY - 19, 0), 2,
                                lor == 0 ? TextHorizontalMode.TextRight : TextHorizontalMode.TextLeft,
                                TextVerticalMode.TextBottom);
                            labelText.LayerId = pmLayerId;
                            labelText.Height = H("AditAuxLabel");
                            ms.AppendEntity(labelText);
                            tr.AddNewlyCreatedDBObject(labelText, true);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// N2：把本次注册的全部 PM / DZ 标签一次性求解并写出。
        /// 两类标签进入同一个 placed 池，跨类别也避让；行距由字高推导，不写死。
        /// </summary>
        private void DrawLaneLabels(BlockTableRecord ms, Transaction tr,
            ObjectId pmLayerId, ObjectId dzLayerId)
        {
            if (_laneRequests == null || _laneRequests.Count == 0) return;
            double step = LabelLane.StepFor(H("AditLabel"), H("GeologyLabel"), 1.0);
            _laneResult = LabelLane.Resolve(_laneRequests, step,
                LabelLane.DefaultMaxMoves, LabelLane.DefaultWidthFactor);

            foreach (LabelPlacement p in _laneResult.Placements)
            {
                DBText t = CreateText(tr, p.Text,
                    new Point3d(p.CenterX, p.CenterY, 0), p.TextHeight,
                    TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                t.LayerId = p.Role == LabelRole.Adit ? pmLayerId : dzLayerId;
                t.Height = p.TextHeight;
                if (p.Role == LabelRole.Geology)
                    t.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)p.ColorIndex);
                ms.AppendEntity(t);
                tr.AddNewlyCreatedDBObject(t, true);

                // V3.13.0：标注被避让挪走后，用一条细引线连回它自己的界线锚点，
                // 多条界线叠在一起时也能一眼看出每个 dz / pm 属于哪一条线。
                if (!LabelLeader.NeedsLeader(p)) continue;
                double[] path = LabelLeader.Path(p);
                if (path.Length < 4) continue;
                Polyline leader = new Polyline();
                leader.AddVertexAt(0, new Point2d(path[0], path[1]), 0, 0, 0);
                leader.AddVertexAt(1, new Point2d(path[2], path[3]), 0, 0, 0);
                leader.LayerId = t.LayerId;
                if (p.Role == LabelRole.Geology)
                    leader.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)p.ColorIndex);
                ms.AppendEntity(leader);
                tr.AddNewlyCreatedDBObject(leader, true);
            }
        }

        private void DrawRFrame(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double[] profileCoords, double planScale, double ell, double emt,
            double sectionScaleX, double sectionScaleY, double tx, double ty, double totalLen,
            double ssx, double ssy, ObjectId gridLayerId, double offsetX, double offsetY,
            double minDist, double maxDist, RulerRangeResult ruler = null, int tickDigits = 0)
        {
            double ps = planScale / 1000.0;
            double leftX = offsetX;
            double rightX = offsetX + (maxDist - minDist) * ssx;
            double startX = 0, startY = 0, endX = 0, endY = 0;

            if (profileCoords != null && profileCoords.Length >= 4)
            {
                int lb = 0;
                int ub = profileCoords.Length - 1;
                startX = profileCoords[lb] * ps;
                startY = profileCoords[lb + 1] * ps;
                endX = profileCoords[ub - 1] * ps;
                endY = profileCoords[ub] * ps;
            }

            double azimuthDeg = CalculateAzimuth(startX, startY, endX, endY);

            DrawLeftBorder(ms, tr, ell, emt, ssy, leftX, offsetY);
            DrawRightBorder(ms, tr, rightX, ell, emt, ssy, offsetY);
            DrawBottomLine(ms, tr, rightX, ell, ssy, leftX, offsetY);

            DrawXTicks(ms, tr, textStyleId, totalLen, tx, ssx, ell, ssy, offsetX, offsetY, minDist, maxDist, tickDigits);
            DrawYTicks(ms, tr, textStyleId, ell, emt, ty, ssy, rightX, leftX, offsetY, ruler, tickDigits);

            DrawElevationLabels(ms, tr, textStyleId, ell, emt, ssy, rightX, leftX, offsetY);
            DrawDistanceLabel(ms, tr, textStyleId, ell, ssy, leftX, offsetY);

            DrawAzimuthArrows(ms, tr, textStyleId, azimuthDeg, ell, emt, ssy, rightX, leftX, offsetY);
        }

        private void DrawLeftBorder(BlockTableRecord ms, Transaction tr, double ell, double emt, double ssy,
            double offsetX, double offsetY)
        {
            Polyline border = new Polyline();
            border.AddVertexAt(0, new Point2d(offsetX, offsetY), 0, 0, 0);
            border.AddVertexAt(1, new Point2d(offsetX, offsetY + (emt - ell) * ssy), 0, 0, 0);
            border.AddVertexAt(2, new Point2d(offsetX - 1, offsetY + (emt - ell) * ssy), 0, 0, 0);
            border.AddVertexAt(3, new Point2d(offsetX - 1, offsetY), 0, 0, 0);
            ms.AppendEntity(border);
            tr.AddNewlyCreatedDBObject(border, true);
        }

        private void DrawRightBorder(BlockTableRecord ms, Transaction tr, double xpnt, double ell, double emt, double ssy,
            double offsetY)
        {
            Polyline border = new Polyline();
            border.AddVertexAt(0, new Point2d(xpnt, offsetY), 0, 0, 0);
            border.AddVertexAt(1, new Point2d(xpnt, offsetY + (emt - ell) * ssy), 0, 0, 0);
            border.AddVertexAt(2, new Point2d(xpnt + 1, offsetY + (emt - ell) * ssy), 0, 0, 0);
            border.AddVertexAt(3, new Point2d(xpnt + 1, offsetY), 0, 0, 0);
            ms.AppendEntity(border);
            tr.AddNewlyCreatedDBObject(border, true);
        }

        private void DrawBottomLine(BlockTableRecord ms, Transaction tr, double xpnt, double ell, double ssy,
            double offsetX, double offsetY)
        {
            Polyline line = new Polyline();
            line.AddVertexAt(0, new Point2d(offsetX, offsetY), 0, 0, 0);
            line.AddVertexAt(1, new Point2d(xpnt, offsetY), 0, 0, 0);
            ms.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
        }

        private void DrawXTicks(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double fdxlh, double tx, double ssx, double ell, double ssy,
            double offsetX, double offsetY, double minDist, double maxDist, int tickDigits = 0)
        {
            double tickY = offsetY;

            Polyline tick0 = new Polyline();
            tick0.AddVertexAt(0, new Point2d(offsetX, tickY), 0, 0, 0);
            tick0.AddVertexAt(1, new Point2d(offsetX, tickY - 2), 0, 0, 0);
            ms.AppendEntity(tick0);
            tr.AddNewlyCreatedDBObject(tick0, true);

            // N9 ·「显示比例尺」：默认 true 时逐位走定稿原路径；关闭后去掉数字读数，
            // 刻度线与轴线几何保留，距离仍可按刻度数读。
            bool showScale = Opt("ShowScaleBar");
            if (showScale)
            {
                DBText text0 = new DBText();
                text0.TextString = RulerTickPolicy.FormatTick(0, tickDigits);
                text0.Position = new Point3d(offsetX, tickY - 5, 0);
                text0.Height = H("TickLabel");
                text0.HorizontalMode = TextHorizontalMode.TextCenter;
                text0.VerticalMode = TextVerticalMode.TextVerticalMid;
                text0.AlignmentPoint = text0.Position;
                text0.TextStyleId = textStyleId;
                ms.AppendEntity(text0);
                tr.AddNewlyCreatedDBObject(text0, true);
            }

            double actualTotalLen = maxDist - minDist;
            // P0/A8 · 与纵轴 RulerRange 的 10000 档防护对齐：极小刻度间距此前会
            // 生成十万级 Polyline+DBText，直接卡死 AutoCAD。超出上限时截断并留痕。
            const int MaxXTicks = 10000;
            double dist = tx;
            int tickCount = 0;
            while (dist <= actualTotalLen && tickCount < MaxXTicks)
            {
                double x = offsetX + dist * ssx;

                Polyline tick = new Polyline();
                tick.AddVertexAt(0, new Point2d(x, tickY), 0, 0, 0);
                tick.AddVertexAt(1, new Point2d(x, tickY - 2), 0, 0, 0);
                ms.AppendEntity(tick);
                tr.AddNewlyCreatedDBObject(tick, true);

                if (showScale)
                {
                    DBText text = new DBText();
                    text.TextString = RulerTickPolicy.FormatTick(dist, tickDigits);
                    text.Position = new Point3d(x, tickY - 5, 0);
                    text.Height = H("TickLabel");
                    text.HorizontalMode = TextHorizontalMode.TextCenter;
                    text.VerticalMode = TextVerticalMode.TextVerticalMid;
                    text.AlignmentPoint = text.Position;
                    text.TextStyleId = textStyleId;
                    ms.AppendEntity(text);
                    tr.AddNewlyCreatedDBObject(text, true);
                }
                dist += tx;
                tickCount++;
            }
            if (tickCount >= MaxXTicks)
                Utils.Logger.Warning("横向刻度超过 " + MaxXTicks + " 档，已截断；请增大刻度间距。");

            // V3.13.0：距离轴末端不再补写总长读数。用户实测它与最后一个刻度
            // 贴在一起变成 "230236.89"，属于图面噪声；刻度序列自身已足够读数。
        }

        private void DrawYTicks(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double ell, double emt, double ty, double ssy, double xpnt,
            double offsetX, double offsetY, RulerRangeResult ruler = null, int tickDigits = 0)
        {
            double startY = offsetY;
            double endY = offsetY + Math.Ceiling((emt - ell) * ssy) - 10;

            for (double y = startY; y <= endY; y += 20)
            {
                Polyline leftTick = new Polyline();
                leftTick.AddVertexAt(0, new Point2d(offsetX - 0.5, y), 0, 0, 0);
                leftTick.AddVertexAt(1, new Point2d(offsetX - 0.5, y + 10), 0, 0, 0);
                leftTick.ConstantWidth = 1.0;
                ms.AppendEntity(leftTick);
                tr.AddNewlyCreatedDBObject(leftTick, true);

                Polyline rightTick = new Polyline();
                rightTick.AddVertexAt(0, new Point2d(xpnt + 0.5, y), 0, 0, 0);
                rightTick.AddVertexAt(1, new Point2d(xpnt + 0.5, y + 10), 0, 0, 0);
                rightTick.ConstantWidth = 1.0;
                ms.AppendEntity(rightTick);
                tr.AddNewlyCreatedDBObject(rightTick, true);
            }

            // V3.5.1：按纯函数给出的完整刻度序列逐值写左右两侧，不再用
            // (ell/ty)+1 起算，短区间也不会只剩 [10,20]。
            double[] ticks;
            if (ruler != null && ruler.Valid && ruler.Ticks != null && ruler.Ticks.Length > 0)
            {
                ticks = ruler.Ticks;
            }
            else
            {
                List<double> fallback = new List<double>();
                for (int i = (int)(ell / ty) + 1; i <= emt / ty; i++) fallback.Add(i * ty);
                ticks = fallback.ToArray();
            }

            foreach (double elev in ticks)
            {
                double y = offsetY + (elev - ell) * ssy;
                // "########" 是可选数字占位符，elev=0 会得到空字符串，
                // 左右标尺上就出现一个看不见的空 DBText（真机 N1 回归抓到）。
                // 显式补 "0"，保证 0 高程刻度在图面上真的可读。
                string tickLabel = RulerTickPolicy.FormatTick(elev, tickDigits);

                DBText leftText = new DBText();
                leftText.TextString = tickLabel;
                leftText.Position = new Point3d(offsetX - 3, y, 0);
                leftText.Height = H("ElevationTickLabel");
                leftText.HorizontalMode = TextHorizontalMode.TextRight;
                leftText.VerticalMode = TextVerticalMode.TextVerticalMid;
                leftText.AlignmentPoint = leftText.Position;
                leftText.TextStyleId = textStyleId;
                ms.AppendEntity(leftText);
                tr.AddNewlyCreatedDBObject(leftText, true);

                DBText rightText = new DBText();
                rightText.TextString = tickLabel;
                rightText.Position = new Point3d(xpnt + 3, y, 0);
                rightText.Height = H("ElevationTickLabel");
                rightText.HorizontalMode = TextHorizontalMode.TextLeft;
                rightText.VerticalMode = TextVerticalMode.TextVerticalMid;
                rightText.AlignmentPoint = rightText.Position;
                rightText.TextStyleId = textStyleId;
                ms.AppendEntity(rightText);
                tr.AddNewlyCreatedDBObject(rightText, true);
            }

            // V3.13.0：「区间 540~650」这类说明文字不再写入图面；左右标尺刻度
            // 已经把区间表达清楚了，用户明确要求去掉。轴标题「高程/m」保留。
        }

        private void DrawElevationLabels(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double ell, double emt, double ssy, double xpnt, double offsetX, double offsetY)
        {
            DBText leftLabel = new DBText();
            leftLabel.TextString = "高程/" + U();
            leftLabel.Position = new Point3d(offsetX - 3,
                offsetY + (emt - ell) * ssy + AnnotationTuning.AxisTitleLift, 0);
            leftLabel.Height = H("AxisTitle");
            leftLabel.HorizontalMode = TextHorizontalMode.TextRight;
            leftLabel.VerticalMode = TextVerticalMode.TextVerticalMid;
            leftLabel.AlignmentPoint = leftLabel.Position;
            leftLabel.TextStyleId = textStyleId;
            ms.AppendEntity(leftLabel);
            tr.AddNewlyCreatedDBObject(leftLabel, true);

            DBText rightLabel = new DBText();
            rightLabel.TextString = "高程/" + U();
            rightLabel.Position = new Point3d(xpnt + 3,
                offsetY + (emt - ell) * ssy + AnnotationTuning.AxisTitleLift, 0);
            rightLabel.Height = H("AxisTitle");
            rightLabel.HorizontalMode = TextHorizontalMode.TextLeft;
            rightLabel.VerticalMode = TextVerticalMode.TextVerticalMid;
            rightLabel.AlignmentPoint = rightLabel.Position;
            rightLabel.TextStyleId = textStyleId;
            ms.AppendEntity(rightLabel);
            tr.AddNewlyCreatedDBObject(rightLabel, true);
        }

        private void DrawDistanceLabel(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double ell, double ssy, double offsetX, double offsetY)
        {
            DBText label = new DBText();
            label.TextString = "距离/" + U();
            label.Position = new Point3d(offsetX - 3, offsetY - 5, 0);
            label.Height = H("AxisTitle");
            label.HorizontalMode = TextHorizontalMode.TextRight;
            label.VerticalMode = TextVerticalMode.TextVerticalMid;
            label.AlignmentPoint = label.Position;
            label.TextStyleId = textStyleId;
            ms.AppendEntity(label);
            tr.AddNewlyCreatedDBObject(label, true);
        }

        private void DrawAzimuthArrows(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double azimuthDeg, double ell, double emt, double ssy, double xpnt,
            double offsetX, double baseOffsetY)
        {
            double offsetY = baseOffsetY + (emt - ell) * ssy + 5 - 10;
            double az1 = azimuthDeg;
            double az2 = (az1 + 180) % 360;

            DrawLeftArrow(ms, tr, textStyleId, az1, offsetY, offsetX);
            DrawRightArrow(ms, tr, textStyleId, az2, offsetY, xpnt, offsetX);
        }

        private void DrawLeftArrow(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double angle, double offsetY, double baseOffsetX)
        {
            double offsetX = baseOffsetX - 3 + 30;

            Polyline doubleLine = new Polyline();
            doubleLine.AddVertexAt(0, new Point2d(offsetX - 5.796, offsetY + 2.377), 0, 0, 0);
            doubleLine.AddVertexAt(1, new Point2d(offsetX - 7.638, offsetY - 1.826), 0, 0, 0);
            ms.AppendEntity(doubleLine);
            tr.AddNewlyCreatedDBObject(doubleLine, true);

            Polyline arrow = new Polyline();
            arrow.AddVertexAt(0, new Point2d(offsetX - 16.743, offsetY), 0, 0, 0);
            arrow.AddVertexAt(1, new Point2d(offsetX, offsetY), 0, 0, 0);
            arrow.AddVertexAt(2, new Point2d(offsetX - 5.139, offsetY + 2.153), 0, 0, 0);
            arrow.AddVertexAt(3, new Point2d(offsetX - 6.838, offsetY - 1.901), 0, 0, 0);
            ms.AppendEntity(arrow);
            tr.AddNewlyCreatedDBObject(arrow, true);

            // N9 ·「显示剖面方向」：默认 true 时逐位走定稿原路径；关闭后只去掉角度读数，
            // 箭头几何保留，避免用户误以为剖面线方向反了。
            if (Opt("ShowDirection"))
            {
                DBText angleText = new DBText();
                angleText.TextString = angle.ToString("0") + "\u00B0";
                angleText.Position = new Point3d(offsetX - 10, offsetY + 3, 0);
                angleText.Height = H("DirectionAngle");
                angleText.HorizontalMode = TextHorizontalMode.TextCenter;
                angleText.VerticalMode = TextVerticalMode.TextVerticalMid;
                angleText.AlignmentPoint = angleText.Position;
                angleText.TextStyleId = textStyleId;
                if (_textLayerId != ObjectId.Null) angleText.LayerId = _textLayerId;
                ms.AppendEntity(angleText);
                tr.AddNewlyCreatedDBObject(angleText, true);
            }
        }

        private void DrawRightArrow(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double angle, double offsetY, double xpnt, double baseOffsetX)
        {
            double offsetX = xpnt + 3 - 30;

            Polyline doubleLine = new Polyline();
            doubleLine.AddVertexAt(0, new Point2d(offsetX + 5.796, offsetY + 2.377), 0, 0, 0);
            doubleLine.AddVertexAt(1, new Point2d(offsetX + 7.638, offsetY - 1.826), 0, 0, 0);
            ms.AppendEntity(doubleLine);
            tr.AddNewlyCreatedDBObject(doubleLine, true);

            Polyline arrow = new Polyline();
            arrow.AddVertexAt(0, new Point2d(offsetX + 16.743, offsetY), 0, 0, 0);
            arrow.AddVertexAt(1, new Point2d(offsetX, offsetY), 0, 0, 0);
            arrow.AddVertexAt(2, new Point2d(offsetX + 5.139, offsetY + 2.153), 0, 0, 0);
            arrow.AddVertexAt(3, new Point2d(offsetX + 6.838, offsetY - 1.901), 0, 0, 0);
            ms.AppendEntity(arrow);
            tr.AddNewlyCreatedDBObject(arrow, true);

            // N9 ·「显示剖面方向」右端箭头读数，规则与左端一致。
            if (Opt("ShowDirection"))
            {
                DBText angleText = new DBText();
                angleText.TextString = angle.ToString("0") + "\u00B0";
                angleText.Position = new Point3d(offsetX + 13, offsetY + 3, 0);
                angleText.Height = H("DirectionAngle");
                angleText.HorizontalMode = TextHorizontalMode.TextCenter;
                angleText.VerticalMode = TextVerticalMode.TextVerticalMid;
                angleText.AlignmentPoint = angleText.Position;
                angleText.TextStyleId = textStyleId;
                if (_textLayerId != ObjectId.Null) angleText.LayerId = _textLayerId;
                ms.AppendEntity(angleText);
                tr.AddNewlyCreatedDBObject(angleText, true);
            }
        }

        private double CalculateAzimuth(double startX, double startY, double endX, double endY)
        {
            double dx = endX - startX;
            double dy = endY - startY;
            double pi = Math.PI;

            if (Math.Abs(dx) < 0.0001 && Math.Abs(dy) < 0.0001)
                return 0;

            if (Math.Abs(dx) < 0.0001)
            {
                return dy > 0 ? 0 : 180;
            }

            double angleFromX = Math.Atan2(dy, dx);
            if (dx < 0)
                angleFromX += pi;
            if (angleFromX < 0)
                angleFromX += 2 * pi;

            double azimuth = 90 - angleFromX * 180 / pi;
            if (azimuth < 0) azimuth += 360;
            if (azimuth >= 360) azimuth -= 360;

            return azimuth;
        }

        /// <summary>
        /// V3.28.8 · 剖面所有文字（图框刻度、孔号/PM/DZ 标注、样品、图例等）
        /// 强制统一为宋体 TrueType。旧 UseShxTextStyle / TextStyleName 仅保留设置项兼容，
        /// 不再决定出图字体：院内模板的 HZ 若指向 SHX，导出 PDF 会变成矢量轮廓，
        /// 与用户确认的 v8 演示不一致。
        /// </summary>
        private ObjectId CreateTextStyle(TextStyleTable tst, Transaction tr)
        {
            return CreateV8TextStyle(tst, tr);
        }

        /// <summary>
        /// 宋体 TrueType 文字样式，XScale=1.0（不压扁）。
        /// V3.28.6 起用于 v8 钻孔标签；V3.28.8 起成为全剖面唯一文字样式。
        /// 模板中若已有同名样式但被改成 SHX / 压扁 / 带 BigFont，现场纠正。
        /// </summary>
        private ObjectId CreateV8TextStyle(TextStyleTable tst, Transaction tr)
        {
            const string styleName = "宋体";
            if (!tst.Has(styleName))
            {
                Utils.Logger.Warning("文字样式「" + styleName + "」不存在，将按内置宋体 TrueType 创建；" +
                    "模板 Standard / SHX 样式若覆盖本样式，出图时现场纠正");
                TextStyleTableRecord tsr = new TextStyleTableRecord();
                tsr.Name = styleName;
                tsr.XScale = 1.0;
                try
                {
                    tsr.FileName = "simsun.ttc";
                    tsr.Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("SimSun", false, false, 0, 0);
                }
                catch
                {
                    tsr.Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("Arial", false, false, 0, 0);
                }
                tst.Add(tsr);
                tr.AddNewlyCreatedDBObject(tsr, true);
            }
            else
            {
                // V3.28.8 · 同名样式复用前强制纠正，防止模板 SHX 覆盖。
                try
                {
                    var tsr = tr.GetObject(tst[styleName], OpenMode.ForWrite) as TextStyleTableRecord;
                    if (tsr != null)
                    {
                        tsr.XScale = 1.0;
                        tsr.FileName = "simsun.ttc";
                        tsr.Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("SimSun", false, false, 0, 0);
                    }
                }
                catch (System.Exception) { /* 样式被外部锁定则保留原样，不影响几何出图 */ }
            }
            return tst[styleName];
        }

        private ObjectId CreateLayer(LayerTable lt, Transaction tr, string name, int colorIndex)
        {
            if (!lt.Has(name))
            {
                LayerTableRecord ltr = new LayerTableRecord();
                ltr.Name = name;
                ltr.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)colorIndex);
                lt.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
            }
            return lt[name];
        }

        /// <summary>V3.28.8 · 模板已存在同名图层时纠正其颜色（本次成图有效），供「钻孔轨」跟随配置色。</summary>
        private static void SetLayerColor(Transaction tr, ObjectId layerId, int colorIndex)
        {
            if (layerId == ObjectId.Null) return;
            var ltr = tr.GetObject(layerId, OpenMode.ForWrite) as LayerTableRecord;
            if (ltr != null) ltr.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)colorIndex);
        }

        /// <summary>
        /// N9 ·「网格」开关：仅在用户显式开启时画网格。
        /// V3.15.1：横向按高程刻度 ty、纵向按距离刻度 tx，两条序列都由
        /// GridPlan 生成，纵向与底部 X 刻度同源，修复「只有横网格」。
        /// 默认 false，图面不新增任何实体；坐标轴图层覆盖优先于网格图层。
        /// </summary>
        private void DrawOptionalGrid(BlockTableRecord ms, Transaction tr, ObjectId gridLayerId,
            double offsetX, double offsetY, double totalLen, double ssx,
            double minElev, double maxElev, double ssy, double tickY, double tickX)
        {
            if (!Opt("ShowGridLines") || tickY <= 0 || tickX <= 0 || ssy <= 0 || ssx <= 0) return;
            ObjectId layer = _axisLayerId != ObjectId.Null ? _axisLayerId : gridLayerId;
            double topY = offsetY + (maxElev - minElev) * ssy;
            double rightX = offsetX + totalLen * ssx;

            foreach (double elev in GridPlan.ElevationTicks(minElev, maxElev, tickY))
            {
                double y = offsetY + (elev - minElev) * ssy;
                AppendGridLine(ms, tr, layer, offsetX, y, rightX, y);
            }
            foreach (double dist in GridPlan.DistanceTicks(totalLen, tickX))
            {
                double x = offsetX + dist * ssx;
                AppendGridLine(ms, tr, layer, x, offsetY, x, topY);
            }
        }

        /// <summary>写一条两顶点网格线；横纵网格共用，保证图层与线型一致。</summary>
        private static void AppendGridLine(BlockTableRecord ms, Transaction tr, ObjectId layer,
            double x0, double y0, double x1, double y1)
        {
            Polyline gl = new Polyline();
            gl.AddVertexAt(0, new Point2d(x0, y0), 0, 0, 0);
            gl.AddVertexAt(1, new Point2d(x1, y1), 0, 0, 0);
            gl.LayerId = layer;
            ms.AppendEntity(gl);
            tr.AddNewlyCreatedDBObject(gl, true);
        }

        /// <summary>
        /// V3.16.0 注记组入口。总勾选打开时走四套行业预设的注记组；
        /// 关闭时保持 N9 的隐式图名行为（默认标题改成非出厂文字才画），
        /// 两条路径互斥，不会画出两个图名。默认不勾选时零新增实体。
        /// </summary>
        private void DrawOptionalTitle(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            double offsetX, double offsetY, double totalLen, double ssx,
            double minElev, double maxElev, double ssy,
            double sectionScaleX, double sectionScaleY)
        {
            if (UiOptionCoverage.AnnotationVisible(DisplayOptions))
            {
                AnnotationFrame frame = new AnnotationFrame();
                frame.LeftX = offsetX;
                frame.RightX = offsetX + totalLen * ssx;
                frame.BottomY = offsetY;
                frame.TopY = offsetY + (maxElev - minElev) * ssy;
                DrawAnnotationGroup(ms, tr, textStyleId, frame, sectionScaleX, sectionScaleY);
                return;
            }

            if (!Opt("ShowTitle") || DisplayOptions == null) return;
            string title = (DisplayOptions.DefaultTitle ?? "").Trim();
            if (title.Length == 0) return;
            DBText t = CreateText(tr, title,
                new Point3d(offsetX + totalLen * ssx / 2.0, offsetY + 80, 0),
                H("DirectionAngle"), TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
            t.TextStyleId = textStyleId;
            if (_titleLayerId != ObjectId.Null) t.LayerId = _titleLayerId;
            ms.AppendEntity(t);
            tr.AddNewlyCreatedDBObject(t, true);
        }

        /// <summary>
        /// 按 AnnotationLayout 的数值绘制：图名 -> 比例注记 -> 剖面编号 -> 高程系统 -> 图解尺。
        /// 比例分母取本次成图实参，与 ssx/ssy 同源；Invalid 时直接返回，绝不写出「1:0」。
        /// 合理性提示只进日志，不改任何几何与实体数量。
        /// </summary>
        private void DrawAnnotationGroup(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            AnnotationFrame frame, double sectionScaleX, double sectionScaleY)
        {
            if (DisplayOptions == null || DisplayOptions.Annotation == null) return;
            AnnotationConfig cfg = DisplayOptions.Annotation.Normalized();
            int nx = (int)Math.Round(sectionScaleX);
            int ny = (int)Math.Round(sectionScaleY);
            ScaleSpecResult spec = ScaleSpec.Build(nx, ny, cfg.ForceSeparate,
                cfg.NumberFormat, cfg.ShowExaggeration);
            if (!spec.Valid) return;

            bool hasBar = cfg.ScaleSpecStyle >= 1;
            AnnotationLayoutResult layout = AnnotationLayout.Build(frame, cfg,
                spec.Lines, hasBar, cfg.TitleText());
            if (!layout.Valid) return;

            ObjectId noteLayer = _scaleSpecLayerId != ObjectId.Null
                ? _scaleSpecLayerId : _textLayerId;

            DBText titleEntity = AppendAnnotationText(ms, tr, textStyleId, layout.Title,
                cfg.TitleText(), layout.TitleHeight,
                _titleLayerId != ObjectId.Null ? _titleLayerId : noteLayer);
            if (cfg.Underline)
            {
                // V3.19.0：线长取 DBText 的真实几何宽度，与字体长度一致；
                // 画上细下粗两条等长线，端点由 CAD-free 纯函数统一给出。
                double measured = MeasuredTitleWidth(titleEntity);
                double[] ends = AnnotationTuning.UnderlineEnds(
                    layout.Title.X, (int)layout.Title.Align, measured,
                    AnnotationTuning.TitleWidth(cfg.TitleText(), layout.TitleHeight));
                AppendLineSeg(ms, tr, noteLayer,
                    ends[0], layout.TitleUnderlineY, ends[1], layout.TitleUnderlineY);
                AppendLineSeg(ms, tr, noteLayer,
                    ends[0], layout.TitleUnderlineThickY,
                    ends[1], layout.TitleUnderlineThickY,
                    layout.TitleUnderlineThickWidth);
            }

            string combined = layout.CombinedScaleText ?? "";
            for (int i = 0; i < layout.ScaleLines.Length; i++)
            {
                string text = combined.Length > 0
                    ? combined : (i < spec.Lines.Length ? spec.Lines[i] : "");
                AppendAnnotationText(ms, tr, textStyleId, layout.ScaleLines[i],
                    text, layout.ScaleHeight, noteLayer);
            }
            if (cfg.HasProfileNumber)
            {
                // V3.20.6：左端 A / 右端 A′，与两侧「高程/m」轴标题同一水平直线（左 A 在右、右 A′ 在左）。
                AppendAnnotationText(ms, tr, textStyleId, layout.ProfileNumber,
                    AnnotationTuning.EndNumber(cfg.ProfileNumber, false),
                    layout.ScaleHeight, noteLayer);
                AppendAnnotationText(ms, tr, textStyleId, layout.ProfileNumberRight,
                    AnnotationTuning.EndNumber(cfg.ProfileNumber, true),
                    layout.ScaleHeight, noteLayer);
            }
            if (cfg.HasDatum)
                AppendAnnotationText(ms, tr, textStyleId, layout.Datum,
                    "高程系统：" + cfg.ElevationDatum.Trim(), layout.ScaleHeight, noteLayer);

            if (hasBar && layout.BarVisible)
                DrawGraphicalBars(ms, tr, textStyleId, layout, noteLayer, nx, ny,
                    cfg.ScaleSpecStyle, cfg.NumberFormat);

            foreach (string line in ScaleAdvisory.Evaluate(nx, ny, cfg.StabilitySection))
                Utils.Logger.Warning("比例尺提示（只提示不拦截）：" + line);
        }

        /// <summary>按布局盒写一条注记文字；图层与字高全部由布局结果给出。</summary>
        private DBText AppendAnnotationText(BlockTableRecord ms, Transaction tr,
            ObjectId textStyleId, AnnotationBox box, string text, double height, ObjectId layer)
        {
            if (box == null || !box.Visible || string.IsNullOrEmpty(text)) return null;
            TextHorizontalMode mode = TextHorizontalMode.TextCenter;
            if (box.Align == AnnotationAlign.Left) mode = TextHorizontalMode.TextLeft;
            else if (box.Align == AnnotationAlign.Right) mode = TextHorizontalMode.TextRight;
            DBText t = CreateText(tr, text, new Point3d(box.X, box.Y, 0),
                height, mode, TextVerticalMode.TextVerticalMid);
            t.TextStyleId = textStyleId;
            if (layer != ObjectId.Null) t.LayerId = layer;
            ms.AppendEntity(t);
            tr.AddNewlyCreatedDBObject(t, true);
            return t;
        }

        /// <summary>
        /// V3.19.0：用 DBText 的真实几何包围盒量文字宽度。
        /// 字体、字宽系数、全角半角差异都不再靠估算；取不到时回退到纯函数估算。
        /// </summary>
        private static double MeasuredTitleWidth(DBText t)
        {
            if (t == null) return 0.0;
            try
            {
                Extents3d ex = t.GeometricExtents;
                double w = ex.MaxPoint.X - ex.MinPoint.X;
                return w > 0.0 ? w : 0.0;
            }
            catch (System.Exception measureEx)
            {
                Utils.Logger.Debug("图名文字宽度实测失败，改用估算：" + measureEx.Message);
                return 0.0;
            }
        }

        /// <summary>写一条两顶点线段（下划线 / 尺条 / 刻度）；constantWidth>0 为粗线。</summary>
        private static void AppendLineSeg(BlockTableRecord ms, Transaction tr, ObjectId layer,
            double x0, double y0, double x1, double y1, double constantWidth = 0.0)
        {
            Polyline line = new Polyline();
            line.AddVertexAt(0, new Point2d(x0, y0), 0, 0, 0);
            line.AddVertexAt(1, new Point2d(x1, y1), 0, 0, 0);
            if (constantWidth > 0.0) line.ConstantWidth = constantWidth;
            if (layer != ObjectId.Null) line.LayerId = layer;
            ms.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
        }

        /// <summary>写一个黑白格的实心四边形；Solid 四个角按 Z 形顺序给出。</summary>
        private static void AppendBarCell(BlockTableRecord ms, Transaction tr, ObjectId layer,
            double x0, double y0, double x1, double y1)
        {
            Solid cell = new Solid();
            cell.SetPointAt(0, new Point3d(x0, y0, 0));
            cell.SetPointAt(1, new Point3d(x1, y0, 0));
            cell.SetPointAt(2, new Point3d(x0, y1, 0));
            cell.SetPointAt(3, new Point3d(x1, y1, 0));
            if (layer != ObjectId.Null) cell.LayerId = layer;
            ms.AppendEntity(cell);
            tr.AddNewlyCreatedDBObject(cell, true);
        }

        /// <summary>
        /// 图解尺：样式 1 只画水平尺（G4 总长 10cm / 尺头 1cm / 单位 m）；
        /// 样式 2 再画一把垂向尺，分母用 1000/ny 并显式标注方向与各自分母，
        /// 避免把水平尺误用于纵向量距（M4 修正：双尺是可选增强，不是强制）。
        /// </summary>
        private void DrawGraphicalBars(BlockTableRecord ms, Transaction tr, ObjectId textStyleId,
            AnnotationLayoutResult layout, ObjectId layer, int nx, int ny,
            int style, int numberFormat)
        {
            ScaleBarResult bar = ScaleBarGeometry.Segments(
                ScaleBarGeometry.TotalLengthMm, nx);
            if (!bar.Valid) return;
            double x0 = layout.BarLeftX;
            double y0 = layout.BarBottomY;
            double h = layout.BarHeightMm;
            double textH = Math.Max(ScaleSpec.MinHeight, layout.ScaleHeight * 0.8);

            // 外框与黑白相间格
            AppendLineSeg(ms, tr, layer, x0, y0, x0 + bar.TotalLengthMm, y0);
            AppendLineSeg(ms, tr, layer, x0, y0 + h, x0 + bar.TotalLengthMm, y0 + h);
            for (int i = 0; i < bar.SegmentCount; i++)
            {
                double a = x0 + bar.EndpointsMm[i];
                double b = x0 + bar.EndpointsMm[i + 1];
                if (bar.BlackCells[i]) AppendBarCell(ms, tr, layer, a, y0, b, y0 + h);
                AppendLineSeg(ms, tr, layer, b, y0, b, y0 + h);
            }
            // 尺头 1mm 细分（G4 E.3.3.6）
            for (int i = 0; i < bar.HeadTicksMm.Length; i++)
                AppendLineSeg(ms, tr, layer, x0 + bar.HeadTicksMm[i], y0,
                    x0 + bar.HeadTicksMm[i], y0 + h * 0.45);
            // 端点读数，单位 m 单独注在尺端
            for (int i = 0; i < bar.Labels.Length; i++)
            {
                AnnotationBox box = new AnnotationBox();
                box.X = x0 + bar.EndpointsMm[i];
                box.Y = y0 + h + 0.9 * textH;
                box.Align = AnnotationAlign.Center;
                box.Visible = true;
                AppendAnnotationText(ms, tr, textStyleId, box, bar.Labels[i], textH, layer);
            }
            string unitBoxText = bar.UnitLabel;
            AnnotationBox unit = new AnnotationBox();
            unit.X = x0 + bar.TotalLengthMm + 1.5;
            unit.Y = y0 + h + 0.9 * textH;
            unit.Align = AnnotationAlign.Left;
            unit.Visible = true;
            AppendAnnotationText(ms, tr, textStyleId, unit, unitBoxText, textH, layer);

            string dirText = style == 2
                ? "横向 " + ScaleSpec.Number(nx, numberFormat)
                : "水平图解尺 " + ScaleSpec.Number(nx, numberFormat);
            AnnotationBox dir = new AnnotationBox();
            dir.X = x0;
            dir.Y = y0 - 1.2 * textH;
            dir.Align = AnnotationAlign.Left;
            dir.Visible = true;
            AppendAnnotationText(ms, tr, textStyleId, dir, dirText, textH, layer);

            if (style != 2) return;

            // 垂向尺：同一套分段纯函数，分母换成 ny，几何绕起点旋转 90°。
            ScaleBarResult vbar = ScaleBarGeometry.Segments(
                ScaleBarGeometry.TotalLengthMm, ny);
            if (!vbar.Valid) return;
            double vx = x0 + bar.TotalLengthMm + 20.0;
            double vy = y0;
            AppendLineSeg(ms, tr, layer, vx, vy, vx, vy + vbar.TotalLengthMm);
            AppendLineSeg(ms, tr, layer, vx + h, vy, vx + h, vy + vbar.TotalLengthMm);
            for (int i = 0; i < vbar.SegmentCount; i++)
            {
                double a = vy + vbar.EndpointsMm[i];
                double b = vy + vbar.EndpointsMm[i + 1];
                if (vbar.BlackCells[i]) AppendBarCell(ms, tr, layer, vx, a, vx + h, b);
                AppendLineSeg(ms, tr, layer, vx, b, vx + h, b);
            }
            for (int i = 0; i < vbar.Labels.Length; i++)
            {
                AnnotationBox box = new AnnotationBox();
                box.X = vx + h + 1.5;
                box.Y = vy + vbar.EndpointsMm[i];
                box.Align = AnnotationAlign.Left;
                box.Visible = true;
                AppendAnnotationText(ms, tr, textStyleId, box, vbar.Labels[i], textH, layer);
            }
            AnnotationBox vdir = new AnnotationBox();
            vdir.X = vx;
            vdir.Y = vy - 1.2 * textH;
            vdir.Align = AnnotationAlign.Left;
            vdir.Visible = true;
            AppendAnnotationText(ms, tr, textStyleId, vdir,
                "垂向 " + ScaleSpec.Number(ny, numberFormat), textH, layer);
        }

        private DBText CreateText(Transaction tr, string content, Point3d position, double height,
            TextHorizontalMode horzMode, TextVerticalMode vertMode)
        {
            DBText text = new DBText();
            text.TextString = content;
            text.Position = position;
            text.Height = height;
            text.HorizontalMode = horzMode;
            text.VerticalMode = vertMode;
            text.AlignmentPoint = position;
            // V3.28.8 · 所有由此辅助函数创建的文字统一挂宋体 TrueType 样式。
            if (_profileTextStyleId != ObjectId.Null) text.TextStyleId = _profileTextStyleId;
            // N9：标注文字图层覆盖。显式指定图层的调用方会在返回后覆盖 LayerId，
            // 因此这里只影响未单独指定图层的刻度 / 轴标题 / 方向角等文字。
            if (_textLayerId != ObjectId.Null) text.LayerId = _textLayerId;
            return text;
        }

        // ------------------------------------------------------------------
        // V3.23.0 · 样品/品位投影叠加层
        // ------------------------------------------------------------------

        /// <summary>由剖面折线坐标（x,y 交替）构建里程脊线，用于把样品投影到剖面。</summary>
        private static ProfileSpine BuildSpineFromCoords(double[] coords)
        {
            var verts = new List<Point3d>();
            for (int i = 0; i + 1 < coords.Length; i += 2)
                verts.Add(new Point3d(coords[i], coords[i + 1], 0));
            return new ProfileSpine(verts);
        }

        /// <summary>
        /// 把投影样品叠加到剖面图：每个范围内样品画一个圆点标记 + 孔号(品位)文字，
        /// 按品位分三段着色（低=绿 / 中=黄 / 高=红），缺测品位用洋红。
        /// 复用 DrawProfileLine 同一变换（X=offsetX+(m-minDist)*ssx，Y=offsetY+(e-ell)*ssy）。
        /// </summary>
        private void DrawSampleLayer(BlockTableRecord ms, Transaction tr, LayerTable lt, ObjectId textStyleId,
            List<ProjectedSample> projected, double ssx, double ssy, double ell, double emt,
            double offsetX, double offsetY, double minDist)
        {
            ObjectId sampleLayerId = CreateLayer(lt, tr, L("Sample"), C("Sample"));

            double minG = double.MaxValue, maxG = double.MinValue;
            bool anyGrade = false;
            foreach (var p in projected)
            {
                if (!p.WithinExtent || !p.Grade.HasValue) continue;
                anyGrade = true;
                if (p.Grade.Value < minG) minG = p.Grade.Value;
                if (p.Grade.Value > maxG) maxG = p.Grade.Value;
            }
            if (minG > maxG) { minG = 0; maxG = 0; }

            // 标记半径随图面尺寸自适应，保证可见又不至于盖住地形线。
            double refSize = Math.Max((emt - ell) * ssy, 1.0);
            double sampleR = refSize * 0.012;
            if (sampleR < 0.2) sampleR = 0.2;
            else if (sampleR > 40) sampleR = 40;

            double labelH = H("BoreholeLabel");
            if (labelH <= 0) labelH = 2.5;

            foreach (var p in projected)
            {
                if (!p.WithinExtent) continue;
                double x = offsetX + (p.Mileage - minDist) * ssx;
                double y = offsetY + (p.Elevation - ell) * ssy;
                int colorIdx = anyGrade ? GradeColorIndex(p.Grade, minG, maxG) : C("Sample");

                var circle = new Circle(new Point3d(x, y, 0), Vector3d.ZAxis, sampleR);
                circle.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)colorIdx);
                circle.LayerId = sampleLayerId;
                ms.AppendEntity(circle);
                tr.AddNewlyCreatedDBObject(circle, true);

                string label = p.HoleId ?? "";
                if (p.Grade.HasValue)
                    label += (label.Length > 0 ? " " : "") + SampleProjection.FormatGrade(p.Grade, 2);
                if (label.Length > 0)
                {
                    var text = new DBText();
                    text.TextString = label;
                    text.Position = new Point3d(x, y + sampleR * 1.6, 0);
                    text.Height = labelH;
                    text.HorizontalMode = TextHorizontalMode.TextCenter;
                    text.VerticalMode = TextVerticalMode.TextBottom;
                    text.AlignmentPoint = text.Position;
                    text.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)colorIdx);
                    text.LayerId = sampleLayerId;
                    if (textStyleId != ObjectId.Null) text.TextStyleId = textStyleId;
                    ms.AppendEntity(text);
                    tr.AddNewlyCreatedDBObject(text, true);
                }
            }
        }

        // ------------------------------------------------------------------
        // V3.25.0 · 地质图层（视倾角产状 / 钻孔轨迹 / 分层外推 / 岩性图例）
        // ------------------------------------------------------------------

        /// <summary>
        /// 把 <see cref="GeologyPlot"/> 编译出的剖面坐标指令落成 CAD 实体。
        /// 坐标变换与样品层逐位一致：X=offsetX+(s-minDist)*ssx，Y=offsetY+(e-ell)*ssy。
        /// 线型、颜色索引、文字高度只在此处换算；几何本身不在本方法里重算。
        /// </summary>
        private void DrawGeologyLayer(BlockTableRecord ms, Transaction tr, LayerTable lt,
            ObjectId textStyleId, GeologyPlotResult plot,
            double symbolMeters, double labelH, double plotWidth,
            double ssx, double ssy, double ell, double emt,
            double offsetX, double offsetY, double minDist)
        {
            if (plot == null || plot.IsEmpty()) return;
            ObjectId geoLayerId = CreateLayer(lt, tr, "PM_GEOLOGY", 7);
            // V3.28.8 · 全剖面文字统一宋体；v8 标签仍走本样式，与图框/地质标注同源。
            ObjectId v8TextStyleId = ObjectId.Null;
            try
            {
                var tst = tr.GetObject(_db.TextStyleTableId, OpenMode.ForWrite) as TextStyleTable;
                if (tst != null) v8TextStyleId = CreateV8TextStyle(tst, tr);
            }
            catch (System.Exception) { /* 样式表不可写时退回原 HZ 样式，不影响几何出图 */ }
            // V3.28.4 · 钻孔柱状标注 v8：按指令的 LayerName 建立对应图层（ByLayer 颜色）。
            // V3.28.8 · 「钻孔轨」图层颜色跟随钻孔标注色，避免模板已有图层时 ByLayer 显示黑。
            int bhCi = Geology != null && Geology.BoreholeLabelColorIndex > 0
                ? Geology.BoreholeLabelColorIndex : 6;
            var namedLayers = new Dictionary<string, ObjectId>(StringComparer.Ordinal);
            foreach (var ln in plot.Lines)
                if (!string.IsNullOrEmpty(ln.LayerName) && !namedLayers.ContainsKey(ln.LayerName))
                    namedLayers[ln.LayerName] = CreateLayer(lt, tr, ln.LayerName,
                        ln.LayerName == GeologyPlot.BHLayerTrack ? bhCi : 7);
            foreach (var lab in plot.Labels)
                if (!string.IsNullOrEmpty(lab.LayerName) && !namedLayers.ContainsKey(lab.LayerName))
                    namedLayers[lab.LayerName] = CreateLayer(lt, tr, lab.LayerName, 7);
            if (namedLayers.ContainsKey(GeologyPlot.BHLayerTrack))
                SetLayerColor(tr, namedLayers[GeologyPlot.BHLayerTrack], bhCi);
            Func<string, ObjectId> layerOf = delegate(string n)
            {
                if (string.IsNullOrEmpty(n)) return geoLayerId;
                ObjectId id;
                return namedLayers.TryGetValue(n, out id) ? id : geoLayerId;
            };

            double refH = Math.Max((emt - ell) * ssy, 1.0);
            if (labelH <= 0) labelH = 2.5;
            // V3.26.0 · 一个「符号单位」对应的图面长度；所有标签偏移与点半径都按它换算，
            // 与预览窗的 34px 口径等价，垂直夸大不影响可读性。
            double unit = symbolMeters * ssx;
            if (unit <= 0) unit = labelH * 5.0;
            double dotR = refH * 0.008;
            if (dotR < 0.2) dotR = 0.2;
            else if (dotR > 30) dotR = 30;

            Func<double, double> fx = delegate(double s) { return offsetX + (s - minDist) * ssx; };
            Func<double, double> fy = delegate(double e) { return offsetY + (e - ell) * ssy; };
            var lines = new List<PlotLine>(plot.Lines);
            lines.Sort((a, b) => a.Layer.CompareTo(b.Layer));
            var dots = new List<PlotDot>(plot.Dots);
            dots.Sort((a, b) => a.Layer.CompareTo(b.Layer));

            ObjectId dashedId = ObjectId.Null;
            try
            {
                var ltt = tr.GetObject(_db.LinetypeTableId, OpenMode.ForRead) as LinetypeTable;
                if (ltt != null && ltt.Has("DASHED")) dashedId = ltt["DASHED"];
            }
            catch (System.Exception) { /* 无 DASHED 线型时退回连续线，不影响几何 */ }

            foreach (var ln in lines)
            {
                // V3.28.5 · 隐藏锚点（旧色带）不落成 CAD 实体。
                if (ln.Hidden) continue;
                // V3.28.6 · v8 绝对图面几何：横线 ±2.0 / 三角 0.8×1.3 不随剖面尺度缩放。
                double x1 = ln.UseFigOffset ? fx(ln.S1) + ln.FigDx1 : fx(ln.S1);
                double y1 = ln.UseFigOffset ? fy(ln.E1) + ln.FigDy1 : fy(ln.E1);
                double x2 = ln.UseFigOffset ? fx(ln.S2) + ln.FigDx2 : fx(ln.S2);
                double y2 = ln.UseFigOffset ? fy(ln.E2) + ln.FigDy2 : fy(ln.E2);
                var line = new Line(new Point3d(x1, y1, 0), new Point3d(x2, y2, 0));
                // V3.28.8 · 钻孔轨虽然落命名图层，仍必须按指令 ColorIndex 上色：
                // 旧逻辑把所有 LayerName 线置 ByLayer，图层默认 7 号色导致孔轨黑、标注洋红。
                bool trackLine = ln.LayerName == GeologyPlot.BHLayerTrack;
                bool colorByIndex = ln.UseFigOffset || string.IsNullOrEmpty(ln.LayerName) || trackLine;
                line.Color = colorByIndex
                    ? Color.FromColorIndex(ColorMethod.ByColor, (short)ln.ColorIndex)
                    : Color.FromColorIndex(ColorMethod.ByLayer, 256);
                line.LayerId = layerOf(ln.LayerName);
                if (ln.Weight >= 3) line.LineWeight = LineWeight.LineWeight050;
                else if (ln.Weight == 2) line.LineWeight = LineWeight.LineWeight035;
                else line.LineWeight = LineWeight.LineWeight018;
                if (ln.Dashed && dashedId != ObjectId.Null) line.LinetypeId = dashedId;
                ms.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
            }

            foreach (var dot in dots)
            {
                double r = dot.Radius * ssx;
                if (r < 0.15) r = 0.15;
                else if (r > dotR * 3) r = dotR * 3;
                var circle = new Circle(new Point3d(fx(dot.S), fy(dot.E), 0), Vector3d.ZAxis, r);
                circle.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)dot.ColorIndex);
                circle.LayerId = geoLayerId;
                ms.AppendEntity(circle);
                tr.AddNewlyCreatedDBObject(circle, true);
            }

            foreach (var lab in plot.Labels)
            {
                if (string.IsNullOrEmpty(lab.Text) || lab.Hidden) continue;
                // V3.28.6 · v8 钻孔标签走 FigDx/FigDy（图面绝对单位），其它标注仍走 Dx/Dy×符号单位。
                double tx = lab.UseFigOffset ? fx(lab.S) + lab.FigDx : fx(lab.S) + lab.Dx * unit;
                double ty = lab.UseFigOffset ? fy(lab.E) + lab.FigDy : fy(lab.E) + lab.Dy * unit;
                double h = lab.AbsHeight > 0 ? lab.AbsHeight
                    : (lab.Size >= 2 ? labelH * 1.15
                        : (lab.Size == 1 ? labelH : labelH * 0.78));
                var text = new DBText();
                text.TextString = lab.Text;
                text.Position = new Point3d(tx, ty, 0);
                text.Height = h;
                // V3.28.4 · v8 对齐：1=居中 2=右；VCenter=true 垂直居中于锚点（分层线）。
                text.HorizontalMode = lab.HAlign == 1 ? TextHorizontalMode.TextCenter
                    : (lab.HAlign == 2 ? TextHorizontalMode.TextRight : TextHorizontalMode.TextLeft);
                text.VerticalMode = lab.VCenter ? TextVerticalMode.TextVerticalMid
                    : TextVerticalMode.TextBottom;
                text.AlignmentPoint = text.Position;
                // V3.28.7 · v8 钻孔标签恢复按 ColorIndex 上色（默认洋红，UI 可改）；
                // V3.28.6 的「有 LayerName 一律 ByLayer 黑」只保留给非 v8 地质标注。
                text.Color = (lab.UseFigOffset || string.IsNullOrEmpty(lab.LayerName))
                    ? Color.FromColorIndex(ColorMethod.ByColor, (short)lab.ColorIndex)
                    : Color.FromColorIndex(ColorMethod.ByLayer, 256);
                text.LayerId = layerOf(lab.LayerName);
                // V3.28.6 · v8 钻孔标签用宋体 TrueType；其它地质标注保持原 HZ/SHX 口径。
                if (lab.UseFigOffset && v8TextStyleId != ObjectId.Null)
                    text.TextStyleId = v8TextStyleId;
                else if (textStyleId != ObjectId.Null) text.TextStyleId = textStyleId;
                ms.AppendEntity(text);
                tr.AddNewlyCreatedDBObject(text, true);
            }

            // V3.26.0 · 图例位置由指令给定（默认右上，避开左上图名区），两端渲染器同源。
            int legendRows = plot.LegendPosition == GeologyLegendPosition.None
                ? 0 : Math.Min(10, plot.Legend.Count);
            double legendLeft = plot.LegendPosition == GeologyLegendPosition.TopRight
                ? offsetX + plotWidth - labelH * 13.0 : offsetX + labelH * 2.0;
            for (int i = 0; i < legendRows; i++)
            {
                var it = plot.Legend[i];
                double lx = legendLeft;
                double ly = offsetY + (emt - ell) * ssy - labelH * (2.5 + i * 1.6);
                var swatch = new Circle(new Point3d(lx - labelH * 0.8, ly, 0),
                    Vector3d.ZAxis, labelH * 0.28);
                swatch.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)it.ColorIndex);
                swatch.LayerId = geoLayerId;
                ms.AppendEntity(swatch);
                tr.AddNewlyCreatedDBObject(swatch, true);

                var text = new DBText();
                text.TextString = (it.Code ?? "") + "  " + (it.Name ?? "");
                text.Position = new Point3d(lx, ly - labelH * 0.3, 0);
                text.Height = labelH * 0.8;
                text.HorizontalMode = TextHorizontalMode.TextLeft;
                text.VerticalMode = TextVerticalMode.TextBottom;
                text.AlignmentPoint = text.Position;
                text.Color = Color.FromColorIndex(ColorMethod.ByColor, (short)it.ColorIndex);
                text.LayerId = geoLayerId;
                if (textStyleId != ObjectId.Null) text.TextStyleId = textStyleId;
                ms.AppendEntity(text);
                tr.AddNewlyCreatedDBObject(text, true);
            }
        }

        /// <summary>品位 → 颜色索引：低=绿(3) / 中=黄(2) / 高=红(1)；缺测=洋红(6)；全同或单值=绿。</summary>
        private static int GradeColorIndex(double? grade, double minG, double maxG)
        {
            // R2/P1-13 · NaN/∞ 品位不得落入最高色（旧逻辑 t 为 NaN 时三个 if 全 false，
            // 直接 return 1 把缺测染成红色）。与缺测同色 6 处理。
            if (!grade.HasValue || double.IsNaN(grade.Value) || double.IsInfinity(grade.Value)) return 6;
            if (double.IsNaN(minG) || double.IsInfinity(minG) ||
                double.IsNaN(maxG) || double.IsInfinity(maxG) || maxG <= minG) return 3;
            double t = (grade.Value - minG) / (maxG - minG);
            if (t < 0.5) return 3;
            if (t < 0.85) return 2;
            return 1;
        }
    }
}