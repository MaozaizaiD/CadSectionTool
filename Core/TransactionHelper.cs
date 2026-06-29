using System;
using Autodesk.AutoCAD.DatabaseServices;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 事务管理辅助类
    /// 提供统一的事务执行模板，确保异常时自动回滚
    /// 所有数据库写操作都应该通过此类执行
    /// </summary>
    public static class TransactionHelper
    {
        /// <summary>
        /// 在事务中执行操作的委托
        /// </summary>
        /// <param name="tr">当前事务对象</param>
        /// <param name="db">数据库对象</param>
        /// <returns>true表示提交事务，false表示回滚</returns>
        public delegate bool TransactionAction(Transaction tr, Database db);

        /// <summary>
        /// 在事务中执行操作（无返回值版本）
        /// </summary>
        /// <param name="tr">当前事务对象</param>
        /// <param name="db">数据库对象</param>
        public delegate void TransactionActionVoid(Transaction tr, Database db);

        /// <summary>
        /// 在事务中执行指定操作
        /// 自动处理异常和回滚
        /// </summary>
        /// <param name="db">数据库对象</param>
        /// <param name="action">要执行的操作，返回true提交，false回滚</param>
        /// <returns>true表示事务成功提交，false表示回滚或异常</returns>
        public static bool ExecuteInTransaction(Database db, TransactionAction action)
        {
            if (db == null)
            {
                Utils.Logger.Error("数据库对象为空，无法执行事务。");
                return false;
            }

            if (action == null)
            {
                Utils.Logger.Error("事务操作委托为空。");
                return false;
            }

            Transaction tr = null;
            try
            {
                // 开启事务
                tr = db.TransactionManager.StartTransaction();

                // 执行用户操作
                bool shouldCommit = action(tr, db);

                if (shouldCommit)
                {
                    // 提交事务
                    tr.Commit();
                    Utils.Logger.Debug("事务提交成功。");
                    return true;
                }
                else
                {
                    // 用户主动回滚
                    tr.Abort();
                    Utils.Logger.Debug("事务已主动回滚。");
                    return false;
                }
            }
            catch (Exception ex)
            {
                // 异常时回滚
                if (tr != null && !tr.IsDisposed)
                {
                    try
                    {
                        tr.Abort();
                        Utils.Logger.Debug("事务异常回滚成功。");
                    }
                    catch (Exception abortEx)
                    {
                        Utils.Logger.Error($"事务回滚失败：{abortEx.Message}");
                    }
                }

                // 记录错误日志
                Utils.Logger.Error($"事务执行异常：{ex.Message}", ex);
                return false;
            }
            finally
            {
                // 确保事务对象被释放
                if (tr != null && !tr.IsDisposed)
                {
                    tr.Dispose();
                }
            }
        }

        /// <summary>
        /// 在事务中执行指定操作（无返回值版本）
        /// 操作成功即提交，异常则回滚
        /// </summary>
        /// <param name="db">数据库对象</param>
        /// <param name="action">要执行的操作</param>
        /// <returns>true表示成功提交，false表示异常回滚</returns>
        public static bool ExecuteInTransaction(Database db, TransactionActionVoid action)
        {
            return ExecuteInTransaction(db, (tr, d) =>
            {
                action(tr, d);
                return true; // 执行完毕即提交
            });
        }

        /// <summary>
        /// 获取模型空间的BlockTableRecord（用于读写）
        /// </summary>
        /// <param name="tr">事务对象</param>
        /// <param name="db">数据库对象</param>
        /// <param name="mode">打开模式</param>
        /// <returns>模型空间记录</returns>
        public static BlockTableRecord GetModelSpace(Transaction tr, Database db, OpenMode mode = OpenMode.ForRead)
        {
            if (tr == null) throw new ArgumentNullException(nameof(tr));
            if (db == null) throw new ArgumentNullException(nameof(db));

            // 获取块表
            BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
            if (bt == null)
            {
                throw new InvalidOperationException("无法获取块表。");
            }

            // 获取模型空间
            BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], mode) as BlockTableRecord;
            if (modelSpace == null)
            {
                throw new InvalidOperationException("无法获取模型空间。");
            }

            return modelSpace;
        }

        /// <summary>
        /// 获取当前空间的ObjectId
        /// 优先返回当前空间（模型空间或图纸空间）
        /// </summary>
        /// <param name="db">数据库对象</param>
        /// <returns>当前空间的ObjectId</returns>
        public static ObjectId GetCurrentSpaceId(Database db)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));

            // 使用当前空间（支持模型空间和图纸空间）
            return db.CurrentSpaceId;
        }

        /// <summary>
        /// 将实体添加到当前空间
        /// </summary>
        /// <param name="tr">事务对象</param>
        /// <param name="db">数据库对象</param>
        /// <param name="entity">要添加的实体</param>
        /// <returns>新添加实体的ObjectId</returns>
        public static ObjectId AddEntityToCurrentSpace(Transaction tr, Database db, Entity entity)
        {
            if (tr == null) throw new ArgumentNullException(nameof(tr));
            if (db == null) throw new ArgumentNullException(nameof(db));
            if (entity == null) throw new ArgumentNullException(nameof(entity));

            // 获取当前空间（写模式）
            BlockTableRecord currentSpace = tr.GetObject(
                db.CurrentSpaceId,
                OpenMode.ForWrite
            ) as BlockTableRecord;

            if (currentSpace == null)
            {
                throw new InvalidOperationException("无法获取当前空间。");
            }

            // 添加实体
            ObjectId newId = currentSpace.AppendEntity(entity);
            tr.AddNewlyCreatedDBObject(entity, true);

            return newId;
        }
    }
}
