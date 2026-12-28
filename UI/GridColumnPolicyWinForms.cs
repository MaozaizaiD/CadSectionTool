using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CadSectionTool.UI
{
    /// <summary>
    /// V3.64.0 · GridColumnPolicy 的 WinForms 薄适配器。
    /// 用 TextRenderer.MeasureText 实测列头宽度，与 LayoutStress.GRID_HEADER_CLIP 同源；
    /// 幂等应用 MinimumWidth，并以 ColumnWidthChanged 兜底 Fill 模式重算绕过。
    /// </summary>
    public static class GridColumnPolicyWinForms
    {
        private static readonly HashSet<DataGridView> _subscribed = new HashSet<DataGridView>();
        private static bool _clamping;

        public static int MeasureHeader(DataGridView grid, DataGridViewColumn col)
        {
            Font hf = grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font;
            return TextRenderer.MeasureText(col.HeaderText ?? "", hf ?? Control.DefaultFont).Width;
        }

        public static int RequiredMinimumWidth(DataGridView grid, DataGridViewColumn col)
        {
            return CadSectionTool.Core.GridColumnPolicy.EffectiveMinimumWidth(
                MeasureHeader(grid, col), col.HeaderText);
        }

        /// <summary>对整张表应用列宽下限；可重复调用，只增不减，不新增可见控件。</summary>
        public static void ApplyMinimumWidths(DataGridView grid)
        {
            if (grid == null) return;
            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            if (grid.ColumnHeadersHeightSizeMode == DataGridViewColumnHeadersHeightSizeMode.EnableResizing)
            {
                grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
                grid.ColumnHeadersHeight = 26;
            }
            _clamping = true;
            try
            {
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    if (!col.Visible) continue;
                    int min = RequiredMinimumWidth(grid, col);
                    if (col.MinimumWidth < min) col.MinimumWidth = min;
                    // Fill 模式自动填充期间禁止直接改 Width；MinimumWidth 由框架在布局中生效。
                    if (grid.AutoSizeColumnsMode != DataGridViewAutoSizeColumnsMode.Fill &&
                        col.Width < min) col.Width = min;
                }
            }
            finally { _clamping = false; }

            if (_subscribed.Add(grid))
            {
                grid.ColumnWidthChanged += Grid_ColumnWidthChanged;
                grid.Disposed += (s, e) => _subscribed.Remove(grid);
            }
        }

        private static void Grid_ColumnWidthChanged(object sender, DataGridViewColumnEventArgs e)
        {
            if (_clamping) return;
            DataGridView grid = sender as DataGridView;
            DataGridViewColumn col = e.Column;
            if (grid == null || col == null || !col.Visible) return;
            int min = RequiredMinimumWidth(grid, col);
            if (col.Width >= min && col.MinimumWidth >= min) return;
            _clamping = true;
            try
            {
                if (col.MinimumWidth < min) col.MinimumWidth = min;
                if (grid.AutoSizeColumnsMode != DataGridViewAutoSizeColumnsMode.Fill &&
                    col.Width < min) col.Width = min;
            }
            finally { _clamping = false; }
        }
    }
}
