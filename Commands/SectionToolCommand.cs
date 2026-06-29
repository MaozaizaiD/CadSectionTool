using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Colors;
using CadSectionTool.Core;
using CadSectionTool.Models;

// 命令类所在命名空间
namespace CadSectionTool.Commands
{
    /// <summary>
    /// 剖面工具主命令类
    /// 包含所有用户可调用的CAD命令入口
    /// </summary>
    public class SectionToolCommand
    {
        /// <summary>
        /// 主命令：SectionTool
        /// 启动剖面工具，显示欢迎信息
        /// </summary>
        [CommandMethod("SectionTool", CommandFlags.Modal)]
        public void SectionToolMain()
        {
            // 获取当前文档和编辑器
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;

            try
            {
                // 输出欢迎信息到命令行
                ed.WriteMessage("\n========================================");
                ed.WriteMessage("\n    CAD剖面工具 v1.0 已加载");
                ed.WriteMessage("\n========================================");
                ed.WriteMessage("\n");
                ed.WriteMessage("\n 功能列表：");
                ed.WriteMessage("\n   QP  - 快速切剖面（两点直线）");
                ed.WriteMessage("\n   QPM - 多段线剖面（折线）");
                ed.WriteMessage("\n   QPS - 剖面设置");
                ed.WriteMessage("\n   QPREV - 反向当前剖面");
                ed.WriteMessage("\n");
                ed.WriteMessage("\n 输入命令或点击菜单开始使用。");
                ed.WriteMessage("\n========================================\n");
            }
            catch (System.Exception ex)
            {
                // 统一错误处理
                Utils.ErrorHandler.HandleException(ex, "SectionTool主命令");
            }
        }

