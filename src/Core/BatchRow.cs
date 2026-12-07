using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;

namespace EasyLabel.Core
{
    public sealed class BatchOptions
    {
        public bool BarcodeEnabled { get; set; }
        public bool QrEnabled { get; set; }
        public bool UseTextFallback { get; set; }
        public BarcodeType BarcodeType { get; set; }
        public QrEcc QrEcc { get; set; }
        public bool ShowBarcodeText { get; set; }
        public LayoutMode LayoutMode { get; set; }
        public TextAlign TextAlign { get; set; }
        public double MarginTopMm { get; set; }
        public double MarginBottomMm { get; set; }
        public double MarginLeftMm { get; set; }
        public double MarginRightMm { get; set; }

        /// <summary>打印偏移补偿（mm），整批统一用设置里的值。</summary>
        public double OffsetXMm { get; set; }
        public double OffsetYMm { get; set; }
        public double FontSizeMm { get; set; }
        public string FontFamily { get; set; }
        public bool Bold { get; set; }
        public LayoutPlan LayoutPlan { get; set; }

        /// <summary>自由排版（多元素）；null 表示按版式自动分区。</summary>
        public FreeLayout FreeLayout { get; set; }
        public int BarcodeHeightPercent { get; set; }
        public int QrSizePercent { get; set; }
        public int Dpi { get; set; }

        public BatchOptions()
        {
            BarcodeEnabled = true;
            QrEnabled = false;
            UseTextFallback = true;
            BarcodeType = BarcodeType.Code128;
            QrEcc = QrEcc.M;
            ShowBarcodeText = true;
            LayoutMode = LayoutMode.Auto;
            TextAlign = TextAlign.Center;
            MarginTopMm = 1.2;
            MarginBottomMm = 1.2;
            MarginLeftMm = 1.2;
            MarginRightMm = 1.2;
            FontSizeMm = 0;
            FontFamily = "Microsoft YaHei UI";
            Bold = false;
            LayoutPlan = null;
            FreeLayout = null;
            BarcodeHeightPercent = 100;
            QrSizePercent = 100;
            Dpi = 600;
        }

        public RenderOptions CreateRenderOptions()
        {
            return new RenderOptions
            {
                Dpi = Dpi,
                LayoutMode = LayoutMode,
                BarcodeType = BarcodeType,
                QrEcc = QrEcc,
                ShowBarcodeText = ShowBarcodeText,
                TextAlign = TextAlign,
                MarginTopMm = MarginTopMm,
                MarginBottomMm = MarginBottomMm,
                MarginLeftMm = MarginLeftMm,
                MarginRightMm = MarginRightMm,
                OffsetXMm = OffsetXMm,
                OffsetYMm = OffsetYMm,
                FontSizeMm = FontSizeMm,
                FontFamily = FontFamily,
                Bold = Bold,
                LayoutPlan = LayoutPlan,
                FreeLayout = FreeLayout,
                BarcodeHeightPercent = BarcodeHeightPercent,
                QrSizePercent = QrSizePercent
            };
        }
    }

    public sealed class BatchRow : INotifyPropertyChanged
    {
        private bool _selected;
        private string _text;
        private string _barcode;
        private string _qr;
        private Dictionary<string, string> _fields;
        private string _status;
        private string _error;
        private bool _isValid;

