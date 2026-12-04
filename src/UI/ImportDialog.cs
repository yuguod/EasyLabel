using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using EasyLabel.Core;

namespace EasyLabel.UI
{
    /// <summary>一列数据的导入角色。</summary>
    public enum ImportRole
    {
        Skip = 0,   // 不导入
        Text = 1,   // 文本（主文字）
        Barcode = 2,// 一维码
        Qr = 3,     // 二维码
        Field = 4   // 自定义字段：自由排版里用 {字段名} 引用
    }

    /// <summary>导入对话框里的一列映射。</summary>
    public sealed class ImportColumn
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public ImportRole Role { get; set; }

        public ImportColumn(int index, string name, ImportRole role)
        {
            Index = index;
            Name = name ?? "";
            Role = role;
        }
    }

    public sealed class ImportDialog : Form
    {
        private const string RoleText = "文本";
        private const string RoleBarcode = "一维码";
        private const string RoleQr = "二维码";
        private const string RoleField = "自定义字段";
        private const string RoleSkip = "不导入";

        private readonly WorkbookData _workbook;
        private readonly ComboBox _sheetCombo;
        private readonly NumericUpDown _headerNum;
        private readonly CheckBox _headerCheck;
        private readonly DataGridView _mapGrid;
        private readonly DataGridView _previewGrid;
        private readonly Label _summary;
        private readonly Label _hint;
        private readonly Button _ok;
        private readonly bool _assetMode;
        private bool _mappingReady;

        public SheetData SelectedSheet { get; private set; }
        public bool HasHeader { get; private set; }
        public int TextColumn { get; private set; }
        public int BarcodeColumn { get; private set; }
        public int QrColumn { get; private set; }

        /// <summary>最终生效的列映射（含自定义字段）。</summary>
        public List<ImportColumn> Columns { get; private set; }

        public List<BatchRow> ResultRows { get; private set; }

        public ImportDialog(WorkbookData workbook, AppSettings settings, bool assetMode = false)
        {
            _workbook = workbook;
            _assetMode = assetMode;
            ResultRows = new List<BatchRow>();
            Columns = new List<ImportColumn>();
            TextColumn = -1;
            BarcodeColumn = -1;
            QrColumn = -1;
            _mappingReady = false;

            Text = "导入 Excel / CSV";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(960, 700);
            BackColor = Theme.Background;
            Font = Theme.Ui(9f);

            var top = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(18, 12, 18, 10)
            };
            top.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawLine(pen, 0, top.Height - 1, top.Width, top.Height - 1);
            };

            var fileTitle = Theme.Label("数据文件", 10.5f, Theme.Text, FontStyle.Bold);
            fileTitle.Location = new Point(18, 12);
            var filePath = Theme.Label(workbook.FilePath, 8.8f, Theme.Muted);
            filePath.Location = new Point(18, 36);
            filePath.AutoSize = false;
            filePath.Width = 820;
            filePath.Height = 20;
            filePath.AutoEllipsis = true;

            var sheetLabel = Theme.Label("工作表", 9.2f, Theme.Muted);
            sheetLabel.Location = new Point(18, 66);
            _sheetCombo = UiKit.Combo();
            _sheetCombo.Location = new Point(74, 62);
            _sheetCombo.Size = new Size(220, 28);
            _sheetCombo.SelectedIndexChanged += (s, e) => RefreshSheet();

            _headerCheck = UiKit.Check("有标题行", true);
            _headerCheck.Location = new Point(314, 66);
            _headerCheck.CheckedChanged += (s, e) => { _headerNum.Enabled = _headerCheck.Checked; RefreshColumns(); };

            var headerHint = Theme.Label("标题在第", 9f, Theme.Muted);
            headerHint.Location = new Point(414, 68);
            headerHint.AutoSize = true;
            _headerNum = UiKit.Numeric(0, 100, 0, 0, 0);
            _headerNum.Location = new Point(478, 64);
            _headerNum.Size = new Size(52, 28);
            _headerNum.ValueChanged += (s, e) => RefreshColumns();
            var headerUnit = Theme.Label("行（0 = 自动识别）", 8.6f, Theme.Muted);
            headerUnit.Location = new Point(534, 68);
            headerUnit.AutoSize = true;

            var hint = Theme.Label("条码列建议在 Excel 中设为“文本”，避免前导零丢失", 8.8f, Theme.Muted);
            hint.Location = new Point(690, 68);
            hint.AutoSize = false;
            hint.Width = 260;
            hint.Height = 20;
            hint.TextAlign = ContentAlignment.MiddleLeft;

            top.Controls.Add(fileTitle);
            top.Controls.Add(filePath);
            top.Controls.Add(sheetLabel);
            top.Controls.Add(_sheetCombo);
            top.Controls.Add(_headerCheck);
            top.Controls.Add(_headerNum);
            top.Controls.Add(headerHint);
            top.Controls.Add(headerUnit);
            top.Controls.Add(hint);

            // ---------------------------------------------------------------- 中部：列映射 + 预览
            var middle = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Background,
                Padding = new Padding(18, 0, 18, 0)
            };
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 330));
            middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var mapCard = new CardPanel("列映射（勾选要导入的列）")
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 10, 0)
            };
            _mapGrid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = false,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                BackgroundColor = Color.White,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect
            };
            Theme.StyleGrid(_mapGrid);
            _mapGrid.RowTemplate.Height = Theme.S(30);
            _mapGrid.Columns.Add(new DataGridViewCheckBoxColumn
            {
                HeaderText = "导入",
                Width = Theme.S(56),
                FillWeight = 40,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            _mapGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "列名",
                ReadOnly = true,
                FillWeight = 110,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            var roleCol = new DataGridViewComboBoxColumn
            {
                HeaderText = "导入为",
                FillWeight = 90,
                SortMode = DataGridViewColumnSortMode.NotSortable
            };
            roleCol.Items.AddRange(RoleSkip, RoleText, RoleBarcode, RoleQr, RoleField);
            _mapGrid.Columns.Add(roleCol);
            _mapGrid.CellValueChanged += MapCellChanged;
            _mapGrid.CurrentCellDirtyStateChanged += (s, e) =>
            {
                if (_mapGrid.IsCurrentCellDirty) _mapGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            };
            mapCard.Content.Controls.Add(_mapGrid);

            var previewCard = new CardPanel("数据预览（前 20 行）")
            {
                Dock = DockStyle.Fill
            };
            _previewGrid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White
            };
            Theme.StyleGrid(_previewGrid);
            _previewGrid.RowTemplate.Height = Theme.S(32);
            previewCard.Content.Controls.Add(_previewGrid);

            middle.Controls.Add(mapCard, 0, 0);
            middle.Controls.Add(previewCard, 1, 0);

            // ---------------------------------------------------------------- 底部
            var bottom = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                Padding = new Padding(18, 10, 18, 10)
            };
            bottom.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawLine(pen, 0, 0, bottom.Width, 0);
            };

            _summary = Theme.Label("", 8.9f, Theme.Muted);
            _summary.Location = new Point(18, 12);
            _summary.AutoSize = false;
            _summary.Width = 600;
            _summary.Height = 20;
            _hint = Theme.Label("", 8.6f, Theme.Warning);
            _hint.Location = new Point(18, 33);
            _hint.AutoSize = false;
            _hint.Width = 640;
            _hint.Height = 20;

            var cancel = UiKit.SecondaryButton("取消");
            cancel.Location = new Point(750, 14);
            cancel.Size = new Size(86, 36);
            cancel.DialogResult = DialogResult.Cancel;
            _ok = UiKit.PrimaryButton("导入");
            _ok.Location = new Point(848, 14);
            _ok.Size = new Size(94, 36);
            _ok.Click += (s, e) => DoImport();

            bottom.Controls.Add(_summary);
            bottom.Controls.Add(_hint);
            bottom.Controls.Add(cancel);
            bottom.Controls.Add(_ok);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Theme.Background
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 158));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            root.Controls.Add(top, 0, 0);
            root.Controls.Add(middle, 0, 1);
            root.Controls.Add(bottom, 0, 2);
            Controls.Add(root);

            AcceptButton = _ok;
            CancelButton = cancel;

            Theme.ApplyScale(this, new Size(960, 700));

            Load += (s, e) =>
            {
                foreach (SheetData sheet in workbook.Sheets)
                    _sheetCombo.Items.Add(sheet.Name);
                if (_sheetCombo.Items.Count > 0) _sheetCombo.SelectedIndex = 0;
                if (workbook.IsCsv) _sheetCombo.Enabled = false;
                _headerNum.Enabled = _headerCheck.Checked;
            };
        }

        private void RefreshSheet()
        {
            int index = _sheetCombo.SelectedIndex;
            if (index < 0 || index >= _workbook.Sheets.Count) return;
            SelectedSheet = _workbook.Sheets[index];
            RefreshColumns();
        }

        /// <summary>实际标题行（0 起）；返回 -1 表示没有标题行（数据从第 0 行开始）。</summary>
        private int HeaderRow()
        {
            if (SelectedSheet == null) return -1;
            if (!_headerCheck.Checked) return -1;
            int manual = (int)_headerNum.Value;
            if (manual > 0) return manual - 1; // 界面显示“第 N 行”，转成 0 起索引
            return SelectedSheet.GuessHeaderRow();
        }

        /// <summary>数据起始行（0 起），= 标题行 + 1。</summary>
        private int DataStartRow()
        {
            int hr = HeaderRow();
            return hr >= 0 ? hr + 1 : 0;
        }

        /// <summary>按当前标题设置重建列映射表，自动猜角色。</summary>
        private void RefreshColumns()
        {
            if (SelectedSheet == null) return;
            int headerRow = HeaderRow();
            int cols = SelectedSheet.ColumnCount;

            // 资产标签模式：所有列默认都勾为「自定义字段」，供后续三行文字 + 二维码两列自由选。
            if (_assetMode)
            {
                _mappingReady = false;
                _mapGrid.Rows.Clear();
                for (int c = 0; c < cols; c++)
                {
                    string name = SelectedSheet.ColumnNameAt(c, headerRow);
                    int row = _mapGrid.Rows.Add();
                    _mapGrid.Rows[row].Cells[0].Value = true;
                    _mapGrid.Rows[row].Cells[1].Value = name;
                    _mapGrid.Rows[row].Cells[2].Value = RoleField;
                }
                _mappingReady = true;
                RefreshPreview();
                return;
            }

            // 先按列名猜角色
            var roles = new ImportRole[cols];
            int textCol = -1, barcodeCol = -1, qrCol = -1;
            for (int c = 0; c < cols; c++)
            {
                string name = SelectedSheet.ColumnNameAt(c, headerRow);
                ImportRole role = GuessRole(name);
                roles[c] = role;
                if (role == ImportRole.Text && textCol < 0) textCol = c;
                if (role == ImportRole.Barcode && barcodeCol < 0) barcodeCol = c;
                if (role == ImportRole.Qr && qrCol < 0) qrCol = c;
            }
            // 没猜到时给兜底：文本取第 0 列，一维码取第 1 列。
            if (textCol < 0 && cols > 0) { roles[0] = ImportRole.Text; textCol = 0; }
            if (barcodeCol < 0 && cols > 1 && roles[1] == ImportRole.Skip) { roles[1] = ImportRole.Barcode; barcodeCol = 1; }

            _mappingReady = false;
            _mapGrid.Rows.Clear();
            for (int c = 0; c < cols; c++)
            {
                string name = SelectedSheet.ColumnNameAt(c, headerRow);
                ImportRole role = roles[c];
                int row = _mapGrid.Rows.Add();
                _mapGrid.Rows[row].Cells[0].Value = role != ImportRole.Skip;
                _mapGrid.Rows[row].Cells[1].Value = name;
                _mapGrid.Rows[row].Cells[2].Value = RoleName(role);
            }
            _mappingReady = true;
            RefreshPreview();
        }

        private static ImportRole GuessRole(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return ImportRole.Skip;
            string n = name.ToLowerInvariant();
            if (ContainsAny(n, "条码", "一维", "序列", "编号", "barcode", "code", "serial", "sn"))
                return ImportRole.Barcode;
            if (ContainsAny(n, "二维码", "qr", "qrcode", "链接", "url"))
                return ImportRole.Qr;
            if (ContainsAny(n, "文本", "内容", "名称", "品名", "产品", "描述", "text", "content", "name", "desc"))
                return ImportRole.Text;
            return ImportRole.Skip;
        }

        private static bool ContainsAny(string text, params string[] keys)
        {
            foreach (string key in keys)
                if (text.Contains(key)) return true;
            return false;
        }

        private static string RoleName(ImportRole role)
        {
            switch (role)
            {
                case ImportRole.Text: return RoleText;
                case ImportRole.Barcode: return RoleBarcode;
                case ImportRole.Qr: return RoleQr;
                case ImportRole.Field: return RoleField;
                default: return RoleSkip;
            }
        }

        private void MapCellChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (!_mappingReady || e.RowIndex < 0) return;
            if (e.ColumnIndex == 0)
            {
                // 勾选：若还没角色默认给“自定义字段”；取消勾选：角色退回“不导入”。
                bool checkedValue = _mapGrid.Rows[e.RowIndex].Cells[0].Value as bool? ?? false;
                string role = _mapGrid.Rows[e.RowIndex].Cells[2].Value as string;
                if (checkedValue)
                {
                    if (string.IsNullOrEmpty(role) || role == RoleSkip)
                        _mapGrid.Rows[e.RowIndex].Cells[2].Value = RoleField;
                }
            }
            RefreshPreview();
        }

        private void RefreshPreview()
        {
            if (SelectedSheet == null) return;
            int start = DataStartRow();

            // 读取当前映射
            var columns = new List<ImportColumn>();
            for (int r = 0; r < _mapGrid.Rows.Count; r++)
            {
                bool import = _mapGrid.Rows[r].Cells[0].Value as bool? ?? false;
                if (!import) continue;
                string name = _mapGrid.Rows[r].Cells[1].Value as string ?? "";
                ImportRole role = ParseRole(_mapGrid.Rows[r].Cells[2].Value as string);
                if (role == ImportRole.Skip) continue;
                columns.Add(new ImportColumn(r, name, role));
            }

            _previewGrid.Rows.Clear();
            _previewGrid.Columns.Clear();
            _previewGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "行",
                Width = Theme.S(48),
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            foreach (ImportColumn col in columns)
                _previewGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = col.Name, FillWeight = 90 });

            int dataRows = Math.Max(0, SelectedSheet.Rows.Count - start);
            int shown = 0;
            for (int i = start; i < SelectedSheet.Rows.Count && shown < 20; i++)
            {
                string[] row = SelectedSheet.Rows[i];
                if (IsEmpty(row)) continue;
                var cells = new List<string> { (i + 1).ToString() };
                foreach (ImportColumn col in columns)
                    cells.Add(Get(row, col.Index));
                _previewGrid.Rows.Add(cells.ToArray());
                shown++;
            }

            bool hasText = columns.Exists(c => c.Role == ImportRole.Text);
            bool hasBarcode = columns.Exists(c => c.Role == ImportRole.Barcode);
            bool hasQr = columns.Exists(c => c.Role == ImportRole.Qr);
            bool hasField = columns.Exists(c => c.Role == ImportRole.Field);
            bool hasAny = hasText || hasBarcode || hasQr || hasField;

            _summary.Text = "共 " + dataRows + " 行数据，已预览 " + shown + " 行 · 文本 " + Bool(hasText) +
                            " · 一维码 " + Bool(hasBarcode) + " · 二维码 " + Bool(hasQr) +
                            " · 自定义字段 " + CountField(columns);
            _hint.Text = SelectedSheet.Truncated
                ? "工作表超过 " + ExcelImporter.MaxRowsPerSheet + " 行，已截断；建议拆分后再导入。"
                : "";
            if (!hasAny) _hint.Text = "请至少勾选并导入一列。";
            else if (!hasText && !hasBarcode && !hasQr)
                _hint.Text = "没有文本/一维码/二维码，仅自定义字段；自由排版里可用 {字段名} 引用。";
            _ok.Enabled = hasAny && dataRows > 0;
        }

        private static string Bool(bool v) { return v ? "有" : "无"; }

        private static int CountField(List<ImportColumn> columns)
        {
            int n = 0;
            foreach (ImportColumn c in columns)
                if (c.Role == ImportRole.Field) n++;
            return n;
        }

        private static ImportRole ParseRole(string name)
        {
            if (name == RoleText) return ImportRole.Text;
            if (name == RoleBarcode) return ImportRole.Barcode;
            if (name == RoleQr) return ImportRole.Qr;
            if (name == RoleField) return ImportRole.Field;
            return ImportRole.Skip;
        }

        private static bool IsEmpty(string[] row)
        {
            if (row == null) return true;
            foreach (string v in row)
                if (!string.IsNullOrWhiteSpace(v)) return false;
            return true;
        }

        private static string Get(string[] row, int col)
        {
            if (row == null || col < 0 || col >= row.Length) return "";
            return (row[col] ?? "").Trim();
        }

        private void DoImport()
        {
            if (SelectedSheet == null)
            {
                MessageBox.Show(this, "请选择工作表", "导入", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var columns = new List<ImportColumn>();
            for (int r = 0; r < _mapGrid.Rows.Count; r++)
            {
                bool import = _mapGrid.Rows[r].Cells[0].Value as bool? ?? false;
                if (!import) continue;
                string name = _mapGrid.Rows[r].Cells[1].Value as string ?? "";
                ImportRole role = ParseRole(_mapGrid.Rows[r].Cells[2].Value as string);
                if (role == ImportRole.Skip) continue;
                columns.Add(new ImportColumn(r, name, role));
            }

            if (columns.Count == 0)
            {
                MessageBox.Show(this, "请至少勾选并导入一列", "导入", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            bool hasHeader = _headerCheck.Checked;
            int start = DataStartRow();
            ResultRows.Clear();
            for (int i = start; i < SelectedSheet.Rows.Count; i++)
            {
                string[] row = SelectedSheet.Rows[i];
                if (IsEmpty(row)) continue;

                string text = "";
                string barcode = "";
                string qr = "";
                var fields = new Dictionary<string, string>();
                bool any = false;
                foreach (ImportColumn col in columns)
                {
                    string v = Get(row, col.Index);
                    switch (col.Role)
                    {
                        case ImportRole.Text:
                            text = v; if (v.Length > 0) any = true; break;
                        case ImportRole.Barcode:
                            barcode = v; if (v.Length > 0) any = true; break;
                        case ImportRole.Qr:
                            qr = v; if (v.Length > 0) any = true; break;
                        case ImportRole.Field:
                            if (v.Length > 0) any = true;
                            if (!fields.ContainsKey(col.Name)) fields[col.Name] = v;
                            break;
                    }
                }
                if (!any) continue;

                var batchRow = new BatchRow
                {
                    RowNumber = i + 1,
                    Text = text,
                    Barcode = barcode,
                    Qr = qr,
                    Selected = true
                };
                if (fields.Count > 0) batchRow.Fields = fields;
                ResultRows.Add(batchRow);
            }

            if (ResultRows.Count == 0)
            {
                Logger.Info("ImportDialog: 没有可导入的数据行");
                MessageBox.Show(this, "没有可导入的数据行", "导入", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            TextColumn = FirstColumn(columns, ImportRole.Text);
            BarcodeColumn = FirstColumn(columns, ImportRole.Barcode);
            QrColumn = FirstColumn(columns, ImportRole.Qr);
            HasHeader = hasHeader;
            Columns = columns;
            Logger.Info("ImportDialog: 导入 " + ResultRows.Count + " 行，工作表 " + SelectedSheet.Name +
                        "，字段 " + CountField(columns) + " 个");
            DialogResult = DialogResult.OK;
            Close();
        }

        private static int FirstColumn(List<ImportColumn> columns, ImportRole role)
        {
            foreach (ImportColumn c in columns)
                if (c.Role == role) return c.Index;
            return -1;
        }
    }
}
