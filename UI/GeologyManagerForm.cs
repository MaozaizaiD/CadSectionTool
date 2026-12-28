using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.ApplicationServices;
using CadSectionTool.Core;
using CadSectionTool.Services;

namespace CadSectionTool.UI
{
    /// <summary>
    /// V3.26.0 · 地质工具箱（唯一入口）：产状/视倾角 · 钻孔/分层 · 样品/品位 · 显示/外推/图例。
    ///
    /// 三条产品口径（对应真机反馈）：
    /// ① 钻孔默认就在剖面线上——主定位键是「里程」，X/Y 完全是选填项，不填不报错；
    /// ② 钻孔分层可在表格里直接增删改，不再只能靠 CSV 导入；
    /// ③ 样品属于地质内容，并入本工具箱，主面板不再有独立「样品」按钮。
    ///
    /// 所有「高程」列都允许留空：留空时由 TerrainProfile 按里程吸附地形线，
    /// 从根上避免手填高程与图面窗口不一致导致符号被裁切（视倾角看不见的历史问题）。
    /// 四张表格是各自数据的唯一写入口，确定时一次性 CommitTables 落到会话态。
    /// </summary>
    public sealed class GeologyManagerForm : Form
    {
        private readonly TabControl _tabs;
        private readonly DataGridView _gridAttitude;
        private readonly DataGridView _gridCollar;
        private readonly DataGridView _gridInterval;
        private readonly DataGridView _gridSample;
        private readonly DataTable _tableAttitude;
        private readonly DataTable _tableCollar;
        private readonly DataTable _tableInterval;
        private readonly DataTable _tableSample;

        private readonly CheckBox _chkAttitude;
        private readonly CheckBox _chkBorehole;
        private readonly CheckBox _chkStrata;
        private readonly CheckBox _chkSamples;
        private readonly CheckBox _chkDetailedBorehole;
        private readonly TextBox _txtAzimuth;
        private readonly TextBox _txtStrataDipAz;
        private readonly TextBox _txtStrataTrueDip;
        private readonly TextBox _txtOffsetTol;
        private readonly TextBox _txtSymbolPixels;
        private readonly ComboBox _cmbLegendPos;
        private readonly TextBox _txtPreview;
        private readonly Label _lblSectionInfo;
        private readonly Label _lblBoreholeInfo;
        /// <summary>V3.28.7 · 钻孔标注颜色按钮（默认洋红），点开 ColorDialog 选色后映射 ACI。</summary>
        private readonly Button _btnBoreholeColor;
        /// <summary>R3 · 切换剖面线清空后的一步撤销入口（只保留最后一次）。</summary>
        private readonly Button _btnUndoClear;
        private readonly Label _lblSampleInfo;

        /// <summary>防止「重算视倾角写回计算列」再次触发 CellValueChanged 形成递归。</summary>
        private bool _recalcGuard;
        /// <summary>载入/回填表格期间屏蔽 CellValueChanged，避免级联与递归。</summary>
        private bool _loading;
        /// <summary>分层表格「上下分层自动续接」级联期间屏蔽二次 CellValueChanged。</summary>
        private bool _ivCascade;
        /// <summary>「清空测斜」按钮置位：CommitTables 时不保留旧测斜序列。</summary>
        private bool _clearSurvey;

        // V3.40.0 / S-01 · 打开地质窗时捕获归属文档；点确定时若已切图/文档已关，
        // 拒绝写全局 GeologyStore，避免 A 的钻孔/产状被写进 B 的隔离作用域。
        private readonly CadSectionTool.Core.DocClaim _claim;
        private readonly Document _ownerDoc;

