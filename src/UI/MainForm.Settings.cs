using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using EasyLabel.Core;

namespace EasyLabel.UI
{
    public sealed partial class MainForm
    {
        private ComboBox _printerCombo;
        private Label _printerHint;
        private CheckBox _networkCheck;
        private TextBox _networkHost;
        private NumericUpDown _networkPort;
        private ComboBox _printerLanguageCombo;
        private CheckBox _toshibaRibbon;
        private ComboBox _toshibaImageCombo;
        private NumericUpDown _toshibaGap;
        private Label _languageHelp;
        private ComboBox _dpiCombo;
        private NumericUpDown _darkness;
        private NumericUpDown _speed;
        private ComboBox _mediaCombo;
        private ComboBox _defaultLabelCombo;
        private ComboBox _defaultBarcodeCombo;
        private ComboBox _defaultQrCombo;
        private ComboBox _alignCombo;
        private CheckBox _settingsShowHri;
        private ComboBox _settingsFontFamily;
        private ComboBox _settingsFontSize;
        private CheckBox _settingsBold;
        private NumericUpDown _settingsMarginTop;
        private NumericUpDown _settingsMarginBottom;
        private NumericUpDown _settingsMarginLeft;
        private NumericUpDown _settingsMarginRight;
        private NumericUpDown _settingsBarcodeScale;
        private NumericUpDown _settingsQrScale;
        private NumericUpDown _offsetX;
        private NumericUpDown _offsetY;
        private Button _testPrint;
        private CheckBox _autoCheckUpdate;
        private CheckBox _autoDownloadUpdate;
        private TextBox _updateFeed;
        private bool _settingsUiLoaded;

        private Panel BuildSettingsPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
            var flow = UiKit.Flow();
            flow.SizeChanged += (s, e) => UiKit.FitCardWidths(flow);
            page.Controls.Add(flow);

            BuildPrinterCard(flow);
            BuildPrintCard(flow);
            BuildOffsetCard(flow);
            BuildDefaultsCard(flow);
            BuildUpdateCard(flow);
            BuildMaintenanceCard(flow);
            _pageLayouts.Add(() => UiKit.FitCardWidths(flow));
            return page;
        }

        private void BuildPrinterCard(FlowLayoutPanel flow)
        {
            var card = AddCard(flow, "打印机连接", 410);
            var table = UiKit.FormTable(10);

            _networkCheck = UiKit.Check("使用网络直连（IP:9100），不经过 Windows 队列", false);
            _networkCheck.CheckedChanged += (s, e) =>
            {
                UpdateNetworkState();
                UpdatePrinterHint();
                if (!_loadingUi)
                {
                    _settings.UseNetwork = _networkCheck.Checked;
                    UpdatePrinterStatus();
                }
            };
            table.Controls.Add(_networkCheck, 0, 0);
            table.SetColumnSpan(_networkCheck, 2);

            var printerRow = new Panel { Height = 32, Dock = DockStyle.Fill };
            _printerCombo = UiKit.Combo();
            _printerCombo.Dock = DockStyle.Fill;
            _printerCombo.SelectedIndexChanged += (s, e) =>
            {
                if (_loadingUi || _refreshingPrinters) return;
                TryGuessDpi();
                UpdatePrinterHint();
                if (_printerCombo.SelectedItem != null)
                {
                    string name = Convert.ToString(_printerCombo.SelectedItem);
                    if (!string.Equals(name, "（未检测到打印机）"))
                    {
                        _settings.PrinterName = name;
                        // 选了队列就关掉网络直连，并同步复选框，避免界面与 _settings 互相覆盖。
                        if (_networkCheck != null && _networkCheck.Checked) _networkCheck.Checked = false;
                        _settings.UseNetwork = false;
                        UpdateNetworkState();
                        UpdatePrinterStatus();
                        // 队列换了，"自动识别"解析出来的语言也可能跟着变。
                        UpdateToshibaState();
                    }
                }
            };
            var refresh = UiKit.SecondaryButton("刷新");
            refresh.Dock = DockStyle.Right;
            refresh.Width = 62;
            refresh.Click += (s, e) => RefreshPrinterList();
            printerRow.Controls.Add(_printerCombo);
            printerRow.Controls.Add(refresh);
            UiKit.AddRow(table, 1, "打印队列", printerRow, fill: true);

            var netRow = new Panel { Height = 32, Dock = DockStyle.Fill };
            _networkHost = UiKit.TextBox(false, 28);
            _networkHost.Dock = DockStyle.Fill;
            _networkHost.TextChanged += (s, e) =>
            {
                UpdatePrinterStatus();
                if (_loadingUi) return;
                _settings.NetworkHost = (_networkHost.Text ?? "").Trim();
            };
            _networkPort = UiKit.Numeric(1, 65535, 9100);
            _networkPort.Dock = DockStyle.Right;
            _networkPort.Width = 78;
            _networkPort.ValueChanged += (s, e) =>
            {
                UpdatePrinterStatus();
                if (_loadingUi) return;
                _settings.NetworkPort = (int)_networkPort.Value;
            };
            var portLabel = Theme.Label("端口", 8.6f, Theme.Muted);
            portLabel.Dock = DockStyle.Right;
            portLabel.Width = 44;
            portLabel.TextAlign = ContentAlignment.MiddleCenter;
            netRow.Controls.Add(_networkHost);
            netRow.Controls.Add(portLabel);
            netRow.Controls.Add(_networkPort);
            UiKit.AddRow(table, 2, "网络地址", netRow, fill: true);

            _printerLanguageCombo = UiKit.Combo();
            _printerLanguageCombo.Items.AddRange(new object[]
            {
                "自动识别（推荐）",
                "ZPL（Zebra / 通用）",
                "TPCL（东芝 Toshiba）"
            });
            _printerLanguageCombo.SelectedIndex = 0;
            _printerLanguageCombo.SelectedIndexChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.Language = (PrinterLanguage)Math.Max(0, _printerLanguageCombo.SelectedIndex);
                UpdateToshibaState();
                UpdatePrinterStatus();
            };
            UiKit.AddRow(table, 3, "指令语言", _printerLanguageCombo, fill: true);

