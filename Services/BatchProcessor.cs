using System;
using System.Collections.Generic;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;
using CadSectionTool.Models;
using CadSectionTool.Commands;
using CadSectionTool.Services;

namespace CadSectionTool.Services
{
    public static class BatchProcessor
    {
        /// <summary>
        /// 按图层批量查找非空 Polyline/Line 等，并依次生成剖面图，水平偏移用于排列输出图
        /// 返回是否全部成功以及报告文本
        /// </summary>
        public static bool ProcessLayerProfiles(Document doc, string sourceLayer, double horizontalOffset, out string report)
        {
            return ProcessLayerProfiles(doc, sourceLayer, horizontalOffset, out report, null);
        }

        public static bool ProcessLayerProfiles(Document doc, string sourceLayer, double horizontalOffset, out string report, Action<int,string> progressCallback)
        {
            report = string.Empty;
            if (doc == null) { report = "未检测到活动文档。"; return false; }

            Database db = doc.Database;
            List<List<Point3d>> profiles = new List<List<Point3d>>();

            try
            {
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                    foreach (ObjectId id in ms)
                    {
                        try
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;
                            if (!string.IsNullOrEmpty(sourceLayer) && !string.Equals(ent.Layer, sourceLayer, StringComparison.OrdinalIgnoreCase)) continue;

                            List<Point3d> verts = null;
                            if (ent is Polyline pl)
                            {
                                verts = new List<Point3d>();
                                for (int i = 0; i < pl.NumberOfVertices; i++) verts.Add(pl.GetPoint3dAt(i));
                            }
                            else if (ent is Polyline3d pl3d)
                            {
                                verts = new List<Point3d>();
                                foreach (ObjectId vid in pl3d)
                                {
                                    var v = tr.GetObject(vid, OpenMode.ForRead) as PolylineVertex3d;
                                    if (v != null) verts.Add(v.Position);
                                }
                            }
                            else if (ent is Line ln)
                            {
                                verts = new List<Point3d> { ln.StartPoint, ln.EndPoint };
                            }

                            if (verts != null && verts.Count >= 2)
                            {
                                profiles.Add(verts);
                            }
                        }
                        catch { }
                    }

                    tr.Commit();
                }

                if (profiles.Count == 0) { report = "未找到符合条件的剖面线。"; return false; }

                // Generate profiles sequentially with offset
                int idx = 0;
                StringBuilder sb = new StringBuilder();
                int total = profiles.Count;
                foreach (var verts in profiles)
                {
                    if (progressCallback != null)
                        progressCallback(idx, $"开始处理第 {idx+1}/{total} 条");

                    idx++;
                    SectionData sd = new SectionData(verts);

                    // scan
                    double buf = SettingsService.Instance.Current.ScanBufferUnits;
                    if (SettingsService.Instance.Current.BufferAsPercent)
                        buf = (SettingsService.Instance.Current.BufferPercent / 100.0) * sd.TotalLength;

                    Extents3d scanExt = CadSectionTool.Utils.GeometryHelper.GetExtents(verts, buf);
                    ContourScanner scanner = new ContourScanner(db);
                    scanner.IgnoreZeroElevation = true;
                    var contours = scanner.ScanInExtents(scanExt);

                    IntersectionCalculator calc = new IntersectionCalculator();
                    calc.RemoveZeroElevation = true;
                    calc.MaxIntersectionCount = 10000;

                    var pts = calc.Calculate(sd, contours);
                    sd.ClearPoints();
                    sd.AddPoints(pts);

                    if (sd.PointCount < 2)
                    {
                        sb.AppendLine($"第{idx}条：交点不足，跳过。");
                        if (progressCallback != null)
                            progressCallback(idx, $"第{idx}条 交点不足，跳过");
                        continue;
                    }

                    // determine insert point: arrange along X by offset
                    Point3d insert = new Point3d(idx * horizontalOffset, 0, 0);

                    // save and generate
                    SectionToolCommand.SaveCurrentSectionData(doc, sd);
                    bool ok = false;
                    using (DocumentLock dl = doc.LockDocument())
                    {
                        ok = SectionToolCommand.GenerateProfileDirect(doc, insert, out string msg);
                        sb.AppendLine($"第{idx}条：{(ok ? "成功" : "失败 - " + msg)}");
                    }

                    if (progressCallback != null)
                        progressCallback(idx, $"第{idx}条 处理完成：{(ok?"成功":"失败")}");
                }

                report = "批量处理完成。\n" + sb.ToString();
                return true;
            }
            catch (Exception ex)
            {
                report = "批量处理异常：" + ex.Message;
                return false;
            }
        }
    }
}
