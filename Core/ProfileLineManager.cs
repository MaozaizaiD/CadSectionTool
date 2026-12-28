using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 剖面线定义与交互管理器
    /// 负责剖面线的用户交互拾取、预览绘制、反向等功能
    /// 支持：两点直线、多点折线、选择已有线三种模式
    /// </summary>
    public class ProfileLineManager
    {
        #region 字段

        private readonly Editor _editor;
        private readonly Document _doc;
        private readonly Database _db;

        #endregion

        #region 构造函数

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="doc">当前文档</param>
        public ProfileLineManager(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
            _editor = doc.Editor;
            _db = doc.Database;
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 两点直线剖面模式
        /// 用户拾取两个点定义剖面线
        /// </summary>
        /// <returns>剖面顶点列表（两个点），用户取消则返回null</returns>
        public List<Point3d> PickTwoPoints()
        {
            List<Point3d> vertices = new List<Point3d>();

            // 拾取起点
            PromptPointOptions ppoStart = new PromptPointOptions(UiNoticeText.PromptStartPoint);
            ppoStart.AllowNone = false;

            PromptPointResult pprStart = _editor.GetPoint(ppoStart);
            if (!Utils.ErrorHandler.ValidatePointResult(pprStart))
            {
                return null; // 用户取消
            }

            Point3d startPt = pprStart.Value;
            vertices.Add(startPt);

            // 拾取终点，使用基准点实现虚线预览
            PromptPointOptions ppoEnd = new PromptPointOptions("\n请指定剖面线终点: ");
            ppoEnd.AllowNone = true;          // 允许回车/ESC取消
            ppoEnd.UseBasePoint = true;       // 使用基准点绘制预览线
            ppoEnd.BasePoint = startPt;       // 基准点为起点
            ppoEnd.UseDashedLine = true;      // 虚线预览

            PromptPointResult pprEnd = _editor.GetPoint(ppoEnd);
            if (!Utils.ErrorHandler.ValidatePointResult(pprEnd))
            {
                return null; // 用户取消
            }

            Point3d endPt = pprEnd.Value;

            // 检查两点是否重合
            if (startPt.DistanceTo(endPt) < Utils.Tolerance.PointEqual)
            {
                Utils.ErrorHandler.ShowWarning("起点和终点距离太近，请重新选择。");
                return null;
            }

            vertices.Add(endPt);

            Utils.Logger.Info($"两点剖面拾取完成：起点({startPt.X:F2},{startPt.Y:F2})，终点({endPt.X:F2},{endPt.Y:F2})");
            return vertices;
        }

        /// <summary>
        /// 多点折线剖面模式
        /// 用户连续点击多个点定义折线剖面线
        /// </summary>
        /// <returns>剖面顶点列表，用户取消或点不足返回null</returns>
        public List<Point3d> PickPolyline()
        {
            List<Point3d> vertices = new List<Point3d>();

            // 拾取第一点
            PromptPointOptions ppoFirst = new PromptPointOptions(UiNoticeText.PromptStartPoint);
            ppoFirst.AllowNone = false;

            PromptPointResult pprFirst = _editor.GetPoint(ppoFirst);
            if (!Utils.ErrorHandler.ValidatePointResult(pprFirst))
            {
                return null;
            }

            vertices.Add(pprFirst.Value);
            _editor.WriteMessage($"\n已拾取第 1 个点，共 {vertices.Count} 个点。");

            // 循环拾取后续点
            int pointIndex = 1;
            while (true)
            {
                pointIndex++;

                PromptPointOptions ppoNext = new PromptPointOptions(
                    $"\n指定下一点 (回车完成 / ESC取消) <第{pointIndex}点>: ");
                ppoNext.AllowNone = true;           // 允许回车结束
                ppoNext.UseBasePoint = true;
                ppoNext.BasePoint = vertices[vertices.Count - 1];
                ppoNext.UseDashedLine = true;       // 虚线预览

                // 添加关键字：反向
                ppoNext.Keywords.Add("Reverse", "反向(R)", "反向(R)", true, true);
                ppoNext.AppendKeywordsToMessage = true;

                PromptPointResult pprNext = _editor.GetPoint(ppoNext);

                switch (pprNext.Status)
                {
                    case PromptStatus.OK:
                        // 拾取了新点
                        Point3d newPt = pprNext.Value;

                        // 检查与上一点是否重合
                        if (newPt.DistanceTo(vertices[vertices.Count - 1]) < Utils.Tolerance.PointEqual)
                        {
                            Utils.ErrorHandler.ShowWarning("该点与上一点距离太近，已忽略。");
                            pointIndex--;
                            continue;
                        }

                        vertices.Add(newPt);
                        _editor.WriteMessage($"\n已拾取第 {pointIndex} 个点，共 {vertices.Count} 个点。");
                        break;

                    case PromptStatus.Keyword:
                        // 用户输入了关键字
                        if (pprNext.StringResult == "Reverse")
                        {
                            // 反向操作
                            if (vertices.Count >= 2)
                            {
                                vertices.Reverse();
                                Utils.ErrorHandler.ShowInfo("剖面方向已反转。");
                            }
                            else
                            {
                                Utils.ErrorHandler.ShowWarning("点数不足，无法反向。");
                            }
                            pointIndex--; // 不增加点数
                        }
                        break;

                    case PromptStatus.None:
                        // 用户回车，完成拾取
                        if (vertices.Count < 2)
                        {
                            Utils.ErrorHandler.ShowWarning(UiNoticeText.NeedTwoPoints);
                            pointIndex--;
                            continue;
                        }
                        goto FinishPick;

                    case PromptStatus.Cancel:
                        // 用户按ESC取消
                        Utils.Logger.Info("用户取消了折线剖面拾取。");
                        return null;

                    default:
                        Utils.Logger.Info($"拾取状态：{pprNext.Status}");
                        return null;
                }
            }

            FinishPick:
            _editor.WriteMessage($"\n剖面线拾取完成，共 {vertices.Count} 个顶点，{vertices.Count - 1} 条线段。");
            Utils.Logger.Info($"折线剖面拾取完成，共 {vertices.Count} 个顶点。");
            return vertices;
        }

        /// <summary>
        /// 选择已有直线或多段线作为剖面线
        /// </summary>
        /// <returns>剖面顶点列表，用户取消或选择无效返回null</returns>
        public List<Point3d> SelectExisting()
        {
            // 提示选择实体（V3.8.0：放开圆弧/圆/椭圆/样条，里程按弧长累计）
            PromptEntityOptions peo = new PromptEntityOptions("\n请选择作为剖面线的直线/多段线/圆弧/圆/椭圆/样条: ");
            peo.SetRejectMessage("\n请选择直线(Line)、多段线(Polyline)、圆弧(Arc)、圆(Circle)、椭圆(Ellipse)或样条(Spline)！");
            peo.AddAllowedClass(typeof(Line), true);
            peo.AddAllowedClass(typeof(Polyline), true);
            peo.AddAllowedClass(typeof(Arc), true);
            peo.AddAllowedClass(typeof(Circle), true);
            peo.AddAllowedClass(typeof(Ellipse), true);
            peo.AddAllowedClass(typeof(Spline), true);
            peo.AllowNone = false;

            PromptEntityResult per = _editor.GetEntity(peo);
            if (per.Status != PromptStatus.OK)
            {
                Utils.Logger.Info("用户取消了剖面线选择。");
                return null;
            }

            List<Point3d> vertices = new List<Point3d>();

            // 从数据库中读取实体，按弧长抽稀为脊线顶点（V3.8.0：曲线同样支持）
            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    Entity ent = tr.GetObject(per.ObjectId, OpenMode.ForRead) as Entity;

                    if (ent is Curve curve)
                    {
                        // 直线/多段线(含弧段)/圆弧/圆/椭圆/样条 统一按弧长采样为脊线顶点。
                        // 这样多段线里的弧段不再被压成弦，里程按真实弧长累计。
                        vertices = SampleCurve(curve);
                    }
                    else
                    {
                        Utils.ErrorHandler.ShowWarning("选择的实体不是可采样的曲线（线/多段线/弧/圆/椭圆/样条）。");
                        return null;
                    }

                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Utils.ErrorHandler.HandleException(ex, "读取剖面线实体");
                    tr.Abort();
                    return null;
                }
            }

            // 验证有效性
            if (vertices.Count < 2)
            {
                Utils.ErrorHandler.ShowWarning("剖面线顶点数量不足。");
                return null;
            }

            // 检查总长度
            double totalLen = 0;
            for (int i = 0; i < vertices.Count - 1; i++)
            {
                totalLen += vertices[i].DistanceTo(vertices[i + 1]);
            }

            if (totalLen < Utils.Tolerance.PointEqual)
            {
                Utils.ErrorHandler.ShowWarning("剖面线总长度为0。");
                return null;
            }

            _editor.WriteMessage($"\n已选择剖面线，共 {vertices.Count} 个顶点，总长度 {totalLen:F2} 图面单位。");
            Utils.Logger.Info($"选择已有剖面线，{vertices.Count} 个顶点，长度 {totalLen:F2}");
            return vertices;
        }

        /// <summary>
        /// 在图面上绘制临时剖面线（用于预览）
        /// 绘制完成后由调用者负责删除
        /// </summary>
        /// <param name="vertices">顶点列表</param>
        /// <param name="colorIndex">颜色索引（1=红，2=黄，3=绿...）</param>
        /// <returns>创建的实体ID列表，用于后续删除</returns>
        public List<ObjectId> DrawTempProfileLine(List<Point3d> vertices, int colorIndex = 1)
        {
            List<ObjectId> entityIds = new List<ObjectId>();

            if (vertices == null || vertices.Count < 2)
                return entityIds;

            // V367 / C-P1-3 · 非模态/PaletteSet 改库必须持 DocumentLock。
            using (DocumentLock dl = _doc.LockDocument())
            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord modelSpace = tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;

                    // 创建多段线
                    Polyline pline = new Polyline();
                    pline.SetDatabaseDefaults();
                    pline.ColorIndex = colorIndex;

                    // 尝试加载虚线线型，如果不存在则使用Continuous
                    LinetypeTable ltTable = tr.GetObject(_db.LinetypeTableId, OpenMode.ForRead) as LinetypeTable;
                    if (ltTable.Has("DASHED"))
                    {
                        pline.Linetype = "DASHED";
                    }
                    else if (ltTable.Has("DASHED2"))
                    {
                        pline.Linetype = "DASHED2";
                    }
                    else
                    {
                        // 使用Continuous线型，但设置线型比例为特殊显示
                        pline.Linetype = "Continuous";
                    }

                    for (int i = 0; i < vertices.Count; i++)
                    {
                        pline.AddVertexAt(i, new Point2d(vertices[i].X, vertices[i].Y), 0, 0, 0);
                    }

                    ObjectId plineId = modelSpace.AppendEntity(pline);
                    tr.AddNewlyCreatedDBObject(pline, true);
                    entityIds.Add(plineId);

                    // 绘制端点标记
                    for (int i = 0; i < vertices.Count; i++)
                    {
                        // 起点用圆标记，终点用另一种标记
                        double markerSize = CalculateMarkerSize(vertices[i]) * 0.5;

                        DBPoint ptMarker = new DBPoint(vertices[i]);
                        ptMarker.SetDatabaseDefaults();
                        ptMarker.ColorIndex = colorIndex;
                        // 实际显示点样式由系统变量PDMODE/PDSIZE控制

                        ObjectId ptId = modelSpace.AppendEntity(ptMarker);
                        tr.AddNewlyCreatedDBObject(ptMarker, true);
                        entityIds.Add(ptId);
                    }

                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Utils.ErrorHandler.HandleException(ex, "绘制临时剖面线");
                    tr.Abort();
                }
            }

            return entityIds;
        }

        /// <summary>
        /// 删除临时实体
        /// </summary>
        /// <param name="entityIds">要删除的实体ID列表</param>
        public void EraseTempEntities(List<ObjectId> entityIds)
        {
            if (entityIds == null || entityIds.Count == 0)
                return;

            // V367 / C-P1-3 · 补 DocumentLock，并对单个已删除 id 逐条容错，避免中止整批擦除。
            using (DocumentLock dl = _doc.LockDocument())
            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    foreach (ObjectId id in entityIds)
                    {
                        if (id.IsNull) continue;
                        try
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                            if (ent != null && !ent.IsErased) ent.Erase();
                        }
                        catch (Autodesk.AutoCAD.Runtime.Exception ex)
                        {
                            if (ex.ErrorStatus != Autodesk.AutoCAD.Runtime.ErrorStatus.WasErased)
                                Utils.Logger.Warning($"删除临时实体跳过 Handle={id.Handle}: {ex.ErrorStatus}");
                        }
                    }
                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Utils.Logger.Debug($"删除临时实体失败：{ex.Message}");
                    tr.Abort();
                }
            }
        }

        /// <summary>
        /// 在剖面线端点添加标注文字（起点/终点或编号）
        /// </summary>
        /// <param name="vertices">剖面线顶点列表</param>
        /// <param name="labelPrefix">标注前缀（如"A-"）</param>
        /// <returns>创建的标注实体ID列表</returns>
        public List<ObjectId> AddProfileLineLabels(List<Point3d> vertices, string labelPrefix = "A")
        {
            List<ObjectId> entityIds = new List<ObjectId>();

            if (vertices == null || vertices.Count < 2)
                return entityIds;

            // V367 / C-P1-3 · 与 DrawTempProfileLine / EraseTempEntities 统一补 DocumentLock。
            using (DocumentLock dl = _doc.LockDocument())
            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord modelSpace = tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;

                    double textHeight = CalculateMarkerSize(vertices[0]) * 1.5;

                    for (int i = 0; i < vertices.Count; i++)
                    {
                        string label;
                        if (i == 0)
                        {
                            label = $"{labelPrefix}-起点";
                        }
                        else if (i == vertices.Count - 1)
                        {
                            label = $"{labelPrefix}-终点";
                        }
                        else
                        {
                            label = $"{labelPrefix}-{i + 1}";
                        }

                        Point3d textPos = vertices[i] + new Vector3d(textHeight * 1.5, textHeight * 1.5, 0);

                        DBText text = new DBText();
                        text.SetDatabaseDefaults();
                        text.TextString = label;
                        text.Position = textPos;
                        text.Height = textHeight;
                        text.ColorIndex = 1;
                        text.HorizontalMode = TextHorizontalMode.TextLeft;
                        text.VerticalMode = TextVerticalMode.TextBottom;
                        text.AlignmentPoint = textPos;

                        ObjectId textId = modelSpace.AppendEntity(text);
                        tr.AddNewlyCreatedDBObject(text, true);
                        entityIds.Add(textId);

                        Circle marker = new Circle(vertices[i], Vector3d.ZAxis, textHeight * 0.3);
                        marker.SetDatabaseDefaults();
                        marker.ColorIndex = 1;

                        ObjectId markerId = modelSpace.AppendEntity(marker);
                        tr.AddNewlyCreatedDBObject(marker, true);
                        entityIds.Add(markerId);
                    }

                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Utils.ErrorHandler.HandleException(ex, "添加剖面线标注");
                    tr.Abort();
                }
            }

            Utils.Logger.Info($"已添加剖面线标注，共 {vertices.Count} 个端点。");
            return entityIds;
        }

        /// <summary>
        /// 显示剖面线选择模式菜单
        /// 用户选择剖面线定义方式
        /// </summary>
        /// <returns>选择结果：1=两点直线，2=多点折线，3=选择已有线，0=取消</returns>
        public int ShowProfileModeMenu()
        {
            PromptKeywordOptions pko = new PromptKeywordOptions(
                "\n请选择剖面线定义方式 [两点(2P)/多点(MP)/选择已有(S)] <两点>: ");
            pko.AllowNone = true;

            pko.Keywords.Add("2P", "两点(2P)", "两点(2P)");
            pko.Keywords.Add("MP", "多点(MP)", "多点(MP)");
            pko.Keywords.Add("S", "选择已有(S)", "选择已有(S)");

            PromptResult pr = _editor.GetKeywords(pko);

            switch (pr.Status)
            {
                case PromptStatus.OK:
                    switch (pr.StringResult)
                    {
                        case "2P": return 1;
                        case "MP": return 2;
                        case "S": return 3;
                        default: return 1;
                    }
                case PromptStatus.None:
                    return 1; // 默认两点模式
                case PromptStatus.Cancel:
                    return 0; // 取消
                default:
                    return 0;
            }
        }

        #endregion

        #region 私有方法

        /// <summary>
        /// 计算合适的标记点大小（基于当前视图）
        /// </summary>
        private double CalculateMarkerSize(Point3d point)
        {
            try
            {
                // 获取当前视图大小
                ViewTableRecord view = _editor.GetCurrentView();
                double viewHeight = view.Height;
                // 标记大小为视图高度的1/100
                return viewHeight / 100.0;
            }
            catch
            {
                // 失败则返回默认值
                return 10.0;
            }
        }

        /// <summary>
        /// 把任意曲线按弧长均匀抽稀为脊线顶点（V3.8.0）。直线/多段线(含弧段)/圆弧/圆/椭圆/样条通用。
        /// 步长 = max(0.25 图面单位, 全长/1000)，段数上限 5000；退化或异常时退回首尾顶点。
        /// 抽稀后的顶点交给 SectionData 构建 ProfileSpine，交点里程即按真实弧长累计。
        /// </summary>
        public static List<Point3d> SampleCurve(Curve c)
        {
            bool sampled;
            string reason;
            List<Point3d> pts = SampleCurveStrict(c, out sampled, out reason);
            if (!sampled)
            {
                // V369 / C-P2-3 · 拒绝首尾弦退化：显式计数 + 完整性决策 + 业务异常，
                // 由选线入口的既有异常处理提示用户改用分段直线，流程不得继续出图。
                ScanStats scan = QpRuntime.LastScan;
                if (scan == null)
                {
                    scan = new ScanStats();
                    scan.DocId = CadSectionTool.Commands.SectionToolCommand.ActiveDocId();
                    QpRuntime.LastScan = scan;
                }
                scan.SampleFailureCount++;
                scan.Completeness = CollectionCompleteness.Decide(
                    0, false, true, scan.NestedTruncated, scan.XDataErrorCount, scan.SampleFailureCount);
                string msg = UiNoticeText.ProfileSampleFailed(reason);
                Utils.Logger.Warning(msg);
                throw new InvalidOperationException(msg);
            }
            return pts;
        }

        /// <summary>
        /// V366 / C-P0-3 + C-P2-3 · 按 [StartParam, EndParam] 真实弧长区间采样，
        /// 显式回传 sampled 与失败原因，供调用方拒绝把退化弦当完整脊线。
        /// </summary>
        public static List<Point3d> SampleCurveStrict(Curve c, out bool sampled, out string reason)
        {
            sampled = false;
            reason = "";
            List<Point3d> pts = new List<Point3d>();
            if (c == null)
            {
                reason = "曲线为空";
                return pts;
            }
            try
            {
                double start = c.StartParam;
                double end = c.EndParam;
                // V366 / C-P0-3 · 裁剪曲线 StartParam 可能不为 0；弧长必须按区间 [from, to] 取点。
                double fromDist = c.GetDistanceAtParameter(start);
                double toDist = c.GetDistanceAtParameter(end);
                double from, to;
                if (!CurveArcLengthPolicy.TryRange(fromDist, toDist, out from, out to))
                {
                    reason = "弧长区间无效（from=" +
                        fromDist.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                        ", to=" + toDist.ToString(System.Globalization.CultureInfo.InvariantCulture) + "）";
                    return FallbackEndpoints(c, pts);
                }
                double len = to - from;
                int n = CurveArcLengthPolicy.StepCount(len);

                // V3.41.0 / G-07 · 按真实弧长取点，不用参数均分。
                for (int i = 0; i <= n; i++)
                    pts.Add(c.GetPointAtDist(CurveArcLengthPolicy.DistanceAt(from, to, i, n)));

                sampled = pts.Count >= 2;
                if (!sampled) reason = "采样点不足 2 个";
                return pts;
            }
            catch (System.Exception ex)
            {
                reason = ex.Message;
                Utils.Logger.Debug($"剖面线弧长采样异常：{ex.Message}");
                return FallbackEndpoints(c, pts);
            }
        }

        private static List<Point3d> FallbackEndpoints(Curve c, List<Point3d> pts)
        {
            try
            {
                pts.Clear();
                pts.Add(c.StartPoint);
                pts.Add(c.EndPoint);
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug($"首尾顶点读取亦失败：{ex.Message}");
            }
            return pts;
        }

        #endregion
    }
}