        public GeologyManagerForm()
        {
            // V3.40.0 / S-01 · 在构造时捕获活动文档归属（只存稳定 id，不写日志/落盘）。
            // 真机无文档或离屏探针（无 AutoCAD 运行时）下 DocumentManager 访问可能抛异常，
            // 此时回退 null：NewClaim(null) 返回 NoDocumentKey，BtnOk 跳过闸门保持旧行为。
            try
            {
                _ownerDoc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            }
            catch (System.Exception)
            {
                _ownerDoc = null;
            }
            _claim = CadSectionTool.Commands.SectionToolCommand.NewClaim(_ownerDoc);

            // UI 审查 L1：版本写法与主面板统一为小写 v3.39.0。
            Text = "地质工具箱 · 产状 / 钻孔 / 分层 / 样品（V3.45.0）";
            Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(980, 680);

            _tabs = new TabControl { Location = new Point(10, 10), Size = new Size(960, 600) };
            Controls.Add(_tabs);

            // ---------------- 页 1：产状 / 视倾角 ----------------
            var tabAtt = new TabPage("产状 / 视倾角");
            _tableAttitude = new DataTable();
            _tableAttitude.Columns.Add("编号", typeof(string));
            _tableAttitude.Columns.Add("里程", typeof(string));
            _tableAttitude.Columns.Add("高程(留空吸附)", typeof(string));
            _tableAttitude.Columns.Add("倾向方位角", typeof(string));
            _tableAttitude.Columns.Add("真倾角", typeof(string));
            _tableAttitude.Columns.Add("岩性", typeof(string));
            _tableAttitude.Columns.Add("视倾角", typeof(string));
            _gridAttitude = MakeGrid(10, 12, 930, 388);
            _gridAttitude.DataSource = _tableAttitude;
            _gridAttitude.CellValueChanged += (s, e) => RecalcApparentDip();
            tabAtt.Controls.Add(_gridAttitude);
            foreach (DataGridViewColumn c in _gridAttitude.Columns)
                if (c.Name == "视倾角")
                { c.ReadOnly = true; c.DefaultCellStyle.BackColor = CadSectionTool.Core.UiDesignTokens.Surface; }

            _lblSectionInfo = new Label
            {
                Location = new Point(12, 406), Size = new Size(930, 22),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary
            };
            tabAtt.Controls.Add(_lblSectionInfo);
            tabAtt.Controls.Add(new Label
            {
                Location = new Point(12, 430), Size = new Size(930, 42),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Text = "高程留空 = 按该里程自动吸附地形线（推荐）。手填高程若落在图面标尺窗口之外，" +
                       "符号会被裁切，本工具箱会在「显示」页给出明确提示。\r\n" +
                       "视倾角 α' 由 tan α' = tan α · cos θ 换算，θ = 剖线方位 − 岩层倾向；图面画迹线 + 倾向齿 + 角度标注。"
            });
            // UI 审查 M6：一个视图一个主操作——「新增行」用既有 Accent 主色边框，其余按钮保持次级样式。
            tabAtt.Controls.Add(MakePrimaryButton(12, 480, 100, "新增行", (s, e) => _tableAttitude.Rows.Add("", "", "", "", "", "", "")));
            tabAtt.Controls.Add(MakeButton(120, 480, 100, "删除选中", (s, e) => DeleteRow(_gridAttitude, _tableAttitude)));
            tabAtt.Controls.Add(MakeButton(228, 480, 120, "导入产状CSV", (s, e) => ImportCsv(GeologyCsvKind.Attitude)));
            tabAtt.Controls.Add(MakeButton(356, 480, 110, "重算视倾角", (s, e) => RecalcApparentDip()));
            tabAtt.Controls.Add(MakeButton(474, 480, 140, "导出全部成果表", (s, e) => ExportAll()));
            _tabs.TabPages.Add(tabAtt);

            // ---------------- 页 2：钻孔 / 分层 ----------------
            var tabBh = new TabPage("钻孔 / 分层");
            _tableCollar = new DataTable();
            _tableCollar.Columns.Add("孔号", typeof(string));
            _tableCollar.Columns.Add("里程", typeof(string));
            _tableCollar.Columns.Add("孔口高程(留空吸附)", typeof(string));
            _tableCollar.Columns.Add("方位角", typeof(string));
            _tableCollar.Columns.Add("倾角", typeof(string));
            _tableCollar.Columns.Add("孔深", typeof(string));
            _tableCollar.Columns.Add("X(东)选填", typeof(string));
            _tableCollar.Columns.Add("Y(北)选填", typeof(string));
            // V3.28.2 · A 方案：填「垂足」时带坐标孔强制按最近点垂足投影重算里程。
            _tableCollar.Columns.Add("投影方式(选填)", typeof(string));
            // R2/P0-3 · 分层续接开关：留空/「是」= 自动续接（默认维持现状）；填「否」保留原始分层值。
            _tableCollar.Columns.Add("分层续接(选填)", typeof(string));
            _gridCollar = MakeGrid(10, 10, 930, 184);
            _gridCollar.DataSource = _tableCollar;
            // V3.58.0 · Fill 等分把 3 个长列头压到 92~93px（实测需 98/98/122），直接裁字。
            // 绑定完成后同时给足 MinimumWidth 与 FillWeight，让长列在 Fill 模式下分到更宽列宽，
            // 其余 7 列按 Fill 自动分摊剩余宽度，列头全部完整可读。
            _gridCollar.DataBindingComplete += (s, e) =>
            {
                foreach (DataGridViewColumn c in _gridCollar.Columns)
                {
                    if (c.Name == "孔口高程(留空吸附)")
                    { c.MinimumWidth = 126; c.FillWeight = 150; }
                    else if (c.Name == "投影方式(选填)" || c.Name == "分层续接(选填)")
                    { c.MinimumWidth = 102; c.FillWeight = 120; }
                }
                // V3.64.0 · 加权后统一抬到列头实测下限（幂等，只增不减）。
                GridColumnPolicyWinForms.ApplyMinimumWidths(_gridCollar);
            };
            tabBh.Controls.Add(_gridCollar);

            tabBh.Controls.Add(new Label
            {
                Location = new Point(12, 198), Size = new Size(930, 38),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Text = "孔号+里程+孔深即可出图，X/Y可留空，高程留空吸附地形；方位正北顺时针、倾角向下(90=铅直)。\r\n" +
                       "坐标不在剖线上时：填 X/Y 且「投影方式」选垂足，按最近点垂足投影自动算里程；测斜用「导入测斜CSV」。"
            });

            _tableInterval = new DataTable();
            _tableInterval.Columns.Add("孔号", typeof(string));
            _tableInterval.Columns.Add("自(m)", typeof(string));
            _tableInterval.Columns.Add("至(m)", typeof(string));
            _tableInterval.Columns.Add("岩性代号", typeof(string));
            _tableInterval.Columns.Add("岩性名称", typeof(string));
            _tableInterval.Columns.Add("品位", typeof(string));
            _tableInterval.Columns.Add("层厚(m)", typeof(string));
            _gridInterval = MakeGrid(10, 240, 930, 208);
            // V3.28.0 · 「层厚(m)」为只读派生列，实时显示每分层厚度，提交时自动归并连续并对应总孔深。
            // 关键修复（V3.28.2）：DataGridView 自动生成的列要等控件获得句柄（窗体显示/ShowDialog）才加入
            // Columns 集合，而本窗体在构造函数末尾即执行 LoadFromStore，彼时按名取列必为 null -> NullReferenceException。
            // 因此改为手动建列（AutoGenerateColumns=false），列对象在构造函数阶段即存在，按名取列与设只读/灰底均可靠。
            _gridInterval.AutoGenerateColumns = false;
            string[] ivColNames = { "孔号", "自(m)", "至(m)", "岩性代号", "岩性名称", "品位", "层厚(m)" };
            foreach (var ivName in ivColNames)
            {
                var ivCol = new DataGridViewTextBoxColumn
                {
                    Name = ivName,
                    HeaderText = ivName,
                    DataPropertyName = ivName
                };
                if (ivName == "层厚(m)")
                {
                    ivCol.ReadOnly = true;
                    ivCol.DefaultCellStyle.BackColor = CadSectionTool.Core.UiDesignTokens.Surface;
                }
                _gridInterval.Columns.Add(ivCol);
            }
            _gridInterval.DataSource = _tableInterval;
            _gridInterval.CellValueChanged += (s, e) => OnIntervalCellChanged(s, e);
            tabBh.Controls.Add(_gridInterval);

            tabBh.Controls.Add(MakeButton(12, 456, 100, "新增孔", (s, e) => _tableCollar.Rows.Add("", "", "", "", "90", "", "", "", "")));
            tabBh.Controls.Add(MakeButton(120, 456, 100, "删除孔", (s, e) => DeleteRow(_gridCollar, _tableCollar)));
            tabBh.Controls.Add(MakeButton(228, 456, 120, "导入孔口CSV", (s, e) => ImportCsv(GeologyCsvKind.Collar)));
            tabBh.Controls.Add(MakeButton(356, 456, 120, "导入测斜CSV", (s, e) => ImportCsv(GeologyCsvKind.Survey)));
            tabBh.Controls.Add(MakeButton(12, 490, 100, "新增分层", (s, e) =>
            {
                // V3.28.0 · 预填「孔号 + 自」= 上一行「孔号 + 至」，实现上下分层自动填写。
                string prefillHole = "", prefillFrom = "";
                if (_tableInterval.Rows.Count > 0)
                {
                    var last = _tableInterval.Rows[_tableInterval.Rows.Count - 1];
                    if (last.RowState != DataRowState.Deleted)
                    {
                        prefillHole = S(last["孔号"]);
                        prefillFrom = S(last["至(m)"]);
                    }
                }
                _tableInterval.Rows.Add(prefillHole, prefillFrom, "", "", "", "", "");
            }));
            tabBh.Controls.Add(MakeButton(120, 490, 100, "删除分层", (s, e) => DeleteRow(_gridInterval, _tableInterval)));
            tabBh.Controls.Add(MakeButton(228, 490, 120, "导入分层CSV", (s, e) => ImportIntervalTable()));
            tabBh.Controls.Add(MakeButton(356, 490, 120, "导出分层CSV", (s, e) => ExportIntervalTable()));
            tabBh.Controls.Add(MakeButton(484, 490, 120, "清空测斜/分层", (s, e) => ClearBoreholeDetails()));
            // V3.28.7 · 钻孔标注颜色：默认洋红，唯一写入口 GeologyStore.BoreholeLabelColorIndex。
            tabBh.Controls.Add(MakeLabel(12, 518, 100, "钻孔标注颜色"));
            _btnBoreholeColor = new Button
            {
                Location = new Point(112, 514), Size = new Size(150, 26),
                Text = "洋红", TextAlign = ContentAlignment.MiddleCenter
            };
            _btnBoreholeColor.Click += (s, e) => PickBoreholeColor();
            tabBh.Controls.Add(_btnBoreholeColor);
            tabBh.Controls.Add(MakeLabel(272, 518, 330,
                "作用于孔号/岩性名/深度值/孔轨/分层线。"));
            _lblBoreholeInfo = new Label
            {
                Location = new Point(12, 544), Size = new Size(930, 22),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary
            };
            tabBh.Controls.Add(_lblBoreholeInfo);
            _btnUndoClear = MakeButton(620, 514, 160, "撤销清空（一次）", (s, e) => UndoLastClear());
            tabBh.Controls.Add(_btnUndoClear);
            _tabs.TabPages.Add(tabBh);

            // ---------------- 页 3：样品 / 品位 ----------------
            var tabSample = new TabPage("样品 / 品位");
            _tableSample = new DataTable();
            _tableSample.Columns.Add("孔号", typeof(string));
            _tableSample.Columns.Add("里程", typeof(string));
            _tableSample.Columns.Add("高程(留空吸附)", typeof(string));
            _tableSample.Columns.Add("品位", typeof(string));
            _tableSample.Columns.Add("岩性", typeof(string));
            _tableSample.Columns.Add("备注", typeof(string));
            _gridSample = MakeGrid(10, 12, 930, 376);
            _gridSample.DataSource = _tableSample;
            tabSample.Controls.Add(_gridSample);
            tabSample.Controls.Add(new Label
            {
                Location = new Point(12, 396), Size = new Size(930, 40),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Text = "样品属于地质内容，与产状/钻孔共用同一张图的图层顺序、标签避让与图例。\r\n" +
                       "高程留空自动吸附地形线；品位按低=绿 / 中=黄 / 高=红着色，相邻样品之间画分段平均品位色带。"
            });
            _lblSampleInfo = new Label
            {
                Location = new Point(12, 440), Size = new Size(930, 22),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary
            };
            tabSample.Controls.Add(_lblSampleInfo);
            tabSample.Controls.Add(MakePrimaryButton(12, 470, 100, "新增行", (s, e) => _tableSample.Rows.Add("", "", "", "", "", "")));
            tabSample.Controls.Add(MakeButton(120, 470, 100, "删除选中", (s, e) => DeleteRow(_gridSample, _tableSample)));
            tabSample.Controls.Add(MakeButton(228, 470, 120, "导入样品CSV", (s, e) => ImportSampleCsv()));
            tabSample.Controls.Add(MakeButton(356, 470, 150, "导出样品/分段品位", (s, e) => ExportSampleCsv()));
            tabSample.Controls.Add(new Label
            {
                Location = new Point(516, 474), Size = new Size(420, 22),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Text = "图面显示开关统一在「显示 / 外推 / 图例」页设置"
            });
            _tabs.TabPages.Add(tabSample);

            // ---------------- 页 4：显示 / 外推 / 图例 ----------------
            var tabShow = new TabPage("显示 / 外推 / 图例");
            _chkAttitude = new CheckBox
            { Text = "显示产状符号与视倾角标注", Location = new Point(14, 14), Size = new Size(300, 24) };
            _chkBorehole = new CheckBox
            { Text = "显示钻孔轨迹、孔深刻度与分层色带", Location = new Point(320, 14), Size = new Size(330, 24) };
            _chkStrata = new CheckBox
            { Text = "显示分层外推界线与岩性图例", Location = new Point(660, 14), Size = new Size(286, 24) };
            _chkSamples = new CheckBox
            { Text = "显示样品标记与分段平均品位色带", Location = new Point(14, 42), Size = new Size(320, 24) };
            _chkDetailedBorehole = new CheckBox
            {
                Text = "钻孔详细标注（孔深刻度数字 + 分层代号/品位）",
                Location = new Point(344, 42), Size = new Size(360, 24)
            };
            tabShow.Controls.Add(_chkAttitude);
            tabShow.Controls.Add(_chkBorehole);
            tabShow.Controls.Add(_chkStrata);
            tabShow.Controls.Add(_chkSamples);
            tabShow.Controls.Add(_chkDetailedBorehole);

            tabShow.Controls.Add(MakeLabel(14, 78, 170, "剖线方位角(°)："));
            _txtAzimuth = MakeText(186, 74, 100);
            tabShow.Controls.Add(_txtAzimuth);
            tabShow.Controls.Add(new Label
            {
                Location = new Point(296, 76), Size = new Size(600, 22), ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Text = "留空 = 由剖面线首末点自动反算（0°北 / 90°东）"
            });

            tabShow.Controls.Add(MakeLabel(14, 110, 170, "外推倾向方位角(°)："));
            _txtStrataDipAz = MakeText(186, 106, 100);
            tabShow.Controls.Add(_txtStrataDipAz);
            tabShow.Controls.Add(MakeLabel(306, 110, 130, "外推真倾角(°)："));
            _txtStrataTrueDip = MakeText(440, 106, 100);
            tabShow.Controls.Add(_txtStrataTrueDip);
            tabShow.Controls.Add(new Label
            {
                Location = new Point(14, 138), Size = new Size(900, 22), ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Text = "钻孔分层界线的外推产状；两项留空(0/0)时自动取第一条产状记录，仍无则按水平层处理。"
            });

            tabShow.Controls.Add(MakeLabel(14, 170, 170, "偏距告警阈值(m)："));
            _txtOffsetTol = MakeText(186, 166, 100);
            tabShow.Controls.Add(_txtOffsetTol);
            tabShow.Controls.Add(MakeLabel(306, 170, 130, "产状符号像素："));
            _txtSymbolPixels = MakeText(440, 166, 100);
            tabShow.Controls.Add(_txtSymbolPixels);
            tabShow.Controls.Add(MakeLabel(556, 170, 110, "图例位置："));
            _cmbLegendPos = new ComboBox
            {
                Location = new Point(670, 166), Size = new Size(230, 24),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbLegendPos.Items.AddRange(new object[]
            { "右上（避开图名）", "左上", "不显示图例" });
            tabShow.Controls.Add(_cmbLegendPos);
            tabShow.Controls.Add(new Label
            {
                Location = new Point(14, 198), Size = new Size(900, 22), ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Text = "符号像素控制产状符号在图面上的大小（16–80，默认 34）；预览与 CAD 出图按同一档位换算。"
            });

            _txtPreview = new TextBox
            {
                Location = new Point(14, 226), Size = new Size(910, 282),
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BackColor = CadSectionTool.Core.UiDesignTokens.Surface,
                Font = CadSectionTool.Core.UiDesignTokens.MonoFont()
            };
            tabShow.Controls.Add(_txtPreview);
            tabShow.Controls.Add(MakeButton(14, 516, 140, "刷新图例与告警", (s, e) => RefreshLegend()));
            tabShow.Controls.Add(MakeButton(162, 516, 160, "导出全部成果表", (s, e) => ExportAll()));
            _tabs.TabPages.Add(tabShow);

            var btnOk = MakeButton(770, 622, 90, "确定", (s, e) => BtnOk_Click());
            var btnCancel = MakeButton(870, 622, 90, "取消", (s, e) => { DialogResult = DialogResult.Cancel; Close(); });
            Controls.Add(btnOk);
            Controls.Add(btnCancel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            LoadFromStore();
            AcadDialogHelper.ApplyUiTokens(this);
            // V365 / U-S2 · 外部命令捕获/撤销清空令牌时即时刷新按钮，无需关闭重开本窗。
            GeologyStore.ClearUndoChanged += OnClearUndoChanged;
        }

        /// <summary>V365 / U-S2 · 地质清空撤销令牌状态变化回调。</summary>
        private void OnClearUndoChanged(object sender, EventArgs e)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) { BeginInvoke(new Action(() => OnClearUndoChanged(sender, e))); return; }
                RefreshUndoButton();
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("刷新地质撤销按钮失败：" + ex.Message);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                GeologyStore.ClearUndoChanged -= OnClearUndoChanged;
            }
            base.Dispose(disposing);
        }