            var toshibaRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                Height = 30,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.Card
            };
            _toshibaRibbon = UiKit.Check("使用碳带（热转印）", true);
            _toshibaRibbon.Margin = new Padding(0, 4, 14, 0);
            _toshibaRibbon.CheckedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.ToshibaUseRibbon = _toshibaRibbon.Checked;
            };
            var imageLabel = Theme.Label("图像", 8.6f, Theme.Muted);
            imageLabel.Margin = new Padding(0, 8, 6, 0);
            _toshibaImageCombo = UiKit.Combo();
            _toshibaImageCombo.Items.AddRange(new object[] { "正常", "上下翻转", "旋转 180°" });
            _toshibaImageCombo.Width = 118;
            _toshibaImageCombo.Margin = new Padding(0, 2, 0, 0);
            _toshibaImageCombo.SelectedIndexChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.ToshibaImage = (ToshibaImageMode)Math.Max(0, _toshibaImageCombo.SelectedIndex);
            };
            toshibaRow.Controls.Add(_toshibaRibbon);
            toshibaRow.Controls.Add(imageLabel);
            toshibaRow.Controls.Add(_toshibaImageCombo);
            UiKit.AddRow(table, 4, "东芝选项", toshibaRow, fill: true);

            _toshibaGap = UiKit.Numeric(0, 20, (decimal)_settings.ToshibaGapMm, 1, 0.1m);
            _toshibaGap.ValueChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.ToshibaGapMm = (double)_toshibaGap.Value;
            };
            UiKit.AddRow(table, 5, "标签间隙 mm", _toshibaGap);

            _printerHint = Theme.Label("", 8.4f, Theme.Muted);
            _printerHint.AutoSize = false;
            _printerHint.Height = 42;
            _printerHint.Dock = DockStyle.Fill;
            table.Controls.Add(_printerHint, 0, 6);
            table.SetColumnSpan(_printerHint, 2);

            var help = Theme.Label("", 8.4f, Theme.Muted);
            help.AutoSize = false;
            help.Dock = DockStyle.Fill;
            help.MinimumSize = new Size(0, 38);
            help.Tag = "language-help";
            _languageHelp = help;
            table.Controls.Add(help, 0, 7);
            table.SetColumnSpan(help, 2);

            var testRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                Height = 40,
                BackColor = Theme.Card
            };
            _testPrint = UiKit.SecondaryButton("打印测试页");
            _testPrint.Size = new Size(116, 36);
            _testPrint.Click += async (s, e) => await TestPrintAsync();
            testRow.Controls.Add(_testPrint);
            table.Controls.Add(testRow, 0, 8);
            table.SetColumnSpan(testRow, 2);

            card.Content.Controls.Add(table);
        }

        private void BuildPrintCard(FlowLayoutPanel flow)
        {
            var card = AddCard(flow, "打印参数", 300);
            var table = UiKit.FormTable(7);

            _dpiCombo = UiKit.Combo();
            _dpiCombo.Items.AddRange(new object[] { "203 dpi（8 点/mm）", "300 dpi（12 点/mm）", "600 dpi（24 点/mm）" });
            _dpiCombo.SelectedIndexChanged += (s, e) =>
            {
                UpdatePrinterStatus();
                if (_loadingUi) return;
                int dpi = DpiFromIndex(_dpiCombo.SelectedIndex);
                if (_settings.Dpi == dpi) return;
                // 预览走的是 _settings.Dpi，改完必须立即写回并重绘，否则要等到点一次打印才生效。
                _settings.Dpi = dpi;
                Logger.Info("打印分辨率改为 " + dpi + " dpi");
                UpdateSinglePreview();
                UpdateBatchPreview();
            };
            UiKit.AddRow(table, 0, "打印分辨率", _dpiCombo, fill: true);

            _darkness = UiKit.Numeric(-30, 30, 0);
            _darkness.ValueChanged += (s, e) => UpdatePrinterStatus();
            UiKit.AddRow(table, 1, "浓度", _darkness);

            _speed = UiKit.Numeric(2, 14, 4);
            UiKit.AddRow(table, 2, "速度 ips", _speed);

            _mediaCombo = UiKit.Combo();
            _mediaCombo.Items.AddRange(new object[] { "间隙纸 / 标签纸（推荐）", "连续纸" });
            _mediaCombo.SelectedIndex = 0;
            UiKit.AddRow(table, 3, "介质类型", _mediaCombo, fill: true);

            var defaultLabel = UiKit.Combo();
            FillLabelSizeCombo(defaultLabel, _settings.GetLabelSpec());
            defaultLabel.SelectedIndexChanged += (s, e) => OnLabelSizeComboChanged(defaultLabel, delegate { });
            _defaultLabelCombo = defaultLabel;
            UiKit.AddRow(table, 4, "默认规格", _defaultLabelCombo, fill: true);

            var hint = Theme.Label("浓度建议先保持 0；偏浅/偏深时再微调。测试页外框可用于核对 DPI 是否选对。", 8.4f, Theme.Muted);
            hint.AutoSize = false;
            hint.Dock = DockStyle.Fill;
            hint.MinimumSize = new Size(0, 38);
            table.Controls.Add(hint, 0, 5);
            table.SetColumnSpan(hint, 2);

            card.Content.Controls.Add(table);
        }

        /// <summary>
        /// 打印偏移补偿：整幅内容按 mm 平移。打印机机械起始位置、非打印区、
        /// 标签在纸上的贴偏都是固定值，用这里的 X/Y 一次性抵消，比反复改边距更直观。
        /// </summary>
        private void BuildOffsetCard(FlowLayoutPanel flow)
        {
            var card = AddCard(flow, "打印偏移补偿", 230);
            var table = UiKit.FormTable(4);

            _offsetX = UiKit.Numeric(-20, 20, (decimal)_settings.PrintOffsetXMm, 1, 0.1m);
            _offsetX.ValueChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.PrintOffsetXMm = (double)_offsetX.Value;
                ScheduleOffsetPreview();
            };
            UiKit.AddRow(table, 0, "X 偏移 mm", _offsetX);

            _offsetY = UiKit.Numeric(-20, 20, (decimal)_settings.PrintOffsetYMm, 1, 0.1m);
            _offsetY.ValueChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.PrintOffsetYMm = (double)_offsetY.Value;
                ScheduleOffsetPreview();
            };
            UiKit.AddRow(table, 1, "Y 偏移 mm", _offsetY);

            var hint = Theme.Label("正数往右/往下，负数往左/往上；整幅内容一起挪，不会被裁掉。\r\n" +
                                   "先打一张测试页量一下差多少，再填这里；不要和边距、布局里的拖动重复补偿。\r\n" +
                                   "上下偏移由打印机 ^LT 指令实现，多数机型最多 ±5 mm（600 dpi），超出部分请在打印机前面板「标签顶部」里继续调整。", 8.4f, Theme.Muted);
            hint.AutoSize = false;
            hint.Dock = DockStyle.Fill;
            hint.MinimumSize = new Size(0, 66);
            table.Controls.Add(hint, 0, 2);
            table.SetColumnSpan(hint, 2);

            card.Content.Controls.Add(table);
        }

        /// <summary>偏移只影响渲染，改完直接重画两张预览即可。</summary>
        private void ScheduleOffsetPreview()
        {
            UpdateSinglePreview();
            UpdateBatchPreview();
        }

        private void BuildDefaultsCard(FlowLayoutPanel flow)
        {
            var card = AddCard(flow, "默认版式", 680);
            var table = UiKit.FormTable(16);

            _defaultBarcodeCombo = UiKit.Combo();
            _defaultBarcodeCombo.Width = 178;
            _defaultBarcodeCombo.Items.AddRange(new object[] { "Code 128（推荐）", "Code 39", "EAN-13" });
            UiKit.AddRow(table, 0, "默认一维码", _defaultBarcodeCombo);

            _defaultQrCombo = UiKit.Combo();
            _defaultQrCombo.Width = 158;
            _defaultQrCombo.Items.AddRange(new object[] { "L（约 7%）", "M（约 15%）", "Q（约 25%）", "H（约 30%）" });
            UiKit.AddRow(table, 1, "默认 QR 纠错", _defaultQrCombo);

            _settingsShowHri = UiKit.Check("默认显示一维码明文", true);
            table.Controls.Add(_settingsShowHri, 0, 2);
            table.SetColumnSpan(_settingsShowHri, 2);

            _alignCombo = UiKit.Combo();
            _alignCombo.Width = 118;
            _alignCombo.Items.AddRange(new object[] { "左对齐", "居中", "右对齐" });
            UiKit.AddRow(table, 3, "文字对齐", _alignCombo);

            _settingsFontFamily = UiKit.FontFamilyCombo();
            UiKit.SelectFontFamily(_settingsFontFamily, _settings.DefaultFontFamily);
            UiKit.AddRow(table, 4, "默认字体", _settingsFontFamily);

            _settingsFontSize = UiKit.FontSizeCombo();
            UiKit.SelectFontSize(_settingsFontSize, _settings.DefaultFontSizeMm);
            UiKit.AddRow(table, 5, "默认字号", _settingsFontSize);

            _settingsBold = UiKit.Check("默认字体加粗", _settings.DefaultBold);
            table.Controls.Add(_settingsBold, 0, 6);
            table.SetColumnSpan(_settingsBold, 2);

            _settingsMarginTop = UiKit.Numeric(-20, 20, (decimal)_settings.MarginTopMm, 1, 0.1m);
            UiKit.AddRow(table, 7, "上边距 mm", _settingsMarginTop);

            _settingsMarginBottom = UiKit.Numeric(0, 20, (decimal)_settings.MarginBottomMm, 1, 0.1m);
            UiKit.AddRow(table, 8, "下边距 mm", _settingsMarginBottom);

            _settingsMarginLeft = UiKit.Numeric(-20, 20, (decimal)_settings.MarginLeftMm, 1, 0.1m);
            UiKit.AddRow(table, 9, "左边距 mm", _settingsMarginLeft);

            _settingsMarginRight = UiKit.Numeric(0, 20, (decimal)_settings.MarginRightMm, 1, 0.1m);
            UiKit.AddRow(table, 10, "右边距 mm", _settingsMarginRight);

            _settingsBarcodeScale = UiKit.Numeric(70, 130, 100, 0, 5);
            UiKit.AddRow(table, 11, "条码高度 %", _settingsBarcodeScale);

            _settingsQrScale = UiKit.Numeric(70, 130, 100, 0, 5);
            UiKit.AddRow(table, 12, "二维码 %", _settingsQrScale);

            var save = UiKit.PrimaryButton("保存设置");
            // 之前用 Dock=Left 放在 FlowLayoutPanel 里，Dock 被忽略且高度被算成 0，按钮显示不出来。
            save.Size = new Size(124, 36);
            save.Margin = new Padding(0, 3, 0, 0);
            save.Click += (s, e) =>
            {
                ReadSettingsFromUi();
                _settings.Save();
                SyncDesignControlsFromSettings();
                UpdatePrinterStatus();
                UpdateSinglePreview();
                UpdateBatchPreview();
                SetStatus("设置已保存到 " + AppSettings.SettingsPath, false, false);
            };
            var saveRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Height = 42, FlowDirection = FlowDirection.LeftToRight, BackColor = Theme.Card };
            saveRow.Controls.Add(save);
            table.Controls.Add(saveRow, 0, 13);
            table.SetColumnSpan(saveRow, 2);

            card.Content.Controls.Add(table);
        }

        private void BuildUpdateCard(FlowLayoutPanel flow)
        {
            var card = AddCard(flow, "软件更新", 256);
            // 这个卡片行数多，交给下面的 SizeChanged 按表格实际高度撑开，不再走 PreferredSize 自适应。
            card.AutoFitHeight = false;
            var table = UiKit.FormTable(5);
            // 五行内容改用“按内容高度撑开”，最后一行的按钮才不会被压掉。
            table.Dock = DockStyle.Top;
            table.AutoSize = true;
            table.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            _autoCheckUpdate = UiKit.Check("自动检查更新（运行期每 2 小时一次）", _settings.AutoCheckUpdate);
            _autoCheckUpdate.CheckedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.AutoCheckUpdate = _autoCheckUpdate.Checked;
            };
            table.Controls.Add(_autoCheckUpdate, 0, 0);
            table.SetColumnSpan(_autoCheckUpdate, 2);

            _autoDownloadUpdate = UiKit.Check("发现新版本时自动下载，下次启动自动安装（运行中仅提示）", _settings.AutoDownloadUpdate);
            _autoDownloadUpdate.CheckedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.AutoDownloadUpdate = _autoDownloadUpdate.Checked;
            };
            table.Controls.Add(_autoDownloadUpdate, 0, 1);
            table.SetColumnSpan(_autoDownloadUpdate, 2);

            _updateFeed = UiKit.TextBox(false, 28);
            _updateFeed.Dock = DockStyle.Fill;
            _updateFeed.Text = _settings.UpdateFeedUrl ?? "";
            _updateFeed.TextChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _settings.UpdateFeedUrl = (_updateFeed.Text ?? "").Trim();
            };
            UiKit.AddRow(table, 2, "更新地址", _updateFeed, false, true);

            var hint = Theme.Label(
                "留空即用默认地址：项目 Release 发布页（" + UpdateService.ReleasesUrl + "）。\r\n" +
                "也可以直接填仓库主页、某个 Release 页面，或内网自建的 update.json 地址。\r\n" +
                "GitHub 无法直连时会自动改走加速节点下载，无需手动配置。",
                8.3f, Theme.Muted);
            hint.AutoSize = false;
            hint.Dock = DockStyle.Fill;
            hint.MinimumSize = new Size(0, 58);
            hint.Margin = new Padding(0, 8, 0, 2);
            table.Controls.Add(hint, 0, 3);
            table.SetColumnSpan(hint, 2);

            var row = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                Height = 42,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Theme.Card
            };
            var check = UiKit.SecondaryButton("立即检查更新");
            check.Width = 122;
            check.Margin = new Padding(0, 3, 8, 0);
            check.Click += (s, e) => OpenUpdateDialog();
            var reset = UiKit.LinkButton("恢复默认地址");
            reset.Margin = new Padding(0, 8, 12, 0);
            reset.Click += (s, e) =>
            {
                _updateFeed.Text = "";
                _settings.UpdateFeedUrl = "";
                SetStatus("更新地址已恢复为默认", false, false);
            };
            var releases = UiKit.LinkButton("打开发布页");
            releases.Margin = new Padding(0, 8, 0, 0);
            releases.Click += (s, e) => OpenUrl(UpdateService.ReleasesUrl);
            row.Controls.Add(check);
            row.Controls.Add(reset);
            row.Controls.Add(releases);
            table.Controls.Add(row, 0, 4);
            table.SetColumnSpan(row, 2);

            // 表格高度要等布局后才算得准；跟着它把卡片撑开，避免最后一行按钮被裁掉。
            table.SizeChanged += (s, e) =>
            {
                int needed = table.Bottom + card.Content.Padding.Bottom + 44 + 2;
                if (card.Height < needed) card.Height = needed;
            };

            card.Content.Controls.Add(table);
        }

        private void BuildMaintenanceCard(FlowLayoutPanel flow)
        {
            var card = AddCard(flow, "维护与关于", 250);
            var table = UiKit.FormTable(4);

            var openData = UiKit.SecondaryButton("打开数据目录");
            openData.Width = 128;
            openData.Click += (s, e) => OpenFolder(AppSettings.DataDirectory);
            var openLogs = UiKit.SecondaryButton("打开日志目录");
            openLogs.Width = 128;
            openLogs.Click += (s, e) => OpenFolder(Logger.LogDirectory);
            var openSamples = UiKit.SecondaryButton("打开示例目录");
            openSamples.Width = 128;
            openSamples.Click += (s, e) =>
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples");
                OpenFolder(Directory.Exists(dir) ? dir : AppDomain.CurrentDomain.BaseDirectory);
            };
            var fonts = UiKit.SecondaryButton("字体管理…");
            fonts.Width = 128;
            fonts.Click += (s, e) => OpenFontManager();
            var about = UiKit.SecondaryButton("关于");
            about.Width = 128;
            about.Click += (s, e) => ShowPage(4);

            var row = new FlowLayoutPanel { Dock = DockStyle.Fill, Height = 118, FlowDirection = FlowDirection.LeftToRight, WrapContents = true, BackColor = Theme.Card };
            row.Controls.Add(openData);
            row.Controls.Add(openLogs);
            row.Controls.Add(openSamples);
            row.Controls.Add(fonts);
            row.Controls.Add(about);
            table.Controls.Add(row, 0, 0);
            table.SetColumnSpan(row, 2);

            var hint = Theme.Label("导入的 ttf / otf 只对本程序生效，保存在数据目录的 Fonts 子目录。\r\n" +
                                   "设置保存在 " + AppSettings.SettingsPath + "；打印内容不写日志。", 8.3f, Theme.Muted);
            hint.AutoSize = false;
            hint.Dock = DockStyle.Fill;
            hint.MinimumSize = new Size(0, 48);
            table.Controls.Add(hint, 0, 1);
            table.SetColumnSpan(hint, 2);

            card.Content.Controls.Add(table);
        }

        private void LoadSettingsToUi()
        {
            if (_printerCombo == null) return;
            _loadingUi = true;
            try
            {
                RefreshPrinterList();
                _networkCheck.Checked = _settings.UseNetwork;
                _networkHost.Text = _settings.NetworkHost;
                _networkPort.Value = Math.Max(1, Math.Min(65535, _settings.NetworkPort));

                _dpiCombo.SelectedIndex = IndexFromDpi(_settings.Dpi);
                _darkness.Value = Math.Max(-30, Math.Min(30, _settings.Darkness));
                _speed.Value = Math.Max(2, Math.Min(14, _settings.Speed));
                _mediaCombo.SelectedIndex = _settings.MediaType == MediaType.Continuous ? 1 : 0;
                if (_printerLanguageCombo != null)
                    _printerLanguageCombo.SelectedIndex = Math.Max(0, Math.Min(2, (int)_settings.Language));
                if (_toshibaRibbon != null) _toshibaRibbon.Checked = _settings.ToshibaUseRibbon;
                if (_toshibaImageCombo != null)
                    _toshibaImageCombo.SelectedIndex = Math.Max(0, Math.Min(2, (int)_settings.ToshibaImage));
                if (_toshibaGap != null) _toshibaGap.Value = (decimal)Math.Max(0, Math.Min(20, _settings.ToshibaGapMm));
                FillLabelSizeCombo(_defaultLabelCombo, _settings.GetLabelSpec());
                _defaultBarcodeCombo.SelectedIndex = (int)_settings.DefaultBarcodeType;
                _defaultQrCombo.SelectedIndex = (int)_settings.DefaultQrEcc;
                _settingsShowHri.Checked = _settings.ShowBarcodeText;
                _alignCombo.SelectedIndex = (int)_settings.TextAlign;
                _settingsMarginTop.Value = (decimal)Math.Max(-20, Math.Min(20, _settings.MarginTopMm));
                _settingsMarginBottom.Value = (decimal)Math.Max(0, Math.Min(20, _settings.MarginBottomMm));
                _settingsMarginLeft.Value = (decimal)Math.Max(-20, Math.Min(20, _settings.MarginLeftMm));
                _settingsMarginRight.Value = (decimal)Math.Max(0, Math.Min(20, _settings.MarginRightMm));
                if (_offsetX != null) _offsetX.Value = (decimal)Math.Max(-20, Math.Min(20, _settings.PrintOffsetXMm));
                if (_offsetY != null) _offsetY.Value = (decimal)Math.Max(-20, Math.Min(20, _settings.PrintOffsetYMm));
                UiKit.SelectFontFamily(_settingsFontFamily, _settings.DefaultFontFamily);
                UiKit.SelectFontSize(_settingsFontSize, _settings.DefaultFontSizeMm);
                _settingsBold.Checked = _settings.DefaultBold;
                _settingsBarcodeScale.Value = Math.Max(70, Math.Min(130, _settings.BarcodeHeightPercent));
                _settingsQrScale.Value = Math.Max(70, Math.Min(130, _settings.QrSizePercent));
                if (_autoCheckUpdate != null) _autoCheckUpdate.Checked = _settings.AutoCheckUpdate;
                if (_autoDownloadUpdate != null) _autoDownloadUpdate.Checked = _settings.AutoDownloadUpdate;
                if (_updateFeed != null) _updateFeed.Text = _settings.UpdateFeedUrl ?? "";
                UpdateNetworkState();
                UpdatePrinterHint();
                UpdateToshibaState();
                _settingsUiLoaded = true;
            }
            finally
            {
                _loadingUi = false;
            }
        }

        private void ReadSettingsFromUi()
        {
            if (_printerCombo == null || _loadingUi) return;
            if (!_settingsUiLoaded) return;
            _settings.UseNetwork = _networkCheck.Checked;
            _settings.NetworkHost = _networkHost.Text.Trim();
            _settings.NetworkPort = (int)_networkPort.Value;
            if (!_settings.UseNetwork && _printerCombo.SelectedItem != null)
            {
                string name = Convert.ToString(_printerCombo.SelectedItem);
                _settings.PrinterName = string.Equals(name, "（未检测到打印机）") ? "" : name;
            }
            else if (_settings.UseNetwork)
            {
                // 保留队列名，取消网络直连时可直接恢复。
            }
            _settings.Dpi = DpiFromIndex(_dpiCombo.SelectedIndex);
            _settings.Darkness = (int)_darkness.Value;
            _settings.Speed = (int)_speed.Value;
            _settings.MediaType = _mediaCombo.SelectedIndex == 1 ? MediaType.Continuous : MediaType.Gap;
            if (_printerLanguageCombo != null)
                _settings.Language = (PrinterLanguage)Math.Max(0, Math.Min(2, _printerLanguageCombo.SelectedIndex));
            if (_toshibaRibbon != null) _settings.ToshibaUseRibbon = _toshibaRibbon.Checked;
            if (_toshibaImageCombo != null)
                _settings.ToshibaImage = (ToshibaImageMode)Math.Max(0, Math.Min(2, _toshibaImageCombo.SelectedIndex));
            if (_toshibaGap != null) _settings.ToshibaGapMm = (double)_toshibaGap.Value;
            LabelSpec defaultSpec = _defaultLabelCombo.SelectedItem as LabelSpec;
            if (defaultSpec != null) _settings.DefaultLabel = defaultSpec.Name;
            _settings.DefaultBarcodeType = (BarcodeType)Math.Max(0, _defaultBarcodeCombo.SelectedIndex);
            _settings.DefaultQrEcc = (QrEcc)Math.Max(0, _defaultQrCombo.SelectedIndex);
            _settings.ShowBarcodeText = _settingsShowHri.Checked;
            _settings.TextAlign = (TextAlign)Math.Max(0, _alignCombo.SelectedIndex);
            _settings.MarginTopMm = (double)_settingsMarginTop.Value;
            _settings.MarginBottomMm = (double)_settingsMarginBottom.Value;
            _settings.MarginLeftMm = (double)_settingsMarginLeft.Value;
            _settings.MarginRightMm = (double)_settingsMarginRight.Value;
            if (_offsetX != null) _settings.PrintOffsetXMm = (double)_offsetX.Value;
            if (_offsetY != null) _settings.PrintOffsetYMm = (double)_offsetY.Value;
            _settings.DefaultFontFamily = UiKit.GetFontFamily(_settingsFontFamily);
            _settings.DefaultFontSizeMm = UiKit.GetFontSizeMm(_settingsFontSize);
            _settings.DefaultBold = _settingsBold.Checked;
            _settings.BarcodeHeightPercent = (int)_settingsBarcodeScale.Value;
            _settings.QrSizePercent = (int)_settingsQrScale.Value;
            if (_autoCheckUpdate != null) _settings.AutoCheckUpdate = _autoCheckUpdate.Checked;
            if (_autoDownloadUpdate != null) _settings.AutoDownloadUpdate = _autoDownloadUpdate.Checked;
            if (_updateFeed != null) _settings.UpdateFeedUrl = (_updateFeed.Text ?? "").Trim();
            _settings.Normalize();
        }

        /// <summary>
        /// 语言不是 TPCL 时把东芝选项灰掉（不是隐藏，用户得看得见有这些开关），
        /// 顺便把说明文字换成当前语言真正要注意的点。
        /// </summary>
        private void UpdateToshibaState()
        {
            if (_settings == null) return;
            bool tpcl = _settings.ResolvePrinterLanguage() == PrinterLanguage.Tpcl;
            if (_toshibaRibbon != null) _toshibaRibbon.Enabled = tpcl;
            if (_toshibaImageCombo != null) _toshibaImageCombo.Enabled = tpcl;
            if (_toshibaGap != null) _toshibaGap.Enabled = tpcl;
            if (_languageHelp == null) return;

            if (tpcl)
            {
                _languageHelp.Text =
                    "东芝（TPCL）：整张标签按位图发送，中文不依赖机器字库。\r\n" +
                    "标签间隙默认 2 mm（卷纸两标签之间），走纸节距 = 标签高度 + 间隙；连续纸按 0 计算。打出来上下颠倒时把“图像”改成上下翻转或旋转 180°。";
                _languageHelp.ForeColor = Theme.Success;
            }
            else
            {
                _languageHelp.Text =
                    "ZPL：以 RAW 方式直接发送 ZPL 指令，适用于 Zebra 及兼容 ZPL 的机型。\r\n" +
                    "东芝 B-462 / B-452 这类机器讲 TPCL，请把指令语言改成“TPCL（东芝）”。";
                _languageHelp.ForeColor = Theme.Muted;
            }
        }

        private void UpdateNetworkState()
        {
            bool network = _networkCheck != null && _networkCheck.Checked;
            if (_printerCombo != null)
            {
                bool hasItems = _printerCombo.Items.Count > 0 &&
                                !string.Equals(Convert.ToString(_printerCombo.Items[0]), "（未检测到打印机）");
                _printerCombo.Enabled = !network && hasItems;
            }
            if (_networkHost != null)
            {
                _networkHost.Enabled = network;
                _networkHost.BackColor = network ? Color.White : Color.FromArgb(246, 247, 249);
            }
            if (_networkPort != null)
            {
                _networkPort.Enabled = network;
                _networkPort.BackColor = network ? Color.White : Color.FromArgb(246, 247, 249);
            }
        }

        private static int DpiFromIndex(int index)
        {
            return index == 1 ? 300 : (index == 2 ? 600 : 203);
        }

        private static int IndexFromDpi(int dpi)
        {
            return dpi == 300 ? 1 : (dpi == 600 ? 2 : 0);
        }

        private void TryGuessDpi()
        {
            if (_printerCombo == null || _dpiCombo == null) return;
            string name = Convert.ToString(_printerCombo.SelectedItem);
            string dpi = PrinterService.GuessDpi(name);
            if (string.IsNullOrEmpty(dpi)) return;
            int value = dpi == "300" ? 300 : (dpi == "600" ? 600 : 203);
            bool changed = false;
            if (_settings.Dpi != value)
            {
                _settings.Dpi = value;
                changed = true;
                Logger.Info("从队列名称识别 DPI=" + value + "：" + name);
            }
            _dpiCombo.SelectedIndex = IndexFromDpi(value);
            UpdatePrinterStatus();
            // 上面已把 _settings.Dpi 改好，下拉框的事件会因“值未变”直接返回，这里补一次重绘。
            if (changed)
            {
                UpdateSinglePreview();
                UpdateBatchPreview();
            }
        }

        private async Task TestPrintAsync()
        {
            ReadSettingsFromUi();
            if (!HasPrinterConfigured())
            {
                MessageBox.Show(this, "请先选择打印机队列或启用网络直连。", "打印测试页",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                LabelSpec spec = _settings.GetLabelSpec();
                RenderOptions render = _settings.CreateRenderOptions();
                render.Dpi = _settings.Dpi;
                render.LayoutMode = LayoutMode.TextQr;
                using (RenderedLabel rendered = LabelRenderer.RenderTestPage(spec, render,
                    _settings.UseNetwork ? _settings.NetworkHost : _settings.PrinterName))
                {
                    byte[] job = LabelJobBuilder.Build(spec, rendered, _settings.CreatePrintOptions(),
                        "EasyLabel test page", 1, _settings);
                    _testPrint.Enabled = false;
                    SetStatus("正在发送测试页…", false, false);
                    await SendJobAsync(job, "EasyLabel test page", 1);
                    MessageBox.Show(this,
                        "测试页已发送。\r\n\r\n" +
                        "请用尺子测量测试页外框宽度：\r\n" +
                        "· " + spec.Name + " 应为 " + spec.WidthMm.ToString("0.#") + " mm 左右。\r\n\r\n" +
                        "如果只有约 " + (spec.WidthMm * 2 / 3).ToString("0.#") + " mm，说明 DPI 选成了 203，但机器可能是 300，请改为 300；\r\n" +
                        "如果只有约 " + (spec.WidthMm / 3).ToString("0.#") + " mm，请改为 600。",
                        "测试页 / DPI 自检", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("打印测试页失败", ex);
                MessageBox.Show(this, "测试页打印失败：\r\n" + ex.Message, "打印测试页",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                SetStatus("测试页失败：" + ex.Message, true);
            }
            finally
            {
                _testPrint.Enabled = true;
            }
        }

        private void OpenFontManager()
        {
            using (var dialog = new FontManagerDialog())
            {
                dialog.ShowDialog(this);
            }
        }

        private void OnFontLibraryChanged(object sender, EventArgs e)
        {
            try { RefreshFontCombos(); }
            catch { }
        }

        /// <summary>字体库有增删后，把三个字体下拉重新填充，保留当前选中值。</summary>
        private void RefreshFontCombos()
        {
            RefreshFontCombo(_singleFontFamily);
            RefreshFontCombo(_batchFontFamily);
            RefreshFontCombo(_settingsFontFamily);
        }

        private static void RefreshFontCombo(ComboBox combo)
        {
            if (combo == null) return;
            string current = UiKit.GetFontFamily(combo);
            UiKit.FillFontFamilies(combo, current);
        }

        private void OpenFolder(string path)
        {
            try
            {
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开目录：\r\n" + ex.Message, "打开目录",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ApplyUiSettingsIfLoaded()
        {
            if (!_settingsUiLoaded) return;
            ReadSettingsFromUi();
            UpdatePrinterStatus();
        }

        private void SyncDesignControlsFromSettings()
        {
            _batchLoading = true;
            try
            {
                if (_singleFontSize != null) UiKit.SelectFontSize(_singleFontSize, _settings.DefaultFontSizeMm);
                if (_batchFontSize != null) UiKit.SelectFontSize(_batchFontSize, _settings.DefaultFontSizeMm);
                if (_singleFontFamily != null) UiKit.SelectFontFamily(_singleFontFamily, _settings.DefaultFontFamily);
                if (_batchFontFamily != null) UiKit.SelectFontFamily(_batchFontFamily, _settings.DefaultFontFamily);
                if (_singleBold != null) _singleBold.Checked = _settings.DefaultBold;
                if (_batchBold != null) _batchBold.Checked = _settings.DefaultBold;
                if (_singleTextAlign != null) _singleTextAlign.SetValueSilent(_settings.TextAlign);
                if (_batchTextAlign != null) _batchTextAlign.SelectedIndex = (int)_settings.TextAlign;

                if (_singleMarginTop != null) _singleMarginTop.Value = (decimal)Math.Max(-20, Math.Min(20, _settings.MarginTopMm));
                if (_singleMarginBottom != null) _singleMarginBottom.Value = (decimal)Math.Max(0, Math.Min(20, _settings.MarginBottomMm));
                if (_singleMarginLeft != null) _singleMarginLeft.Value = (decimal)Math.Max(-20, Math.Min(20, _settings.MarginLeftMm));
                if (_singleMarginRight != null) _singleMarginRight.Value = (decimal)Math.Max(0, Math.Min(20, _settings.MarginRightMm));
                if (_batchMarginTop != null) _batchMarginTop.Value = (decimal)Math.Max(-20, Math.Min(20, _settings.MarginTopMm));
                if (_batchMarginBottom != null) _batchMarginBottom.Value = (decimal)Math.Max(0, Math.Min(20, _settings.MarginBottomMm));
                if (_batchMarginLeft != null) _batchMarginLeft.Value = (decimal)Math.Max(-20, Math.Min(20, _settings.MarginLeftMm));
                if (_batchMarginRight != null) _batchMarginRight.Value = (decimal)Math.Max(0, Math.Min(20, _settings.MarginRightMm));
                if (_singleBarcodeScale != null) _singleBarcodeScale.Value = Math.Max(70, Math.Min(130, _settings.BarcodeHeightPercent));
                if (_batchBarcodeScale != null) _batchBarcodeScale.Value = Math.Max(70, Math.Min(130, _settings.BarcodeHeightPercent));
                if (_singleQrScale != null) _singleQrScale.Value = Math.Max(70, Math.Min(130, _settings.QrSizePercent));
                if (_batchQrScale != null) _batchQrScale.Value = Math.Max(70, Math.Min(130, _settings.QrSizePercent));
                if (_singleQrEcc != null) _singleQrEcc.SelectedIndex = (int)_settings.DefaultQrEcc;
                if (_batchQrEcc != null) _batchQrEcc.SelectedIndex = (int)_settings.DefaultQrEcc;
                if (_singleBarcodeType != null) _singleBarcodeType.SelectedIndex = (int)_settings.DefaultBarcodeType;
                if (_batchBarcodeType != null) _batchBarcodeType.SelectedIndex = (int)_settings.DefaultBarcodeType;
                if (_singleShowHri != null) _singleShowHri.Checked = _settings.ShowBarcodeText;
                if (_batchShowHri != null) _batchShowHri.Checked = _settings.ShowBarcodeText;
            }
            finally
            {
                _batchLoading = false;
            }
            ValidateAllBasic();
            UpdateBatchSummary();
        }
    }
}
