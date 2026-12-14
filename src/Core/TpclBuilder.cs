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
    /// 只使用 4 条命令，把机型差异带来的风险降到最低：
    ///   [ESC]C    清图像缓冲区
    ///   [ESC]SG   绘制图形（Hex 模式，8 点/字节，点阵顺序与 ZPL ^GFA 一致）
    ///   [ESC]XS   发行（份数 / 传感器 / 批处理 / 速度 / 碳带）
    ///   [LF][NUL] 每条命令的结束符
    ///
    /// 刻意不发送 [ESC]D（标签尺寸）：B-462 这类机型的标签间距、有效长度、传感器类型
    /// 都在打印机系统模式里配置好了；软件侧并不知道标签之间的间隙是多少，
    /// 用软件值覆盖面板设置反而会把走纸节距设错、整卷标签越打越偏。
    /// </summary>
    public static class TpclBuilder
    {
        private const byte ESC = 0x1B;
        private const byte LF = 0x0A;
        private const byte NUL = 0x00;

        private static readonly string[] HexDigits =
        {
            "00", "01", "02", "03", "04", "05", "06", "07", "08", "09", "0A", "0B", "0C", "0D", "0E", "0F",
            "10", "11", "12", "13", "14", "15", "16", "17", "18", "19", "1A", "1B", "1C", "1D", "1E", "1F",
            "20", "21", "22", "23", "24", "25", "26", "27", "28", "29", "2A", "2B", "2C", "2D", "2E", "2F",
            "30", "31", "32", "33", "34", "35", "36", "37", "38", "39", "3A", "3B", "3C", "3D", "3E", "3F",
            "40", "41", "42", "43", "44", "45", "46", "47", "48", "49", "4A", "4B", "4C", "4D", "4E", "4F",
            "50", "51", "52", "53", "54", "55", "56", "57", "58", "59", "5A", "5B", "5C", "5D", "5E", "5F",
            "60", "61", "62", "63", "64", "65", "66", "67", "68", "69", "6A", "6B", "6C", "6D", "6E", "6F",
            "70", "71", "72", "73", "74", "75", "76", "77", "78", "79", "7A", "7B", "7C", "7D", "7E", "7F",
            "80", "81", "82", "83", "84", "85", "86", "87", "88", "89", "8A", "8B", "8C", "8D", "8E", "8F",
            "90", "91", "92", "93", "94", "95", "96", "97", "98", "99", "9A", "9B", "9C", "9D", "9E", "9F",
            "A0", "A1", "A2", "A3", "A4", "A5", "A6", "A7", "A8", "A9", "AA", "AB", "AC", "AD", "AE", "AF",
            "B0", "B1", "B2", "B3", "B4", "B5", "B6", "B7", "B8", "B9", "BA", "BB", "BC", "BD", "BE", "BF",
            "C0", "C1", "C2", "C3", "C4", "C5", "C6", "C7", "C8", "C9", "CA", "CB", "CC", "CD", "CE", "CF",
            "D0", "D1", "D2", "D3", "D4", "D5", "D6", "D7", "D8", "D9", "DA", "DB", "DC", "DD", "DE", "DF",
            "E0", "E1", "E2", "E3", "E4", "E5", "E6", "E7", "E8", "E9", "EA", "EB", "EC", "ED", "EE", "EF",
            "F0", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "FA", "FB", "FC", "FD", "FE", "FF"
        };

        private static readonly byte[] ReverseTable = BuildReverseTable();

        /// <summary>生成一张标签的完整 TPCL 作业（含份数）。</summary>
        public static byte[] BuildLabel(LabelSpec spec, RenderedLabel image, PrintOptions printOptions,
            string comment, int copies, bool useRibbon, ToshibaImageMode imageMode)
        {
            if (image == null) throw new ArgumentNullException("image");
            if (printOptions == null) throw new ArgumentNullException("printOptions");
            printOptions.Normalize();
            if (copies < 1) copies = 1;

            byte[] bits = Transform(image.PackedBits, image.Stride, image.WidthDots, image.HeightDots, imageMode);
            if (bits == null) bits = new byte[0];

            using (var stream = new MemoryStream(bits.Length * 2 + 128))
            {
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
        /// 绘制图形：<c>[ESC]SG;xxxxD,yyyyD,wwww,hhh,1,&lt;hex&gt;</c>
        /// 坐标带 D 后缀表示按打印点（dots）而不是 0.1 mm 指定，避免毫米换算的舍入误差。
        /// </summary>
        private static void WriteGraphic(Stream stream, RenderedLabel image, byte[] bits)
        {
            WriteText(stream, "\x1BSG;");
            WriteText(stream, Dots(image.OffsetXDots) + "," + Dots(image.OffsetYDots) + ",");
            WriteText(stream, image.WidthDots.ToString("0000", CultureInfo.InvariantCulture) + ",");
            WriteText(stream, image.HeightDots.ToString(CultureInfo.InvariantCulture) + ",1,");
            WriteHex(stream, bits);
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

        private static void WriteHex(Stream stream, byte[] data)
        {
            // 逐字节写，避免大标签再拼一个 2 倍大小的字符串。
            for (int i = 0; i < data.Length; i++)
            {
                string pair = HexDigits[data[i]];
                stream.WriteByte((byte)pair[0]);
                stream.WriteByte((byte)pair[1]);
            }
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
