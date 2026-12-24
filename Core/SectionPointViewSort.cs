using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>剖面点表格列排序方向（三态：默认 → 升序 → 降序）。</summary>
    public enum PointViewSortDirection
    {
        None = 0,
        Ascending = 1,
        Descending = 2
    }

    /// <summary>
    /// V3.57.0 · 「剖面数据编辑」双击表头列排序的 CAD-free 纯函数核心。
    /// 只生成视图行序，绝不修改 _currentData.Points 的物理顺序：
    /// 剖面连线、保存与「数据验证」始终要求 Points 按里程升序。
    /// </summary>
    public static class SectionPointViewSort
    {
        /// <summary>表格列数，与 ProfileDataEditorForm.SetupGridColumns() 一一对应。</summary>
        public const int ColumnCount = 12;

        /// <summary>
        /// 三态切换：未排序/其他列 → 升序；升序 → 降序；降序 → 恢复默认（None）。
        /// 点击列索引越界时状态不变。
        /// </summary>
        public static void NextState(
            ref int columnIndex,
            ref PointViewSortDirection direction,
            int clickedColumnIndex)
        {
            if (clickedColumnIndex < 0 || clickedColumnIndex >= ColumnCount) return;
            if (columnIndex != clickedColumnIndex)
            {
                columnIndex = clickedColumnIndex;
                direction = PointViewSortDirection.Ascending;
                return;
            }
            if (direction == PointViewSortDirection.None)
                direction = PointViewSortDirection.Ascending;
            else if (direction == PointViewSortDirection.Ascending)
                direction = PointViewSortDirection.Descending;
            else
            {
                columnIndex = -1;
                direction = PointViewSortDirection.None;
            }
        }

        /// <summary>
        /// 按列生成视图列表。None 时返回原始顺序副本。
        /// 数值列 NaN/Infinity 与空字符串恒排末尾；同键值以原始下标决胜，保证稳定可复现。
        /// </summary>
        public static List<SectionPoint> BuildViewOrder(
            IReadOnlyList<SectionPoint> source,
            int columnIndex,
            PointViewSortDirection direction)
        {
            var result = new List<SectionPoint>();
            if (source == null) return result;
            for (int i = 0; i < source.Count; i++)
                if (source[i] != null) result.Add(source[i]);

            if (direction == PointViewSortDirection.None ||
                columnIndex < 0 || columnIndex >= ColumnCount ||
                result.Count < 2)
                return result;

            var keys = new List<RowKey>(result.Count);
            for (int i = 0; i < result.Count; i++)
                keys.Add(ExtractKey(result[i], columnIndex, i));

            keys.Sort((a, b) => Compare(a, b, direction));

            var ordered = new List<SectionPoint>(result.Count);
            for (int i = 0; i < keys.Count; i++) ordered.Add(keys[i].Point);
            return ordered;
        }

        /// <summary>列头是否显示排序箭头对应的列（供断言与 UI 状态核对）。</summary>
        public static bool IsSortableColumn(int columnIndex)
        {
            return columnIndex >= 0 && columnIndex < ColumnCount;
        }

        private struct RowKey
        {
            public SectionPoint Point;
            public int OriginalIndex;
            public double? Number;
            public string Text;
            public bool? Flag;
        }

        private static RowKey ExtractKey(SectionPoint p, int columnIndex, int originalIndex)
        {
            var k = new RowKey { Point = p, OriginalIndex = originalIndex };
            switch (columnIndex)
            {
                case 0: k.Number = Finite(p.Index); break;
                case 1: k.Number = Finite(p.Distance); break;
                case 2: k.Number = Finite(p.Elevation); break;
                case 3: k.Number = Finite(p.Position.X); break;
                case 4: k.Number = Finite(p.Position.Y); break;
                case 5: k.Text = NormalizeText(p.ContourLayer); break;
                case 6: k.Text = NormalizeText(p.PointClassText); break;
                case 7: k.Text = NormalizeText(p.PointLabel); break;
                case 8: k.Text = NormalizeText(p.LabelSource); break;
                case 9: k.Flag = p.HasElevationValue; break;
                case 10: k.Text = NormalizeText(p.Annotation); break;
                case 11: k.Flag = p.IsKeyPoint; break;
            }
            return k;
        }

        private static string NormalizeText(string raw)
        {
            string s = (raw ?? "").Trim();
            if (s.Length == 0 || s == "—") return null;
            return s;
        }

        private static double? Finite(double v)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
        }

        private static int Compare(RowKey a, RowKey b, PointViewSortDirection direction)
        {
            // 空值/非有限值恒排末尾，升降序皆如此。
            bool aEmpty = IsEmpty(a), bEmpty = IsEmpty(b);
            if (aEmpty != bEmpty) return aEmpty ? 1 : -1;
            if (aEmpty) return a.OriginalIndex.CompareTo(b.OriginalIndex);

            int cmp;
            if (a.Number.HasValue)
                cmp = a.Number.Value.CompareTo(b.Number.Value);
            else if (a.Flag.HasValue)
                cmp = a.Flag.Value.CompareTo(b.Flag.Value);
            else
            {
                cmp = string.Compare(a.Text, b.Text, StringComparison.OrdinalIgnoreCase);
                if (cmp == 0)
                    cmp = string.CompareOrdinal(a.Text, b.Text);
            }

            if (direction == PointViewSortDirection.Descending) cmp = -cmp;
            if (cmp != 0) return cmp;
            return a.OriginalIndex.CompareTo(b.OriginalIndex);
        }

        private static bool IsEmpty(RowKey k)
        {
            if (k.Number.HasValue) return false;
            if (k.Flag.HasValue) return false;
            return k.Text == null;
        }
    }
}