        public int RowNumber { get; set; }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Raise("Selected"); } }
        }

        public string Text
        {
            get { return _text; }
            set { if (_text != value) { _text = value; Raise("Text"); } }
        }

        public string Barcode
        {
            get { return _barcode; }
            set { if (_barcode != value) { _barcode = value; Raise("Barcode"); } }
        }

        public string Qr
        {
            get { return _qr; }
            set { if (_qr != value) { _qr = value; Raise("Qr"); } }
        }

        /// <summary>
        /// 导入的额外字段。键是字段名（小写，例如“卡片编号”“资产名称”），
        /// 值是该行的内容。自由排版文本块里用 {卡片编号} 这类占位符引用。
        /// </summary>
        public Dictionary<string, string> Fields
        {
            get { return _fields; }
            set { _fields = value ?? new Dictionary<string, string>(); }
        }

        public string Status
        {
            get { return _status; }
            set { if (_status != value) { _status = value; Raise("Status"); } }
        }

        public string Error
        {
            get { return _error; }
            set { if (_error != value) { _error = value; Raise("Error"); } }
        }

        public bool IsValid
        {
            get { return _isValid; }
            set { if (_isValid != value) { _isValid = value; Raise("IsValid"); } }
        }

        public BatchRow()
        {
            _selected = true;
            _text = "";
            _barcode = "";
            _qr = "";
            _fields = new Dictionary<string, string>();
            _status = "待打印";
            _error = "";
            _isValid = true;
        }

        public string EffectiveBarcode(BatchOptions options)
        {
            string v = (Barcode ?? "").Trim();
            if (v.Length == 0 && options.UseTextFallback) v = (Text ?? "").Trim();
            return v;
        }

        public string EffectiveQr(BatchOptions options)
        {
            string v = (Qr ?? "").Trim();
            if (v.Length == 0 && options.UseTextFallback) v = (Text ?? "").Trim();
            return v;
        }

        public LabelContent ToContent(BatchOptions options)
        {
            string barcode = EffectiveBarcode(options);
            string qr = EffectiveQr(options);
            var tokens = new Dictionary<string, string>
            {
                { "row", RowNumber.ToString() },
                { "行号", RowNumber.ToString() }
            };
            if (Fields != null)
            {
                foreach (var pair in Fields)
                {
                    if (string.IsNullOrEmpty(pair.Key)) continue;
                    string key = pair.Key.ToLowerInvariant();
                    if (!tokens.ContainsKey(key)) tokens[key] = pair.Value ?? "";
                    // 保留原始写法，方便 {卡片编号} 这类中文占位符也能命中。
                    if (!tokens.ContainsKey(pair.Key)) tokens[pair.Key] = pair.Value ?? "";
                }
            }

            return new LabelContent
            {
                Text = Text ?? "",
                ShowBarcode = options.BarcodeEnabled && barcode.Length > 0,
                BarcodeType = options.BarcodeType,
                BarcodeValue = barcode,
                UseTextForBarcode = false,
                ShowQr = options.QrEnabled && qr.Length > 0,
                QrValue = qr,
                UseTextForQr = false,
                // 自由排版里可以用 {row} 打上行号，也可以用 {字段名} 引用导入的任意字段。
                Tokens = tokens
            };
        }

        public void ValidateBasic(BatchOptions options)
        {
            var errors = new StringBuilder();
            string text = (Text ?? "").Trim();
            string barcode = EffectiveBarcode(options);
            string qr = EffectiveQr(options);

            bool hasField = false;
            if (Fields != null)
            {
                foreach (var pair in Fields)
                {
                    if (!string.IsNullOrWhiteSpace(pair.Value)) { hasField = true; break; }
                }
            }
            // 资产标签等场景下内容在自定义字段里（自由排版用 {字段名} 引用），
            // 此时即使文本/一维码/二维码为空也不算「没有可打印内容」。
            if (text.Length == 0 && barcode.Length == 0 && qr.Length == 0 && !hasField)
                errors.Append("没有可打印内容");

            if (options.BarcodeEnabled && barcode.Length > 0)
            {
                string err = BarcodeFactory.ValidateBarcodeSyntax(barcode, options.BarcodeType);
                if (err != null)
                {
                    if (errors.Length > 0) errors.Append("；");
                    errors.Append(err);
                }
            }

            if (options.QrEnabled && qr.Length > 0)
            {
                if (Encoding.UTF8.GetByteCount(qr) > 1200)
                {
                    if (errors.Length > 0) errors.Append("；");
                    errors.Append("二维码内容过长（超过 1200 字节）");
                }
            }

            if (errors.Length > 0)
            {
                IsValid = false;
                Error = errors.ToString();
                Status = "有误";
            }
            else
            {
                IsValid = true;
                Error = "";
                Status = "待打印";
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Raise(string name)
        {
            var handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(name));
        }
    }
}
