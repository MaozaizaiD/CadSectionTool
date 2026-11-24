using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;
using CadSectionTool.Models;
using CadSectionTool.Utils;

namespace CadSectionTool.Services
{
    /// <summary>
    /// 定稿版唯一业务流水线：剖面线顶点提取 → 等高线扫描 → 交点计算 → 会话保存 → 成图。
    /// 该类不引用 WinForms，也不做 Editor 交互；所有命令与界面都复用这一条链，
    /// 消除此前 VBA 移植链与原生 Core 链并存、同一流程被复制 5 处的问题。
    /// </summary>
    public static class ProfileWorkflow
    {
        /// <summary>
        /// 从实体提取剖面线顶点。直线/多段线取原生顶点，曲线按采样点数离散。
        /// 返回 false 时 error 是可直接显示给用户的中文说明。
        /// </summary>
        public static bool ExtractVertices(Database db, ObjectId id, int sampleCount,
            out List<Point3d> vertices, out string error)
        {
            vertices = new List<Point3d>();
            error = string.Empty;
            if (db == null || id == ObjectId.Null)
            {
                error = "剖面线实体无效。";
                return false;
            }

            int sample = Math.Max(2, sampleCount);
            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null)
                    {
                        error = "无法读取剖面线实体。";
                        return false;
                    }

                    if (ent is Line line)
                    {
                        vertices.Add(line.StartPoint);
                        vertices.Add(line.EndPoint);
                    }
                    else if (ent is Polyline pl)
                    {
                        for (int i = 0; i < pl.NumberOfVertices; i++)
                            vertices.Add(pl.GetPoint3dAt(i));
                    }
                    else if (ent is Polyline2d pl2d)
                    {
                        foreach (ObjectId vId in pl2d)
                        {
                            Vertex2d v = tr.GetObject(vId, OpenMode.ForRead) as Vertex2d;
                            if (v != null) vertices.Add(v.Position);
                        }
                    }
                    else if (ent is Polyline3d pl3d)
                    {
                        foreach (ObjectId vId in pl3d)
                        {
                            PolylineVertex3d v = tr.GetObject(vId, OpenMode.ForRead) as PolylineVertex3d;
                            if (v != null) vertices.Add(v.Position);
                        }
                    }
                    else if (ent is Arc arc)
                    {
                        int n = Math.Max(2, sample);
                        double start = arc.StartAngle;
                        double delta = arc.EndAngle - start;
                        if (delta <= 0) delta += Math.PI * 2;
                        for (int i = 0; i < n; i++)
                        {
                            double ang = start + delta * i / (n - 1);
                            vertices.Add(new Point3d(
                                arc.Center.X + arc.Radius * Math.Cos(ang),
                                arc.Center.Y + arc.Radius * Math.Sin(ang),
                                arc.Center.Z));
                        }
                    }
                    else if (ent is Circle circle)
                    {
                        int n = Math.Max(4, sample);
                        for (int i = 0; i < n; i++)
                        {
                            double ang = 2 * Math.PI * i / n;
                            vertices.Add(new Point3d(
                                circle.Center.X + circle.Radius * Math.Cos(ang),
                                circle.Center.Y + circle.Radius * Math.Sin(ang),
                                circle.Center.Z));
                        }
                    }
                    else if (ent is Curve curve)
                    {
                        int n = Math.Max(4, sample);
                        double p0 = curve.StartParam;
                        double p1 = curve.EndParam;
                        if (!double.IsNaN(p0) && !double.IsNaN(p1) && p1 > p0)
                        {
                            for (int i = 0; i < n; i++)
                            {
                                double p = p0 + (p1 - p0) * i / (n - 1);
                                try { vertices.Add(curve.GetPointAtParameter(p)); }
                                catch (System.Exception ex) { Logger.Warning("曲线采样点跳过：" + ex.Message); }
                            }
                        }
                    }

                    tr.Commit();
                }
            }
            catch (System.Exception ex)
            {
                Logger.Error("提取剖面线顶点失败", ex);
                error = "读取剖面线失败：" + ex.Message;
                return false;
            }

            if (vertices.Count < 2)
            {
                error = "剖面线顶点不足 2 个，无法生成剖面。";
                return false;
            }
            return true;
        }

        /// <summary>
        /// 唯一采集流程：构造剖面数据 → 按设置计算扫描范围 → 扫描等高线 →
        /// 计算交点 → 写入文档会话。任何失败都返回可直接显示的中文说明。
        /// </summary>
        public static bool Compute(Document doc, List<Point3d> vertices,
            out SectionData data, out string error)
        {
            data = null;
            error = string.Empty;
            if (doc == null || vertices == null || vertices.Count < 2)
            {
                error = "没有有效的剖面线（至少需要 2 个顶点）。";
                return false;
            }

            try
            {
                SectionData section = new SectionData(vertices);
                ProfileStyleSettings s = SettingsService.Instance.Current;
                double buffer = s.BufferAsPercent
                    ? (s.BufferPercent / 100.0) * section.TotalLength
                    : s.ScanBufferUnits;
                Extents3d scanExt = GeometryHelper.GetExtents(vertices, buffer);

                ContourScanner scanner = new ContourScanner(doc.Database);
                scanner.IgnoreZeroElevation = true;

                List<ContourInfo> contours;
                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    contours = scanner.ScanInExtents(scanExt);
                    tr.Commit();
                }

                if (contours == null || contours.Count == 0)
                {
                    error = "未找到带高程的有效等高线。请检查等高线 Z 值或高程文字图层。";
                    return false;
                }

                IntersectionCalculator calc = new IntersectionCalculator();
                calc.RemoveZeroElevation = true;
                calc.MaxIntersectionCount = 10000;
                List<SectionPoint> points = calc.Calculate(section, contours);
                section.ClearPoints();
                section.AddPoints(points);

                if (section.PointCount < 2)
                {
                    error = "有效交点不足 2 个，无法生成剖面。";
                    return false;
                }

                ProfileSession.Save(doc, section);
                data = section;
                return true;
            }
            catch (System.Exception ex)
            {
                Logger.Error("剖面数据采集失败", ex);
                error = "剖面数据采集失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 唯一成图流程：从会话取当前剖面数据，在事务中由 ProfileGenerator 绘制并提交。
        /// </summary>
        public static bool Draw(Document doc, Point3d insertPt, out string message)
        {
            message = string.Empty;
            if (doc == null)
            {
                message = "未检测到活动文档。";
                return false;
            }

            try
            {
                SectionData current = ProfileSession.Get(doc);
                if (current == null || current.PointCount < 2)
                {
                    message = "当前没有有效的剖面数据（交点不足），请先用 QP / QPM 采集。";
                    return false;
                }

                Database db = doc.Database;
                ProfileStyleSettings settings = SettingsService.Instance.Current;
                ProfileGenerator generator = new ProfileGenerator(db, current, settings, insertPt);

                bool success = TransactionHelper.ExecuteInTransaction(db, (tr, database) =>
                {
                    generator.Generate(tr);
                    return true;
                });

                message = success
                    ? "剖面图生成成功，共 " + current.PointCount + " 个交点。"
                    : "剖面图生成失败，事务已回滚。";
                return success;
            }
            catch (System.Exception ex)
            {
                Logger.Error("生成剖面图失败", ex);
                message = "生成剖面图异常：" + ex.Message;
                return false;
            }
        }
    }
}
