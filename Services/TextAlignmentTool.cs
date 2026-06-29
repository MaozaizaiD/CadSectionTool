using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Services
{
    /// <summary>
    /// 文字排版辅助工具
    /// 提供文字水平对齐和垂直对齐功能
    /// </summary>
    public class TextAlignmentTool
    {
        /// <summary>
        /// 水平对齐方式
        /// </summary>
        public enum HorizontalAlign
        {
            Left,   // 左对齐
            Center, // 居中
            Right   // 右对齐
        }

        /// <summary>
        /// 垂直对齐方式
        /// </summary>
        public enum VerticalAlign
        {
            Top,    // 顶部对齐
            Middle, // 居中
            Bottom  // 底部对齐
        }

        /// <summary>
        /// 水平对齐选定的文字
        /// </summary>
        /// <param name="doc">CAD文档</param>
        /// <param name="align">对齐方式</param>
        /// <returns>成功对齐的文字数量</returns>
        public static int AlignHorizontally(Document doc, HorizontalAlign align)
        {
            if (doc == null) return 0;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            // 1. 选择文字
            PromptSelectionOptions pso = new PromptSelectionOptions();
            pso.MessageForAdding = "\n请选择要对齐的文字（支持单行文字、多行文字）：";
            pso.AllowDuplicates = false;

            TypedValue[] filter = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Operator, "<or"),
                new TypedValue((int)DxfCode.Start, "TEXT"),
                new TypedValue((int)DxfCode.Start, "MTEXT"),
                new TypedValue((int)DxfCode.Operator, "or>")
            };

            SelectionFilter sf = new SelectionFilter(filter);
            PromptSelectionResult psr = ed.GetSelection(pso, sf);

            if (psr.Status != PromptStatus.OK || psr.Value.Count == 0)
                return 0;

            int count = 0;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    // 2. 获取所有文字的位置和范围
                    List<DBText> dbTexts = new List<DBText>();
                    List<MText> mtexts = new List<MText>();
                    double minX = double.MaxValue;
                    double maxX = double.MinValue;
                    double refY = 0; // 基准Y坐标（第一个文字的Y）

                    foreach (SelectedObject so in psr.Value)
                    {
                        Entity ent = tr.GetObject(so.ObjectId, OpenMode.ForWrite) as Entity;
                        if (ent == null) continue;

                        if (ent is DBText)
                        {
                            DBText txt = ent as DBText;
                            dbTexts.Add(txt);

                            // 获取文字边界
                            Extents3d ext = txt.GeometricExtents;
                            if (ext.MinPoint.X < minX) minX = ext.MinPoint.X;
                            if (ext.MaxPoint.X > maxX) maxX = ext.MaxPoint.X;

                            if (count == 0) refY = txt.Position.Y;
                            count++;
                        }
                        else if (ent is MText)
                        {
                            MText mtxt = ent as MText;
                            mtexts.Add(mtxt);

                            Extents3d ext = mtxt.GeometricExtents;
                            if (ext.MinPoint.X < minX) minX = ext.MinPoint.X;
                            if (ext.MaxPoint.X > maxX) maxX = ext.MaxPoint.X;

                            if (count == 0) refY = mtxt.Location.Y;
                            count++;
                        }
                    }

                    if (count == 0) return 0;

                    // 3. 对齐计算
                    double targetX = 0;
                    switch (align)
                    {
                        case HorizontalAlign.Left:
                            targetX = minX;
                            break;
                        case HorizontalAlign.Center:
                            targetX = (minX + maxX) / 2.0;
                            break;
                        case HorizontalAlign.Right:
                            targetX = maxX;
                            break;
                    }

                    // 4. 执行对齐
                    foreach (DBText txt in dbTexts)
                    {
                        Extents3d ext = txt.GeometricExtents;
                        double delta = 0;

                        switch (align)
                        {
                            case HorizontalAlign.Left:
                                delta = targetX - ext.MinPoint.X;
                                break;
                            case HorizontalAlign.Center:
                                double center = (ext.MinPoint.X + ext.MaxPoint.X) / 2.0;
                                delta = targetX - center;
                                break;
                            case HorizontalAlign.Right:
                                delta = targetX - ext.MaxPoint.X;
                                break;
                        }

                        if (Math.Abs(delta) > 0.0001)
                        {
                            txt.Position = new Point3d(
                                txt.Position.X + delta,
                                txt.Position.Y,
                                txt.Position.Z);
                        }
                    }

                    foreach (MText mtxt in mtexts)
                    {
                        Extents3d ext = mtxt.GeometricExtents;
                        double delta = 0;

                        switch (align)
                        {
                            case HorizontalAlign.Left:
                                delta = targetX - ext.MinPoint.X;
                                break;
                            case HorizontalAlign.Center:
                                double center = (ext.MinPoint.X + ext.MaxPoint.X) / 2.0;
                                delta = targetX - center;
                                break;
                            case HorizontalAlign.Right:
                                delta = targetX - ext.MaxPoint.X;
                                break;
                        }

                        if (Math.Abs(delta) > 0.0001)
                        {
                            mtxt.Location = new Point3d(
                                mtxt.Location.X + delta,
                                mtxt.Location.Y,
                                mtxt.Location.Z);
                        }
                    }

                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Utils.Logger.Error($"文字对齐失败：{ex.Message}", ex);
                    return 0;
                }
            }

            return count;
        }

        /// <summary>
        /// 垂直对齐选定的文字
        /// </summary>
        public static int AlignVertically(Document doc, VerticalAlign align)
        {
            if (doc == null) return 0;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            // 1. 选择文字
            PromptSelectionOptions pso = new PromptSelectionOptions();
            pso.MessageForAdding = "\n请选择要对齐的文字：";
            pso.AllowDuplicates = false;

            TypedValue[] filter = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Operator, "<or"),
                new TypedValue((int)DxfCode.Start, "TEXT"),
                new TypedValue((int)DxfCode.Start, "MTEXT"),
                new TypedValue((int)DxfCode.Operator, "or>")
            };

            SelectionFilter sf = new SelectionFilter(filter);
            PromptSelectionResult psr = ed.GetSelection(pso, sf);

            if (psr.Status != PromptStatus.OK || psr.Value.Count == 0)
                return 0;

            int count = 0;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    List<DBText> dbTexts = new List<DBText>();
                    List<MText> mtexts = new List<MText>();
                    double minY = double.MaxValue;
                    double maxY = double.MinValue;

                    foreach (SelectedObject so in psr.Value)
                    {
                        Entity ent = tr.GetObject(so.ObjectId, OpenMode.ForWrite) as Entity;
                        if (ent == null) continue;

                        if (ent is DBText)
                        {
                            DBText txt = ent as DBText;
                            dbTexts.Add(txt);
                            Extents3d ext = txt.GeometricExtents;
                            if (ext.MinPoint.Y < minY) minY = ext.MinPoint.Y;
                            if (ext.MaxPoint.Y > maxY) maxY = ext.MaxPoint.Y;
                            count++;
                        }
                        else if (ent is MText)
                        {
                            MText mtxt = ent as MText;
                            mtexts.Add(mtxt);
                            Extents3d ext = mtxt.GeometricExtents;
                            if (ext.MinPoint.Y < minY) minY = ext.MinPoint.Y;
                            if (ext.MaxPoint.Y > maxY) maxY = ext.MaxPoint.Y;
                            count++;
                        }
                    }

                    if (count == 0) return 0;

                    double targetY = 0;
                    switch (align)
                    {
                        case VerticalAlign.Bottom:
                            targetY = minY;
                            break;
                        case VerticalAlign.Middle:
                            targetY = (minY + maxY) / 2.0;
                            break;
                        case VerticalAlign.Top:
                            targetY = maxY;
                            break;
                    }

                    // 执行对齐
                    foreach (DBText txt in dbTexts)
                    {
                        Extents3d ext = txt.GeometricExtents;
                        double delta = 0;

                        switch (align)
                        {
                            case VerticalAlign.Bottom:
                                delta = targetY - ext.MinPoint.Y;
                                break;
                            case VerticalAlign.Middle:
                                double center = (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0;
                                delta = targetY - center;
                                break;
                            case VerticalAlign.Top:
                                delta = targetY - ext.MaxPoint.Y;
                                break;
                        }

                        if (Math.Abs(delta) > 0.0001)
                        {
                            txt.Position = new Point3d(
                                txt.Position.X,
                                txt.Position.Y + delta,
                                txt.Position.Z);
                        }
                    }

                    foreach (MText mtxt in mtexts)
                    {
                        Extents3d ext = mtxt.GeometricExtents;
                        double delta = 0;

                        switch (align)
                        {
                            case VerticalAlign.Bottom:
                                delta = targetY - ext.MinPoint.Y;
                                break;
                            case VerticalAlign.Middle:
                                double center = (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0;
                                delta = targetY - center;
                                break;
                            case VerticalAlign.Top:
                                delta = targetY - ext.MaxPoint.Y;
                                break;
                        }

                        if (Math.Abs(delta) > 0.0001)
                        {
                            mtxt.Location = new Point3d(
                                mtxt.Location.X,
                                mtxt.Location.Y + delta,
                                mtxt.Location.Z);
                        }
                    }

                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Utils.Logger.Error($"文字对齐失败：{ex.Message}", ex);
                    return 0;
                }
            }

            return count;
        }
    }
}