        /// <summary>
        /// 命令：QP（QuickProfile）
        /// 快速切剖面 - 两点直线剖面
        /// 这是MVP阶段的主入口命令
        /// </summary>
        [CommandMethod("QP", CommandFlags.Modal)]
        public void QuickProfile()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            try
            {
                ed.WriteMessage("\n[剖面工具] ===== 快速切剖面（两点直线） =====");

                // 创建剖面线管理器
                ProfileLineManager lineMgr = new ProfileLineManager(doc);

                // 显示模式选择菜单
                int mode = lineMgr.ShowProfileModeMenu();
                if (mode == 0)
                {
                    ed.WriteMessage("\n[剖面工具] 已取消。");
                    return;
                }

                List<Point3d> vertices = null;

                switch (mode)
                {
                    case 1: // 两点直线
                        vertices = lineMgr.PickTwoPoints();
                        break;
                    case 2: // 多点折线
                        vertices = lineMgr.PickPolyline();
                        break;
                    case 3: // 选择已有线
                        vertices = lineMgr.SelectExisting();
                        break;
                }

                if (vertices == null || vertices.Count < 2)
                {
                    ed.WriteMessage("\n[剖面工具] 剖面线定义失败或已取消。");
                    return;
                }

                // 创建剖面数据对象
                SectionData sectionData = new SectionData(vertices);

                // 输出剖面信息
                ed.WriteMessage($"\n[剖面工具] 剖面线已定义：");
                ed.WriteMessage($"\n       顶点数：{sectionData.ProfileVertices.Count}");
                ed.WriteMessage($"\n       线段数：{sectionData.SegmentCount}");
                ed.WriteMessage($"\n       总长度：{sectionData.TotalLength:F2} 图面单位");

                // 显示剖面方向
                if (sectionData.SegmentCount >= 1)
                {
                    string direction = Utils.GeometryHelper.GetDirectionDescription(
                        sectionData.Segments[0].StartPoint,
                        sectionData.Segments[sectionData.SegmentCount - 1].EndPoint);
                    ed.WriteMessage($"\n       剖面方向：{direction}");
                }

                // 在图面上绘制临时剖面线（红色虚线）
                List<ObjectId> tempEntities = lineMgr.DrawTempProfileLine(vertices, 1);

                // 询问用户是否确认，或反向，或取消
                PromptKeywordOptions pkoConfirm = new PromptKeywordOptions(
                    "\n剖面线预览中... [确认(Y)/反向(R)/取消(N)] <确认>: ");
                pkoConfirm.AllowNone = true;
                pkoConfirm.Keywords.Add("是", "确认(Y)", "确认(Y)", false, true);
                pkoConfirm.Keywords.Add("反向", "反向(R)", "反向(R)", false, false);
                pkoConfirm.Keywords.Add("否", "取消(N)", "取消(N)", false, false);

                bool confirmed = false;
                while (true)
                {
                    PromptResult pr = ed.GetKeywords(pkoConfirm);

                    if (pr.Status == PromptStatus.None || pr.Status == PromptStatus.OK)
                    {
                        if (pr.StringResult == "是" || pr.Status == PromptStatus.None)
                        {
                            confirmed = true;
                            break;
                        }
                        else if (pr.StringResult == "反向")
                        {
                            // 反转剖面
                            sectionData.Reverse();
                            // 重新绘制临时线
                            lineMgr.EraseTempEntities(tempEntities);
                            tempEntities = lineMgr.DrawTempProfileLine(sectionData.ProfileVertices, 1);
                            ed.WriteMessage("\n[剖面工具] 剖面方向已反转。");
                            continue;
                        }
                        else if (pr.StringResult == "否")
                        {
                            confirmed = false;
                            break;
                        }
                    }
                    else if (pr.Status == PromptStatus.Cancel)
                    {
                        confirmed = false;
                        break;
                    }
                }

                // 清理临时实体
                lineMgr.EraseTempEntities(tempEntities);

                if (!confirmed)
                {
                    ed.WriteMessage("\n[剖面工具] 已取消。");
                    return;
                }

                // 将剖面数据保存到文档扩展数据（供后续命令使用）
                SaveCurrentSectionData(doc, sectionData);

                // ============ 第3轮：数据自动采集 ============
                ed.WriteMessage("\n[剖面工具] 开始扫描等高线...");

                // 1. 创建等高线扫描器
                ContourScanner scanner = new ContourScanner(db);
                // 暂时扫描所有图层（后续可配置）
                // scanner.ContourLayers.AddRange(new[] { "等高线", "GCDX" });
                scanner.IgnoreZeroElevation = true;

                // 计算剖面线范围（加缓冲）
                Extents3d profileExtents = Utils.GeometryHelper.GetExtents(
                    sectionData.ProfileVertices,
                    Utils.Tolerance.SpatialFilterBuffer);

                // 2. 扫描等高线
                List<ContourInfo> contours = scanner.ScanInExtents(profileExtents);

                ed.WriteMessage($"\n[剖面工具] 扫描完成：");
                ed.WriteMessage($"\n       扫描到曲线：{scanner.TotalScannedCount} 条");
                ed.WriteMessage($"\n       有效等高线：{scanner.ValidCount} 条");
                ed.WriteMessage($"\n       无高程曲线：{scanner.NoElevationCount} 条");

                if (scanner.ValidCount == 0)
                {
                    ed.WriteMessage("\n[剖面工具] 错误：未找到有效的等高线（带高程的曲线）。");
                    ed.WriteMessage("\n       请检查：");
                    ed.WriteMessage("\n       1. 等高线是否有Z值（Elevation）");
                    ed.WriteMessage("\n       2. 等高线图层名是否正确");
                    ed.WriteMessage("\n       3. 剖面线是否穿过等高线区域");
                    return;
                }

                // 3. 计算交点
                ed.WriteMessage("\n[剖面工具] 正在计算交点...");

                IntersectionCalculator calc = new IntersectionCalculator();
                calc.RemoveZeroElevation = true;
                calc.MaxIntersectionCount = 10000;

                List<SectionPoint> points = calc.Calculate(sectionData, contours);

                // 4. 将交点添加到剖面数据
                sectionData.ClearPoints();
                sectionData.AddPoints(points);

                ed.WriteMessage($"\n[剖面工具] 交点计算完成：");
                ed.WriteMessage($"\n       有效交点：{sectionData.PointCount} 个");
                ed.WriteMessage($"\n       最低高程：{sectionData.MinElevation:F2}");
                ed.WriteMessage($"\n       最高高程：{sectionData.MaxElevation:F2}");
                ed.WriteMessage($"\n       平均高程：{sectionData.AverageElevation:F2}");

                if (sectionData.PointCount < 2)
                {
                    ed.WriteMessage("\n[剖面工具] 错误：有效交点不足2个，无法生成剖面图。");
                    ed.WriteMessage("\n       可能原因：剖面线未穿过等高线，或等高线高程为0。");
                    return;
                }

                // 5. 输出前10个交点供查看
                ed.WriteMessage("\n[剖面工具] 前10个交点预览：");
                int displayCount = Math.Min(10, sectionData.PointCount);
                for (int i = 0; i < displayCount; i++)
                {
                    SectionPoint p = sectionData.Points[i];
                    ed.WriteMessage(
                        $"\n   {p.Index,3}. 里程={p.Distance,10:F2}  " +
                        $"高程={p.Elevation,8:F2}  " +
                        $"图层={p.ContourLayer}");
                }
                if (sectionData.PointCount > 10)
                {
                    ed.WriteMessage($"\n   ... 共 {sectionData.PointCount} 个交点");
                }

                // 保存更新后的数据
                SaveCurrentSectionData(doc, sectionData);

                ed.WriteMessage("\n[剖面工具] ==================================");
                ed.WriteMessage("\n[剖面工具] 数据采集完成！");
                ed.WriteMessage("\n[剖面工具] 下一步：数据编辑（开发中...）");
                ed.WriteMessage("\n[剖面工具] 可用 QPEDIT 命令编辑交点数据");
                ed.WriteMessage("\n[剖面工具] 可用 QPGEN 命令生成剖面图");
                ed.WriteMessage("\n[剖面工具] ==================================\n");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QP快速剖面");
            }
        }