        // ---------------- 控件工厂 ----------------

        private static DataGridView MakeGrid(int x, int y, int w, int h)
        {
            var grid = new DataGridView
            {
                Location = new Point(x, y), Size = new Size(w, h),
                AllowUserToAddRows = true, AllowUserToDeleteRows = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowHeadersVisible = false,
                // V3.28.2 全界面真实窗体渲染核查：无数据时默认 Control 灰底会留出一大片
                // 「像没画完」的灰块；与主工作台表格统一为窗口底色。
                BackgroundColor = System.Drawing.SystemColors.Window
            };
            // V3.64.0 · 地质工具箱 4 张表统一列宽下限：绑定完成后按实际字体测量抬升
            // MinimumWidth，并挂 ColumnWidthChanged 兜底，防止拖窄或 Fill 重算裁掉列头。
            grid.DataBindingComplete += (s, e) => GridColumnPolicyWinForms.ApplyMinimumWidths(grid);
            GridColumnPolicyWinForms.ApplyMinimumWidths(grid);
            // M-3 · 空态占位：数据行为 0 时在表格区居中绘制指引，替代整片留白。
            // 只在 Paint 阶段绘制，不改列集合/绑定/布局，探针审计不受影响。
            grid.Paint += (s, e) =>
            {
                var g = (DataGridView)s;
                if (g.RowCount > 1) return; // AllowUserToAddRows 的新增行占位算 1
                const string hint = "暂无数据，点击【新增行】或【导入 CSV】开始录入";
                TextFormatFlags flags = TextFormatFlags.HorizontalCenter |
                                        TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak;
                TextRenderer.DrawText(e.Graphics, hint, g.Font,
                    new Rectangle(0, g.ColumnHeadersHeight, g.Width,
                                  Math.Max(0, g.Height - g.ColumnHeadersHeight)),
                    CadSectionTool.Core.UiDesignTokens.TextSecondary, flags);
            };
            return grid;
        }

