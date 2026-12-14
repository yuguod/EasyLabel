namespace EasyLabel.Core
{
    public enum BarcodeType
    {
        Code128 = 0,
        Code39 = 1,
        Ean13 = 2
    }

    public enum QrEcc
    {
        L = 0,
        M = 1,
        Q = 2,
        H = 3
    }

    public enum MediaType
    {
        Gap = 0,
        Continuous = 1
    }

    public enum LayoutMode
    {
        Auto = 0,
        TextOnly = 1,
        BarcodeOnly = 2,
        QrOnly = 3,
        TextBarcode = 4,
        TextQr = 5,
        BarcodeQr = 6,
        All = 7
    }

    public enum TextAlign
    {
        Left = 0,
        Center = 1,
        Right = 2
    }

    /// <summary>标签打印机指令语言。Auto 时按队列名自动判断。</summary>
    public enum PrinterLanguage
    {
        Auto = 0,
        Zpl = 1,
        Tpcl = 2
    }

    /// <summary>
    /// 东芝（TPCL）位图方向。不同机型的打印起始方向不一致，
    /// 同一份位图可能需要翻转才能正着打出来。
    /// </summary>
    public enum ToshibaImageMode
    {
        Normal = 0,
        FlipVertical = 1,
        Rotate180 = 2
    }
}