        /// <summary>
        /// 命令：QPM（QuickProfileMulti）
        /// 多段线剖面 - 支持折线剖面
        /// 与QP类似，但默认进入多点折线模式
        /// </summary>
        [CommandMethod("QPM", CommandFlags.Modal)]
        public void QuickProfileMulti()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;

            try
            {
                ed.WriteMessage("\n[剖面工具] ===== 多段线剖面 =====");

                ProfileLineManager lineMgr = new ProfileLineManager(doc);

                // 默认进入多点折线模式
                List<Point3d> vertices = lineMgr.PickPolyline();

                if (vertices == null || vertices.Count < 2)
                {
                    ed.WriteMessage("\n[剖面工具] 剖面线定义失败或已取消。");
                    return;
                }

                SectionData sectionData = new SectionData(vertices);

                ed.WriteMessage($"\n[剖面工具] 折线剖面已定义：");
                ed.WriteMessage($"\n       顶点数：{sectionData.ProfileVertices.Count}");
                ed.WriteMessage($"\n       线段数：{sectionData.SegmentCount}");
                ed.WriteMessage($"\n       总长度：{sectionData.TotalLength:F2} 图面单位");

                // 绘制临时预览线
                List<ObjectId> tempEntities = lineMgr.DrawTempProfileLine(vertices, 2); // 黄色

                PromptKeywordOptions pko = new PromptKeywordOptions(
                    "\n确认剖面线？[是(Y)/反向(R)/否(N)] <是>: ");
                pko.AllowNone = true;
                pko.Keywords.Add("是", "是(Y)", "是(Y)", false, true);
                pko.Keywords.Add("反向", "反向(R)", "反向(R)", false, false);
                pko.Keywords.Add("否", "否(N)", "否(N)", false, false);

                bool confirmed = false;
                while (true)
                {
                    PromptResult pr = ed.GetKeywords(pko);
                    if (pr.Status == PromptStatus.None || pr.StringResult == "是")
                    {
                        confirmed = true;
                        break;
                    }
                    else if (pr.StringResult == "反向")
                    {
                        sectionData.Reverse();
                        lineMgr.EraseTempEntities(tempEntities);
                        tempEntities = lineMgr.DrawTempProfileLine(sectionData.ProfileVertices, 2);
                        ed.WriteMessage("\n[剖面工具] 剖面方向已反转。");
                        continue;
                    }
                    else
                    {
                        confirmed = false;
                        break;
                    }
                }

                lineMgr.EraseTempEntities(tempEntities);

                if (confirmed)
                {
                    SaveCurrentSectionData(doc, sectionData);
                    ed.WriteMessage("\n[剖面工具] 多段线剖面定义完成！");
                }
                else
                {
                    ed.WriteMessage("\n[剖面工具] 已取消。");
                }
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPM多段线剖面");
            }
        }

        /// <summary>
        /// 命令：QPREV（QuickProfileReverse）
        /// 反转当前剖面的方向
        /// </summary>
        [CommandMethod("QPREV", CommandFlags.Modal)]
        public void ReverseProfile()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有定义剖面线，请先用 QP 或 QPM 命令定义。");
                    return;
                }

                currentData.Reverse();
                SaveCurrentSectionData(doc, currentData);

                ed.WriteMessage($"\n[剖面工具] 剖面方向已反转。");
                ed.WriteMessage($"\n       原起点现变为终点，终点变为起点。");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPREV剖面反向");
            }
        }

        /// <summary>
        /// 命令：QPEDIT（QuickProfileEditor）
        /// 打开交点数据编辑窗口
        /// </summary>
        [CommandMethod("QPEDIT", CommandFlags.Modal)]
        public void EditProfileData()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有剖面数据，请先用 QP 命令生成。");
                    return;
                }

                if (currentData.PointCount == 0)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有交点数据，无法编辑。");
                    return;
                }

                ed.WriteMessage("\n[剖面工具] 打开数据编辑窗口...");

                // 使用模态对话框显示编辑窗口
                // 注意：AutoCAD插件中ShowDialog会阻塞CAD，这是预期行为
                using (UI.ProfileDataEditorForm dlg = new UI.ProfileDataEditorForm(currentData))
                {
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && dlg.Confirmed)
                    {
                        // 保存修改后的数据
                        SaveCurrentSectionData(doc, dlg.ResultData);
                        ed.WriteMessage($"\n[剖面工具] 数据已更新，当前 {dlg.ResultData.PointCount} 个交点。");
                    }
                    else
                    {
                        ed.WriteMessage("\n[剖面工具] 已取消编辑，数据未修改。");
                    }
                }
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPEDIT数据编辑");
            }
        }

        /// <summary>
        /// 命令：QPGEN（QuickProfileGenerate）
        /// 生成剖面图
        /// </summary>
        [CommandMethod("QPGEN", CommandFlags.Modal)]
        public void GenerateProfileDrawing()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            try
            {
                // 1. 检查是否有数据
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null || currentData.PointCount < 2)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有有效的剖面数据，请先用 QP 命令生成。");
                    return;
                }

                ed.WriteMessage("\n[剖面工具] ===== 生成剖面图 =====");

                // 2. 让用户选择插入位置
                PromptPointOptions ppo = new PromptPointOptions("\n请指定剖面图插入位置（左下角点）: ");
                ppo.AllowNone = true;
                ppo.UseBasePoint = false;

                PromptPointResult ppr = ed.GetPoint(ppo);
                if (ppr.Status != PromptStatus.OK)
                {
                    ed.WriteMessage("\n[剖面工具] 已取消。");
                    return;
                }

                Point3d insertPt = ppr.Value;

                // 3. 创建设置（默认值，后续可通过设置界面配置）
                Models.ProfileStyleSettings settings = new Models.ProfileStyleSettings();

                // 4. 创建生成器并生成剖面图
                ProfileGenerator generator = new ProfileGenerator(db, currentData, settings, insertPt);

                ed.WriteMessage("\n[剖面工具] 正在生成剖面图...");

                // 使用事务包装，确保原子性
                int entityCount = 0;
                bool success = Core.TransactionHelper.ExecuteInTransaction(db, (tr, d) =>
                {
                    entityCount = generator.Generate(tr);
                    return true;
                });

                if (success)
                {
                    ed.WriteMessage($"\n[剖面工具] 剖面图生成成功！");
                    ed.WriteMessage($"\n       插入位置：({insertPt.X:F2}, {insertPt.Y:F2})");
                    ed.WriteMessage($"\n       生成实体：{entityCount} 个");
                    ed.WriteMessage($"\n       横向比例尺：1:{settings.HorizontalScale}");
                    ed.WriteMessage($"\n       纵向比例尺：1:{settings.VerticalScale}");
                    ed.WriteMessage($"\n       交点数量：{currentData.PointCount} 个");
                    ed.WriteMessage("\n");
                }
                else
                {
                    ed.WriteMessage("\n[剖面工具] 剖面图生成失败，事务已回滚。");
                }
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPGEN生成剖面图");
            }
        }

        /// <summary>
        /// 命令：QPS（QuickProfileSettings）
        /// 剖面参数设置
        /// </summary>
        [CommandMethod("QPS", CommandFlags.Modal)]
        public void ProfileSettings()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;

            try
            {
                ed.WriteMessage("\n[剖面工具] 打开参数设置...");

                using (UI.SettingsForm dlg = new UI.SettingsForm(doc))
                {
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[剖面工具] 设置已保存。");
                    }
                    else
                    {
                        ed.WriteMessage("\n[剖面工具] 已取消设置。");
                    }
                }
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPS参数设置");
            }
        }

        // 主面板窗口引用（非模态）
        private static UI.MainPaletteForm _mainPalette;

        /// <summary>
        /// 命令：QPPAL（QuickProfilePalette）
        /// 显示/隐藏主界面面板（非模态调色板）
        /// </summary>
        [CommandMethod("QPPAL", CommandFlags.Modal)]
        public void ShowMainPalette()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;

            try
            {
                if (_mainPalette == null || _mainPalette.IsDisposed)
                {
                    _mainPalette = new UI.MainPaletteForm();
                    _mainPalette.FormClosed += (s, e) => { _mainPalette = null; };
                }

                if (_mainPalette.Visible)
                {
                    _mainPalette.Hide();
                    ed.WriteMessage("\n[剖面工具] 主面板已隐藏。（再次输入 QPPAL 显示）");
                }
                else
                {
                    _mainPalette.Show();
                    ed.WriteMessage("\n[剖面工具] 主面板已显示。");
                }
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPPAL主面板");
            }
        }

        /// <summary>
        /// 测试命令：TestTransaction
        /// 演示事务管理模板的使用
        /// 用于验证项目搭建是否正确
        /// </summary>
        [CommandMethod("TestTrans", CommandFlags.Modal)]
        public void TestTransaction()
        {
            Document doc = Application.DocumentManager.MdiActiveDocument;
            Editor ed = doc.Editor;
            Database db = doc.Database;

            ed.WriteMessage("\n[剖面工具] 事务测试开始...");

            // 使用事务模板执行数据库操作
            bool success = Core.TransactionHelper.ExecuteInTransaction(db, (tr, database) =>
            {
                // 示例：获取模型空间（仅读取，不修改）
                BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                int count = 0;
                foreach (ObjectId id in modelSpace)
                {
                    count++;
                }

                ed.WriteMessage($"\n[剖面工具] 当前模型空间共有 {count} 个实体。");

                // 返回true表示提交事务，false表示回滚
                return true;
            });

            if (success)
            {
                ed.WriteMessage("\n[剖面工具] 事务执行成功，已提交。");
            }
            else
            {
                ed.WriteMessage("\n[剖面工具] 事务已回滚。");
            }
        }

        #region 文档级数据存储

         // 存储当前文档的剖面数据（静态字典，按文档区分）
         // 使用线程安全锁保护
        private static Dictionary<Document, SectionData> _sectionDataCache
            = new Dictionary<Document, SectionData>();
        private static readonly object _cacheLock = new object();

        /// <summary>
        /// 保存当前文档的剖面数据到缓存
        /// </summary>
        public static void SaveCurrentSectionData(Document doc, SectionData data)
        {
            if (doc == null) return;

            lock (_cacheLock)
            {
                if (_sectionDataCache.ContainsKey(doc))
                {
                    _sectionDataCache[doc] = data;
                }
                else
                {
                    _sectionDataCache.Add(doc, data);
                }
            }
        }

        /// <summary>
        /// 获取当前文档的剖面数据
        /// </summary>
        public static SectionData GetCurrentSectionData(Document doc)
        {
            if (doc == null) return null;

            lock (_cacheLock)
            {
                if (_sectionDataCache.ContainsKey(doc))
                {
                    return _sectionDataCache[doc];
                }
            }
            return null;
        }

        /// <summary>
        /// 文档关闭时清理缓存
        /// </summary>
        private static void Document_CloseAndSave(object sender, EventArgs e)
        {
            Document doc = sender as Document;
            if (doc != null)
            {
                lock (_cacheLock)
                {
                    if (_sectionDataCache.ContainsKey(doc))
                    {
                        _sectionDataCache.Remove(doc);
                    }
                }
            }
        }

        /// <summary>
        /// 直接生成剖面图（非交互）并在事务中提交
        /// 返回 true 表示生成并提交成功，false 表示失败并返回简短说明
        /// </summary>
        public static bool GenerateProfileDirect(Document doc, Point3d insertPt, out string message)
        {
            message = string.Empty;
            if (doc == null)
            {
                message = "未检测到活动文档。";
                return false;
            }

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null || currentData.PointCount < 2)
                {
                    message = "当前没有有效的剖面数据（交点不足）。";
                    return false;
                }

                Database db = doc.Database;
                // 获取设置
                ProfileStyleSettings settings = Services.SettingsService.Instance.Current;

                ProfileGenerator generator = new ProfileGenerator(db, currentData, settings, insertPt);

                bool success = Core.TransactionHelper.ExecuteInTransaction(db, (tr, d) =>
                {
                    generator.Generate(tr);
                    return true;
                });

                if (success)
                {
                    message = $"剖面图生成成功，共 {currentData.PointCount} 个交点。";
                    return true;
                }
                else
                {
                    message = "剖面图生成失败，事务已回滚。";
                    return false;
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("直接生成剖面失败", ex);
                message = "异常: " + ex.Message;
                return false;
            }
        }

        #endregion

        #region 测试辅助命令

        /// <summary>
        /// 自动生成测试等高线（非交互）。
        /// 如果 startPt 或 endPt 为 null，会基于模型空间范围自动计算。
        /// 返回 true 并通过 out message 返回成功信息；否则返回 false 并提供错误信息。
        /// </summary>
        public static bool AutoGenerateTestContours(Document doc, int count, Point3d? startPt, Point3d? endPt, out string message)
        {
            message = string.Empty;
            if (doc == null)
            {
                message = "未检测到活动文档。";
                return false;
            }

            try
            {
                Database db = doc.Database;

                // 如果未传入范围，则从模型空间计算范围
                Point3d sPt, ePt;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                    if (!startPt.HasValue || !endPt.HasValue)
                    {
                        // 计算模型空间的包围盒
                        double minX = double.MaxValue, minY = double.MaxValue;
                        double maxX = double.MinValue, maxY = double.MinValue;
                        bool hasAny = false;
                        foreach (ObjectId id in modelSpace)
                        {
                            try
                            {
                                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                                if (ent != null)
                                {
                                    try
                                    {
                                        Extents3d eb = ent.GeometricExtents;
                                        if (!hasAny)
                                        {
                                            minX = eb.MinPoint.X; minY = eb.MinPoint.Y;
                                            maxX = eb.MaxPoint.X; maxY = eb.MaxPoint.Y;
                                            hasAny = true;
                                        }
                                        else
                                        {
                                            if (eb.MinPoint.X < minX) minX = eb.MinPoint.X;
                                            if (eb.MinPoint.Y < minY) minY = eb.MinPoint.Y;
                                            if (eb.MaxPoint.X > maxX) maxX = eb.MaxPoint.X;
                                            if (eb.MaxPoint.Y > maxY) maxY = eb.MaxPoint.Y;
                                        }
                                    }
                                    catch { }
                                }
                            }
                            catch { }
                        }

                        if (hasAny)
                        {
                            sPt = new Point3d(minX, minY, 0);
                            ePt = new Point3d(maxX, maxY, 0);
                        }
                        else
                        {
                            // 随机小范围
                            sPt = new Point3d(0, 0, 0);
                            ePt = new Point3d(100, 100, 0);
                        }
                    }
                    else
                    {
                        sPt = startPt.Value;
                        ePt = endPt.Value;
                    }

                    tr.Abort();
                }

                // 执行生成逻辑（事务内）
                bool ok = Core.TransactionHelper.ExecuteInTransaction(db, (tr, database) =>
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;

                    // 创建图层
                    LayerTable lt = tr.GetObject(db.LayerTableId, OpenMode.ForWrite) as LayerTable;
                    string testLayerName = "等高线-测试";
                    if (!lt.Has(testLayerName))
                    {
                        LayerTableRecord ltr = new LayerTableRecord();
                        ltr.Name = testLayerName;
                        ltr.Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 3);
                        lt.Add(ltr);
                        tr.AddNewlyCreatedDBObject(ltr, true);
                    }

                    ObjectId layerId = lt[testLayerName];

                    double minX = Math.Min(sPt.X, ePt.X);
                    double maxX = Math.Max(sPt.X, ePt.X);
                    double minY = Math.Min(sPt.Y, ePt.Y);
                    double maxY = Math.Max(sPt.Y, ePt.Y);
                    double width = maxX - minX;
                    double height = maxY - minY;

                    double elevationStep = 10.0;
                    Random rand = new Random();

                    for (int i = 0; i < count; i++)
                    {
                        double elevation = i * elevationStep;

                        // 创建随机起伏的多段线
                        Polyline pline = new Polyline();
                        int ptCount = 5 + rand.Next(5);
                        for (int j = 0; j < ptCount; j++)
                        {
                            double x = minX + (width * j / (ptCount - 1));
                            double y = minY + height * 0.3 + rand.NextDouble() * height * 0.4;
                            pline.AddVertexAt(j, new Autodesk.AutoCAD.Geometry.Point2d(x, y), 0, 0, 0);
                        }
                        pline.Elevation = elevation;
                        pline.LayerId = layerId;
                        pline.ColorIndex = 3;

                        modelSpace.AppendEntity(pline);
                        tr.AddNewlyCreatedDBObject(pline, true);
                    }

                    return true;
                });

                if (ok)
                {
                    message = $"成功生成 {count} 条测试等高线，图层：等高线-测试";
                    return true;
                }
                else
                {
                    message = "事务执行失败或回滚。";
                    return false;
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("自动生成测试等高线失败", ex);
                message = "异常: " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 自动执行完整流程测试（非交互）：从剖面线定义（start/end）到剖面图生成
        /// 若 start/end 为空，则基于模型范围自动选择一条剖面线。
        /// </summary>
        public static bool AutoFullFlowTest(Document doc, Point3d? startPt, Point3d? endPt, out string message)
        {
            message = string.Empty;
            if (doc == null)
            {
                message = "未检测到活动文档。";
                return false;
            }

            try
            {
                Database db = doc.Database;

                // 如果未传入剖面线，自动选择模型范围中心横线
                Point3d sPt, ePt;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                    Extents3d? ext = null;
                    double minXX = double.MaxValue, minYY = double.MaxValue;
                    double maxXX = double.MinValue, maxYY = double.MinValue;
                    bool any = false;
                    foreach (ObjectId id in modelSpace)
                    {
                        try
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent != null)
                            {
                                try
                                {
                                    Extents3d eb = ent.GeometricExtents;
                                    if (!any)
                                    {
                                        minXX = eb.MinPoint.X; minYY = eb.MinPoint.Y;
                                        maxXX = eb.MaxPoint.X; maxYY = eb.MaxPoint.Y;
                                        any = true;
                                    }
                                    else
                                    {
                                        if (eb.MinPoint.X < minXX) minXX = eb.MinPoint.X;
                                        if (eb.MinPoint.Y < minYY) minYY = eb.MinPoint.Y;
                                        if (eb.MaxPoint.X > maxXX) maxXX = eb.MaxPoint.X;
                                        if (eb.MaxPoint.Y > maxYY) maxYY = eb.MaxPoint.Y;
                                    }
                                }
                                catch { }
                            }
                        }
                        catch { }
                    }

                    if (any)
                    {
                        double midY = (minYY + maxYY) / 2.0;
                        sPt = new Point3d(minXX, midY, 0);
                        ePt = new Point3d(maxXX, midY, 0);
                    }
                    else
                    {
                        sPt = new Point3d(0, 0, 0);
                        ePt = new Point3d(100, 0, 0);
                    }

                    if (startPt.HasValue && endPt.HasValue)
                    {
                        sPt = startPt.Value;
                        ePt = endPt.Value;
                    }

                    tr.Abort();
                }

                // 扫描等高线
                ContourScanner scanner = new ContourScanner(db);
                scanner.IgnoreZeroElevation = true;

                // 使用剖面两点构造一个稍微扩展的矩形范围进行扫描
                double buf = 10.0;
                double minX = Math.Min(sPt.X, ePt.X) - buf;
                double maxX = Math.Max(sPt.X, ePt.X) + buf;
                double minY = Math.Min(sPt.Y, ePt.Y) - buf;
                double maxY = Math.Max(sPt.Y, ePt.Y) + buf;
                Extents3d scanExt = new Extents3d(new Point3d(minX, minY, -1000), new Point3d(maxX, maxY, 1000));
                List<ContourInfo> contours = scanner.ScanInExtents(scanExt);

                if (contours == null || contours.Count == 0)
                {
                    message = "未发现等高线，无法继续完整流程。";
                    return false;
                }

                // 计算交点
                SectionData sectionData = new SectionData(new System.Collections.Generic.List<Point3d> { sPt, ePt });
                IntersectionCalculator calc = new IntersectionCalculator();
                calc.RemoveZeroElevation = true;
                calc.MaxIntersectionCount = 10000;
                List<SectionPoint> points = calc.Calculate(sectionData, contours);

                if (points == null || points.Count < 2)
                {
                    message = "计算交点失败或数量不足。";
                    return false;
                }

                sectionData.ClearPoints();
                sectionData.AddPoints(points);

                // 生成剖面图，插入点使用剖面起点偏移
                Point3d insertPt = new Point3d(sPt.X, sPt.Y - 200, 0);

                ProfileStyleSettings settings = Services.SettingsService.Instance.Current;
                ProfileGenerator generator = new ProfileGenerator(db, sectionData, settings, insertPt);

                bool ok = Core.TransactionHelper.ExecuteInTransaction(db, (tr, database) =>
                {
                    generator.Generate(tr);
                    return true;
                });

                if (ok)
                {
                    message = $"完整流程自动测试成功，生成剖面图（交点数={sectionData.PointCount}）。";
                    return true;
                }
                else
                {
                    message = "完整流程生成失败，事务回滚。";
                    return false;
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("自动完整流程测试失败", ex);
                message = "异常: " + ex.Message;
                return false;
            }
        }

        #endregion
    }
}
