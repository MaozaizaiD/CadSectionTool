using System;
using System.IO;
using System.Reflection;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;

namespace CadSectionTool.Services
{
    public static class LinetypeService
    {
        /// <summary>
        /// 尝试从指定文件加载线型到数据库（最佳努力）
        /// </summary>
        public static bool TryLoadFromFile(Database db, string filePath, out string message)
        {
            message = string.Empty;
            if (db == null) { message = "Database 为 null"; return false; }
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) { message = "文件不存在"; return false; }

            try
            {
                // 尝试通过反射调用 Database.LoadLineTypeFile 或同义方法
                MethodInfo mi = typeof(Database).GetMethod("LoadLineTypeFile", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mi == null)
                {
                    // 兼容命名差异
                    mi = typeof(Database).GetMethod("LoadLinetypeFile", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }

                if (mi != null)
                {
                    try
                    {
                        mi.Invoke(db, new object[] { filePath });
                        message = "尝试通过 Database.LoadLineTypeFile 加载（反射）。";
                        return true;
                    }
                    catch (System.Exception ex)
                    {
                        // 继续后续尝试
                        message = "反射调用 LoadLineTypeFile 失败: " + ex.Message;
                    }
                }

                // 如果没有可调用方法，尝试通过命令串让宿主加载（较弱的方法）
                try
                {
                    string cmd = $"-LINETYPE\nLOAD\n{filePath}\n\n";
                    Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument.SendStringToExecute(cmd, true, false, false);
                    message = "已发送命令行请求加载线型（异步），请检查线型表。";
                    return true;
                }
                catch (System.Exception ex)
                {
                    message = "尝试通过命令行加载线型失败: " + ex.Message;
                }
            }
            catch (System.Exception ex)
            {
                message = "加载线型异常: " + ex.Message;
            }

            return false;
        }
    }
}
