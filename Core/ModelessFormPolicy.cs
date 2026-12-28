using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V369 / U-S3 · 非模态编辑类子窗的单例策略真源（CAD-free 纯函数）。
    /// 编辑/选项类子窗按 (DocId, 窗体类型) 去重，避免同类子窗重复打开、关闭回调互相覆盖；
    /// 预览/报告类子窗不在此表，保留每次新建的既有行为。
    /// </summary>
    public static class ModelessFormPolicy
    {
        private static readonly HashSet<string> SingletonForms = new HashSet<string>(StringComparer.Ordinal)
        {
            "AddPointForm",
            "BatchAdjustForm",
            "CollectionOptionsForm"
        };

        public static bool IsSingleton(string formTypeName)
        {
            return !string.IsNullOrEmpty(formTypeName) && SingletonForms.Contains(formTypeName);
        }

        public static int SingletonFormCount
        {
            get { return SingletonForms.Count; }
        }

        public static string Describe()
        {
            List<string> names = new List<string>(SingletonForms);
            names.Sort(StringComparer.Ordinal);
            return string.Join(",", names.ToArray());
        }
    }
}