        private static Button MakeButton(int x, int y, int w, string text, EventHandler handler)
        {
            var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 26) };
            b.Click += handler;
            return b;
        }

        /// <summary>UI 审查 M6：沿用 UiDesignTokens.Accent，只给主操作加边框，不引入新配色体系。</summary>
        private static Button MakePrimaryButton(int x, int y, int w, string text, EventHandler handler)
        {
            Button b = MakeButton(x, y, w, text, handler);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = CadSectionTool.Core.UiDesignTokens.Accent;
            b.FlatAppearance.BorderSize = 2;
            return b;
        }

        /// <summary>V3.28.7 · 按钮回显当前钻孔标注颜色（色块 + 中文色名）。</summary>
        private void RefreshBoreholeColorButton()
        {
            if (_btnBoreholeColor == null) return;
            int idx = GeologyStore.BoreholeLabelColorIndex > 0
                ? GeologyStore.BoreholeLabelColorIndex : 6;
            int rgb = StratigraphyPlot.ToRgb(idx);
            _btnBoreholeColor.BackColor = Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            _btnBoreholeColor.ForeColor = (idx == 2 || idx == 8) ? Color.Black : Color.White;
            _btnBoreholeColor.Text = StratigraphyPlot.AciName(idx);
        }

        /// <summary>V3.28.7 · 弹颜色对话框，RGB 映射最近 ACI，写入唯一入口并重绘按钮。</summary>
        private void PickBoreholeColor()
        {
            using (var dlg = new ColorDialog())
            {
                int cur = GeologyStore.BoreholeLabelColorIndex > 0
                    ? GeologyStore.BoreholeLabelColorIndex : 6;
                int rgb = StratigraphyPlot.ToRgb(cur);
                dlg.Color = Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
                dlg.FullOpen = true;
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;
                GeologyStore.BoreholeLabelColorIndex = StratigraphyPlot.NearestAciIndex(
                    dlg.Color.R, dlg.Color.G, dlg.Color.B);
                RefreshBoreholeColorButton();
            }
        }

        /// <summary>R3 · 恢复最近一次因切换剖面线而清空的录入；令牌只消费一次。</summary>
        private void UndoLastClear()
        {
            if (!GeologyStore.HasClearUndo)
            {
                AcadDialogHelper.Info(UiNoticeText.NoGeologyUndo);
                return;
            }
            int restored = GeologyStore.ClearUndoCount;
            if (!GeologyStore.UndoClear()) return;
            LoadFromStore();
            RefreshBoreholeColorButton();
            RefreshUndoButton();
            AcadDialogHelper.Info(UiNoticeText.GeologyUndoRestored(restored));
        }

        private void RefreshUndoButton()
        {
            if (_btnUndoClear == null) return;
            _btnUndoClear.Enabled = GeologyStore.HasClearUndo;
            _btnUndoClear.Text = GeologyStore.HasClearUndo
                ? "撤销清空（一次，" + GeologyStore.ClearUndoCount + "）"
                : "撤销清空（一次）";
        }

        private static Label MakeLabel(int x, int y, int w, string text)
        {
            return new Label { Text = text, Location = new Point(x, y), Size = new Size(w, 22) };
        }

        private static TextBox MakeText(int x, int y, int w)
        {
            return new TextBox { Location = new Point(x, y), Size = new Size(w, 24) };
        }

        private static void DeleteRow(DataGridView grid, DataTable table)
        {
            if (grid.CurrentRow != null && !grid.CurrentRow.IsNewRow && grid.CurrentRow.Index >= 0 &&
                grid.CurrentRow.Index < table.Rows.Count)
                table.Rows.RemoveAt(grid.CurrentRow.Index);
        }

        // ---------------- 载入 / 回写 ----------------

        private void LoadFromStore()
        {
            _loading = true;
            try
            {
            _tableAttitude.Rows.Clear();
            foreach (var a in GeologyStore.Attitudes)
                _tableAttitude.Rows.Add(a.Id ?? "", F(a.Mileage),
                    a.AutoElevation ? "" : F(a.Elevation),
                    F(a.DipAzimuth), F(a.TrueDip), a.Lithology ?? "", "");

            _tableCollar.Rows.Clear();
            foreach (var b in GeologyStore.Boreholes)
                _tableCollar.Rows.Add(b.HoleId ?? "",
                    b.CollarMileage.HasValue ? F(b.CollarMileage.Value) : "",
                    b.AutoCollarElevation ? "" : F(b.CollarZ),
                    b.CollarAzimuth.HasValue ? F(b.CollarAzimuth.Value) : "",
                    b.CollarInclination.HasValue ? F(b.CollarInclination.Value) : "",
                    F(b.TotalDepth),
                    b.HasWorldXY ? F(b.CollarX) : "",
                    b.HasWorldXY ? F(b.CollarY) : "",
                    b.FootprintProjection ? "垂足" : "",
                    b.ForceIntervalContinuity ? "" : "否");

            _tableInterval.Rows.Clear();
            foreach (var b in GeologyStore.Boreholes)
                foreach (var iv in b.Intervals)
                    _tableInterval.Rows.Add(b.HoleId ?? "", F(iv.FromDepth), F(iv.ToDepth),
                        iv.Code ?? "", iv.Name ?? "",
                        iv.Grade.HasValue ? SampleProjection.FormatGrade(iv.Grade, 3) : "", "");

            _tableSample.Rows.Clear();
            foreach (var s in SampleStore.Samples)
                _tableSample.Rows.Add(s.HoleId ?? "",
                    s.Mileage.HasValue ? F(s.Mileage.Value) : "",
                    s.AutoElevation ? "" : F(s.Elevation),
                    SampleProjection.FormatGrade(s.Grade, 3),
                    s.Lithology ?? "", s.Comment ?? "");

            _chkAttitude.Checked = GeologyStore.ShowAttitudes;
            _chkBorehole.Checked = GeologyStore.ShowBoreholes;
            _chkStrata.Checked = GeologyStore.ShowStrata;
            _chkSamples.Checked = SampleStore.ShowMarkers;
            _chkDetailedBorehole.Checked = GeologyStore.DetailedBorehole;
            RefreshBoreholeColorButton();   // V3.28.7 · 颜色按钮回显当前 ACI
            _txtAzimuth.Text = GeologyStore.SectionAzimuth.HasValue
                ? F(GeologyStore.SectionAzimuth.Value) : "";
            _txtStrataDipAz.Text = F(GeologyStore.StrataDipAzimuth);
            _txtStrataTrueDip.Text = F(GeologyStore.StrataTrueDip);
            _txtOffsetTol.Text = F(GeologyStore.OffsetTolerance);
            _txtSymbolPixels.Text = F0(GeologyStore.SymbolPixels);
            int lp = GeologyStore.LegendPosition == GeologyLegendPosition.TopRight ? 0
                : (GeologyStore.LegendPosition == GeologyLegendPosition.TopLeft ? 1 : 2);
            _cmbLegendPos.SelectedIndex = lp;

            double auto = GeologyStore.ResolveSectionAzimuth(GeologyStore.ProfileVertices);
            _lblSectionInfo.Text = "当前剖面线方位角 " + auto.ToString("F2", CultureInfo.InvariantCulture) +
                "°（里程增大方向）｜地形基准 " + (GeologyStore.Terrain == null ? 0 : GeologyStore.Terrain.Count) +
                " 点｜tan α' = tan α · cos θ，θ = 剖线方位 − 岩层倾向";
            RefreshCounts();
            RecalcApparentDip();
            RefreshLegend();
            RefreshUndoButton();
            }
            finally
            {
                _loading = false;
                RecalcIntervalThickness();
            }
        }

        private void RefreshCounts()
        {
            int survey = 0, intervals = _tableInterval.Rows.Count;
            foreach (var b in GeologyStore.Boreholes) survey += b.Survey == null ? 0 : b.Survey.Count;

            // V3.28.0 · 总孔深 vs 分层累加 实时对照：提示用户数据是否对应总孔深。
            var totalByHole = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in _tableCollar.Rows)
            {
                if (row.RowState == DataRowState.Deleted) continue;
                string h = S(row["孔号"]); if (h.Length == 0) continue;
                double d; if (TryDouble(S(row["孔深"]), out d)) totalByHole[h] = d;
            }
            var sumByHole = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in _tableInterval.Rows)
            {
                if (row.RowState == DataRowState.Deleted) continue;
                string h = S(row["孔号"]); if (h.Length == 0) continue;
                double f, t;
                if (TryDouble(S(row["自(m)"]), out f) && TryDouble(S(row["至(m)"]), out t) && t > f)
                    sumByHole[h] = (sumByHole.ContainsKey(h) ? sumByHole[h] : 0) + (t - f);
            }
            var depthInfo = new List<string>();
            foreach (var kv in totalByHole)
            {
                double sum = sumByHole.ContainsKey(kv.Key) ? sumByHole[kv.Key] : 0;
                if (Math.Abs(sum - kv.Value) > 1e-6)
                    depthInfo.Add(kv.Key + " 总孔深" + kv.Value.ToString("F1", CultureInfo.InvariantCulture) +
                        "/分层累加" + sum.ToString("F1", CultureInfo.InvariantCulture));
            }

            _lblBoreholeInfo.Text = "孔口 " + _tableCollar.Rows.Count + " 行，分层 " + intervals +
                " 段（表格可直接编辑；提交时自动归并为连续并对应总孔深）" +
                (depthInfo.Count > 0 ? " ｜ 提示：" + string.Join("，", depthInfo.ToArray()) : "");
            _lblSampleInfo.Text = "样品 " + _tableSample.Rows.Count +
                " 件；显示开关在「显示 / 外推 / 图例」页。";
        }

        /// <summary>
        /// V3.28.0 · 实时计算每一分层的层厚（至−自）填入只读「层厚(m)」列；
        /// 自/至任一改动都重算。设置单元格时只在值变化时写入，避免触发递归。
        /// </summary>
        private void RecalcIntervalThickness()
        {
            if (_loading) return;
            foreach (DataRow row in _tableInterval.Rows)
            {
                if (row.RowState == DataRowState.Deleted) continue;
                double from, to;
                string val;
                if (TryDouble(S(row["自(m)"]), out from) && TryDouble(S(row["至(m)"]), out to) && to > from)
                    val = (to - from).ToString("F1", CultureInfo.InvariantCulture);
                else
                    val = "";
                if (S(row["层厚(m)"]) != val) row["层厚(m)"] = val;
            }
        }

        /// <summary>
        /// V3.28.0 · 分层表格级联：改「至」→下一行「自」续接；改「自」→上一行「至」续接（同孔才联动）。
        /// 同时重算层厚。借此实现「上下分层自动填写」。
        /// </summary>
        private void OnIntervalCellChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_loading || _ivCascade) return;
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var grid = sender as DataGridView;
            if (grid == null) return;
            string col = grid.Columns[e.ColumnIndex].Name;
            if (col != "自(m)" && col != "至(m)")
            {
                RecalcIntervalThickness();
                return;
            }
            if (e.RowIndex >= _tableInterval.Rows.Count) return; // 新行占位，不在 DataTable 内
            _ivCascade = true;
            try
            {
                if (col == "至(m)")
                {
                    double to;
                    if (TryDouble(S(_tableInterval.Rows[e.RowIndex]["至(m)"]), out to) &&
                        e.RowIndex + 1 < _tableInterval.Rows.Count)
                    {
                        var next = _tableInterval.Rows[e.RowIndex + 1];
                        if (next.RowState != DataRowState.Deleted &&
                            S(next["孔号"]) == S(_tableInterval.Rows[e.RowIndex]["孔号"]))
                        {
                            double nf; bool hasNext = TryDouble(S(next["自(m)"]), out nf);
                            if (!hasNext || Math.Abs(nf - to) > 1e-6)
                                next["自(m)"] = F(to);
                        }
                    }
                }
                else if (col == "自(m)")
                {
                    double from;
                    if (TryDouble(S(_tableInterval.Rows[e.RowIndex]["自(m)"]), out from) && e.RowIndex - 1 >= 0)
                    {
                        var prev = _tableInterval.Rows[e.RowIndex - 1];
                        if (prev.RowState != DataRowState.Deleted &&
                            S(prev["孔号"]) == S(_tableInterval.Rows[e.RowIndex]["孔号"]))
                        {
                            double pt; bool hasPrev = TryDouble(S(prev["至(m)"]), out pt);
                            if (!hasPrev || Math.Abs(pt - from) > 1e-6)
                                prev["至(m)"] = F(from);
                        }
                    }
                }
            }
            finally { _ivCascade = false; }
            RecalcIntervalThickness();
        }

        private void RecalcApparentDip()
        {
            if (_recalcGuard) return;
            _recalcGuard = true;
            try
            {
                double az = ParseSectionAzimuth();
                foreach (DataRow row in _tableAttitude.Rows)
                {
                    if (row.RowState == DataRowState.Deleted) continue;
                    double mileage, dipAz, trueDip;
                    // V3.26.0 · 高程可空，不再参与视倾角计算。
                    if (!TryD(row["里程"], out mileage) ||
                        !TryD(row["倾向方位角"], out dipAz) || !TryD(row["真倾角"], out trueDip))
                    { row["视倾角"] = ""; continue; }
                    var r = ApparentDip.Resolve(dipAz, trueDip, az);
                    row["视倾角"] = ApparentDip.Format(r, 2);
                }
            }
            finally { _recalcGuard = false; }
        }

        private double ParseSectionAzimuth()
        {
            double v;
            if (double.TryParse(_txtAzimuth.Text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out v))
                return ApparentDip.NormalizeAzimuth(v);
            return GeologyStore.ResolveSectionAzimuth(GeologyStore.ProfileVertices);
        }

        /// <summary>四张表格是唯一写入口：确定时一次性解析落到会话态。</summary>
        private void CommitTables()
        {
            var errors = new List<string>();

            // --- 产状 ---
            var attitudes = new List<AttitudeRecord>();
            foreach (DataRow row in _tableAttitude.Rows)
            {
                if (row.RowState == DataRowState.Deleted) continue;
                string id = S(row["编号"]), lith = S(row["岩性"]);
                string sm = S(row["里程"]), se = S(row["高程(留空吸附)"]);
                string sa = S(row["倾向方位角"]), sd = S(row["真倾角"]);
                if (sm.Length == 0 && se.Length == 0 && sa.Length == 0 && sd.Length == 0 && id.Length == 0) continue;
                double m, a, d;
                if (!TryDouble(sm, out m) || !TryDouble(sa, out a) || !TryDouble(sd, out d))
                { errors.Add("产状 " + (id.Length > 0 ? id : "?") + "：里程/倾向/真倾角非数值"); continue; }
                double e;
                bool autoE = !TryDouble(se, out e);
                attitudes.Add(new AttitudeRecord
                {
                    Id = id, Mileage = m, Elevation = autoE ? 0 : e,
                    AutoElevation = autoE, DipAzimuth = a, TrueDip = d, Lithology = lith
                });
            }
            GeologyStore.Attitudes = attitudes;

            // --- 钻孔孔口（保留已导入的测斜） ---
            var oldSurvey = new Dictionary<string, List<SurveyStation>>(StringComparer.OrdinalIgnoreCase);
            if (!_clearSurvey)
                foreach (var b in GeologyStore.Boreholes)
                    if (b != null && b.Survey != null && b.Survey.Count > 0)
                        oldSurvey[b.HoleId ?? ""] = new List<SurveyStation>(b.Survey);

            var boreholes = new List<Borehole>();
            var index = new Dictionary<string, Borehole>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in _tableCollar.Rows)
            {
                if (row.RowState == DataRowState.Deleted) continue;
                string hole = S(row["孔号"]);
                string sMile = S(row["里程"]), sX = S(row["X(东)选填"]), sY = S(row["Y(北)选填"]);
                string sZ = S(row["孔口高程(留空吸附)"]), sAz = S(row["方位角"]);
                string sInc = S(row["倾角"]), sDepth = S(row["孔深"]);
                string sProj = S(row["投影方式(选填)"]);
                string sContinuity = _tableCollar.Columns.Contains("分层续接(选填)") ? S(row["分层续接(选填)"]) : "";
                if (hole.Length == 0 && sMile.Length == 0 && sX.Length == 0 && sY.Length == 0) continue;
                if (hole.Length == 0) { errors.Add("钻孔：孔号为空，已忽略该行"); continue; }

                double? mile = NullableDouble(sMile);
                double x = 0, y = 0;
                bool hasXY = TryDouble(sX, out x) && TryDouble(sY, out y);
                if (!mile.HasValue && !hasXY)
                { errors.Add("钻孔 " + hole + "：里程与 X/Y 均未填"); continue; }
                double z;
                bool autoZ = !TryDouble(sZ, out z);

                var bh = new Borehole
                {
                    HoleId = hole,
                    CollarMileage = mile,
                    HasWorldXY = hasXY,
                    FootprintProjection = IsFootprint(sProj) && hasXY,
                    CollarX = hasXY ? x : 0, CollarY = hasXY ? y : 0,
                    CollarZ = autoZ ? 0 : z,
                    AutoCollarElevation = autoZ,
                    TotalDepth = DefaultDouble(sDepth, 0),
                    CollarAzimuth = NullableDouble(sAz),
                    CollarInclination = NullableDouble(sInc),
                    ForceIntervalContinuity = !IsNoContinuity(sContinuity)
                };
                List<SurveyStation> sv;
                if (oldSurvey.TryGetValue(hole, out sv)) bh.Survey = sv;
                boreholes.Add(bh);
                index[hole] = bh;
            }

            // --- 分层表按孔号归并（先收集原始分段，再统一归并）---
            var rawIntervals = new Dictionary<string, List<LithologyInterval>>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in _tableInterval.Rows)
            {
                if (row.RowState == DataRowState.Deleted) continue;
                string hole = S(row["孔号"]), sa = S(row["自(m)"]), sb = S(row["至(m)"]);
                string code = S(row["岩性代号"]), name = S(row["岩性名称"]), sg = S(row["品位"]);
                if (hole.Length == 0 && sa.Length == 0 && sb.Length == 0) continue;
                double from, to;
                if (!TryDouble(sa, out from) || !TryDouble(sb, out to) || to <= from)
                { errors.Add("分层 " + (hole.Length > 0 ? hole : "?") + "：自/至非数值或区间倒置"); continue; }
                Borehole bh;
                if (!index.TryGetValue(hole, out bh))
                {
                    bh = new Borehole { HoleId = hole, CollarMileage = 0 };
                    boreholes.Add(bh);
                    index[hole] = bh;
                }
                if (!rawIntervals.ContainsKey(hole)) rawIntervals[hole] = new List<LithologyInterval>();
                rawIntervals[hole].Add(new LithologyInterval
                {
                    FromDepth = from, ToDepth = to,
                    Code = code, Name = name, Grade = NullableDouble(sg)
                });
            }
            // V3.28.0 · 归并：连续 + 末段对应总孔深（上下分层自动续接、对应总孔深）。
            var normNotes = new List<string>();
            foreach (var kv in index)
            {
                var bh = kv.Value;
                List<LithologyInterval> raw;
                if (!rawIntervals.TryGetValue(kv.Key, out raw)) raw = new List<LithologyInterval>();
                bh.Intervals = raw;
                List<string> n;
                bh.Intervals = BoreholeGeometry.NormalizeIntervals(bh, out n, bh.ForceIntervalContinuity);
                if (n.Count > 0) normNotes.AddRange(n);
            }
            GeologyStore.Boreholes = boreholes;
            _clearSurvey = false;

            // --- 样品 ---
            var samples = new List<SamplePoint>();
            foreach (DataRow row in _tableSample.Rows)
            {
                if (row.RowState == DataRowState.Deleted) continue;
                string hole = S(row["孔号"]), sm = S(row["里程"]);
                string se = S(row["高程(留空吸附)"]), sg = S(row["品位"]);
                string lith = S(row["岩性"]), comm = S(row["备注"]);
                if (hole.Length == 0 && sm.Length == 0 && se.Length == 0 && sg.Length == 0) continue;
                double m;
                if (!TryDouble(sm, out m))
                { errors.Add("样品 " + (hole.Length > 0 ? hole : "?") + "：里程非数值"); continue; }
                double e;
                bool autoE = !TryDouble(se, out e);
                samples.Add(new SamplePoint
                {
                    HoleId = hole, Mileage = m, Elevation = autoE ? 0 : e,
                    AutoElevation = autoE, Grade = NullableDouble(sg),
                    Lithology = lith, Comment = comm
                });
            }
            SampleStore.Samples = samples;

            // --- 显示与口径（唯一写入口） ---
            GeologyStore.ShowAttitudes = _chkAttitude.Checked;
            GeologyStore.ShowBoreholes = _chkBorehole.Checked;
            GeologyStore.ShowStrata = _chkStrata.Checked;
            SampleStore.ShowMarkers = _chkSamples.Checked;
            double az;
            GeologyStore.SectionAzimuth = TryDouble(_txtAzimuth.Text.Trim(), out az)
                ? (double?)ApparentDip.NormalizeAzimuth(az) : null;
            GeologyStore.StrataDipAzimuth = DefaultDouble(_txtStrataDipAz.Text, 0);
            GeologyStore.StrataTrueDip = DefaultDouble(_txtStrataTrueDip.Text, 0);
            double tol = DefaultDouble(_txtOffsetTol.Text, 5);
            GeologyStore.OffsetTolerance = tol < 0 ? 0 : tol;
            double px = DefaultDouble(_txtSymbolPixels.Text, 34);
            GeologyStore.SymbolPixels = ApparentDip.Clamp(px, 16, 80);
            GeologyStore.LegendPosition = _cmbLegendPos.SelectedIndex == 1
                ? GeologyLegendPosition.TopLeft
                : (_cmbLegendPos.SelectedIndex == 2 ? GeologyLegendPosition.None
                    : GeologyLegendPosition.TopRight);
            GeologyStore.DetailedBorehole = _chkDetailedBorehole.Checked;

            if (errors.Count > 0 || normNotes.Count > 0)
            {
                var sb = new StringBuilder();
                if (errors.Count > 0)
                    sb.AppendLine("以下行无法解析，已忽略：").AppendLine(string.Join("\r\n", errors.ToArray()));
                if (normNotes.Count > 0)
                    sb.AppendLine("分层已自动归并（连续 + 对应总孔深）：").AppendLine(string.Join("\r\n", normNotes.ToArray()));
                AcadDialogHelper.Info(UiNoticeText.GeologyCommitResult(errors.Count > 0, sb.ToString()));
            }
        }

        // ---------------- 导入 / 导出 ----------------

        private void ImportCsv(GeologyCsvKind kind)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "CSV文件 (*.csv)|*.csv|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                dlg.Title = "导入 " + KindName(kind) + " CSV";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;
                GeologyCsvReport report;
                string message;
                if (!GeologyCsvService.TryLoad(dlg.FileName, kind, out report, out message))
                {
                    AcadDialogHelper.Error(UiNoticeText.ImportFailedFor(message));
                    return;
                }
                // V3.42.0/I-08 + V3.61.0/F03 · 含错误行的报告整批不落库；
                // 必须先判错误再决定是否提交编辑窗草稿，否则"导入未执行"却已把草稿
                // 绕过【确定】的文档归属校验写进全局 GeologyStore。
                bool rejected = report.Errors != null && report.Errors.Count > 0;
                if (rejected)
                {
                    AcadDialogHelper.Info(UiNoticeText.ImportRejected(report.Summary()));
                    return;
                }
                CommitTables();
                GeologyCsvService.Apply(report);
                LoadFromStore();
                if (report.Skipped > 0)
                    AcadDialogHelper.Info(UiNoticeText.ImportCompletedWithSkips(report.Summary()));
            }
        }

        private static string KindName(GeologyCsvKind kind)
        {
            switch (kind)
            {
                case GeologyCsvKind.Attitude: return "产状";
                case GeologyCsvKind.Collar: return "孔口";
                case GeologyCsvKind.Survey: return "测斜";
                default: return "分层";
            }
        }

        /// <summary>分层 CSV 直接进表格，不绕过唯一写入口。</summary>
        private void ImportIntervalTable()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "CSV文件 (*.csv)|*.csv|所有文件 (*.*)|*.*";
                dlg.Title = "导入分层 CSV";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;
                GeologyCsvReport report;
                string message;
                if (!GeologyCsvService.TryLoad(dlg.FileName, GeologyCsvKind.Interval, out report, out message))
                {
                    AcadDialogHelper.Error(UiNoticeText.ImportFailedFor(message));
                    return;
                }
                // M01 · 与 ImportCsv 的 I-08 保护同源：含错误行整批拒绝，0 行落表。
                if (report.Errors != null && report.Errors.Count > 0)
                {
                    AcadDialogHelper.Info(UiNoticeText.ImportRejected(report.Summary()));
                    return;
                }
                _loading = true;
                try
                {
                foreach (var row in report.IntervalRows)
                {
                    var iv = row.Item2;
                    _tableInterval.Rows.Add(row.Item1 ?? "", F(iv.FromDepth), F(iv.ToDepth),
                        iv.Code ?? "", iv.Name ?? "",
                        iv.Grade.HasValue ? SampleProjection.FormatGrade(iv.Grade, 3) : "", "");
                }
                }
                finally { _loading = false; RecalcIntervalThickness(); }
                RefreshCounts();
                if (report.Skipped > 0)
                    AcadDialogHelper.Info(UiNoticeText.ImportCompletedWithSkips(report.Summary()));
            }
        }

        private void ExportIntervalTable()
        {
            var rows = new List<Tuple<string, LithologyInterval>>();
            foreach (DataRow row in _tableInterval.Rows)
            {
                if (row.RowState == DataRowState.Deleted) continue;
                double from, to;
                if (!TryDouble(S(row["自(m)"]), out from) || !TryDouble(S(row["至(m)"]), out to)) continue;
                rows.Add(new Tuple<string, LithologyInterval>(S(row["孔号"]),
                    new LithologyInterval
                    {
                        FromDepth = from, ToDepth = to,
                        Code = S(row["岩性代号"]), Name = S(row["岩性名称"]),
                        Grade = NullableDouble(S(row["品位"]))
                    }));
            }
            SaveText("分层表.csv", "导出分层表", GeologyCsvService.ToIntervalCsv(rows));
        }

        private void ImportSampleCsv()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "CSV文件 (*.csv)|*.csv|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                dlg.Title = "导入样品 CSV";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;
                SampleCsvReport report;
                string message;
                if (!SampleCsvService.TryLoad(dlg.FileName, out report, out message))
                {
                    AcadDialogHelper.Error(UiNoticeText.ImportFailedFor(message));
                    return;
                }
                // M01 · 与 ImportCsv 的 I-08 保护同源：含错误行整批拒绝，0 行落表。
                if (report.Errors != null && report.Errors.Count > 0)
                {
                    AcadDialogHelper.Info(UiNoticeText.ImportRejected(report.Summary()));
                    return;
                }
                foreach (var r in report.Rows)
                    _tableSample.Rows.Add(r.HoleId ?? "",
                        r.Mileage.HasValue ? F(r.Mileage.Value) : "",
                        r.AutoElevation ? "" : F(r.Elevation),
                        SampleProjection.FormatGrade(r.Grade, 3), r.Lithology ?? "", r.Comment ?? "");
                RefreshCounts();
                if (report.Skipped > 0)
                    AcadDialogHelper.Info(UiNoticeText.ImportCompletedWithSkips(report.Summary()));
            }
        }

        private void ExportSampleCsv()
        {
            CommitTables();
            if (SampleStore.Samples.Count == 0)
            {
                AcadDialogHelper.Info(UiNoticeText.NoSampleToExport);
                return;
            }
            var verts = GeologyStore.ProfileVertices ?? new List<Point3d>();
            var spine = new ProfileSpine(new List<Point3d>(verts));
            SaveText("样品品位导出.csv", "导出样品 / 分段平均品位",
                SampleCsvService.ToCsv(SampleStore.Samples, spine));
        }

        private void SaveText(string defaultName, string title, string content)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV文件 (*.csv)|*.csv|所有文件 (*.*)|*.*";
                dlg.FileName = defaultName;
                dlg.Title = title;
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dlg.FileName, content, new UTF8Encoding(true));
                    AcadDialogHelper.Info(UiNoticeText.ExportedTo(dlg.FileName));
                }
                catch (Exception ex)
                {
                    AcadDialogHelper.Error(UiNoticeText.ExportFailedFor(ex.Message));
                }
            }
        }

        private void ClearBoreholeDetails()
        {
            _tableInterval.Rows.Clear();
            _clearSurvey = true;
            foreach (var b in GeologyStore.Boreholes) b.Survey = new List<SurveyStation>();
            RefreshCounts();
            RefreshLegend();
        }

        private void ExportAll()
        {
            CommitTables();
            var verts = GeologyStore.ProfileVertices ?? new List<Point3d>();
            var snap = GeologyStore.Snapshot(verts).ForExport(); // I-07：导出用全量快照，不受显示开关影响
            var plot = BuildPlot(true);
            SaveText("地质成果表_产状_钻孔_分层_样品.csv", "导出地质成果表",
                GeologyCsvService.ToCsv(snap, plot));
        }

        // ---------------- 图例 / 告警预览 ----------------

        private void RefreshLegend()
        {
            var plot = BuildPlot();
            var sb = new StringBuilder();
            sb.AppendLine(plot.Summary());
            sb.AppendLine("绘制指令：线 " + plot.Lines.Count + " 条，点 " + plot.Dots.Count +
                " 个，标注 " + plot.Labels.Count + " 个（图层顺序与标签避让已编译）");
            sb.AppendLine();
            sb.AppendLine("代号".PadRight(18) + "岩性名称".PadRight(22) + "颜色索引");
            foreach (var it in plot.Legend)
                sb.AppendLine((it.Code ?? "").PadRight(18) + (it.Name ?? "").PadRight(22) + it.ColorIndex);
            if (plot.Legend.Count == 0)
                sb.AppendLine("（暂无岩性代号：填写产状「岩性」或分层「岩性代号」后生成）");

            // V3.28.0 · 钻孔柱状分层表：孔口标高（未填时吸附地形线）+ 逐层厚度，满足「每个分层标注层厚及表格」。
            if (plot.Boreholes.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【钻孔柱状分层表】孔口标高（未填自动吸附地形线）与逐层厚度");
                foreach (var pbh in plot.Boreholes)
                {
                    double collarE = pbh.Track.Count > 0 ? pbh.Track[0].Elevation : 0;
                    double total = pbh.Track.Count > 0 ? pbh.Track[pbh.Track.Count - 1].Depth : 0;
                    sb.AppendLine("  " + (pbh.HoleId ?? "") + " 孔口标高 " + collarE.ToString("F1", CultureInfo.InvariantCulture) +
                        "m ｜ 总孔深 " + total.ToString("F1", CultureInfo.InvariantCulture) + "m ｜ " + pbh.Intervals.Count + " 层");
                    foreach (var iv in pbh.Intervals)
                    {
                        double th = iv.ToDepth - iv.FromDepth;
                        string g = iv.Grade.HasValue ? (" 品位" + iv.Grade.Value.ToString("F2", CultureInfo.InvariantCulture)) : "";
                        sb.AppendLine("    " + iv.FromDepth.ToString("F1", CultureInfo.InvariantCulture) + "–" +
                            iv.ToDepth.ToString("F1", CultureInfo.InvariantCulture) + "m 厚" +
                            th.ToString("F1", CultureInfo.InvariantCulture) + "m " + (iv.Code ?? "") +
                            (iv.Name != null && iv.Name.Length > 0 ? ("(" + iv.Name + ")") : "") + g);
                    }
                }
            }
            if (plot.Warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("【图面可见性告警】以下对象落在当前窗口之外，出图时不可见：");
                foreach (var w in plot.Warnings) sb.AppendLine("  · " + w);
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("【图面可见性】所有对象均在窗口内。");
            }
            _txtPreview.Text = sb.ToString();
        }

        /// <summary>
        /// 用当前会话状态编译绘图指令（与预览/成图器同一真源）。
        /// V3.42.0/I-07 · forExport=true 时用全量快照（显示开关全开），导出成果表不受 Show* 影响。
        /// </summary>
        private GeologyPlotResult BuildPlot(bool forExport = false)
        {
            var verts = GeologyStore.ProfileVertices ?? new List<Point3d>();
            var spine = new ProfileSpine(new List<Point3d>(verts));
            double sMax = spine.TotalLength > 0 ? spine.TotalLength : 100.0;
            var terrain = GeologyStore.Terrain ?? new List<TerrainNode>();
            double minE, maxE;
            if (!TerrainProfile.Extent(terrain, out minE, out maxE)) { minE = 0; maxE = 100; }
            foreach (var a in GeologyStore.Attitudes) Track(ref minE, ref maxE, a.Elevation);
            foreach (var b in GeologyStore.Boreholes)
            { Track(ref minE, ref maxE, b.CollarZ - b.TotalDepth); Track(ref minE, ref maxE, b.CollarZ); }
            foreach (var s in SampleStore.Samples) Track(ref minE, ref maxE, s.Elevation);
            double pad = Math.Max((maxE - minE) * 0.15, 1.0);
            minE -= pad; maxE += pad;
            var snap = GeologyStore.Snapshot(verts);
            if (forExport) snap = snap.ForExport();
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = sMax, MinE = minE, MaxE = maxE,
                SymbolMeters = 0, Spine = spine, SectionLength = sMax,
                LegendPosition = snap.LegendPosition,
                DetailedBorehole = snap.DetailedBorehole
            };
            return GeologyPlot.Build(snap, ctx);
        }

        private static void Track(ref double minE, ref double maxE, double v)
        {
            if (v < minE) minE = v;
            if (v > maxE) maxE = v;
        }

        private void BtnOk_Click()
        {
            // V3.40.0 / S-01 · 归属校验：捕获了有效文档时，若已切换到别的图或文档已关闭，
            // 拒绝把本窗数据写入全局 GeologyStore，杜绝 A 的录入串到 B 的隔离作用域。
            // 无有效文档（NoDocumentKey）时保持旧行为，不影响无文档入口。
            if (_claim != null &&
                !string.Equals(_claim.DocId, CadSectionTool.Core.SectionSession.NoDocumentKey,
                    StringComparison.OrdinalIgnoreCase))
            {
                var decision = CadSectionTool.Commands.SectionToolCommand
                    .CheckClaimForUi(_claim);
                if (!decision.AllowCommit)
                {
                    CadSectionTool.UI.AcadDialogHelper.Info(
                        UiNoticeText.ClaimRejected("地质数据"));
                    return; // 保留表格草稿、不关闭窗口
                }
            }
            CommitTables();
            var verts = GeologyStore.ProfileVertices ?? new List<Point3d>();
            var snap = GeologyStore.Snapshot(verts);
            _lblSectionInfo.Text = "当前剖面线方位角 " +
                snap.SectionAzimuth.ToString("F2", CultureInfo.InvariantCulture) + "°｜已应用";
            RefreshLegend();
            DialogResult = DialogResult.OK;
            // 非模态窗口：设 DialogResult 不会自动关闭，必须显式 Close 才会触发 FormClosed 回调。
            Close();
        }

        // ---------------- 解析小工具 ----------------

        private static string S(object o) { return (o as string ?? "").Trim(); }

        // V3.28.2 · A 方案投影方式判定，与 GeologyCsvService 口径一致。
        private static bool IsFootprint(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            return s == "垂足" || s == "垂足投影" || s == "投影" ||
                   s == "a" || s == "footprint" || s == "projection";
        }

        /// <summary>R2/P0-3 · 分层续接列：留空/「是」维持默认续接；「否」/「不续接」/no/false 关闭。</summary>
        private static bool IsNoContinuity(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            return s == "否" || s == "不续接" || s == "no" || s == "false" || s == "0";
        }

        private static bool TryD(object o, out double v)
        {
            return double.TryParse((o as string ?? ""), NumberStyles.Float,
                CultureInfo.InvariantCulture, out v);
        }

        private static bool TryDouble(string raw, out double v)
        {
            return double.TryParse((raw ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static double? NullableDouble(string raw)
        {
            double v;
            return TryDouble(raw, out v) ? (double?)v : null;
        }

        private static double DefaultDouble(string raw, double def)
        {
            double v;
            return TryDouble(raw, out v) ? v : def;
        }

        private static string F(double v)
        {
            return v.ToString("F3", CultureInfo.InvariantCulture);
        }

        private static string F0(double v)
        {
            return v.ToString("F0", CultureInfo.InvariantCulture);
        }
    }
}
