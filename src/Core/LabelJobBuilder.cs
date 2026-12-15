using System;

namespace EasyLabel.Core
{
    /// <summary>
    /// 标签作业入口：按当前打印机指令语言，把渲染好的标签变成可以 RAW 发送的字节流。
    /// 打印相关的地方都走这里，避免每个入口各自判断品牌、各自拼 ZPL。
    /// </summary>
    public static class LabelJobBuilder
    {
        public static byte[] Build(LabelSpec spec, RenderedLabel image, PrintOptions printOptions,
            string comment, int copies, AppSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            return Build(spec, image, printOptions, comment, copies,
                settings.ResolvePrinterLanguage(), settings.ToshibaUseRibbon, settings.ToshibaImage,
                settings.ToshibaGapMm);
        }

        public static byte[] Build(LabelSpec spec, RenderedLabel image, PrintOptions printOptions,
            string comment, int copies, PrinterLanguage language, bool useRibbon, ToshibaImageMode imageMode,
            double toshibaGapMm)
        {
            if (language == PrinterLanguage.Tpcl)
                return TpclBuilder.BuildLabel(spec, image, printOptions, comment, copies, useRibbon, imageMode, toshibaGapMm);
            return ZplBuilder.ToAscii(ZplBuilder.BuildLabel(spec, image, printOptions, comment, copies));
        }

        /// <summary>纯 ZPL 文本（保存 .zpl、写内嵌模版用），与打印机语言无关。</summary>
        public static string BuildZplText(LabelSpec spec, RenderedLabel image, PrintOptions printOptions,
            string comment, int copies)
        {
            return ZplBuilder.BuildLabel(spec, image, printOptions, comment, copies);
        }

        /// <summary>当前语言下，是否还能直接发送现成的 ZPL 指令（导入的纯 ZPL 模版只剩这条路）。</summary>
        public static bool CanSendRawZpl(AppSettings settings)
        {
            return settings == null || settings.ResolvePrinterLanguage() != PrinterLanguage.Tpcl;
        }

        /// <summary>给界面提示用：当前实际使用的指令语言。</summary>
        public static string Describe(PrinterLanguage language)
        {
            return language == PrinterLanguage.Tpcl ? "TPCL（东芝）" : "ZPL";
        }
    }
}
