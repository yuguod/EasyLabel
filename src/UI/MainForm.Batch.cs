using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using EasyLabel.Core;

namespace EasyLabel.UI
{
    public sealed partial class MainForm
    {
        /// <summary>动态字段列的 DataPropertyName 前缀，用于在 CellFormatting 里识别并回填值。</summary>
        private const string FieldColumnPrefix = "__field__";

        private DataGridView _batchGrid;
        private BindingList<BatchRow> _batchBinding;
        private List<BatchRow> _batchRows = new List<BatchRow>();
        private LabelPreviewControl _batchPreview;
        private Label _batchInfo;
        private Label _batchWarnings;
        private Label _batchSummary;
        private ComboBox _batchLabelSize;
        private ComboBox _batchLayout;
        private ComboBox _batchBarcodeType;
        private ComboBox _batchQrEcc;
        private CheckBox _batchBarcodeEnabled;
        private CheckBox _batchQrEnabled;
        private CheckBox _batchFallback;
        private CheckBox _batchShowHri;
        private CheckBox _batchOnlySelected;
        private NumericUpDown _batchCopies;
        private NumericUpDown _batchMarginTop;
        private NumericUpDown _batchMarginBottom;
        private NumericUpDown _batchMarginLeft;
        private NumericUpDown _batchMarginRight;
        private ComboBox _batchFontSize;
        private ComboBox _batchFontFamily;
        private ComboBox _batchTextAlign;
        private CheckBox _batchBold;
        private NumericUpDown _batchBarcodeScale;
        private NumericUpDown _batchQrScale;
        private Button _batchPrint;
        private Button _batchSaveZpl;
        private Button _batchImport;
        private Button _batchSequence;
        private Button _batchLayoutEdit;
        private LayoutPlan _batchLayoutPlan;
        private FreeLayout _batchFreeLayout;
        private Label _batchFreeSummary;
        private bool _batchLoading;
        private bool _batchPrinting;
        private FlowLayoutPanel _batchRightFlow;

        private Panel BuildBatchPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };

            var toolbar = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(14, 10, 14, 8)
            };
            toolbar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawLine(pen, 0, toolbar.Height - 1, toolbar.Width, toolbar.Height - 1);
            };

            var left = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.White,
                AutoScroll = true,
                AutoScrollMargin = new Size(0, 0)
            };
            _batchImport = UiKit.PrimaryButton("导入 Excel/CSV");
            _batchImport.Size = new Size(150, 36);
            _batchImport.Click += (s, e) => ImportBatch();
            var template = UiKit.SecondaryButton("导入模板");
            template.Size = new Size(72, 36);
            template.Click += (s, e) => SaveTemplate();
            _batchSequence = UiKit.SecondaryButton("序列…");
            _batchSequence.Size = new Size(80, 36);
            _batchSequence.Click += (s, e) => GenerateSequence();
            _batchLayoutEdit = UiKit.SecondaryButton("布局编辑…");
            _batchLayoutEdit.Size = new Size(86, 36);
            _batchLayoutEdit.Click += (s, e) => EditBatchLayout();
            var asset = UiKit.SecondaryButton("资产标签…");
            asset.Size = new Size(86, 36);
            asset.Click += (s, e) => AssetLabel();
            var clear = UiKit.SecondaryButton("清空");
            clear.Size = new Size(50, 36);
            clear.Click += (s, e) => ClearBatch();
            var all = UiKit.LinkButton("全选");
            all.AutoSize = false;
            all.Size = new Size(52, 36);
            all.Margin = new Padding(2, 3, 2, 3);
            all.Click += (s, e) => SelectAll(true);
            var none = UiKit.LinkButton("全不选");
            none.AutoSize = false;
            none.Size = new Size(64, 36);
            none.Margin = new Padding(2, 3, 2, 3);
            none.Click += (s, e) => SelectAll(false);
            left.Controls.Add(_batchImport);
            left.Controls.Add(template);
            left.Controls.Add(_batchSequence);
            left.Controls.Add(_batchLayoutEdit);
            left.Controls.Add(asset);
            left.Controls.Add(clear);
            left.Controls.Add(all);
            left.Controls.Add(none);

            var right = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                Width = 410,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Color.White
            };
            var copiesLabel = Theme.Label("份数", 8.8f, Theme.Muted);
            copiesLabel.Margin = new Padding(0, 10, 4, 0);
            _batchCopies = UiKit.Numeric(1, 999, 1);
            _batchCopies.Width = 62;
            _batchCopies.Margin = new Padding(0, 3, 8, 0);
            _batchOnlySelected = UiKit.Check("仅勾选行", true);
            _batchOnlySelected.Margin = new Padding(0, 10, 8, 0);
            _batchSaveZpl = UiKit.SecondaryButton("保存 ZPL");
            _batchSaveZpl.Size = new Size(92, 36);
            _batchSaveZpl.Click += (s, e) => SaveBatchZpl();
            _batchPrint = UiKit.PrimaryButton("打印");
            _batchPrint.Size = new Size(78, 36);
            _batchPrint.Click += async (s, e) => await PrintBatchAsync();
            right.Controls.Add(copiesLabel);
            right.Controls.Add(_batchCopies);
            right.Controls.Add(_batchOnlySelected);
            right.Controls.Add(_batchSaveZpl);
            right.Controls.Add(_batchPrint);

            toolbar.Controls.Add(left);
            toolbar.Controls.Add(right);

            var gridHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card };
            var gridCard = new CardPanel("标签数据") { AutoFitHeight = false };
            _batchGrid = new DataGridView { Dock = DockStyle.Fill, AutoGenerateColumns = false };
            Theme.StyleGrid(_batchGrid);
            _batchGrid.CellValueChanged += (s, e) => OnBatchCellChanged();
            _batchGrid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_batchGrid.IsCurrentCellDirty) _batchGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            _batchGrid.SelectionChanged += (s, e) => UpdateBatchPreview();
            _batchGrid.CellFormatting += (s, e) => FormatBatchCell(e);
            _batchGrid.CellToolTipTextNeeded += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                string prop = _batchGrid.Columns[e.ColumnIndex].DataPropertyName;
                if (prop == "Text" || prop == "Barcode" || prop == "Qr" ||
                    (prop != null && prop.StartsWith(FieldColumnPrefix, StringComparison.Ordinal)))
                    e.ToolTipText = Convert.ToString(_batchGrid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value);
            };
            _batchGrid.DataError += (s, e) =>
            {
                Logger.Error("批量表格数据错误：" + e.Exception.Message);
                e.ThrowException = false;
            };

            var cSelected = new DataGridViewCheckBoxColumn
            {
                HeaderText = "选",
                DataPropertyName = "Selected",
                Width = Theme.S(42),
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            var cRow = new DataGridViewTextBoxColumn
            {
                HeaderText = "行",
                DataPropertyName = "RowNumber",
                Width = Theme.S(52),
                ReadOnly = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            var cText = new DataGridViewTextBoxColumn
            {
                HeaderText = "文本",
                DataPropertyName = "Text",
                FillWeight = 110,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            var cBarcode = new DataGridViewTextBoxColumn
            {
                HeaderText = "一维码",
                DataPropertyName = "Barcode",
                FillWeight = 60,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            var cQr = new DataGridViewTextBoxColumn
            {
                HeaderText = "二维码",
                DataPropertyName = "Qr",
                FillWeight = 80,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            var cStatus = new DataGridViewTextBoxColumn
            {
                HeaderText = "状态",
                DataPropertyName = "Status",
                Width = Theme.S(72),
                ReadOnly = true,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            _batchGrid.Columns.AddRange(cSelected, cRow, cText, cBarcode, cQr, cStatus);

            _batchSummary = Theme.Label("尚未导入数据", 8.6f, Theme.Muted);
            _batchSummary.Dock = DockStyle.Bottom;
            _batchSummary.Height = 26;
            _batchSummary.TextAlign = ContentAlignment.MiddleLeft;
            _batchSummary.Padding = new Padding(4, 0, 0, 0);

            gridHost.Controls.Add(_batchGrid);
            gridHost.Controls.Add(_batchSummary);
            gridCard.Content.Controls.Add(gridHost);

            var rightFlow = UiKit.Flow();
            rightFlow.Padding = new Padding(0);
            rightFlow.SizeChanged += (s, e) => UiKit.FitCardWidths(rightFlow);
            BuildBatchPreviewCard(rightFlow);
            BuildBatchOptionsCard(rightFlow);
            _batchRightFlow = rightFlow;

            var content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
            gridCard.Dock = DockStyle.None;
            rightFlow.Dock = DockStyle.None;
            content.Controls.Add(gridCard);
            content.Controls.Add(rightFlow);

            Action layout = () =>
            {
                int w = content.ClientSize.Width;
                int h = content.ClientSize.Height;
                if (w < 100 || h < 100) return;
                int left = (int)(w * 0.64);
                int minRight = Math.Min(Theme.S(380), Math.Max(Theme.S(330), w - Theme.S(520)));
                left = Math.Max(Theme.S(480), Math.Min(left, w - minRight - Theme.S(14)));
                gridCard.SetBounds(Theme.S(14), Theme.S(10), left - Theme.S(21), h - Theme.S(22));
                rightFlow.SetBounds(left, Theme.S(10), w - left - Theme.S(14), h - Theme.S(22));
                UiKit.FitCardWidths(rightFlow);
                ResetBatchScroll();
            };
            content.Resize += (s, e) => layout();
            content.VisibleChanged += (s, e) => { if (content.Visible) layout(); };

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Background
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(toolbar, 0, 0);
            root.Controls.Add(content, 0, 1);
            page.Controls.Add(root);

            _batchBinding = new BindingList<BatchRow>();
            _batchGrid.DataSource = _batchBinding;
            _pageLayouts.Add(layout);
            layout();
            return page;
        }

        private void BuildBatchPreviewCard(FlowLayoutPanel flow)
        {
            var card = AddCard(flow, "选中行预览", 320);
            card.AutoFitHeight = false;
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Card
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));

            _batchPreview = new LabelPreviewControl { Dock = DockStyle.Fill };
            var infoPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card };
            _batchInfo = Theme.Label("", 8.4f, Theme.Muted);
            _batchInfo.AutoSize = false;
            _batchInfo.Dock = DockStyle.Top;
            _batchInfo.Height = 36;
            _batchWarnings = Theme.Label("", 8.2f, Theme.Warning);
            _batchWarnings.AutoSize = false;
            _batchWarnings.Dock = DockStyle.Top;
            _batchWarnings.Height = 44;
            infoPanel.Controls.Add(_batchWarnings);
            infoPanel.Controls.Add(_batchInfo);
            layout.Controls.Add(_batchPreview, 0, 0);
            layout.Controls.Add(infoPanel, 0, 1);
            card.Content.Controls.Add(layout);
        }

        private void BuildBatchOptionsCard(FlowLayoutPanel flow)
        {
            var card = AddCard(flow, "批量版式", 712);
            var table = UiKit.FormTable(18);

            _batchLabelSize = UiKit.Combo();
            FillLabelSizeCombo(_batchLabelSize, _settings.GetLabelSpec());
            _batchLabelSize.SelectedIndexChanged += (s, e) =>
            {
                _batchLayoutPlan = null;
                OnLabelSizeComboChanged(_batchLabelSize, OnBatchOptionsChanged);
            };
            UiKit.AddRow(table, 0, "标签规格", _batchLabelSize);

            _batchLayout = UiKit.Combo();
            _batchLayout.Items.AddRange(new object[] { "自动", "纯文本", "仅一维码", "仅二维码", "文本+一维码", "文本+二维码", "一维码+二维码", "全部" });
            _batchLayout.SelectedIndex = 0;
            _batchLayout.SelectedIndexChanged += (s, e) =>
            {
                _batchLayoutPlan = null;
                OnBatchOptionsChanged();
            };
            UiKit.AddRow(table, 1, "版式", _batchLayout);

            _batchBarcodeType = UiKit.Combo();
            _batchBarcodeType.Items.AddRange(new object[] { "Code 128", "Code 39", "EAN-13" });
            _batchBarcodeType.SelectedIndex = (int)_settings.DefaultBarcodeType;
            _batchBarcodeType.SelectedIndexChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 2, "一维码", _batchBarcodeType);

            _batchQrEcc = UiKit.Combo();
            _batchQrEcc.Items.AddRange(new object[] { "L（约 7%）", "M（约 15%）", "Q（约 25%）", "H（约 30%）" });
            _batchQrEcc.SelectedIndex = (int)_settings.DefaultQrEcc;
            _batchQrEcc.SelectedIndexChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 3, "QR 纠错", _batchQrEcc);

            _batchFontFamily = UiKit.FontFamilyCombo();
            UiKit.SelectFontFamily(_batchFontFamily, _settings.DefaultFontFamily);
            _batchFontFamily.SelectedIndexChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 4, "字体", _batchFontFamily);

            _batchFontSize = UiKit.FontSizeCombo();
            UiKit.SelectFontSize(_batchFontSize, _settings.DefaultFontSizeMm);
            _batchFontSize.SelectedIndexChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 5, "文字大小", _batchFontSize);

            _batchBold = UiKit.Check("字体加粗", _settings.DefaultBold);
            _batchBold.CheckedChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 6, "文字样式", _batchBold);
            _batchBold.Anchor = AnchorStyles.Left;

            _batchTextAlign = UiKit.Combo();
            _batchTextAlign.Width = 118;
            _batchTextAlign.Items.AddRange(new object[] { "左对齐", "居中", "右对齐" });
            _batchTextAlign.SelectedIndex = (int)_settings.TextAlign;
            _batchTextAlign.SelectedIndexChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 7, "文字对齐", _batchTextAlign);
            _batchTextAlign.Anchor = AnchorStyles.Left;

            _batchMarginTop = UiKit.Numeric(-20, 20, (decimal)_settings.MarginTopMm, 1, 0.1m);
            _batchMarginTop.ValueChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 8, "上边距 mm", _batchMarginTop);

            _batchMarginBottom = UiKit.Numeric(0, 20, (decimal)_settings.MarginBottomMm, 1, 0.1m);
            _batchMarginBottom.ValueChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 9, "下边距 mm", _batchMarginBottom);

            _batchMarginLeft = UiKit.Numeric(-20, 20, (decimal)_settings.MarginLeftMm, 1, 0.1m);
            _batchMarginLeft.ValueChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 10, "左边距 mm", _batchMarginLeft);

            _batchMarginRight = UiKit.Numeric(0, 20, (decimal)_settings.MarginRightMm, 1, 0.1m);
            _batchMarginRight.ValueChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 11, "右边距 mm", _batchMarginRight);

            _batchBarcodeScale = UiKit.Numeric(70, 130, _settings.BarcodeHeightPercent, 0, 5);
            _batchBarcodeScale.ValueChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 12, "条码高度 %", _batchBarcodeScale);

            _batchQrScale = UiKit.Numeric(70, 130, _settings.QrSizePercent, 0, 5);
            _batchQrScale.ValueChanged += (s, e) => OnBatchOptionsChanged();
            UiKit.AddRow(table, 13, "二维码 %", _batchQrScale);

            var checks = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                Height = 58,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Card
            };
            _batchBarcodeEnabled = UiKit.Check("打印一维码", true);
            _batchQrEnabled = UiKit.Check("打印二维码", false);
            _batchBarcodeEnabled.CheckedChanged += (s, e) =>
            {
                _batchLayoutPlan = null;
                UpdateBatchControlStates();
                OnBatchOptionsChanged();
            };
            _batchQrEnabled.CheckedChanged += (s, e) =>
            {
                _batchLayoutPlan = null;
                UpdateBatchControlStates();
                OnBatchOptionsChanged();
            };
            checks.Controls.Add(_batchBarcodeEnabled);
            checks.Controls.Add(_batchQrEnabled);
            table.Controls.Add(checks, 0, 14);
            table.SetColumnSpan(checks, 2);

            _batchFallback = UiKit.Check("空值时用文本补齐", true);
            _batchFallback.CheckedChanged += (s, e) => OnBatchOptionsChanged();
            table.Controls.Add(_batchFallback, 0, 15);
            table.SetColumnSpan(_batchFallback, 2);

            _batchShowHri = UiKit.Check("显示一维码明文", true);
            _batchShowHri.CheckedChanged += (s, e) => OnBatchOptionsChanged();
            table.Controls.Add(_batchShowHri, 0, 16);
            table.SetColumnSpan(_batchShowHri, 2);

            var freeRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Height = 58,
                BackColor = Theme.Card
            };
            var freeButtons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                BackColor = Theme.Card,
                Margin = new Padding(0)
            };
            var openFree = UiKit.SecondaryButton("自由排版…");
            openFree.Size = new Size(106, 30);
            openFree.Margin = new Padding(0, 0, 8, 0);
            openFree.Click += (s, e) => EditBatchFreeLayout();
            var resetFree = UiKit.LinkButton("恢复自动排版");
            resetFree.Size = new Size(100, 30);
            resetFree.Click += (s, e) => ResetBatchFreeLayout();
            freeButtons.Controls.Add(openFree);
            freeButtons.Controls.Add(resetFree);
            _batchFreeSummary = Theme.Label("当前：自动排版", 8.2f, Theme.Muted);
            _batchFreeSummary.AutoSize = false;
            _batchFreeSummary.Width = 300;
            _batchFreeSummary.Height = 22;
            _batchFreeSummary.TextAlign = ContentAlignment.MiddleLeft;
            freeRow.Controls.Add(freeButtons);
            freeRow.Controls.Add(_batchFreeSummary);
            table.Controls.Add(freeRow, 0, 17);
            table.SetColumnSpan(freeRow, 2);

            card.Content.Controls.Add(table);
            UpdateBatchFreeSummary();
        }

        /// <summary>批量自由排版：所有行共用同一套元素位置，内容来自各自行。</summary>
        private void EditBatchFreeLayout()
        {
            if (_batchRows == null || _batchRows.Count == 0)
            {
                MessageBox.Show(this, "请先导入 Excel/CSV 数据，或点击“模板”添加示例行。", "自由排版",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            BatchOptions options = GetBatchOptions();
            BatchRow row = _batchRows.FirstOrDefault(r => r.Selected) ?? _batchRows[0];
            LabelContent content = row.ToContent(options);

            using (var dialog = new FreeLayoutDialog(GetBatchSpec(), content, options.CreateRenderOptions(), _batchFreeLayout))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                if (dialog.UseAutoLayout) _batchFreeLayout = null;
                else
                {
                    _batchFreeLayout = dialog.LayoutResult.Clone();
                    _batchLayoutPlan = null;
                }
                _batchMarginTop.Value = ToBatchMarginValue(_batchMarginTop, dialog.MarginTopMm);
                _batchMarginBottom.Value = ToBatchMarginValue(_batchMarginBottom, dialog.MarginBottomMm);
                _batchMarginLeft.Value = ToBatchMarginValue(_batchMarginLeft, dialog.MarginLeftMm);
                _batchMarginRight.Value = ToBatchMarginValue(_batchMarginRight, dialog.MarginRightMm);
                UpdateBatchFreeSummary();
                OnBatchOptionsChanged();
                SetStatus(dialog.UseAutoLayout
                    ? "已恢复批量自动排版。"
                    : "已应用批量自由排版：" + _batchFreeLayout.Summary + "；所有勾选行按该布局打印。", false, false);
            }
        }

        private void ResetBatchFreeLayout()
        {
            if (_batchFreeLayout == null) return;
            _batchFreeLayout = null;
            UpdateBatchFreeSummary();
            OnBatchOptionsChanged();
            SetStatus("已退出批量自由排版。", false, false);
        }

        private void UpdateBatchFreeSummary()
        {
            if (_batchFreeSummary == null) return;
            bool on = _batchFreeLayout != null && _batchFreeLayout.HasElements;
            _batchFreeSummary.Text = on
                ? "当前：自由排版 · " + _batchFreeLayout.Summary
                : "当前：自动排版（按版式分区）";
            _batchFreeSummary.ForeColor = on ? Theme.Accent : Theme.Muted;
        }

        private void OnBatchCellChanged()
        {
            if (_batchLoading) return;
            var row = _batchGrid.CurrentRow != null ? _batchGrid.CurrentRow.DataBoundItem as BatchRow : null;
            if (row != null) row.ValidateBasic(GetBatchOptions());
            UpdateBatchSummary();
            UpdateBatchPreview();
        }

        private void FormatBatchCell(DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            string prop = _batchGrid.Columns[e.ColumnIndex].DataPropertyName;
            // 自定义字段列：值存在 BatchRow.Fields 字典里，这里手动填到单元格。
            if (prop != null && prop.StartsWith(FieldColumnPrefix, StringComparison.Ordinal))
            {
                string key = prop.Substring(FieldColumnPrefix.Length);
                var row = _batchGrid.Rows[e.RowIndex].DataBoundItem as BatchRow;
                if (row != null && row.Fields != null && row.Fields.TryGetValue(key, out string v))
                    e.Value = v;
                else
                    e.Value = "";
                return;
            }
            if (prop != "Status") return;
            string status = Convert.ToString(e.Value);
            if (status == "有误") e.CellStyle.ForeColor = Theme.Error;
            else if (status == "已发送") e.CellStyle.ForeColor = Theme.Success;
            else e.CellStyle.ForeColor = Theme.Muted;
        }

        /// <summary>
        /// 批量序列：固定前缀 + 连续编号，直接生成多行，不用先做 Excel。
        /// 行里的条码/二维码跟随页面上的勾选状态（勾了就填同一个序列号）。
        /// </summary>
        private void GenerateSequence()
        {
            using (var dialog = new SequenceDialog())
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (dialog.Values == null || dialog.Values.Count == 0) return;

                if (dialog.ClearExisting)
                {
                    // 先解除绑定再清空集合，避免 DataGridView 访问失效行报「索引0没有值」。
                    _batchLoading = true;
                    try { _batchGrid.DataSource = null; _batchBinding = null; _batchRows.Clear(); }
                    finally { _batchLoading = false; }
                }

                bool barcode = _batchBarcodeEnabled != null && _batchBarcodeEnabled.Checked;
                bool qr = _batchQrEnabled != null && _batchQrEnabled.Checked;

                int firstNew = _batchRows.Count;
                int number = _batchRows.Count == 0 ? 0 : _batchRows.Max(r => r.RowNumber);
                foreach (string value in dialog.Values)
                {
                    number++;
                    _batchRows.Add(new BatchRow
                    {
                        RowNumber = number,
                        Text = value,
                        Barcode = barcode ? value : "",
                        Qr = qr ? value : "",
                        Selected = true
                    });
                }

                BindBatchRows();
                ValidateAllBasic();
                UpdateBatchSummary();
                if (_batchGrid.Rows.Count > 0)
                {
                    int target = Math.Min(firstNew, _batchGrid.Rows.Count - 1);
                    _batchGrid.ClearSelection();
                    _batchGrid.Rows[target].Selected = true;
                    _batchGrid.CurrentCell = _batchGrid.Rows[target].Cells[2];
                    try { _batchGrid.FirstDisplayedScrollingRowIndex = target; }
                    catch { }
                }
                UpdateBatchPreview();
                SetStatus("已生成 " + dialog.Values.Count + " 个序列号：" + dialog.Values[0] + " → " +
                          dialog.Values[dialog.Values.Count - 1] + "，可直接打印或继续改表格。", false, false);
                ResetBatchScroll();
            }
        }

        private void EditBatchLayout()
        {
            if (_batchRows == null || _batchRows.Count == 0)
            {
                MessageBox.Show(this, "请先导入 Excel/CSV 数据，或点击“模板”添加示例行。", "布局编辑",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            BatchOptions options = GetBatchOptions();
            BatchRow row = _batchRows.FirstOrDefault(r => r.Selected) ?? _batchRows[0];
            LabelContent content = row.ToContent(options);
            if (!content.HasText && !content.HasBarcode && !content.HasQr)
            {
                MessageBox.Show(this, "当前行没有可编辑的内容。", "布局编辑",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var dialog = new LayoutEditorDialog(GetBatchSpec(), content, options.CreateRenderOptions()))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _batchLayoutPlan = dialog.UseAutoLayout ? null : dialog.LayoutResult;
                    _batchMarginTop.Value = ToBatchMarginValue(_batchMarginTop, dialog.MarginTopMm);
                    _batchMarginBottom.Value = ToBatchMarginValue(_batchMarginBottom, dialog.MarginBottomMm);
                    _batchMarginLeft.Value = ToBatchMarginValue(_batchMarginLeft, dialog.MarginLeftMm);
                    _batchMarginRight.Value = ToBatchMarginValue(_batchMarginRight, dialog.MarginRightMm);
                    OnBatchOptionsChanged();
                    SetStatus(dialog.UseAutoLayout
                        ? "已恢复批量自动布局。"
                        : "已应用批量布局；所有行按该位置/尺寸打印。", false, false);
                }
            }
        }

        private static decimal ToBatchMarginValue(NumericUpDown num, double mm)
        {
            decimal value = (decimal)Math.Round(mm, 2);
            if (value < num.Minimum) value = num.Minimum;
            if (value > num.Maximum) value = num.Maximum;
            return value;
        }

        /// <summary>从已导入的行里收集字段名（按首次出现顺序，去重）。</summary>
        private List<string> CollectImportedFields()
        {
            var fields = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BatchRow row in _batchRows)
            {
                if (row.Fields == null) continue;
                foreach (var pair in row.Fields)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                    if (seen.Add(pair.Key)) fields.Add(pair.Key);
                }
            }
            return fields;
        }

        /// <summary>
        /// 资产标签：先选文件导入（按资产标签逻辑把每列勾为“自定义字段”），
        /// 再选三列文字 + 两列二维码（可自选）与二维码左右位置，一键生成自由排版。
        /// </summary>
        private void AssetLabel()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "选择资产标签数据文件（Excel / CSV）";
                dialog.Filter = "Excel / CSV (*.xlsx;*.xls;*.xlsm;*.csv)|*.xlsx;*.xls;*.xlsm;*.csv|Excel (*.xlsx;*.xls;*.xlsm)|*.xlsx;*.xls;*.xlsm|CSV (*.csv)|*.csv|所有文件 (*.*)|*.*";
                dialog.InitialDirectory = Directory.Exists(_settings.LastImportFolder)
                    ? _settings.LastImportFolder
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    Cursor = Cursors.WaitCursor;
                    WorkbookData workbook = ExcelImporter.LoadWorkbook(dialog.FileName);
                    Cursor = Cursors.Default;

                    // 资产标签模式：导入对话框里默认所有列勾为“自定义字段”。
                    using (var import = new ImportDialog(workbook, _settings, assetMode: true))
                    {
                        if (import.ShowDialog(this) != DialogResult.OK) return;
                        _settings.LastImportFolder = Path.GetDirectoryName(dialog.FileName);
                        ApplyImportedRows(import.ResultRows, dialog.FileName);
                    }

                    List<string> fields = CollectImportedFields();
                    if (fields.Count == 0)
                    {
                        MessageBox.Show(this, "没有可用的字段列。", "资产标签",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }

                    using (var config = new AssetLabelDialog(GetBatchSpec(), fields))
                    {
                        if (config.ShowDialog(this) != DialogResult.OK || config.LayoutResult == null) return;
                        _batchFreeLayout = config.LayoutResult;
                        _batchLayoutPlan = null;
                        UpdateBatchFreeSummary();
                        OnBatchOptionsChanged();
                        SetStatus("已生成资产标签：三行文字 + 二维码，所有行按该布局打印。", false, false);
                    }
                }
                catch (Exception ex)
                {
                    Cursor = Cursors.Default;
                    Logger.Error("资产标签导入失败", ex);
                    MessageBox.Show(this, "导入失败：\r\n" + ex.Message, "资产标签", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private BatchOptions GetBatchOptions()
        {
            return new BatchOptions
            {
                BarcodeEnabled = _batchBarcodeEnabled != null && _batchBarcodeEnabled.Checked,
                QrEnabled = _batchQrEnabled != null && _batchQrEnabled.Checked,
                UseTextFallback = _batchFallback == null || _batchFallback.Checked,
                BarcodeType = (BarcodeType)Math.Max(0, _batchBarcodeType.SelectedIndex),
                QrEcc = (QrEcc)Math.Max(0, _batchQrEcc.SelectedIndex),
                ShowBarcodeText = _batchShowHri == null || _batchShowHri.Checked,
                LayoutMode = (LayoutMode)Math.Max(0, _batchLayout.SelectedIndex),
                Dpi = _settings.Dpi,
                MarginTopMm = (double)_batchMarginTop.Value,
                MarginBottomMm = (double)_batchMarginBottom.Value,
                MarginLeftMm = (double)_batchMarginLeft.Value,
                MarginRightMm = (double)_batchMarginRight.Value,
                OffsetXMm = _settings.PrintOffsetXMm,
                OffsetYMm = _settings.PrintOffsetYMm,
                FontSizeMm = UiKit.GetFontSizeMm(_batchFontSize),
                FontFamily = UiKit.GetFontFamily(_batchFontFamily),
                Bold = _batchBold != null && _batchBold.Checked,
                LayoutPlan = _batchLayoutPlan == null ? null : _batchLayoutPlan.Clone(),
                FreeLayout = _batchFreeLayout == null ? null : _batchFreeLayout.Clone(),
                BarcodeHeightPercent = (int)_batchBarcodeScale.Value,
                QrSizePercent = (int)_batchQrScale.Value,
                TextAlign = _batchTextAlign == null ? _settings.TextAlign : (TextAlign)Math.Max(0, _batchTextAlign.SelectedIndex)
            };
        }

        private LabelSpec GetBatchSpec()
        {
            LabelSpec selected = _batchLabelSize.SelectedItem as LabelSpec;
            return selected ?? _settings.GetLabelSpec();
        }

        private void UpdateBatchControlStates()
        {
            bool barcode = _batchBarcodeEnabled != null && _batchBarcodeEnabled.Checked;
            bool qr = _batchQrEnabled != null && _batchQrEnabled.Checked;
            if (_batchBarcodeType != null) _batchBarcodeType.Enabled = barcode;
            if (_batchShowHri != null) _batchShowHri.Enabled = barcode;
            if (_batchQrEcc != null) _batchQrEcc.Enabled = qr;
            if (_batchFallback != null) _batchFallback.Enabled = barcode || qr;
        }

        private void OnBatchOptionsChanged()
        {
            if (_batchLoading) return;
            UpdateBatchControlStates();
            ValidateAllBasic();
            UpdateBatchSummary();
            UpdateBatchPreview();
        }

        private void ValidateAllBasic()
        {
            if (_batchRows == null) return;
            BatchOptions options = GetBatchOptions();
            _batchLoading = true;
            try
            {
                foreach (BatchRow row in _batchRows) row.ValidateBasic(options);
            }
            finally
            {
                _batchLoading = false;
            }
        }

        private void UpdateBatchSummary()
        {
            if (_batchSummary == null) return;
            if (_batchRows == null || _batchRows.Count == 0)
            {
                _batchSummary.Text = "尚未导入数据";
                _batchSummary.ForeColor = Theme.Muted;
                return;
            }
            int selected = 0, valid = 0;
            foreach (BatchRow row in _batchRows)
            {
                if (row.Selected) selected++;
                if (row.IsValid) valid++;
            }
            _batchSummary.Text = "共 " + _batchRows.Count + " 行 · 勾选 " + selected + " · 有效 " + valid;
            _batchSummary.ForeColor = valid == _batchRows.Count ? Theme.Success : Theme.Warning;
        }

        private void UpdateBatchPreview()
        {
            if (_batchPreview == null) return;
            BatchRow row = null;
            if (_batchGrid != null && _batchGrid.CurrentRow != null)
                row = _batchGrid.CurrentRow.DataBoundItem as BatchRow;
            if (row == null && _batchRows.Count > 0) row = _batchRows[0];
            if (row == null)
            {
                _batchPreview.SetPlaceholder("导入数据后，选择一行查看预览");
                _batchInfo.Text = "";
                _batchWarnings.Text = "";
                return;
            }
            if (string.IsNullOrWhiteSpace(row.Text) && string.IsNullOrWhiteSpace(row.Barcode) && string.IsNullOrWhiteSpace(row.Qr))
            {
                // 自由排版用导入字段（{字段名} / {字段名::}）渲染，即使 Text/Barcode/Qr 为空也能出内容，
                // 这里只在没有自由排版时才提示“没有可打印内容”。
                if (_batchFreeLayout == null || !_batchFreeLayout.HasElements)
                {
                    _batchPreview.SetPlaceholder("该行没有可打印内容");
                    _batchInfo.Text = "第 " + row.RowNumber + " 行";
                    _batchWarnings.Text = "";
                    return;
                }
            }

            try
            {
                BatchOptions options = GetBatchOptions();
                LabelSpec spec = GetBatchSpec();
                LabelContent content = row.ToContent(options);
                RenderedLabel rendered = LabelRenderer.Render(spec, content, options.CreateRenderOptions());
                _batchPreview.SetImage(rendered.Bitmap,
                    rendered.WidthDots + " × " + rendered.HeightDots + " 点 · " + _settings.Dpi + " dpi",
                    rendered.OffsetXDots, rendered.OffsetYDots);
                _batchInfo.Text = "第 " + row.RowNumber + " 行 · " + spec.Name + " · " + rendered.Info;
                _batchWarnings.Text = rendered.Warnings.Count > 0 ? string.Join("\r\n", rendered.Warnings.ToArray()) : "";
                _batchWarnings.ForeColor = Theme.Warning;
            }
            catch (LabelRenderException ex)
            {
                _batchPreview.SetPlaceholder("该行无法生成标签\r\n" + ex.Message);
                _batchInfo.Text = "第 " + row.RowNumber + " 行";
                _batchWarnings.Text = ex.Message;
                _batchWarnings.ForeColor = Theme.Error;
            }
            catch (Exception ex)
            {
                Logger.Error("批量预览失败", ex);
                _batchPreview.SetPlaceholder("预览失败\r\n" + ex.Message);
                _batchWarnings.Text = ex.Message;
                _batchWarnings.ForeColor = Theme.Error;
            }
        }

        private void ImportBatch()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "选择 Excel 或 CSV 文件";
                dialog.Filter = "Excel / CSV (*.xlsx;*.xls;*.xlsm;*.csv)|*.xlsx;*.xls;*.xlsm;*.csv|Excel (*.xlsx;*.xls;*.xlsm)|*.xlsx;*.xls;*.xlsm|CSV (*.csv)|*.csv|所有文件 (*.*)|*.*";
                dialog.InitialDirectory = Directory.Exists(_settings.LastImportFolder)
                    ? _settings.LastImportFolder
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    Cursor = Cursors.WaitCursor;
                    WorkbookData workbook = ExcelImporter.LoadWorkbook(dialog.FileName);
                    Cursor = Cursors.Default;
                    using (var import = new ImportDialog(workbook, _settings))
                    {
                        DialogResult importResult = import.ShowDialog(this);
                        Logger.Info("ImportBatch: result=" + importResult + ", rows=" + import.ResultRows.Count);
                        if (importResult != DialogResult.OK) return;
                        _settings.LastImportFolder = Path.GetDirectoryName(dialog.FileName);
                        ApplyImportedRows(import.ResultRows, dialog.FileName);
                    }
                }
                catch (Exception ex)
                {
                    Cursor = Cursors.Default;
                    Logger.Error("导入 Excel/CSV 失败", ex);
                    MessageBox.Show(this, "导入失败：\r\n" + ex.Message, "导入", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BindBatchRows()
        {
            _batchLoading = true;
            try
            {
                _batchGrid.DataSource = null;
                _batchBinding = new BindingList<BatchRow>(_batchRows);
                _batchGrid.DataSource = _batchBinding;
            }
            finally
            {
                _batchLoading = false;
            }
        }

        /// <summary>
        /// 根据导入行里的自定义字段，动态在「状态」列前追加字段列。
        /// 字段列固定宽度，字段多时表格整体超宽 → 自动出现横向滚动条，
        /// 方便资产标签等场景下查看每行的字段内容。
        /// </summary>
        private void RebuildFieldColumns()
        {
            if (_batchGrid == null) return;

            // 先移除旧字段列（从后往前避免索引错位）。
            for (int i = _batchGrid.Columns.Count - 1; i >= 0; i--)
            {
                string prop = _batchGrid.Columns[i].DataPropertyName;
                if (prop != null && prop.StartsWith(FieldColumnPrefix, StringComparison.Ordinal))
                    _batchGrid.Columns.RemoveAt(i);
            }

            // 收集字段名（按首次出现顺序），跳过与固定列冲突的保留名。
            var fields = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BatchRow row in _batchRows)
            {
                if (row.Fields == null) continue;
                foreach (var pair in row.Fields)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                    if (!seen.Add(pair.Key)) continue;
                    fields.Add(pair.Key);
                }
            }
            if (fields.Count == 0) return;

            // 「状态」列始终排最后，字段列插到它前面。
            int insertIndex = _batchGrid.Columns.Count;
            for (int i = 0; i < _batchGrid.Columns.Count; i++)
            {
                if (_batchGrid.Columns[i].DataPropertyName == "Status") { insertIndex = i; break; }
            }

            foreach (string name in fields)
            {
                var col = new DataGridViewTextBoxColumn
                {
                    HeaderText = name,
                    DataPropertyName = FieldColumnPrefix + name,
                    Width = Theme.S(130),
                    ReadOnly = true,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                    SortMode = DataGridViewColumnSortMode.NotSortable
                };
                _batchGrid.Columns.Insert(insertIndex++, col);
            }
        }

        private void ApplyImportedRows(List<BatchRow> rows, string fileName)
        {
            _batchRows = rows ?? new List<BatchRow>();
            BindBatchRows();
            RebuildFieldColumns();

            bool hasBarcode = false, hasQr = false;
            foreach (BatchRow row in _batchRows)
            {
                if (!string.IsNullOrWhiteSpace(row.Barcode)) hasBarcode = true;
                if (!string.IsNullOrWhiteSpace(row.Qr)) hasQr = true;
            }
            _batchLoading = true;
            _batchBarcodeEnabled.Checked = hasBarcode;
            _batchQrEnabled.Checked = hasQr;
            _batchFallback.Checked = true;
            _batchLoading = false;
            UpdateBatchControlStates();
            ValidateAllBasic();
            UpdateBatchSummary();
            if (_batchGrid.Rows.Count > 0)
            {
                _batchGrid.ClearSelection();
                _batchGrid.Rows[0].Selected = true;
                _batchGrid.CurrentCell = _batchGrid.Rows[0].Cells[2];
            }
            UpdateBatchPreview();
            SetStatus("已导入 " + _batchRows.Count + " 行数据：" + Path.GetFileName(fileName ?? ""), false, false);
            ResetBatchScroll();
        }

        private void ResetBatchScroll()
        {
            if (_batchRightFlow == null) return;
            try
            {
                _batchRightFlow.AutoScrollPosition = new Point(0, 0);
                _batchRightFlow.VerticalScroll.Value = 0;
                _batchRightFlow.PerformLayout();
            }
            catch { }
        }

        private void SelectAll(bool selected)
        {
            if (_batchRows.Count == 0) return;
            _batchLoading = true;
            try
            {
                foreach (BatchRow row in _batchRows) row.Selected = selected;
            }
            finally
            {
                _batchLoading = false;
            }
            _batchGrid.Refresh();
            UpdateBatchSummary();
        }

        private void ClearBatch()
        {
            if (_batchRows.Count == 0) return;
            if (MessageBox.Show(this, "确定清空当前批量数据？", "清空", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes) return;
            // 必须先解除 DataGridView 的数据绑定，再清空集合。
            // 若反过来先 Clear 集合，DataGridView 仍绑着旧 BindingList，paint/刷新时
            // 会经 CurrencyManager.get_Item 访问失效行，抛出「索引0没有值」。
            _batchLoading = true;
            try
            {
                _batchGrid.DataSource = null;
                _batchBinding = null;
                _batchRows.Clear();
            }
            finally
            {
                _batchLoading = false;
            }
            BindBatchRows();
            UpdateBatchSummary();
            UpdateBatchPreview();
            SetStatus("批量数据已清空", false, false);
        }

        private void SaveTemplate()
        {
            using (var dialog = new SaveFileDialog())
            {
                dialog.Title = "保存导入模板";
                dialog.Filter = "Excel 模板 (*.xlsx)|*.xlsx|CSV 模板 (*.csv)|*.csv";
                dialog.FileName = "标签导入模板.xlsx";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (dialog.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                    {
                        string sample = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples", "sample-data.xlsx");
                        if (File.Exists(sample))
                        {
                            File.Copy(sample, dialog.FileName, true);
                        }
                        else
                        {
                            string csv = Path.ChangeExtension(dialog.FileName, ".csv");
                            WriteCsvTemplate(csv);
                            MessageBox.Show(this, "未找到示例 xlsx，已改为保存 CSV 模板：\r\n" + csv,
                                "模板", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }
                    else
                    {
                        WriteCsvTemplate(dialog.FileName);
                    }
                    SetStatus("模板已保存：" + dialog.FileName, false, false);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "保存模板失败：\r\n" + ex.Message, "模板", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static void WriteCsvTemplate(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("文本,条码,二维码");
            sb.AppendLine("产品A,A-2026-001,https://example.com/A-001");
            sb.AppendLine("产品B,B-2026-002,https://example.com/B-002");
            sb.AppendLine("产品C,C-2026-003,https://example.com/C-003");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private void SaveBatchZpl()
        {
            ApplyUiSettingsIfLoaded();
            if (_batchRows.Count == 0) return;
            var rows = GetRowsToPrint();
            if (rows.Count == 0) return;
            try
            {
                Cursor = Cursors.WaitCursor;
                LabelSpec spec = GetBatchSpec();
                BatchOptions options = GetBatchOptions();
                PrintOptions print = _settings.CreatePrintOptions();
                var sb = new StringBuilder();
                int copies = (int)_batchCopies.Value;
                foreach (BatchRow row in rows)
                {
                    using (RenderedLabel rendered = LabelRenderer.Render(spec, row.ToContent(options), options.CreateRenderOptions()))
                    {
                        sb.Append(ZplBuilder.BuildLabel(spec, rendered, print, "EasyLabel row " + row.RowNumber, copies));
                    }
                }
                using (var dialog = new SaveFileDialog())
                {
                    dialog.Title = "保存批量 ZPL";
                    dialog.Filter = "ZPL 文件 (*.zpl)|*.zpl|所有文件 (*.*)|*.*";
                    dialog.FileName = "batch-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zpl";
                    dialog.InitialDirectory = Directory.Exists(_settings.LastFolder)
                        ? _settings.LastFolder
                        : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    File.WriteAllText(dialog.FileName, sb.ToString(), Encoding.ASCII);
                    _settings.LastFolder = Path.GetDirectoryName(dialog.FileName);
                    _settings.Save();
                    SetStatus("已保存批量 ZPL：" + dialog.FileName, false, false);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("保存批量 ZPL 失败", ex);
                MessageBox.Show(this, "保存批量 ZPL 失败：\r\n" + ex.Message, "保存 ZPL",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private List<BatchRow> GetRowsToPrint()
        {
            var rows = new List<BatchRow>();
            bool only = _batchOnlySelected.Checked;
            foreach (BatchRow row in _batchRows)
            {
                if (only && !row.Selected) continue;
                rows.Add(row);
            }
            return rows;
        }

        private async Task PrintBatchAsync()
        {
            if (_batchPrinting) return;
            ApplyUiSettingsIfLoaded();
            if (!HasPrinterConfigured())
            {
                var result = MessageBox.Show(this, "尚未配置打印机。\r\n是否先保存 ZPL 文件？", "打印",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (result == DialogResult.Yes) SaveBatchZpl();
                else ShowPage(2);
                return;
            }

            var rows = GetRowsToPrint();
            if (rows.Count == 0)
            {
                MessageBox.Show(this, "没有可打印的行。请导入数据或勾选行。", "打印",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            LabelSpec spec = GetBatchSpec();
            BatchOptions options = GetBatchOptions();
            int copies = Math.Max(1, (int)_batchCopies.Value);
            PrintOptions print = _settings.CreatePrintOptions();
            int total = rows.Count * copies;
            int max = Math.Max(1, Math.Min(1000000, rows.Count + total));
            var progress = new ProgressForm("批量打印", max);
            progress.Show(this);
            _batchPrinting = true;
            SetBatchBusy(true);
            try
            {
                var result = await Task.Run(() => RunBatch(rows, options, spec, print, copies, progress, progress.Token));
                try { progress.Finish(); } catch { }

                if (result.Canceled)
                {
                    int sent = result.SentLabels;
                    SetStatus("批量打印已取消：已发送 " + sent + " / " + total + " 张", false, true);
                    MessageBox.Show(this,
                        "已取消。\r\n\r\n" +
                        "已发送 " + sent + " 张（已进入打印队列，可能仍会出纸），" +
                        "剩余 " + Math.Max(0, total - sent) + " 张未发送。",
                        "批量打印", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (result.ValidationErrors.Count > 0)
                {
                    foreach (var kv in result.RowErrors)
                    {
                        kv.Key.IsValid = false;
                        kv.Key.Error = kv.Value;
                        kv.Key.Status = "有误";
                    }
                    UpdateBatchSummary();
                    var preview = new StringBuilder();
                    for (int i = 0; i < result.ValidationErrors.Count && i < 10; i++)
                        preview.AppendLine(result.ValidationErrors[i]);
                    if (result.ValidationErrors.Count > 10)
                        preview.AppendLine("… 另有 " + (result.ValidationErrors.Count - 10) + " 行错误");
                    MessageBox.Show(this, "有 " + result.ValidationErrors.Count + " 行无法打印，未发送任何标签：\r\n\r\n" +
                        preview, "批量打印", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    SetStatus("批量校验未通过，未发送", true);
                    return;
                }

                foreach (BatchRow row in rows)
                {
                    row.Status = "已发送";
                    row.Error = "";
                }
                SetStatus("已发送 " + result.SentLabels + " 张标签", false, false);
                MessageBox.Show(this, "已发送 " + result.SentLabels + " 张标签。\r\n\r\n" +
                    "注意：这是发送到打印队列的成功计数，实际出纸请查看打印机。",
                    "批量打印", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (OperationCanceledException)
            {
                SetStatus("批量打印已取消（校验阶段取消，未发送任何标签）", false, true);
            }
            catch (Exception ex)
            {
                Logger.Error("批量打印失败", ex);
                MessageBox.Show(this, "批量打印失败：\r\n" + ex.Message, "打印", MessageBoxButtons.OK, MessageBoxIcon.Error);
                SetStatus("批量打印失败：" + ex.Message, true);
            }
            finally
            {
                _batchPrinting = false;
                SetBatchBusy(false);
                try { progress.Finish(); } catch { }
            }
        }

        /// <summary>
        /// 打印期间锁住批量页：否则后台线程遍历的 BatchRow 会被用户同时编辑/清空，
        /// 出现前 100 张新内容、后 100 张旧内容的错乱。
        /// </summary>
        private void SetBatchBusy(bool busy)
        {
            if (_pages != null && _pages.Length > 1 && _pages[1] != null) _pages[1].Enabled = !busy;
            if (_batchPrint != null) _batchPrint.Enabled = !busy;
            if (_batchSaveZpl != null) _batchSaveZpl.Enabled = !busy;
            if (_batchImport != null) _batchImport.Enabled = !busy;
            if (_batchLayoutEdit != null) _batchLayoutEdit.Enabled = !busy;
        }

        private BatchRunResult RunBatch(List<BatchRow> rows, BatchOptions options, LabelSpec spec,
            PrintOptions print, int copies, ProgressForm progress, CancellationToken token)
        {
            var result = new BatchRunResult();
            RenderOptions renderOptions = options.CreateRenderOptions();
            renderOptions.Dpi = _settings.Dpi;
            renderOptions.LayoutMode = options.LayoutMode;
            renderOptions.BarcodeType = options.BarcodeType;
            renderOptions.QrEcc = options.QrEcc;
            renderOptions.ShowBarcodeText = options.ShowBarcodeText;
            renderOptions.MarginTopMm = options.MarginTopMm;
            renderOptions.MarginBottomMm = options.MarginBottomMm;
            renderOptions.MarginLeftMm = options.MarginLeftMm;
            renderOptions.MarginRightMm = options.MarginRightMm;
            renderOptions.FontSizeMm = options.FontSizeMm;
            renderOptions.FontFamily = options.FontFamily;
            renderOptions.Bold = options.Bold;
            renderOptions.LayoutPlan = options.LayoutPlan;
            renderOptions.BarcodeHeightPercent = options.BarcodeHeightPercent;
            renderOptions.QrSizePercent = options.QrSizePercent;
            renderOptions.TextAlign = options.TextAlign;

            for (int i = 0; i < rows.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                BatchRow row = rows[i];
                progress.Report(i, "正在校验第 " + (i + 1) + " / " + rows.Count + " 行");
                ValidationResult check = LabelRenderer.Validate(spec, row.ToContent(options), renderOptions);
                if (!check.IsValid)
                {
                    string err = check.ErrorText;
                    result.RowErrors[row] = err;
                    result.ValidationErrors.Add("第 " + row.RowNumber + " 行：" + err);
                }
            }
            if (result.ValidationErrors.Count > 0) return result;

            const int ChunkLimit = 50;
            // 一律按字节攒：ZPL 是纯 ASCII，TPCL 里带 0x00 结束符，字符串拼装会把它当普通字符截断。
            var chunk = new MemoryStream();
            int labelsInChunk = 0;
            int sent = 0;
            int chunkIndex = 0;
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");

            try
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    BatchRow row = rows[i];
                    using (RenderedLabel rendered = LabelRenderer.Render(spec, row.ToContent(options), renderOptions))
                    {
                        // 份数交给 ^PQ / XS，不再把整张位图复制 N 份发送。
                        byte[] one = LabelJobBuilder.Build(spec, rendered, print,
                            "EasyLabel row " + row.RowNumber, copies, _settings);
                        chunk.Write(one, 0, one.Length);
                        labelsInChunk += copies;
                        progress.Report(rows.Count + Math.Min(sent + labelsInChunk, rows.Count * copies),
                            "正在发送 " + (sent + labelsInChunk) + " / " + (rows.Count * copies) + " 张…");
                        if (labelsInChunk >= ChunkLimit)
                        {
                            chunkIndex++;
                            SendBatchChunk(chunk, stamp, chunkIndex);
                            sent += labelsInChunk;
                            labelsInChunk = 0;
                            chunk.SetLength(0);
                        }
                    }
                }
                if (labelsInChunk > 0)
                {
                    chunkIndex++;
                    SendBatchChunk(chunk, stamp, chunkIndex);
                    sent += labelsInChunk;
                }
                result.SentLabels = sent;
            }
            catch (OperationCanceledException)
            {
                // 未凑满一块的数据直接丢弃；SentLabels 只统计已经真正写进打印机的张数。
                result.Canceled = true;
                result.SentLabels = sent;
            }
            return result;
        }

        private void SendBatchChunk(MemoryStream chunk, string stamp, int index)
        {
            if (chunk == null || chunk.Length == 0) return;
            PrinterService.Send(chunk.ToArray(),
                "EasyLabel batch " + stamp + " #" + index, _settings);
        }

        private sealed class BatchRunResult
        {
            public int SentLabels { get; set; }
            public bool Canceled { get; set; }
            public List<string> ValidationErrors { get; private set; }
            public Dictionary<BatchRow, string> RowErrors { get; private set; }

            public BatchRunResult()
            {
                ValidationErrors = new List<string>();
                RowErrors = new Dictionary<BatchRow, string>();
            }
        }

        private void ShowImportDemo()
        {
            try
            {
                string sample = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples", "sample-data.xlsx");
                if (!File.Exists(sample)) return;
                WorkbookData wb = ExcelImporter.LoadWorkbook(sample);
                using (var dialog = new ImportDialog(wb, _settings))
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        ApplyImportedRows(dialog.ResultRows, sample);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error("导入示例失败", ex);
            }
        }
    }
}
