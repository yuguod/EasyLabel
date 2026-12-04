using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EasyLabel.Core;

namespace EasyLabel.UI
{
    /// <summary>
    /// 资产标签：从已导入的字段里选三列作三行文字（表头: 值），
    /// 另外选两列拼成二维码内容，一键生成「左文字 + 右二维码」的自由排版。
    /// </summary>
    public sealed class AssetLabelDialog : Form
    {
        private readonly LabelSpec _spec;
        private readonly List<string> _fields;

        private ComboBox _line1;
        private ComboBox _line2;
        private ComboBox _line3;
        private ComboBox _qrColA;
        private ComboBox _qrColB;
        private TextBox _separator;
        private ComboBox _qrSide;
        private Label _summary;
        private Label _hint;
        private Button _ok;

        /// <summary>生成好的自由排版；null 表示取消。</summary>
        public FreeLayout LayoutResult { get; private set; }

        public AssetLabelDialog(LabelSpec spec, List<string> fields)
        {
            _spec = spec ?? LabelSpec.Label40x15;
            _fields = fields ?? new List<string>();
            LayoutResult = null;

            Text = "资产标签 — 三行文字 + 二维码";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(560), Theme.S(460));
            BackColor = Theme.Background;
            Font = Theme.Ui(9f);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Theme.Background,
                Padding = new Padding(Theme.S(16), Theme.S(12), Theme.S(16), Theme.S(10))
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(34)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.S(56)));

            var intro = Theme.Label(
                "三行文字各选一列，打印成「表头: 值」；二维码由另外两列拼接。表头即导入时的列名。",
                8.8f, Theme.Muted);
            intro.AutoSize = false;
            intro.Dock = DockStyle.Fill;
            intro.TextAlign = ContentAlignment.MiddleLeft;
            root.Controls.Add(intro, 0, 0);

            var body = BuildBody();
            root.Controls.Add(body, 0, 1);

            // 底部：提示 + 按钮
            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Background,
                Margin = Padding.Empty
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.S(190)));

            _hint = Theme.Label("", 8.4f, Theme.Muted);
            _hint.AutoSize = false;
            _hint.Dock = DockStyle.Fill;
            _hint.TextAlign = ContentAlignment.MiddleLeft;
            bottom.Controls.Add(_hint, 0, 0);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.Background
            };
            var cancel = UiKit.SecondaryButton("取消");
            cancel.Size = new Size(Theme.S(84), Theme.S(36));
            cancel.DialogResult = DialogResult.Cancel;
            _ok = UiKit.PrimaryButton("生成标签");
            _ok.Size = new Size(Theme.S(98), Theme.S(36));
            _ok.Click += (s, e) => Generate();
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(_ok);
            bottom.Controls.Add(buttons, 1, 0);

            root.Controls.Add(bottom, 0, 2);
            Controls.Add(root);

            AcceptButton = _ok;
            CancelButton = cancel;

            Load += (s, e) => RefreshSummary();
        }

        private Control BuildBody()
        {
            var card = new CardPanel("字段配对") { Dock = DockStyle.Fill };
            var table = UiKit.FormTable(8);

            _line1 = UiKit.Combo();
            FillFields(_line1);
            UiKit.AddRow(table, 0, "第一行", _line1, fill: true);

            _line2 = UiKit.Combo();
            FillFields(_line2);
            UiKit.AddRow(table, 1, "第二行", _line2, fill: true);

            _line3 = UiKit.Combo();
            FillFields(_line3);
            UiKit.AddRow(table, 2, "第三行", _line3, fill: true);

            // 二维码两列 + 分隔符
            var qrRow = new Panel { Height = 32, Dock = DockStyle.Fill };
            _qrColA = UiKit.Combo();
            _qrColA.Dock = DockStyle.Fill;
            FillFields(_qrColA);
            var sepLabel = Theme.Label("分隔符", 8.6f, Theme.Muted);
            sepLabel.Dock = DockStyle.Right;
            sepLabel.Width = Theme.S(54);
            sepLabel.TextAlign = ContentAlignment.MiddleCenter;
            _separator = UiKit.TextBox(false, 28);
            _separator.Dock = DockStyle.Right;
            _separator.Width = Theme.S(64);
            _separator.Text = "-";
            qrRow.Controls.Add(_qrColA);
            qrRow.Controls.Add(sepLabel);
            qrRow.Controls.Add(_separator);
            UiKit.AddRow(table, 3, "二维码·列A", qrRow, fill: true);

            var qrRow2 = new Panel { Height = 32, Dock = DockStyle.Fill };
            _qrColB = UiKit.Combo();
            _qrColB.Dock = DockStyle.Fill;
            FillFields(_qrColB);
            qrRow2.Controls.Add(_qrColB);
            UiKit.AddRow(table, 4, "二维码·列B", qrRow2, fill: true);

            // 二维码位置：左 / 右（三行文字在另一侧）。
            _qrSide = UiKit.Combo();
            _qrSide.DropDownStyle = ComboBoxStyle.DropDownList;
            _qrSide.Items.AddRange(new object[] { "右侧", "左侧" });
            _qrSide.SelectedIndex = 0;
            UiKit.AddRow(table, 5, "二维码位置", _qrSide, fill: true);

            AssignDefaults();

            // 选择变化时刷新二维码内容示例。
            _line1.SelectedIndexChanged += (s, e) => RefreshSummary();
            _line2.SelectedIndexChanged += (s, e) => RefreshSummary();
            _line3.SelectedIndexChanged += (s, e) => RefreshSummary();
            _qrColA.SelectedIndexChanged += (s, e) => RefreshSummary();
            _qrColB.SelectedIndexChanged += (s, e) => RefreshSummary();
            _separator.TextChanged += (s, e) => RefreshSummary();

            _summary = Theme.Label("", 8.6f, Theme.Muted);
            _summary.AutoSize = false;
            _summary.Dock = DockStyle.Fill;
            _summary.MinimumSize = new Size(0, Theme.S(40));
            table.Controls.Add(_summary, 0, 6);
            table.SetColumnSpan(_summary, 2);

            card.Content.Controls.Add(table);
            return card;
        }

        private void FillFields(ComboBox combo)
        {
            combo.Items.Clear();
            foreach (string f in _fields) combo.Items.Add(f);
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        /// <summary>给五个下拉框按字段顺序分配默认值：前三列作三行文字，后两列作二维码。</summary>
        private void AssignDefaults()
        {
            int n = _fields.Count;
            if (n == 0) return;
            _line1.SelectedIndex = 0;
            _line2.SelectedIndex = Math.Min(1, n - 1);
            _line3.SelectedIndex = Math.Min(2, n - 1);
            _qrColA.SelectedIndex = Math.Min(3, n - 1);
            _qrColB.SelectedIndex = Math.Min(4, n - 1);
        }

        private void RefreshSummary()
        {
            if (_summary == null || _ok == null) return;
            string a = _qrColA == null || _qrColA.SelectedItem == null ? "" : Convert.ToString(_qrColA.SelectedItem);
            string b = _qrColB == null || _qrColB.SelectedItem == null ? "" : Convert.ToString(_qrColB.SelectedItem);
            string sep = _separator == null ? "-" : _separator.Text;
            if (a.Length == 0 || b.Length == 0)
            {
                _summary.Text = "请为二维码选择两列内容。";
                _ok.Enabled = false;
                return;
            }
            _summary.Text = "二维码内容示例：{" + a + "}" + sep + "{" + b + "}";
            _ok.Enabled = true;
        }

        private void Generate()
        {
            string l1 = _line1.SelectedItem == null ? "" : Convert.ToString(_line1.SelectedItem);
            string l2 = _line2.SelectedItem == null ? "" : Convert.ToString(_line2.SelectedItem);
            string l3 = _line3.SelectedItem == null ? "" : Convert.ToString(_line3.SelectedItem);
            string a = _qrColA.SelectedItem == null ? "" : Convert.ToString(_qrColA.SelectedItem);
            string b = _qrColB.SelectedItem == null ? "" : Convert.ToString(_qrColB.SelectedItem);
            string sep = (_separator.Text ?? "").Replace("{", "{{").Replace("}", "}}");
            bool qrRight = _qrSide == null || _qrSide.SelectedIndex != 1; // 1 = 左侧

            if (l1.Length == 0 && l2.Length == 0 && l3.Length == 0)
            {
                MessageBox.Show(this, "请至少为一行文字选择字段。", "资产标签",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (a.Length == 0 || b.Length == 0)
            {
                MessageBox.Show(this, "请为二维码选择两列内容。", "资产标签",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            LayoutResult = BuildLayout(l1, l2, l3, a, b, sep, qrRight);
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>
        /// 按标签安全区生成「文字 + 二维码」布局，二维码可在左或右。
        /// 文字块占剩余宽度、均分高度；二维码为正方形。
        /// </summary>
        private FreeLayout BuildLayout(string l1, string l2, string l3, string a, string b, string sep, bool qrRight)
        {
            var layout = new FreeLayout();

            // 安全区：标签尺寸去掉约 1.2mm 四边距（与默认边距一致）。
            double m = 1.2;
            float W = (float)(_spec.WidthMm - m * 2);
            float H = (float)(_spec.HeightMm - m * 2);
            if (W <= 0 || H <= 0) { W = (float)_spec.WidthMm; H = (float)_spec.HeightMm; }

            // 二维码尺寸：正方形，取安全区高度的 82%（留边），宽度同高。
            float qrSize = Math.Min(H * 0.82f, W * 0.34f);
            float qrY = (H - qrSize) / 2f;

            // 二维码 X：右侧 = W - qrSize；左侧 = 0。
            float qrX = qrRight ? W - qrSize : 0f;
            // 文字区：二维码另一侧的剩余宽度。
            float textX = qrRight ? 0f : qrSize;
            float textW = qrRight ? qrX : W - qrSize;
            float rowH = H / 3f;

            var lines = new string[] { l1, l2, l3 };
            for (int i = 0; i < 3; i++)
            {
                if (string.IsNullOrEmpty(lines[i])) continue;
                layout.Elements.Add(new FreeElement
                {
                    Kind = FreeElementKind.Text,
                    Name = "第" + (i + 1) + "行",
                    Box = new RectangleF(textX, rowH * i, textW, rowH),
                    // 「表头: 值」成对输出。
                    Content = "{" + lines[i] + "::}",
                    FontSizeMm = 0,
                    Align = TextAlign.Left,
                    FontFamily = ""
                });
            }

            // 二维码：内容 = 列A + 分隔符 + 列B。
            layout.Elements.Add(new FreeElement
            {
                Kind = FreeElementKind.Qr,
                Name = "二维码",
                Box = new RectangleF(qrX, qrY, qrSize, qrSize),
                Content = "{" + a + "}" + sep + "{" + b + "}"
            });

            return layout;
        }
    }
}
