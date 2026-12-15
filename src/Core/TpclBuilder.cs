using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace EasyLabel.Core
{
    /// <summary>
    /// 东芝 TEC（Toshiba）条码打印机的 TPCL 指令生成。
    ///
    /// 做法和 ZPL 一样：把渲染好的整张单色点阵当作图形发过去，文字、条码、二维码
    /// 都在软件里已经画进位图，所以不需要在打印机侧再拼字体/条码命令，中文也不依赖机器字库。
    ///
    /// 使用 4 条命令，把机型差异带来的风险降到最低：
    ///   [ESC]D    标签尺寸（节距 = 标签高度 + 间隙，有效印宽，有效印长；间隙纸按设置的间隙）
    ///   [ESC]C    清图像缓冲区
    ///   [ESC]SG   绘制图形（Hex 模式，8 点/字节，原始二进制点阵，与 ZPL ^GFA 数据一致）
    ///   [ESC]XS   发行（份数 / 传感器 / 批处理 / 速度 / 碳带）
    ///   [LF][NUL] 每条命令的结束符
    ///
    /// [ESC]D 的参数全部按 0.1 mm 定点数发送（宽度固定 4 位，节距/长度 4 位），
    /// 走纸节距 = 标签高度 + 间隙；连续纸没有间隙，按 0 处理。这样打印不同规格的
    /// 标签时不需要再去打印机面板改标签尺寸。
    /// </summary>
    public static class TpclBuilder
    {
        private const byte ESC = 0x1B;
        private const byte LF = 0x0A;
        private const byte NUL = 0x00;

        private static readonly byte[] ReverseTable = BuildReverseTable();

        /// <summary>生成一张标签的完整 TPCL 作业（含份数）。labelGapMm 为间隙纸的标签间隙（mm）。</summary>
        public static byte[] BuildLabel(LabelSpec spec, RenderedLabel image, PrintOptions printOptions,
            string comment, int copies, bool useRibbon, ToshibaImageMode imageMode, double labelGapMm)
        {
            if (image == null) throw new ArgumentNullException("image");
            if (printOptions == null) throw new ArgumentNullException("printOptions");
            printOptions.Normalize();
            if (copies < 1) copies = 1;

            byte[] bits = Transform(image.PackedBits, image.Stride, image.WidthDots, image.HeightDots, imageMode);
            if (bits == null) bits = new byte[0];

            using (var stream = new MemoryStream(bits.Length * 2 + 160))
            {
                WriteLabelSize(stream, spec, printOptions, labelGapMm);
                // 清掉上一张残留的图像缓冲，避免两张标签叠在一起。
                WriteCommand(stream, "C");
                WriteGraphic(stream, image, bits);
                WriteIssue(stream, copies, printOptions, useRibbon);
                return stream.ToArray();
            }
        }

        /// <summary>仅生成绘制命令（不发行），调试/测试用。</summary>
        public static byte[] BuildGraphicOnly(RenderedLabel image, ToshibaImageMode imageMode)
        {
            if (image == null) throw new ArgumentNullException("image");
            byte[] bits = Transform(image.PackedBits, image.Stride, image.WidthDots, image.HeightDots, imageMode);
            if (bits == null) bits = new byte[0];
            using (var stream = new MemoryStream(bits.Length * 2 + 64))
            {
                WriteGraphic(stream, image, bits);
                return stream.ToArray();
            }
        }

        /// <summary>
        /// 标签尺寸：<c>[ESC]Daaaa,bbbb,cccc</c>
        /// aaaa=标签节距（标签高度 + 间隙），bbbb=有效印宽，cccc=有效印长，单位 0.1 mm。
        /// 宽固定 4 位，节距/长度 4 位；超范围先夹到机型可接受区间，避免命令错误灯。
        /// </summary>
        private static void WriteLabelSize(Stream stream, LabelSpec spec, PrintOptions printOptions, double gapMm)
        {
            if (spec == null) return;

            if (double.IsNaN(gapMm) || double.IsInfinity(gapMm) || gapMm < 0) gapMm = 0;
            if (gapMm > 20) gapMm = 20;
            // 连续纸没有间隙，按标签高度作为节距。
            if (printOptions.MediaType == MediaType.Continuous) gapMm = 0;

            int dpi = printOptions.Dpi;
            int maxLength = dpi >= 600 ? 2286 : dpi >= 300 ? 4552 : 9970;
            int maxPitch = dpi >= 600 ? 2296 : dpi >= 300 ? 4572 : 9990;

            int pitch = RoundTenths(spec.HeightMm + gapMm);
            int width = RoundTenths(spec.WidthMm);
            int length = RoundTenths(spec.HeightMm);

            if (width < 100) width = 100;
            if (width > 1057) width = 1057;
            if (length < 60) length = 60;
            if (length > maxLength) length = maxLength;
            if (pitch < length) pitch = length;
            if (pitch < 100) pitch = 100;
            if (pitch > maxPitch) pitch = maxPitch;

            string command = "D" +
                pitch.ToString("0000", CultureInfo.InvariantCulture) + "," +
                width.ToString("0000", CultureInfo.InvariantCulture) + "," +
                length.ToString("0000", CultureInfo.InvariantCulture);
            WriteCommand(stream, command);
        }

        private static int RoundTenths(double mm)
        {
            return (int)Math.Round(mm * 10.0, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// 绘制图形：<c>[ESC]SG;xxxxD,yyyyD,wwww,hhhh,e,&lt;data&gt;</c>
        /// 坐标带 D 后缀表示按打印点（dots）而不是 0.1 mm 指定，避免毫米换算的舍入误差。
        ///
        /// 规范强制：宽度（cccc）4 位、高度（dddd）4 或 5 位，位数不对直接算“命令错误”
        /// （打印机 ERROR 灯亮）。e=1 是 Hex 模式（8 点/字节），数据是 00H–FFH 的
        /// 原始二进制字节，不是 ASCII 十六进制文本；字节数必须正好等于
        /// ceil(宽/8) × 高，多发或少发都会让后续命令解析错位。
        /// </summary>
        private static void WriteGraphic(Stream stream, RenderedLabel image, byte[] bits)
        {
            WriteText(stream, "\x1BSG;");
            WriteText(stream, Dots(image.OffsetXDots) + "," + Dots(image.OffsetYDots) + ",");
            WriteText(stream, image.WidthDots.ToString("0000", CultureInfo.InvariantCulture) + ",");
            WriteText(stream, image.HeightDots.ToString("0000", CultureInfo.InvariantCulture) + ",1,");
            stream.Write(bits, 0, bits.Length);
            WriteTerminator(stream);
        }

        /// <summary>
        /// 发行：<c>[ESC]XS;I,aaaa,bbbcdefgh</c>
        /// aaaa=份数，bbb=切刀间隔，c=传感器，d=发行模式，e=速度，f=碳带，g=旋转，h=状态回传。
        /// </summary>
        private static void WriteIssue(Stream stream, int copies, PrintOptions printOptions, bool useRibbon)
        {
            int count = copies;
            if (count > 9999) count = 9999;

            // 传感器：间隙纸用透射传感器，连续纸不检测。
            char sensor = printOptions.MediaType == MediaType.Continuous ? '0' : '2';
            // B-462 300 dpi 的最高速度是 4 ips，代码 4 = 4 ips；低于 2 会报参数错误。
            int speed = printOptions.Speed;
            if (speed < 2) speed = 2;
            if (speed > 4) speed = 4;
            // 碳带：2 = 有碳带（不做碳带节省），0 = 热敏纸无碳带。
            char ribbon = useRibbon ? '2' : '0';

            string command = "XS;I," + count.ToString("0000", CultureInfo.InvariantCulture) +
                             ",000" + sensor + "C" + speed.ToString(CultureInfo.InvariantCulture) +
                             ribbon + "00";
            WriteCommand(stream, command);
        }

        /// <summary>把偏移点转成 TPCL 的点坐标；TPCL 坐标不接受负数，负偏移按 0 处理。</summary>
        private static string Dots(int value)
        {
            if (value < 0) value = 0;
            if (value > 9999) value = 9999;
            return value.ToString("0000", CultureInfo.InvariantCulture) + "D";
        }

        private static void WriteCommand(Stream stream, string command)
        {
            WriteText(stream, "\x1B" + command);
            WriteTerminator(stream);
        }

        private static void WriteTerminator(Stream stream)
        {
            stream.WriteByte(LF);
            stream.WriteByte(NUL);
        }

        private static void WriteText(Stream stream, string text)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(text ?? "");
            stream.Write(bytes, 0, bytes.Length);
        }

        /// <summary>
        /// 按配置翻转点阵。FlipVertical 只反行序，Rotate180 反行序再按位反转每行。
        ///
        /// 行宽不是 8 的整数倍时，一行末尾有 padding 位。整行位反转后 padding 会跑到高位，
        /// 有效像素反而落到低位，所以要把整行左移 padding 位，把它们推回行首对齐位置。
        /// </summary>
        public static byte[] Transform(byte[] packed, int stride, int width, int height, ToshibaImageMode mode)
        {
            if (packed == null || stride <= 0 || height <= 0) return packed;
            if (mode == ToshibaImageMode.Normal) return packed;
            if (packed.Length < stride * height) return packed;

            var output = new byte[stride * height];
            int shift = stride * 8 - width;
            if (shift < 0) shift = 0;
            if (shift > 7) shift = 7;

            for (int y = 0; y < height; y++)
            {
                int sourceRow = (height - 1 - y) * stride;
                int targetRow = y * stride;
                for (int x = 0; x < stride; x++)
                {
                    output[targetRow + x] = mode == ToshibaImageMode.Rotate180
                        ? ReverseTable[packed[sourceRow + (stride - 1 - x)]]
                        : packed[sourceRow + x];
                }
                if (mode == ToshibaImageMode.Rotate180 && shift > 0)
                    ShiftRowLeft(output, targetRow, stride, shift);
            }
            return output;
        }

        /// <summary>整行按位左移，行首字节在最低索引（大端）。</summary>
        private static void ShiftRowLeft(byte[] row, int offset, int length, int shift)
        {
            int carry = 0;
            for (int i = length - 1; i >= 0; i--)
            {
                int current = row[offset + i];
                row[offset + i] = (byte)(((current << shift) | carry) & 0xFF);
                carry = (current >> (8 - shift)) & 0xFF;
            }
        }

        private static byte[] BuildReverseTable()
        {
            var table = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                int value = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((i & (1 << bit)) != 0) value |= 1 << (7 - bit);
                }
                table[i] = (byte)value;
            }
            return table;
        }
    }
}
