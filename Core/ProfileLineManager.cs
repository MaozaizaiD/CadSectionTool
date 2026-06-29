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
            PromptPointOptions ppoStart = new PromptPointOptions("\n请指定剖面线起点: ");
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
            PromptPointOptions ppoFirst = new PromptPointOptions("\n请指定剖面线起点: ");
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
                            Utils.ErrorHandler.ShowWarning("至少需要2个点才能定义剖面线。");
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
            // 提示选择实体
            PromptEntityOptions peo = new PromptEntityOptions("\n请选择作为剖面线的直线或多段线: ");
            peo.SetRejectMessage("\n请选择直线(Line)或多段线(Polyline)！");
            peo.AddAllowedClass(typeof(Line), true);
            peo.AddAllowedClass(typeof(Polyline), true);
            peo.AllowNone = false;

            PromptEntityResult per = _editor.GetEntity(peo);
            if (per.Status != PromptStatus.OK)
            {
                Utils.Logger.Info("用户取消了剖面线选择。");
                return null;
            }

            List<Point3d> vertices = new List<Point3d>();

            // 从数据库中读取实体，提取顶点
            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    Entity ent = tr.GetObject(per.ObjectId, OpenMode.ForRead) as Entity;

                    if (ent is Line line)
                    {
                        // 直线：两个端点
                        vertices.Add(line.StartPoint);
                        vertices.Add(line.EndPoint);
                    }
                    else if (ent is Polyline pline)
                    {
                        // 多段线：提取所有顶点
                        for (int i = 0; i < pline.NumberOfVertices; i++)
                        {
                            Point3d pt = pline.GetPoint3dAt(i);
                            vertices.Add(pt);
                        }

                        // 如果是闭合的，且最后一点和第一点重合，不额外添加
                        // （闭合多段线的NumberOfVertices已包含闭合点，通常不需要处理）
                    }
                    else
                    {
                        Utils.ErrorHandler.ShowWarning("选择的实体不是直线或多段线。");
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
                    pline.Linetype = "DASHED"; // 虚线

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

            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    foreach (ObjectId id in entityIds)
                    {
                        if (!id.IsNull)
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                            if (ent != null)
                            {
                                ent.Erase();
                            }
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
        /// 显示剖面线选择模式菜单
        /// 用户选择剖面线定义方式
        /// </summary>
        /// <returns>选择结果：1=两点直线，2=多点折线，3=选择已有线，0=取消</returns>
        public int ShowProfileModeMenu()
        {
            PromptKeywordOptions pko = new PromptKeywordOptions(
                "\n请选择剖面线定义方式 [两点(2P)/多点(MP)/选择已有(S)] <两点>: ");
            pko.AllowNone = true;

            pko.Keywords.Add("两点");
            pko.Keywords.Add("多点");
            pko.Keywords.Add("选择");

            PromptResult pr = _editor.GetKeywords(pko);

            switch (pr.Status)
            {
                case PromptStatus.OK:
                    switch (pr.StringResult)
                    {
                        case "两点": return 1;
                        case "多点": return 2;
                        case "选择": return 3;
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

        #endregion
    }
}
