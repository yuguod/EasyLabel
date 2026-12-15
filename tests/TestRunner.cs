using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using EasyLabel.Core;
using ZXing;

internal static class TestRunner
{
    private static int _passed;
    private static int _failed;
    private static string _outDir;

    private static void Main(string[] args)
    {
        _outDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "out");
        Directory.CreateDirectory(_outDir);

        // 测试期间不要动用户的字体目录。
        FontLibrary.ResetForTests();
        FontLibrary.FontDirectory = Path.Combine(_outDir, "fonts-ambient");

        TestSpecs();
        TestDpiGuess();
        TestNewSizes();
        TestBarcodeRoundTrip();
        TestQrRoundTrip();
        TestRenderAndDecode40x15();
        TestRenderAndDecode30x25();
        TestRender30x20_600();
        TestTextOnly();
        TestHighResolution();
        TestMarginsAndFont();
        TestBold();
        TestLayoutPlan();
        TestLayoutPlanRoundTrip();
        TestMarginsWithLayoutPlan();
        TestPrintOffsetAndNegativeMargins();
        TestLegacyLayoutMigration();
        TestLayoutHelpers();
        TestFreeLayout();
        TestZplCopies();
        TestSequence();
        TestXlsxExport();
        TestTemplates();
        TestZplTemplates();
        TestImportPrint();
        TestExcelImport();
        TestCsvImport();
        TestZpl();
        TestTestPage();
        TestValidation();
        TestFontSize();
        TestTextAlign();
        TestFontLibrary();
        TestUpdates();
        TestLabelary();

        Console.WriteLine();
        Console.WriteLine("PASS=" + _passed + " FAIL=" + _failed);
        Environment.ExitCode = _failed == 0 ? 0 : 1;
    }

    private static void Check(bool condition, string name, string detail)
    {
        if (condition)
        {
            _passed++;
            Console.WriteLine("[PASS] " + name + (string.IsNullOrEmpty(detail) ? "" : "  " + detail));
        }
        else
        {
            _failed++;
            Console.WriteLine("[FAIL] " + name + (string.IsNullOrEmpty(detail) ? "" : "  " + detail));
        }
    }

    private static void Skip(string name, string detail)
    {
        Console.WriteLine("[SKIP] " + name + (string.IsNullOrEmpty(detail) ? "" : "  " + detail));
    }

    private static void TestSpecs()
    {
        Check(LabelSpec.Label40x15.WidthDots(203) == 320, "40x15 width @203", LabelSpec.Label40x15.WidthDots(203).ToString());
        Check(LabelSpec.Label40x15.HeightDots(203) == 120, "40x15 height @203", LabelSpec.Label40x15.HeightDots(203).ToString());
        Check(LabelSpec.Label30x25.WidthDots(203) == 240, "30x25 width @203", LabelSpec.Label30x25.WidthDots(203).ToString());
        Check(LabelSpec.Label30x25.HeightDots(203) == 200, "30x25 height @203", LabelSpec.Label30x25.HeightDots(203).ToString());
        Check(LabelSpec.Label40x15.WidthDots(300) == 472, "40x15 width @300", LabelSpec.Label40x15.WidthDots(300).ToString());
        Check(LabelSpec.Label40x15.HeightDots(600) == 354, "40x15 height @600", LabelSpec.Label40x15.HeightDots(600).ToString());
    }

    private static void TestDpiGuess()
    {
        Check(PrinterService.GuessDpi("ZDesigner ZT610-203dpi ZPL") == "203", "guess 203", "");
        Check(PrinterService.GuessDpi("ZDesigner ZT610-300dpi ZPL") == "300", "guess 300", "");
        Check(PrinterService.GuessDpi("ZDesigner ZT610-600dpi ZPL") == "600", "guess 600", "");
        Check(PrinterService.GuessDpi("Zebra ZT610") == "", "guess unknown", "");
    }

    private static void TestNewSizes()
    {
        Check(LabelSpec.Label30x20.WidthDots(600) == 709, "30x20 width @600", LabelSpec.Label30x20.WidthDots(600).ToString());
        Check(LabelSpec.Label30x20.HeightDots(600) == 472, "30x20 height @600", LabelSpec.Label30x20.HeightDots(600).ToString());
        LabelSpec custom = LabelSpec.FromName("35×22 mm");
        Check(Math.Abs(custom.WidthMm - 35) < 0.001 && Math.Abs(custom.HeightMm - 22) < 0.001,
            "custom size parse", custom.Name);
        Check(LabelSpec.FromName("30×20 mm") == LabelSpec.Label30x20, "static 30x20 parse", "");
        Check(LabelSpec.All.Count == 3, "label size list", LabelSpec.All.Count.ToString());
        Check(new AppSettings().Dpi == 600, "default dpi 600", new AppSettings().Dpi.ToString());
    }

    private static void TestRender30x20_600()
    {
        var content = new LabelContent
        {
            Text = "产品C",
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = "C-2026-003",
            ShowQr = true,
            QrValue = "https://example.com/C-003",
            UseTextForQr = false
        };
        RenderCase("30x20_all_600", LabelSpec.Label30x20, content,
            new RenderOptions { Dpi = 600, LayoutMode = LayoutMode.All, QrEcc = QrEcc.M }, true, true);
    }

    private static void TestMarginsAndFont()
    {
        var content = new LabelContent { Text = "边距字体测试" };
        var options = new RenderOptions
        {
            Dpi = 600,
            LayoutMode = LayoutMode.TextOnly,
            MarginTopMm = 4,
            MarginBottomMm = 2,
            MarginLeftMm = 3,
            MarginRightMm = 5,
            FontFamily = "SimHei",
            FontSizeMm = 5
        };
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            LabelLayout layout = LabelLayout.Build(LabelSpec.Label40x15, content, options, g);
            Check(layout.IsValid, "margins layout valid", string.Join("；", layout.Errors.ToArray()));
            Check(Math.Abs(layout.TextRect.Left - options.MmToPx(3)) < 1.5, "left margin", layout.TextRect.Left.ToString("0.0"));
            Check(Math.Abs(layout.TextRect.Top - options.MmToPx(4)) < 1.5, "top margin", layout.TextRect.Top.ToString("0.0"));
            Check(Math.Abs(layout.TextRect.Width - options.MmToPx(32)) < 1.5, "margin width", layout.TextRect.Width.ToString("0.0"));
            Check(Math.Abs(layout.TextRect.Height - options.MmToPx(9)) < 1.5, "margin height", layout.TextRect.Height.ToString("0.0"));
        }
        using (RenderedLabel rendered = LabelRenderer.Render(LabelSpec.Label40x15, content, options))
        {
            Check(rendered.WidthDots == 945 && rendered.HeightDots == 354, "600dpi custom font render", rendered.WidthDots + "x" + rendered.HeightDots);
            rendered.Bitmap.Save(Path.Combine(_outDir, "40x15_font_simhei_600.png"), ImageFormat.Png);
        }
    }

    private static void TestBarcodeRoundTrip()
    {
        foreach (BarcodeType type in new[] { BarcodeType.Code128, BarcodeType.Code39, BarcodeType.Ean13 })
        {
            string value = type == BarcodeType.Ean13 ? "690123456789" : (type == BarcodeType.Code39 ? "ABC-123" : "A-2026-001");
            EncodedBarcode code = BarcodeFactory.EncodeBarcode(value, type);
            Check(code.Matrix.Width > 20, type + " encoded", "width=" + code.Matrix.Width);
        }
    }

    private static void TestQrRoundTrip()
    {
        EncodedQr qr = BarcodeFactory.EncodeQr("https://example.com/测试", QrEcc.M);
        Check(qr.Matrix.Width >= 21, "QR encoded", "v" + qr.Version + " width=" + qr.Matrix.Width);
        using (var bmp = RenderQr(qr, 6))
        {
            string decoded;
            Check(TryDecode(bmp, BarcodeFormat.QR_CODE, out decoded), "QR decoded", decoded);
        }
    }

    private static void TestRenderAndDecode40x15()
    {
        var content = new LabelContent
        {
            Text = "产品A",
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = "A-2026-001",
            ShowQr = true,
            QrValue = "https://example.com/A-001",
            UseTextForQr = false
        };
        var options = new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.All, QrEcc = QrEcc.M };
        RenderCase("40x15_all_203", LabelSpec.Label40x15, content, options, true, true);
    }

    private static void TestRenderAndDecode30x25()
    {
        var content = new LabelContent
        {
            Text = "产品B",
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = "20260001",
            ShowQr = true,
            QrValue = "https://example.com/B-001",
            UseTextForQr = false
        };
        var options = new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.All, QrEcc = QrEcc.M };
        RenderCase("30x25_all_203", LabelSpec.Label30x25, content, options, true, true);
    }

    private static void TestTextOnly()
    {
        var content = new LabelContent { Text = "中文标签测试\n第二行文字\nZebra ZT610" };
        var options = new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextOnly };
        RenderCase("40x15_text_203", LabelSpec.Label40x15, content, options, false, false);
    }

    private static void TestHighResolution()
    {
        var content = new LabelContent
        {
            Text = "产品A",
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = "A-2026-001",
            ShowQr = true,
            QrValue = "https://example.com/A-001",
            UseTextForQr = false
        };
        RenderCase("40x15_all_300", LabelSpec.Label40x15, content,
            new RenderOptions { Dpi = 300, LayoutMode = LayoutMode.All, QrEcc = QrEcc.M }, true, true);
        RenderCase("30x25_all_300", LabelSpec.Label30x25,
            new LabelContent
            {
                Text = "产品B",
                ShowBarcode = true,
                BarcodeType = BarcodeType.Code128,
                BarcodeValue = "20260001",
                ShowQr = true,
                QrValue = "https://example.com/B-001",
                UseTextForQr = false
            },
            new RenderOptions { Dpi = 300, LayoutMode = LayoutMode.All, QrEcc = QrEcc.M }, true, true);
    }

    private static void RenderCase(string name, LabelSpec spec, LabelContent content, RenderOptions options,
        bool expectBarcode, bool expectQr)
    {
        try
        {
            using (RenderedLabel rendered = LabelRenderer.Render(spec, content, options))
            {
                string path = Path.Combine(_outDir, name + ".png");
                rendered.Bitmap.Save(path, ImageFormat.Png);
                Console.WriteLine("       " + path + "  " + rendered.WidthDots + "x" + rendered.HeightDots +
                                  "  " + rendered.Info);
                foreach (string w in rendered.Warnings) Console.WriteLine("       warning: " + w);
                Check(rendered.WidthDots == spec.WidthDots(options.Dpi) && rendered.HeightDots == spec.HeightDots(options.Dpi),
                    name + " size", rendered.WidthDots + "x" + rendered.HeightDots);
                Check(rendered.PackedBits.Length == rendered.Stride * rendered.HeightDots, name + " packed", rendered.PackedBits.Length.ToString());

                if (expectBarcode)
                {
                    string decoded;
                    bool ok = TryDecode(rendered.Bitmap, BarcodeFormat.CODE_128, out decoded);
                    Check(ok, name + " barcode decode", decoded);
                }
                if (expectQr)
                {
                    string decoded;
                    bool ok = TryDecode(rendered.Bitmap, BarcodeFormat.QR_CODE, out decoded);
                    Check(ok, name + " qr decode", decoded);
                }
            }
        }
        catch (Exception ex)
        {
            Check(false, name + " render", ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static bool TryDecode(Bitmap bmp, BarcodeFormat format, out string text)
    {
        text = "";
        var reader = new BarcodeReader();
        reader.AutoRotate = true;
        reader.Options.TryHarder = true;
        reader.Options.PossibleFormats = new List<BarcodeFormat> { format };
        Result result = reader.Decode(bmp);
        if (result == null) return false;
        text = result.Text;
        return true;
    }

    private static Bitmap RenderQr(EncodedQr qr, int scale)
    {
        int total = qr.Matrix.Width + 8;
        var bmp = new Bitmap(total * scale, total * scale);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            using (var brush = new SolidBrush(Color.Black))
            {
                for (int y = 0; y < qr.Matrix.Height; y++)
                {
                    for (int x = 0; x < qr.Matrix.Width; x++)
                    {
                        if (qr.Matrix[x, y] == 1)
                            g.FillRectangle(brush, (x + 4) * scale, (y + 4) * scale, scale, scale);
                    }
                }
            }
        }
        return bmp;
    }

    private static void TestBold()
    {
        var content = new LabelContent { Text = "加粗测试 ABC" };
        var regular = new RenderOptions
        {
            Dpi = 600,
            LayoutMode = LayoutMode.TextOnly,
            FontFamily = "Microsoft YaHei UI",
            FontSizeMm = 5,
            Bold = false
        };
        var bold = regular.Clone();
        bold.Bold = true;

        int regularDark, boldDark;
        using (RenderedLabel r = LabelRenderer.Render(LabelSpec.Label40x15, content, regular))
        {
            r.Bitmap.Save(Path.Combine(_outDir, "bold_regular.png"), ImageFormat.Png);
            regularDark = CountDark(r.Bitmap);
        }
        using (RenderedLabel b = LabelRenderer.Render(LabelSpec.Label40x15, content, bold))
        {
            b.Bitmap.Save(Path.Combine(_outDir, "bold_bold.png"), ImageFormat.Png);
            boldDark = CountDark(b.Bitmap);
        }
        Check(boldDark > regularDark * 1.03, "bold adds ink", "regular=" + regularDark + " bold=" + boldDark);
        Check(new BatchOptions { Bold = true }.CreateRenderOptions().Bold, "batch bold copied", "");
        Check(!new AppSettings().DefaultBold, "default bold off", "");
    }

    private static int CountDark(Bitmap bitmap)
    {
        int count = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                Color c = bitmap.GetPixel(x, y);
                if (c.R < 128 && c.G < 128 && c.B < 128) count++;
            }
        }
        return count;
    }

    private static void TestLayoutPlan()
    {
        var content = new LabelContent
        {
            Text = "A",
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = "A-2026-001",
            ShowQr = true,
            QrValue = "https://example.com/A"
        };
        // 这套断言只看“安全区内坐标怎么落到点阵上”，所以边距清零，让安全区等于整张标签。
        var options = new RenderOptions
        {
            Dpi = 600,
            LayoutMode = LayoutMode.All,
            MarginTopMm = 0,
            MarginBottomMm = 0,
            MarginLeftMm = 0,
            MarginRightMm = 0
        };
        LayoutPlan auto;
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            LabelLayout layout = LabelLayout.Build(LabelSpec.Label40x15, content, options, g);
            Check(layout.IsValid, "layout plan auto valid", string.Join("；", layout.Errors.ToArray()));
            auto = LayoutPlan.FromLayout(layout);
        }

        var custom = auto.Clone();
        custom.Text = new RectangleF(1.0f, 1.0f, 15.0f, 4.0f);
        custom.Barcode = new RectangleF(1.0f, 6.0f, 20.0f, 7.0f);
        custom.Qr = new RectangleF(24.0f, 6.0f, 8.0f, 8.0f);
        options.LayoutPlan = custom;
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            LabelLayout layout = LabelLayout.Build(LabelSpec.Label40x15, content, options, g);
            Check(layout.IsValid, "layout plan custom valid", string.Join("；", layout.Errors.ToArray()));
            Check(Math.Abs(layout.TextRect.Left - options.MmToPx(1)) < 1.5, "layout plan text x", layout.TextRect.Left.ToString("0.0"));
            Check(Math.Abs(layout.BarcodeRect.Top - options.MmToPx(6)) < 1.5, "layout plan barcode y", layout.BarcodeRect.Top.ToString("0.0"));
            Check(Math.Abs(layout.QrRect.Width - options.MmToPx(8)) < 1.5, "layout plan qr size", layout.QrRect.Width.ToString("0.0"));
        }
        using (RenderedLabel rendered = LabelRenderer.Render(LabelSpec.Label40x15, content, options))
        {
            rendered.Bitmap.Save(Path.Combine(_outDir, "layout_plan_custom.png"), ImageFormat.Png);
            Check(rendered.WidthDots == 945 && rendered.HeightDots == 354, "layout plan render", rendered.WidthDots + "x" + rendered.HeightDots);
        }
        Check(new BatchOptions { LayoutPlan = custom.Clone() }.CreateRenderOptions().LayoutPlan != null, "batch layout copied", "");
    }

    /// <summary>
    /// 进出一趟布局编辑器必须完全不变形：FromLayout → ApplyLayoutPlan 幂等。
    /// 旧实现把条码区固定按 74% 拆条/明文，且完全忽略“条码高度 %”，打开不动都会偏。
    /// </summary>
    private static void TestLayoutPlanRoundTrip()
    {
        var content = new LabelContent
        {
            Text = "产品A",
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = "A-2026-001",
            ShowQr = true,
            QrValue = "https://example.com/A"
        };

        foreach (int barPercent in new[] { 100, 85, 120 })
        {
            // 百分比在自定义布局下也必须继续生效：往返后仍与自动布局一致即证明没被吞掉。
            foreach (int qrPercent in new[] { 100, 80, 120 })
                RoundTripCase(content, barPercent, qrPercent, barPercent + "/" + qrPercent);
        }

        // 明文关闭时也不应因为百分比而重复缩放。
        var noHri = new LabelContent
        {
            Text = "产品A",
            ShowBarcode = true,
            BarcodeValue = "A-2026-001"
        };
        RectangleF barOnly;
        LayoutPlan plan2;
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            var options = new RenderOptions
            {
                Dpi = 600,
                LayoutMode = LayoutMode.TextBarcode,
                ShowBarcodeText = false,
                BarcodeHeightPercent = 90
            };
            LabelLayout layout = LabelLayout.Build(LabelSpec.Label40x15, noHri, options, g);
            Check(layout.IsValid, "roundtrip nohri valid", string.Join("；", layout.Errors.ToArray()));
            barOnly = layout.BarcodeRect;
            plan2 = LayoutPlan.FromLayout(layout);
        }
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            var options = new RenderOptions
            {
                Dpi = 600,
                LayoutMode = LayoutMode.TextBarcode,
                ShowBarcodeText = false,
                BarcodeHeightPercent = 90,
                LayoutPlan = plan2
            };
            LabelLayout layout = LabelLayout.Build(LabelSpec.Label40x15, noHri, options, g);
            Check(SameRect(barOnly, layout.BarcodeRect, 1.5f), "roundtrip nohri bar",
                Fmt(barOnly) + " -> " + Fmt(layout.BarcodeRect));
        }
    }

    private static void RoundTripCase(LabelContent content, int barPercent, int qrPercent, string tag)
    {
        RectangleF bar1, hri1, qr1;
        LayoutPlan plan;
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            var options = new RenderOptions
            {
                Dpi = 600,
                LayoutMode = LayoutMode.All,
                BarcodeHeightPercent = barPercent,
                QrSizePercent = qrPercent
            };
            LabelLayout layout = LabelLayout.Build(LabelSpec.Label40x15, content, options, g);
            Check(layout.IsValid, "roundtrip auto valid " + tag, string.Join("；", layout.Errors.ToArray()));
            bar1 = layout.BarcodeRect;
            hri1 = layout.HriRect;
            qr1 = layout.QrRect;
            plan = LayoutPlan.FromLayout(layout);
        }

        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            var options = new RenderOptions
            {
                Dpi = 600,
                LayoutMode = LayoutMode.All,
                BarcodeHeightPercent = barPercent,
                QrSizePercent = qrPercent,
                LayoutPlan = plan
            };
            LabelLayout layout = LabelLayout.Build(LabelSpec.Label40x15, content, options, g);
            Check(layout.IsValid, "roundtrip plan valid " + tag, string.Join("；", layout.Errors.ToArray()));
            Check(SameRect(bar1, layout.BarcodeRect, 1.5f), "roundtrip bar " + tag,
                Fmt(bar1) + " -> " + Fmt(layout.BarcodeRect));
            Check(SameRect(hri1, layout.HriRect, 1.5f), "roundtrip hri " + tag,
                Fmt(hri1) + " -> " + Fmt(layout.HriRect));
            Check(SameRect(qr1, layout.QrRect, 1.5f), "roundtrip qr " + tag,
                Fmt(qr1) + " -> " + Fmt(layout.QrRect));
        }
    }

    /// <summary>边距在自定义布局下同样生效：改边距后墨迹必须跟着移动。</summary>
    private static void TestMarginsWithLayoutPlan()
    {
        LabelSpec spec = LabelSpec.CreateCustom(55, 33);
        var content = new LabelContent { Text = "边距生效", ShowBarcode = false, ShowQr = false };

        int autoSmall, autoLarge, planSmall, planLarge, planClamped, unused;

        using (RenderedLabel r = LabelRenderer.Render(spec, content, MarginOptions(2, null)))
            InkBounds(r.Bitmap, out autoSmall, out unused);
        using (RenderedLabel r = LabelRenderer.Render(spec, content, MarginOptions(12, null)))
            InkBounds(r.Bitmap, out autoLarge, out unused);
        Check(autoLarge - autoSmall >= 50, "auto margin shifts ink",
            autoSmall + " -> " + autoLarge);

        LayoutPlan plan;
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            RenderOptions options = MarginOptions(2, null);
            LabelLayout layout = LabelLayout.Build(spec, content, options, g);
            Check(layout.IsValid, "margin plan layout valid", string.Join("；", layout.Errors.ToArray()));
            Check(Math.Abs(layout.TextRect.Left - options.MmToPx(2)) < 1.5, "auto text starts at margin",
                layout.TextRect.Left.ToString("0.0"));
            plan = LayoutPlan.FromLayout(layout);
            Check(Math.Abs(plan.Text.X) < 0.05 && Math.Abs(plan.Text.Y) < 0.05,
                "plan uses safe-box origin", Fmt(plan.Text));
            Check(Math.Abs(plan.Text.Width - 51) < 0.2 && Math.Abs(plan.Text.Height - 29) < 0.2,
                "plan size excludes margins", Fmt(plan.Text));
        }

        using (RenderedLabel r = LabelRenderer.Render(spec, content, MarginOptions(2, plan)))
            InkBounds(r.Bitmap, out planSmall, out unused);
        using (RenderedLabel r = LabelRenderer.Render(spec, content, MarginOptions(12, plan)))
            InkBounds(r.Bitmap, out planLarge, out unused);

        Check(Math.Abs(planSmall - autoSmall) <= 2, "plan same margin matches auto",
            planSmall + " vs " + autoSmall);
        // 关键：同一份布局，只改边距，输出必须变。
        Check(planLarge - planSmall >= 50, "plan follows margin change",
            planSmall + " -> " + planLarge);
        Check(Math.Abs(planLarge - autoLarge) <= 2, "plan new margin matches auto",
            planLarge + " vs " + autoLarge);

        // 布局比安全区大时会被夹进安全区，而不是溢出到边距里。
        var tooBig = new LayoutPlan { Text = new RectangleF(0, 0, 60, 40) };
        using (RenderedLabel r = LabelRenderer.Render(spec, content, MarginOptions(12, tooBig)))
            InkBounds(r.Bitmap, out planClamped, out unused);
        Check(planClamped >= (int)Math.Round(12.0 * 8) - 2, "oversized plan clamped into safe box",
            planClamped + " dots");

        using (RenderedLabel r = LabelRenderer.Render(spec, content, MarginOptions(2, null)))
            r.Bitmap.Save(Path.Combine(_outDir, "margin-plan-2mm.png"), ImageFormat.Png);
        using (RenderedLabel r = LabelRenderer.Render(spec, content, MarginOptions(12, plan)))
            r.Bitmap.Save(Path.Combine(_outDir, "margin-plan-12mm.png"), ImageFormat.Png);
    }

    private static RenderOptions MarginOptions(double margin, LayoutPlan plan)
    {
        return new RenderOptions
        {
            Dpi = 203,
            LayoutMode = LayoutMode.TextOnly,
            TextAlign = TextAlign.Left,
            FontFamily = "SimHei",
            FontSizeMm = 4,
            MarginTopMm = margin,
            MarginBottomMm = margin,
            MarginLeftMm = margin,
            MarginRightMm = margin,
            LayoutPlan = plan
        };
    }

    /// <summary>打印偏移、负边距、越界布局：三条“手动补偿”路径都要真的动到墨迹。</summary>
    private static void TestPrintOffsetAndNegativeMargins()
    {
        LabelSpec spec = LabelSpec.CreateCustom(55, 33);
        var content = new LabelContent { Text = "AB" };

        // ---- 打印偏移补偿：位图保持完整（不裁剪），偏移写成 ZPL 的 ^LS/^LT ----
        RenderOptions plain = OffsetTestOptions(2, null, TextAlign.Center);
        RenderOptions moved = OffsetTestOptions(2, null, TextAlign.Center);
        moved.OffsetXMm = 3;
        moved.OffsetYMm = 2;

        Rectangle at0, at3;
        using (RenderedLabel r = LabelRenderer.Render(spec, content, plain)) at0 = InkRect(r.Bitmap);
        using (RenderedLabel r = LabelRenderer.Render(spec, content, moved)) at3 = InkRect(r.Bitmap);
        Check(at0.Width > 0 && at3.Width > 0, "offset ink present", at0 + " / " + at3);
        // 偏移不再改位图墨迹位置（交给 ZPL 指令整幅移动，避免负偏移被裁剪）。
        Check(Math.Abs(at3.X - at0.X) <= 1 && Math.Abs(at3.Y - at0.Y) <= 1,
            "offset no longer shifts bitmap ink", at0 + " -> " + at3);

        // 偏移量以点阵记录在 RenderedLabel 上。
        using (RenderedLabel r = LabelRenderer.Render(spec, content, moved))
        {
            Check(r.OffsetXDots == 3 * 8 && r.OffsetYDots == 2 * 8, "offset stored as dots",
                r.OffsetXDots + " / " + r.OffsetYDots);
        }

        // ZPL 里按方向换算成 ^LS（正左负右）与 ^LT（正下负上）。
        var printOpts = new PrintOptions { Dpi = 203 };
        string zpl = null;
        using (RenderedLabel r = LabelRenderer.Render(spec, content, moved))
            zpl = ZplBuilder.BuildLabel(spec, r, printOpts, "offset test");
        Check(zpl != null && zpl.IndexOf("^LS-24", StringComparison.Ordinal) >= 0,
            "zpl ^LS = -offsetX", zpl == null ? "" : ExtractShift(zpl));
        Check(zpl != null && zpl.IndexOf("^LT16", StringComparison.Ordinal) >= 0,
            "zpl ^LT = offsetY", zpl == null ? "" : ExtractShift(zpl));

        // 负偏移（向左上）不再被裁剪，位图墨迹完整。
        RenderOptions upLeft = OffsetTestOptions(2, null, TextAlign.Center);
        upLeft.OffsetXMm = -3;
        upLeft.OffsetYMm = -2;
        Rectangle ul;
        using (RenderedLabel r = LabelRenderer.Render(spec, content, upLeft))
        {
            ul = InkRect(r.Bitmap);
            string zplUp = ZplBuilder.BuildLabel(spec, r, printOpts, "offset up-left");
            Check(zplUp.IndexOf("^LS24", StringComparison.Ordinal) >= 0, "zpl ^LS positive shifts left",
                ExtractShift(zplUp));
            Check(zplUp.IndexOf("^LT-16", StringComparison.Ordinal) >= 0, "zpl ^LT negative shifts up",
                ExtractShift(zplUp));
        }
        Check(ul.X == at0.X && ul.Y == at0.Y, "negative offset keeps ink intact", at0 + " -> " + ul);

        RenderOptions bigOffset = new RenderOptions { OffsetXMm = 25, OffsetYMm = -25 };
        bigOffset.Normalize();
        Check(bigOffset.OffsetXMm == 20 && bigOffset.OffsetYMm == -20, "offset clamped",
            bigOffset.OffsetXMm + " / " + bigOffset.OffsetYMm);

        // ---- 负边距：纯平移，安全区尺寸不变 ----
        RenderOptions zero = OffsetTestOptions(0, null, TextAlign.Center);
        RenderOptions negative = OffsetTestOptions(0, null, TextAlign.Center);
        negative.MarginLeftMm = -3;
        negative.MarginTopMm = -2;
        negative.Normalize();

        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            LabelLayout l0 = LabelLayout.Build(spec, content, zero, g);
            LabelLayout ln = LabelLayout.Build(spec, content, negative, g);
            Check(ln.IsValid, "negative margin layout valid", string.Join("；", ln.Errors.ToArray()));
            Check(Math.Abs(ln.TextRect.Width - l0.TextRect.Width) < 0.6f, "negative margin keeps width",
                l0.TextRect.Width.ToString("0.0") + " vs " + ln.TextRect.Width.ToString("0.0"));
            Check(Math.Abs(ln.TextRect.Left + 3 * 8) < 1.6f, "negative left margin shifts origin",
                ln.TextRect.Left.ToString("0.0"));
            Check(Math.Abs(ln.TextRect.Top + 2 * 8) < 1.6f, "negative top margin shifts origin",
                ln.TextRect.Top.ToString("0.0"));
        }

        Rectangle negInk;
        using (RenderedLabel r = LabelRenderer.Render(spec, content, negative)) negInk = InkRect(r.Bitmap);
        Check(Math.Abs((at0.X - negInk.X) - 3 * 8) <= 2, "negative margin shifts ink", at0.X + " -> " + negInk.X);

        RenderOptions clamped = new RenderOptions
        {
            MarginLeftMm = -30,
            MarginTopMm = 30,
            MarginBottomMm = -5,
            MarginRightMm = 40
        };
        clamped.Normalize();
        Check(clamped.MarginLeftMm == -20 && clamped.MarginTopMm == 20 &&
              clamped.MarginBottomMm == 0 && clamped.MarginRightMm == 20,
            "margin clamps", clamped.MarginLeftMm + "/" + clamped.MarginTopMm + "/" +
                             clamped.MarginBottomMm + "/" + clamped.MarginRightMm);

        // ---- 越界布局：元素可以放到标签外，不再被夹回安全区 ----
        var outside = new LayoutPlan { Text = new RectangleF(-6, -2, 20, 10) };
        RenderOptions withPlan = OffsetTestOptions(5, outside, TextAlign.Left);
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            LabelLayout lp = LabelLayout.Build(spec, content, withPlan, g);
            Check(lp.IsValid, "out-of-bounds plan valid", string.Join("；", lp.Errors.ToArray()));
            Check(lp.TextRect.Left < -1f, "out-of-bounds plan not clamped", lp.TextRect.Left.ToString("0.0"));
            Check(Math.Abs(lp.TextRect.Left - (5 - 6) * 8) < 2f, "out-of-bounds plan applied",
                lp.TextRect.Left.ToString("0.0"));
        }
        using (RenderedLabel r = LabelRenderer.Render(spec, content, withPlan))
        {
            Rectangle ink = InkRect(r.Bitmap);
            Check(ink.Width > 0 && ink.X == 0, "out-of-bounds content clipped at edge", ink.ToString());
            r.Bitmap.Save(Path.Combine(_outDir, "out-of-bounds-plan.png"), ImageFormat.Png);
        }

        // ---- 允许越界的范围：标签四边各 8 mm ----
        RenderOptions allowOptions = OffsetTestOptions(1.2, null, TextAlign.Left);
        RectangleF allow = LayoutPlan.AllowBox(spec, allowOptions);
        Check(Math.Abs(allow.X + 9.2f) < 0.05f && Math.Abs(allow.Width - 71f) < 0.05f,
            "allow box covers overflow", Fmt(allow));

        // ---- 设置 → 渲染参数 ----
        var settings = new AppSettings { PrintOffsetXMm = -1.5, PrintOffsetYMm = 2.5 };
        RenderOptions fromSettings = settings.CreateRenderOptions();
        Check(fromSettings.OffsetXMm == -1.5 && fromSettings.OffsetYMm == 2.5,
            "settings offset into render options",
            fromSettings.OffsetXMm + " / " + fromSettings.OffsetYMm);
    }

    private static RenderOptions OffsetTestOptions(double margin, LayoutPlan plan, TextAlign align)
    {
        return new RenderOptions
        {
            Dpi = 203,
            LayoutMode = LayoutMode.TextOnly,
            TextAlign = align,
            FontFamily = "SimHei",
            FontSizeMm = 4,
            MarginTopMm = margin,
            MarginBottomMm = margin,
            MarginLeftMm = margin,
            MarginRightMm = margin,
            LayoutPlan = plan
        };
    }

    private static Rectangle InkRect(Bitmap bmp)
    {
        int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                Color c = bmp.GetPixel(x, y);
                if (c.R > 128 || c.G > 128 || c.B > 128) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < 0) return Rectangle.Empty;
        return Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }

    private static string ExtractShift(string zpl)
    {
        if (zpl == null) return "";
        var sb = new System.Text.StringBuilder();
        foreach (string line in zpl.Split('\r', '\n'))
        {
            if (line.StartsWith("^LS", StringComparison.Ordinal) ||
                line.StartsWith("^LT", StringComparison.Ordinal))
                sb.Append(line).Append(' ');
        }
        return sb.ToString().Trim();
    }

    /// <summary>旧版模版里的布局是绝对坐标，读取时要按当时的边距平移过来。</summary>
    private static void TestLegacyLayoutMigration()
    {
        string dir = Path.Combine(Path.GetTempPath(), "EasyLabel-legacy-" + Guid.NewGuid().ToString("N"));
        string path = null;
        try
        {
            var store = new TemplateStore(dir);
            var options = new RenderOptions
            {
                Dpi = 203,
                LayoutMode = LayoutMode.TextBarcode,
                MarginLeftMm = 3,
                MarginTopMm = 2,
                MarginRightMm = 1,
                MarginBottomMm = 1,
                LayoutPlan = new LayoutPlan
                {
                    Text = new RectangleF(5, 4, 20, 6),
                    Barcode = new RectangleF(5, 11, 30, 8),
                    BarHeightRatio = 0.7f
                }
            };
            var content = new LabelContent { Text = "旧模版", ShowBarcode = true, BarcodeValue = "A-1", UseTextForBarcode = false };
            LabelTemplate template = LabelTemplate.Capture("旧模版", LabelSpec.CreateCustom(55, 33), options, content, 1);
            path = store.Save(template);

            string saved = File.ReadAllText(path);
            Check(saved.IndexOf("space=\"margins\"", StringComparison.Ordinal) >= 0, "plan writes margin space", "");

            // 去掉坐标系标记，模拟 v1.8 及更早保存的模版。
            File.WriteAllText(path, saved.Replace(" space=\"margins\"", ""));

            LabelTemplate loaded = store.Load(path);
            Check(loaded.LayoutPlan != null, "legacy plan loaded", loaded.LayoutPlan == null ? "null" : Fmt(loaded.LayoutPlan.Text));
            if (loaded.LayoutPlan != null)
            {
                Check(Math.Abs(loaded.LayoutPlan.Text.X - 2) < 0.01 && Math.Abs(loaded.LayoutPlan.Text.Y - 2) < 0.01,
                    "legacy plan shifted by margin", Fmt(loaded.LayoutPlan.Text));
                Check(Math.Abs(loaded.LayoutPlan.Barcode.X - 2) < 0.01 && Math.Abs(loaded.LayoutPlan.Barcode.Y - 9) < 0.01,
                    "legacy barcode shifted by margin", Fmt(loaded.LayoutPlan.Barcode));
            }
        }
        catch (Exception ex)
        {
            Check(false, "legacy layout migration", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    /// <summary>对齐 / 吸附 / 安全区计算。</summary>
    private static void TestFreeLayout()
    {
        var now = new DateTime(2026, 11, 17, 9, 5, 0);
        var content = new LabelContent
        {
            Text = "产品A\n第二行",
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = "A-2026-001",
            ShowQr = true,
            QrValue = "https://example.com/A",
            Tokens = new Dictionary<string, string> { { "row", "12" } }
        };

        // ---- 占位符 ----
        Check(LabelTokens.Expand("{text}|{barcode}|{qr}", content, now) ==
              "产品A\n第二行|A-2026-001|https://example.com/A",
            "free tokens basic", LabelTokens.Expand("{text}|{barcode}|{qr}", content, now).Replace("\n", "\\n"));
        Check(LabelTokens.Expand("{date} {time} {datetime}", content, now) ==
              "2026-11-17 09:05 2026-11-17 09:05", "free tokens date",
            LabelTokens.Expand("{date} {time} {datetime}", content, now));
        Check(LabelTokens.Expand("{row} 行 / {内容}", content, now) == "12 行 / 产品A\n第二行",
            "free tokens extra and chinese", LabelTokens.Expand("{row} 行 / {内容}", content, now));

        // 导入字段作为占位符：键是中文字段名。
        var fieldContent = new LabelContent
        {
            Text = "笔记本电脑",
            Tokens = new Dictionary<string, string>
            {
                { "资产名称", "笔记本电脑" },
                { "卡片编号", "0000000001" },
                { "使用部门", "综合办公室" }
            }
        };
        Check(LabelTokens.Expand("资产：{资产名称} 编号：{卡片编号} 部门：{使用部门}", fieldContent, now) ==
              "资产：笔记本电脑 编号：0000000001 部门：综合办公室",
            "free tokens imported fields", LabelTokens.Expand("资产：{资产名称} 编号：{卡片编号}", fieldContent, now));
        Check(LabelTokens.Expand("{资产名称::}", fieldContent, now) == "资产名称: 笔记本电脑",
            "free tokens header-value pair", LabelTokens.Expand("{资产名称::}", fieldContent, now));
        Check(LabelTokens.Expand("{卡片编号::} / {使用部门::}", fieldContent, now) == "卡片编号: 0000000001 / 使用部门: 综合办公室",
            "free tokens header-value multi", LabelTokens.Expand("{卡片编号::} / {使用部门::}", fieldContent, now));
        Check(LabelTokens.Expand("{unknown}", content, now) == "{unknown}", "free tokens unknown kept", "");
        Check(LabelTokens.Expand("没有占位符", content, now) == "没有占位符", "free tokens plain text", "");
        Check(LabelTokens.UnknownTokens("{text} {nope}", content).Count == 1, "free tokens unknown list",
            string.Join(",", LabelTokens.UnknownTokens("{text} {nope}", content).ToArray()));
        Check(LabelTokens.Expand("{qr}", new LabelContent(), now) == "", "free tokens empty qr", "");

        // ---- 从自动布局生成 ----
        var spec = LabelSpec.CreateCustom(50, 30);
        var options = new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.All };
        LabelLayout auto;
        using (var bmp = new Bitmap(1, 1))
        using (var g = Graphics.FromImage(bmp))
        {
            auto = LabelLayout.Build(spec, content, options, g);
        }
        Check(auto.IsValid, "free auto layout valid", auto.InfoText);
        FreeLayout fromAuto = FreeLayout.FromAuto(auto);
        Check(fromAuto.CountOf(FreeElementKind.Text) == 1 &&
              fromAuto.CountOf(FreeElementKind.Barcode) == 1 &&
              fromAuto.CountOf(FreeElementKind.Qr) == 1, "free from auto element count", fromAuto.Summary);
        Check(fromAuto.Elements[0].Content == "{text}", "free from auto uses token", fromAuto.Elements[0].Content);
        Check(fromAuto.Elements[0].Box.Width > 0 && fromAuto.Elements[0].Box.Height > 0,
            "free from auto has box", fromAuto.Elements[0].Box.ToString());

        // ---- 资产标签场景：Text/Barcode/Qr 全空，仅 Fields 有值，靠自由排版出内容 ----
        var assetContent = new LabelContent
        {
            Text = "",
            ShowBarcode = false,
            ShowQr = false,
            Tokens = new Dictionary<string, string>
            {
                { "编号", "0000000001" },
                { "名称", "笔记本电脑" },
                { "部门", "综合办公室" },
                { "卡片编号", "0000000001" },
                { "资产名称", "笔记本电脑" }
            }
        };
        var assetLayout = new FreeLayout();
        assetLayout.Elements.Add(FreeText("行1", 1, 1, 20, 4, "{编号::}", 0, TextAlign.Left));
        assetLayout.Elements.Add(FreeText("行2", 1, 5, 20, 4, "{名称::}", 0, TextAlign.Left));
        assetLayout.Elements.Add(FreeText("行3", 1, 9, 20, 4, "{部门::}", 0, TextAlign.Left));
        assetLayout.Elements.Add(new FreeElement
        {
            Kind = FreeElementKind.Qr,
            Name = "二维码",
            Box = new RectangleF(22, 2, 10, 10),
            Content = "{卡片编号}-{资产名称}"
        });
        using (RenderedLabel rendered = LabelRenderer.Render(spec, assetContent,
                   new RenderOptions { Dpi = 203, FreeLayout = assetLayout }))
        {
            Check(InkRect(rendered.Bitmap).Width > 0, "free asset label has ink without text/barcode/qr",
                InkRect(rendered.Bitmap).ToString());
        }

        // ---- 多文字块 + 一维码 + 二维码 ----
        var layout = new FreeLayout();
        layout.Elements.Add(FreeText("品名", 1, 1, 40, 8, "精品红茶 · 特级", 4.2, TextAlign.Left));
        layout.Elements.Add(FreeText("价格", 41, 1, 8, 8, "38.00", 3.0, TextAlign.Right));
        layout.Elements.Add(FreeText("日期", 1, 24, 30, 4, "日期 {date}", 2.4, TextAlign.Left));
        layout.Elements.Add(new FreeElement
        {
            Kind = FreeElementKind.Barcode,
            Name = "条码",
            Content = "{barcode}",
            Box = new RectangleF(1, 12, 34, 10)
        });
        layout.Elements.Add(new FreeElement
        {
            Kind = FreeElementKind.Qr,
            Name = "二维码",
            Content = "{qr}",
            Box = new RectangleF(36, 11, 13, 13)
        });

        // 这套断言只关心元素自身的位置，所以边距清零，让安全区等于整张标签。
        var freeOptions = new RenderOptions
        {
            Dpi = 203,
            LayoutMode = LayoutMode.Auto,
            FreeLayout = layout,
            MarginTopMm = 0,
            MarginBottomMm = 0,
            MarginLeftMm = 0,
            MarginRightMm = 0
        };
        using (RenderedLabel rendered = LabelRenderer.Render(spec, content, freeOptions))
        {
            Check(rendered.Info.Contains("自由排版") && rendered.Info.Contains("3 个文字块"),
                "free render info", rendered.Info);
            Check(rendered.Warnings.Count == 0, "free render no warnings",
                string.Join(" / ", rendered.Warnings.ToArray()));

            Rectangle ink = InkRect(rendered.Bitmap);
            Check(ink.Width > rendered.WidthDots * 0.6 && ink.Height > rendered.HeightDots * 0.6,
                "free render covers most of label", ink.ToString());
        }

        // 二维码元素框比二维码大时，不该把旁边的一维码擦掉
        var overlap = new FreeLayout();
        overlap.Elements.Add(new FreeElement
        {
            Kind = FreeElementKind.Qr, Name = "二维码", Content = "{qr}",
            Box = new RectangleF(1, 1, 20, 12)
        });
        using (RenderedLabel rendered = LabelRenderer.Render(spec, content,
                   new RenderOptions { Dpi = 203, FreeLayout = overlap }))
        {
            Check(rendered.Warnings.Count == 0, "free qr non-square box ok",
                string.Join(" / ", rendered.Warnings.ToArray()));
        }

        // ---- 空内容：跳过并提示；全空则报错 ----
        var withEmpty = new FreeLayout();
        withEmpty.Elements.Add(FreeText("品名", 1, 1, 40, 8, "A", 3.0, TextAlign.Left));
        withEmpty.Elements.Add(FreeText("空块", 1, 12, 20, 6, "", 3.0, TextAlign.Left));
        using (RenderedLabel rendered = LabelRenderer.Render(spec, content,
                   new RenderOptions { Dpi = 203, FreeLayout = withEmpty }))
        {
            Check(rendered.Warnings.Count == 1 && rendered.Warnings[0].Contains("空块"),
                "free empty block skipped", string.Join(" / ", rendered.Warnings.ToArray()));
        }

        var allEmpty = new FreeLayout();
        allEmpty.Elements.Add(FreeText("空块", 1, 1, 20, 6, "", 3.0, TextAlign.Left));
        bool threw = false;
        try
        {
            using (RenderedLabel rendered = LabelRenderer.Render(spec, content,
                       new RenderOptions { Dpi = 203, FreeLayout = allEmpty }))
            {
            }
        }
        catch (LabelRenderException)
        {
            threw = true;
        }
        Check(threw, "free all empty throws", "");

        // ---- 一维码放不下：报错而不是画出残码 ----
        var tooSmall = new FreeLayout();
        tooSmall.Elements.Add(new FreeElement
        {
            Kind = FreeElementKind.Barcode, Name = "过窄条码", Content = "A-2026-001-TOO-LONG",
            Box = new RectangleF(1, 1, 6, 8)
        });
        string error = null;
        try
        {
            using (RenderedLabel rendered = LabelRenderer.Render(spec, content,
                       new RenderOptions { Dpi = 203, FreeLayout = tooSmall }))
            {
            }
        }
        catch (LabelRenderException ex)
        {
            error = ex.Message;
        }
        Check(error != null && error.Contains("过窄条码"), "free barcode too narrow", error ?? "");

        // ---- 归整：越界坐标与过小尺寸 ----
        var wild = new FreeLayout();
        wild.Elements.Add(FreeText("越界", -999, -999, 999, 999, "x", 3.0, TextAlign.Left));
        wild.Normalize(spec, freeOptions);
        RectangleF box = wild.Elements[0].Box;
        Check(box.Left >= -8.01f && box.Top >= -8.01f, "free normalize clamps origin", box.ToString());
        Check(box.Width <= spec.WidthMm + 16.1 && box.Height <= spec.HeightMm + 16.1,
            "free normalize clamps size", box.ToString());

        // ---- 模版往返 ----
        var template = LabelTemplate.Capture("自由排版", spec, freeOptions, content, 2);
        Check(template.FreeLayout != null && template.FreeLayout.Elements.Count == 5,
            "free template capture", template.FreeLayout == null ? "null" : template.FreeLayout.Summary);
        string xml = TemplateStore.Serialize(template);
        LabelTemplate restored = TemplateStore.Deserialize(xml, "free.elbl");
        Check(restored.FreeLayout != null && restored.FreeLayout.Elements.Count == 5,
            "free template round trip count",
            restored.FreeLayout == null ? "null" : restored.FreeLayout.Elements.Count.ToString());
        Check(restored.FreeLayout != null &&
              restored.FreeLayout.Elements[0].Content == "精品红茶 · 特级" &&
              Math.Abs(restored.FreeLayout.Elements[0].FontSizeMm - 4.2) < 0.05,
            "free template round trip content", restored.FreeLayout == null ? "null" :
                restored.FreeLayout.Elements[0].Content);

        // 旧的模版没有 FreeLayout，读出来应该是 null，不能凭空造一个
        var plain = LabelTemplate.Capture("普通", spec, options, content, 1);
        Check(TemplateStore.Deserialize(TemplateStore.Serialize(plain), "plain.elbl").FreeLayout == null,
            "free template absent stays null", "");
    }

    private static FreeElement FreeText(string name, float x, float y, float w, float h,
        string text, double fontMm, TextAlign align)
    {
        return new FreeElement
        {
            Kind = FreeElementKind.Text,
            Name = name,
            Box = new RectangleF(x, y, w, h),
            Content = text,
            FontSizeMm = fontMm,
            Align = align
        };
    }

    private static void TestLayoutHelpers()
    {
        var area = new RectangleF(0, 0, 30, 12);
        var rect = new RectangleF(1, 2, 10, 4);
        Check(Math.Abs(LayoutPlan.AlignRect(rect, area, LayoutAnchor.Left).X - 0) < 0.01, "align left", "");
        Check(Math.Abs(LayoutPlan.AlignRect(rect, area, LayoutAnchor.CenterHorizontal).X - 10) < 0.01,
            "align center h", LayoutPlan.AlignRect(rect, area, LayoutAnchor.CenterHorizontal).X.ToString("0.0"));
        Check(Math.Abs(LayoutPlan.AlignRect(rect, area, LayoutAnchor.Right).X - 20) < 0.01, "align right",
            LayoutPlan.AlignRect(rect, area, LayoutAnchor.Right).X.ToString("0.0"));
        Check(Math.Abs(LayoutPlan.AlignRect(rect, area, LayoutAnchor.Top).Y - 0) < 0.01, "align top", "");
        Check(Math.Abs(LayoutPlan.AlignRect(rect, area, LayoutAnchor.CenterVertical).Y - 4) < 0.01,
            "align center v", LayoutPlan.AlignRect(rect, area, LayoutAnchor.CenterVertical).Y.ToString("0.0"));
        Check(Math.Abs(LayoutPlan.AlignRect(rect, area, LayoutAnchor.Bottom).Y - 8) < 0.01, "align bottom",
            LayoutPlan.AlignRect(rect, area, LayoutAnchor.Bottom).Y.ToString("0.0"));

        Check(Math.Abs(LayoutPlan.Snap(1.24f, 0.5f) - 1.0f) < 0.01, "snap down to grid", "");
        Check(Math.Abs(LayoutPlan.Snap(1.26f, 0.5f) - 1.5f) < 0.01, "snap up to grid", "");
        Check(Math.Abs(LayoutPlan.Snap(3.3f, 1f) - 3f) < 0.01, "snap 1mm grid", "");
        Check(Math.Abs(LayoutPlan.Snap(3.3f, 0f) - 3.3f) < 0.001, "snap disabled keeps value", "");

        RectangleF box = LayoutPlan.ContentBox(LabelSpec.Label40x15, 2, 3, 4, 1);
        Check(Math.Abs(box.Width - 34) < 0.01 && Math.Abs(box.Height - 11) < 0.01,
            "content box excludes margins", box.Width + "x" + box.Height);
        RectangleF noRoom = LayoutPlan.ContentBox(LabelSpec.Label40x15, 20, 20, 20, 20);
        Check(noRoom.Width >= 2 && noRoom.Height >= 2, "content box keeps minimum", noRoom.Width + "x" + noRoom.Height);
    }

    private static void TestSequence()
    {
        // 用户场景：20261117DLX0001 起 50 个 → 末个 20261117DLX0050
        var spec = new SequenceSpec { Prefix = "20261117DLX", Start = 1, Step = 1, Digits = 4, Count = 50 };
        var list = SequenceGenerator.Build(spec);
        Check(list.Count == 50, "sequence count 50", list.Count.ToString());
        Check(list[0] == "20261117DLX0001", "sequence first", list[0]);
        Check(list[49] == "20261117DLX0050", "sequence last", list[49]);

        Check(SequenceGenerator.LastValue(1, 1, 50) == 50, "sequence last value", "");
        Check(SequenceGenerator.CountFor(1, 50, 1) == 50, "sequence count from last", "");
        Check(SequenceGenerator.CountFor(1, 9, 2) == 5, "sequence count step 2", "");
        Check(SequenceGenerator.CountFor(1, 11, 3) == -1, "sequence count not divisible", "");
        Check(SequenceGenerator.CountFor(1, 10, 3) == 4, "sequence count step 3", "");
        Check(SequenceGenerator.CountFor(5, 1, 1) == 0, "sequence last before start", "");

        Check(SequenceGenerator.Format(7, 4) == "0007", "sequence pad", SequenceGenerator.Format(7, 4));
        Check(SequenceGenerator.Format(12345, 4) == "12345", "sequence overflow digits", SequenceGenerator.Format(12345, 4));

        long value;
        int digits;
        Check(SequenceGenerator.TryParseNumber("0001", out value, out digits) && value == 1 && digits == 4,
            "sequence parse padding", value + "/" + digits);
        Check(!SequenceGenerator.TryParseNumber("12A", out value, out digits), "sequence parse reject", "");

        string head, number;
        Check(SequenceGenerator.TrySplitTrailingNumber("20261117DLX0001", out head, out number) &&
              head == "20261117DLX" && number == "0001", "sequence split code", head + "|" + number);

        var spec2 = new SequenceSpec { Prefix = "A-", Suffix = "-X", Start = 100, Step = 5, Digits = 3, Count = 3 };
        var list2 = SequenceGenerator.Build(spec2);
        Check(list2[0] == "A-100-X" && list2[2] == "A-110-X", "sequence prefix suffix step",
            string.Join(",", list2.ToArray()));

        Check(SequenceGenerator.Validate(new SequenceSpec { Count = 0 }).Length > 0, "sequence reject zero count", "");
        Check(SequenceGenerator.Validate(new SequenceSpec { Count = 1, Step = 0 }).Length > 0, "sequence reject zero step", "");
        Check(SequenceGenerator.Validate(new SequenceSpec { Count = SequenceGenerator.MaxCount + 1 }).Length > 0,
            "sequence reject too many", "");
        Check(SequenceGenerator.Build(new SequenceSpec { Start = 1, Digits = 1, Count = 3 })[2] == "3",
            "sequence no padding", "");
    }

    private static void TestXlsxExport()
    {
        string path = Path.Combine(_outDir, "sequence-export.xlsx");
        if (File.Exists(path)) File.Delete(path);

        var values = new List<string> { "20261117DLX0001", "20261117DLX0002", "A&B<C>\"D\"", "带中文的内容" };
        XlsxWriter.WriteList(path, "序列", "条码内容", values);
        Check(File.Exists(path) && new FileInfo(path).Length > 800, "xlsx file written",
            new FileInfo(path).Length + " bytes");

        using (var zip = System.IO.Compression.ZipFile.OpenRead(path))
        {
            Check(zip.GetEntry("[Content_Types].xml") != null, "xlsx content types", "");
            Check(zip.GetEntry("xl/workbook.xml") != null, "xlsx workbook part", "");
            Check(zip.GetEntry("xl/styles.xml") != null, "xlsx styles part", "");
            var sheetEntry = zip.GetEntry("xl/worksheets/sheet1.xml");
            Check(sheetEntry != null, "xlsx sheet part", "");
            if (sheetEntry == null) return;

            string sheet;
            using (var reader = new StreamReader(sheetEntry.Open()))
                sheet = reader.ReadToEnd();

            Check(sheet.Contains("20261117DLX0001"), "xlsx contains first value", "");
            Check(sheet.Contains("带中文的内容"), "xlsx keeps chinese", "");
            Check(sheet.Contains("A&amp;B&lt;C&gt;&quot;D&quot;"), "xlsx escapes xml", "");
            Check(sheet.Contains("<c r=\"A1\" s=\"1\""), "xlsx header bold style", "");
            Check(sheet.Contains("<row r=\"5\">"), "xlsx row count includes header", "");
            try
            {
                System.Xml.Linq.XDocument.Parse(sheet);
                Check(true, "xlsx sheet xml parses", "");
            }
            catch (Exception ex)
            {
                Check(false, "xlsx sheet xml parses", ex.Message);
            }
        }

        // 20000 行也要能写出来（批量序列上限）
        string big = Path.Combine(_outDir, "sequence-export-big.xlsx");
        if (File.Exists(big)) File.Delete(big);
        var many = SequenceGenerator.Build(new SequenceSpec
        {
            Prefix = "20261117DLX",
            Start = 1,
            Step = 1,
            Digits = 5,
            Count = SequenceGenerator.MaxCount
        });
        XlsxWriter.WriteList(big, "序列", "条码内容", many);
        Check(File.Exists(big) && new FileInfo(big).Length > 200 * 1024, "xlsx writes 20000 rows",
            new FileInfo(big).Length + " bytes");
    }

    private static void TestZplCopies()    {
        var content = new LabelContent { Text = "ZPL COPIES", ShowBarcode = false, ShowQr = false };
        var options = new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextOnly };
        using (RenderedLabel rendered = LabelRenderer.Render(LabelSpec.Label40x15, content, options))
        {
            string one = ZplBuilder.BuildLabel(LabelSpec.Label40x15, rendered, new PrintOptions(), "copies", 1);
            string multi = ZplBuilder.BuildLabel(LabelSpec.Label40x15, rendered, new PrintOptions(), "copies", 5);

            Check(!one.Contains("^PQ"), "no pq for 1 copy", "");
            Check(CountOf(multi, "^PQ5\r\n") == 1, "pq once for 5 copies", "");
            Check(CountOf(multi, "^XA") == 1, "pq keeps single format", "");
            Check(multi.Length == one.Length + 6, "pq only adds command", (multi.Length - one.Length).ToString());

            string wrapped = ZplBuilder.Wrap(new[] { one, one }, 3);
            Check(CountOf(wrapped, "^PQ3\r\n") == 2, "wrap pq per label", "");
            Check(CountOf(wrapped, "^XA\r\n") == 2, "wrap keeps two formats", "");
            Check(ZplBuilder.Wrap(new[] { one }, 1) == one, "wrap 1 copy unchanged", "");

            // 单行 ZPL（无换行符）：^PQ 要插进 ^XA 后面，不能把 ^XA 重复拼一遍
            string singleLine = "^XA^FO10,10^FDHello^FS^XZ";
            string wrappedSingle = ZplBuilder.Wrap(new[] { singleLine }, 3);
            Check(CountOf(wrappedSingle, "^XA") == 1, "单行 ZPL 只保留一个 ^XA", wrappedSingle);
            Check(wrappedSingle.Contains("^PQ3"), "单行 ZPL 被插入 ^PQ", wrappedSingle);

            // 小写 ^pq 也不能被重复插入
            string lowerPq = "^XA\r\n^pq2\r\n^FO0,0^FDX^FS\r\n^XZ";
            Check(ZplBuilder.Wrap(new[] { lowerPq }, 5) == lowerPq, "小写 ^pq 视为已有份数", "");

            File.WriteAllText(Path.Combine(_outDir, "sample-copies.zpl"), wrapped, System.Text.Encoding.ASCII);
        }
    }

    private static void TestTemplates()
    {
        string dir = Path.Combine(Path.GetTempPath(), "EasyLabel-template-" + Guid.NewGuid().ToString("N"));
        string exportPath = Path.Combine(Path.GetTempPath(), "EasyLabel-export-" + Guid.NewGuid().ToString("N") + TemplateStore.Extension);
        try
        {
            var store = new TemplateStore(dir);
            Check(store.List().Count == 0, "template store empty", dir);

            LabelSpec spec = LabelSpec.CreateCustom(55, 33);
            var content = new LabelContent
            {
                Text = "第一行\r\n第二行 中文",
                ShowBarcode = true,
                BarcodeType = BarcodeType.Code39,
                BarcodeValue = "AB-123",
                UseTextForBarcode = false,
                ShowQr = true,
                QrValue = "https://example.com/中文",
                UseTextForQr = false
            };
            var options = new RenderOptions
            {
                Dpi = 300,
                LayoutMode = LayoutMode.All,
                BarcodeType = BarcodeType.Code39,
                QrEcc = QrEcc.Q,
                TextAlign = TextAlign.Right,
                ShowBarcodeText = false,
                MarginTopMm = 2.5,
                MarginBottomMm = 0.8,
                MarginLeftMm = 3.1,
                MarginRightMm = 1.4,
                FontSizeMm = 2.5,
                FontFamily = "SimHei",
                Bold = true,
                BarcodeHeightPercent = 115,
                QrSizePercent = 90,
                LayoutPlan = new LayoutPlan
                {
                    Text = new RectangleF(2f, 3f, 20f, 10f),
                    Barcode = new RectangleF(2f, 14f, 30f, 12f),
                    Qr = new RectangleF(40f, 2f, 12f, 12f),
                    BarHeightRatio = 0.68f,
                    HriGapMm = 0.35f
                }
            };

            LabelTemplate template = LabelTemplate.Capture("产品甲 · 55×33", spec, options, content, 3);
            string path = store.Save(template);
            Check(File.Exists(path), "template saved", path);
            Check(path.EndsWith(TemplateStore.Extension), "template extension", Path.GetFileName(path));
            Check(store.List().Count == 1, "template listed", store.List().Count.ToString());

            LabelTemplate loaded = store.Load(path);
            Check(loaded.Name == "产品甲 · 55×33", "template name roundtrip", loaded.Name);
            Check(Math.Abs(loaded.WidthMm - 55) < 0.001 && Math.Abs(loaded.HeightMm - 33) < 0.001,
                "template size roundtrip", loaded.WidthMm + "x" + loaded.HeightMm);
            Check(loaded.LayoutMode == LayoutMode.All && loaded.BarcodeType == BarcodeType.Code39 &&
                  loaded.QrEcc == QrEcc.Q && loaded.TextAlign == TextAlign.Right,
                "template layout roundtrip", loaded.LayoutModeName);
            Check(!loaded.ShowBarcodeText && loaded.Bold && Math.Abs(loaded.FontSizeMm - 2.5) < 0.001 &&
                  loaded.FontFamily == "SimHei", "template font roundtrip", loaded.FontFamily);
            Check(Math.Abs(loaded.MarginLeftMm - 3.1) < 0.001 && Math.Abs(loaded.MarginBottomMm - 0.8) < 0.001 &&
                  Math.Abs(loaded.MarginRightMm - 1.4) < 0.001, "template margin roundtrip",
                loaded.MarginLeftMm + "/" + loaded.MarginBottomMm);
            Check(loaded.BarcodeHeightPercent == 115 && loaded.QrSizePercent == 90, "template scale roundtrip", "");
            Check(loaded.Text.Replace("\r\n", "\n") == "第一行\n第二行 中文", "template multiline text roundtrip",
                loaded.Text.Replace("\n", "\\n"));
            Check(loaded.BarcodeValue == "AB-123" && loaded.QrValue == "https://example.com/中文",
                "template content roundtrip", loaded.BarcodeValue);
            Check(loaded.ShowBarcode && loaded.ShowQr && !loaded.BarcodeFromText && !loaded.QrFromText,
                "template content flags roundtrip", "");
            Check(loaded.Copies == 3, "template copies roundtrip", loaded.Copies.ToString());
            Check(loaded.LayoutPlan != null &&
                  Math.Abs(loaded.LayoutPlan.Text.X - 2) < 0.01 &&
                  Math.Abs(loaded.LayoutPlan.Qr.Width - 12) < 0.01 &&
                  Math.Abs(loaded.LayoutPlan.BarHeightRatio - 0.68f) < 0.001f &&
                  Math.Abs(loaded.LayoutPlan.HriGapMm - 0.35f) < 0.001f,
                "template custom layout roundtrip", Fmt(loaded.LayoutPlan == null ? RectangleF.Empty : loaded.LayoutPlan.Text));

            LabelSpec loadedSpec = loaded.GetSpec();
            Check(Math.Abs(loadedSpec.WidthMm - 55) < 0.001 && Math.Abs(loadedSpec.HeightMm - 33) < 0.001,
                "template getspec custom size", loadedSpec.Name);

            RenderOptions restored = loaded.CreateRenderOptions(600);
            Check(restored.Dpi == 600 && restored.FontFamily == "SimHei" && restored.BarcodeHeightPercent == 115,
                "template render options", restored.Dpi + " dpi");
            Check(restored.LayoutPlan != null && Math.Abs(restored.LayoutPlan.Barcode.Y - 14) < 0.01,
                "template render options keep layout", "");

            LabelContent restoredContent = loaded.CreateContent();
            Check(restoredContent.ShowQr && !restoredContent.UseTextForQr && restoredContent.HasBarcode,
                "template content object", "");

            try
            {
                using (RenderedLabel rendered = LabelRenderer.Render(loaded.GetSpec(), restoredContent, restored))
                {
                    Check(rendered.WidthDots == loaded.GetSpec().WidthDots(600),
                        "template renders at spec width", rendered.WidthDots + " dots");
                }
            }
            catch (Exception ex)
            {
                Check(false, "template renders", ex.Message);
            }

            // 同名保存是覆盖，不应出现第二份
            loaded.Note = "第二次保存";
            store.Save(loaded);
            Check(store.List().Count == 1, "template overwrite keeps one file", store.List().Count.ToString());

            // 文件名非法字符
            LabelTemplate weird = loaded.Clone();
            weird.Name = "A/B:C*D?";
            string weirdPath = store.Save(weird);
            string weirdFile = Path.GetFileName(weirdPath);
            Check(File.Exists(weirdPath), "template weird name saved", weirdFile);
            Check(weirdFile.IndexOfAny(new[] { '/', '\\', ':', '*', '?' }) < 0, "template filename sanitized", weirdFile);
            Check(store.Load(weirdPath).Name == "A/B:C*D?", "template display name kept", store.Load(weirdPath).Name);
            Check(store.List().Count == 2, "template store has two", store.List().Count.ToString());

            // 重命名：换文件，不新增条目
            LabelTemplate renameTarget = store.Load(weirdPath);
            string renamedPath = store.Rename(renameTarget, "改名之后");
            Check(File.Exists(renamedPath) && !File.Exists(weirdPath), "template rename moves file", Path.GetFileName(renamedPath));
            Check(store.List().Count == 2, "template rename keeps count", store.List().Count.ToString());
            Check(store.Load(renamedPath).Name == "改名之后", "template rename name", store.Load(renamedPath).Name);

            // 删除
            store.Delete(renamedPath);
            Check(store.List().Count == 1 && !File.Exists(renamedPath), "template delete", store.List().Count.ToString());

            // 损坏文件不影响列表，直接读取则报错
            string broken = Path.Combine(dir, "损坏" + TemplateStore.Extension);
            File.WriteAllText(broken, "这不是 XML");
            Check(store.List().Count == 1, "template list skips broken", store.List().Count.ToString());
            bool threw = false;
            try { store.Load(broken); }
            catch (InvalidDataException) { threw = true; }
            catch (Exception) { threw = true; }
            Check(threw, "template load broken throws", "");

            // 导出 / 导入：重名自动加序号
            store.Export(store.List()[0], exportPath);
            Check(File.Exists(exportPath), "template exported", exportPath);
            LabelTemplate imported = store.Import(exportPath);
            Check(imported.Name != "产品甲 · 55×33" && store.List().Count == 2,
                "template import unique name", imported.Name);

            // 已知规格应还原成内置实例，下拉框才能选中
            var known = new LabelTemplate { LabelName = LabelSpec.Label40x15.Name, WidthMm = 40, HeightMm = 15 };
            Check(ReferenceEquals(known.GetSpec(), LabelSpec.Label40x15), "template known spec instance", known.GetSpec().Name);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            try { if (File.Exists(exportPath)) File.Delete(exportPath); } catch { }
        }
    }

    /// <summary>.zpl 模版：内嵌信息可还原、外部 ZPL 只能直发、导入导出改名。</summary>
    private static void TestZplTemplates()
    {
        string dir = Path.Combine(Path.GetTempPath(), "EasyLabel-zpl-" + Guid.NewGuid().ToString("N"));
        string externalPath = Path.Combine(Path.GetTempPath(), "EasyLabel-ext-" + Guid.NewGuid().ToString("N") +
                                           ZplTemplateFile.Extension);
        string exportPath = Path.Combine(Path.GetTempPath(), "EasyLabel-zpl-export-" + Guid.NewGuid().ToString("N") +
                                         ZplTemplateFile.Extension);
        try
        {
            var store = new TemplateStore(dir);
            LabelSpec spec = LabelSpec.CreateCustom(50, 30);
            var content = new LabelContent
            {
                Text = "ZPL 往返",
                ShowBarcode = true,
                BarcodeType = BarcodeType.Code128,
                BarcodeValue = "Z-2026-001",
                UseTextForBarcode = false,
                ShowQr = true,
                QrValue = "https://example.com/zpl",
                UseTextForQr = false
            };
            var options = new RenderOptions
            {
                Dpi = 300,
                LayoutMode = LayoutMode.All,
                BarcodeType = BarcodeType.Code128,
                QrEcc = QrEcc.Q,
                TextAlign = TextAlign.Left,
                MarginLeftMm = 2.4,
                MarginTopMm = 1.8,
                FontSizeMm = 2.5,
                Bold = true,
                BarcodeHeightPercent = 110,
                QrSizePercent = 95
            };
            LabelTemplate template = LabelTemplate.Capture("ZPL 往返 · 50×30", spec, options, content, 4);
            template.Normalize();

            using (RenderedLabel rendered = LabelRenderer.Render(spec, content, options))
            {
                string zpl = ZplBuilder.BuildLabel(spec, rendered, new PrintOptions(), "EasyLabel 50x30", 4);
                Check(zpl.StartsWith("^XA", StringComparison.Ordinal), "zpl body starts with ^XA", "");
                Check(zpl.IndexOf("EasyLabel-Template", StringComparison.Ordinal) < 0,
                    "zpl body has no metadata", "");

                string embedded = ZplTemplateFile.Embed(template, zpl);
                Check(embedded.IndexOf("^FX EasyLabel-Template v1", StringComparison.Ordinal) >= 0,
                    "zpl metadata marker", "");
                Check(CountOf(embedded, "^XA") == 1, "zpl metadata keeps one format", "");
                Check(embedded.IndexOf("^GFA,", StringComparison.Ordinal) >= 0, "zpl keeps graphic", "");
                Check(ZplTemplateFile.LooksLikeZpl(embedded), "zpl still printable", "");
                Check(ZplTemplateFile.StripMetadata(embedded).IndexOf("^PW", StringComparison.Ordinal) >= 0,
                    "zpl strip keeps commands", "");

                LabelTemplate parsed;
                bool read = ZplTemplateFile.TryReadTemplate(embedded, out parsed);
                Check(read && parsed != null, "zpl metadata readable", "");
                if (parsed != null)
                {
                    Check(parsed.Name == "ZPL 往返 · 50×30", "zpl metadata name", parsed.Name);
                    Check(Math.Abs(parsed.WidthMm - 50) < 0.001 && Math.Abs(parsed.HeightMm - 30) < 0.001,
                        "zpl metadata size", parsed.WidthMm + "x" + parsed.HeightMm);
                    Check(parsed.LayoutMode == LayoutMode.All && parsed.BarcodeType == BarcodeType.Code128 &&
                          parsed.QrEcc == QrEcc.Q && parsed.TextAlign == TextAlign.Left,
                        "zpl metadata layout", parsed.LayoutModeName);
                    Check(parsed.Bold && Math.Abs(parsed.FontSizeMm - 2.5) < 0.001 &&
                          Math.Abs(parsed.MarginLeftMm - 2.4) < 0.001,
                        "zpl metadata font/margin", parsed.FontFamily);
                    Check(parsed.BarcodeHeightPercent == 110 && parsed.QrSizePercent == 95,
                        "zpl metadata scale", "");
                    Check(parsed.Copies == 4 && parsed.BarcodeValue == "Z-2026-001" &&
                          parsed.QrValue == "https://example.com/zpl",
                        "zpl metadata content", parsed.BarcodeValue);
                    Check(parsed.Text == "ZPL 往返", "zpl metadata text", parsed.Text);
                }

                ZplSummary summary = ZplTemplateFile.Inspect(embedded);
                Check(summary.WidthDots == spec.WidthDots(300) && summary.HeightDots == spec.HeightDots(300),
                    "zpl inspect size", summary.SizeText);
                Check(summary.Copies == 4 && summary.HasGraphic && summary.HasEmbeddedTemplate,
                    "zpl inspect flags", summary.ByteText);

                // 保存成 .zpl 模版：列表能读到，且是可编辑模版而不是纯指令
                string path = store.SaveZpl(template, zpl);
                Check(path.EndsWith(TemplateStore.ZplExtension, StringComparison.OrdinalIgnoreCase),
                    "zpl template extension", Path.GetFileName(path));
                Check(File.Exists(path), "zpl template saved", path);
                Check(store.List().Count == 1, "zpl template listed", store.List().Count.ToString());

                LabelTemplate loaded = store.Load(path);
                Check(loaded.IsZplFile && !loaded.IsPrintableOnly, "zpl template editable", "");
                Check(loaded.Name == "ZPL 往返 · 50×30", "zpl template name", loaded.Name);
                Check(Math.Abs(loaded.WidthMm - 50) < 0.001 && loaded.Copies == 4,
                    "zpl template fields", loaded.SizeText);
                Check(loaded.LayoutPlan == null && loaded.Text == "ZPL 往返", "zpl template content", "");
                Check(!string.IsNullOrEmpty(loaded.RawZpl) && loaded.RawZpl.StartsWith("^XA", StringComparison.Ordinal),
                    "zpl template keeps raw", "");

                // 覆盖保存不应该产生第二份
                store.SaveZpl(loaded, zpl);
                Check(store.List().Count == 1, "zpl template overwrite", store.List().Count.ToString());

                // 改名后文件里的名字也要跟着变，否则下次加载显示旧名
                LabelTemplate renameTarget = store.Load(path);
                string renamed = store.Rename(renameTarget, "改名后的 ZPL");
                Check(renamed.EndsWith(TemplateStore.ZplExtension, StringComparison.OrdinalIgnoreCase) &&
                      !File.Exists(path), "zpl rename moves file", Path.GetFileName(renamed));
                Check(store.Load(renamed).Name == "改名后的 ZPL", "zpl rename updates metadata",
                    store.Load(renamed).Name);
                Check(store.List().Count == 1, "zpl rename keeps count", store.List().Count.ToString());

                // 导出：内容仍是完整 ZPL
                store.Export(store.Load(renamed), exportPath);
                Check(File.Exists(exportPath), "zpl export exists", exportPath);
                Check(ZplTemplateFile.LooksLikeZpl(ZplTemplateFile.ReadText(exportPath)),
                    "zpl export printable", "");
            }

            // 外部 ZPL：没有内嵌信息，只能直发
            File.WriteAllText(externalPath, "^XA\r\n^PW406\r\n^LL203\r\n^FO0,0^GB406,203,2^FS\r\n^XZ\r\n",
                System.Text.Encoding.ASCII);
            LabelTemplate raw = store.Load(externalPath);
            Check(raw.IsZplFile && raw.IsPrintableOnly, "external zpl is printable only", raw.FileTypeName);
            Check(raw.ZplWidthDots == 406 && raw.ZplHeightDots == 203 && raw.ZplCopies == 1,
                "external zpl inspect", raw.SizeText);
            Check(raw.Name == Path.GetFileNameWithoutExtension(externalPath), "external zpl name", raw.Name);
            LabelTemplate unknown;
            Check(!ZplTemplateFile.TryReadTemplate(raw.RawZpl, out unknown), "external zpl no metadata", "");

            // 导入外部 .zpl：进库后仍是 .zpl
            LabelTemplate imported = store.Import(externalPath);
            Check(imported.IsZplFile && imported.IsPrintableOnly, "external zpl imported", imported.Name);
            Check(store.List().Count == 2, "zpl store has two", store.List().Count.ToString());

            // 不是 ZPL 的文件：列表跳过，直接读取报错
            string bad = Path.Combine(dir, "坏文件" + TemplateStore.ZplExtension);
            File.WriteAllText(bad, "这不是 ZPL");
            Check(store.List().Count == 2, "zpl list skips broken", store.List().Count.ToString());
            bool threw = false;
            try { store.Load(bad); }
            catch (InvalidDataException) { threw = true; }
            catch (Exception) { threw = true; }
            Check(threw, "zpl load broken throws", "");

            // .elbl 与 .zpl 互不干扰：同名不同扩展名可以共存
            LabelTemplate plain = template.Clone();
            plain.Name = "同名共存";
            store.Save(plain);
            LabelTemplate zplSame = template.Clone();
            zplSame.Name = "同名共存";
            using (RenderedLabel rendered = LabelRenderer.Render(spec, content, options))
            {
                store.SaveZpl(zplSame, ZplBuilder.BuildLabel(spec, rendered, new PrintOptions(), "EasyLabel", 1));
            }
            Check(File.Exists(store.PathFor("同名共存", false)) && File.Exists(store.PathFor("同名共存", true)),
                "elbl and zpl coexist", "");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            try { if (File.Exists(externalPath)) File.Delete(externalPath); } catch { }
            try { if (File.Exists(exportPath)) File.Delete(exportPath); } catch { }
        }
    }

    private static bool SameRect(RectangleF a, RectangleF b, float tolerance)    {
        return Math.Abs(a.Left - b.Left) <= tolerance && Math.Abs(a.Top - b.Top) <= tolerance &&
               Math.Abs(a.Right - b.Right) <= tolerance && Math.Abs(a.Bottom - b.Bottom) <= tolerance;
    }

    private static string Fmt(RectangleF r)
    {
        return "(" + r.Left.ToString("0.0") + "," + r.Top.ToString("0.0") + "," +
               r.Width.ToString("0.0") + "x" + r.Height.ToString("0.0") + ")";
    }

    private static int CountOf(string text, string token)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(token)) return 0;
        int count = 0, index = 0;
        while ((index = text.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += token.Length;
        }
        return count;
    }

    /// <summary>
    /// “导入并打印”链路：份数改写（覆盖已有 ^PQ、多段作业、带参数）/ 从任意路径读 .elbl 与 .zpl。
    /// 界面部分（预览、按钮）由人工验证，这里只覆盖能被断言的核心行为。
    /// </summary>
    private static void TestImportPrint()
    {
        string dir = Path.Combine(Path.GetTempPath(), "EasyLabel-import-" + Guid.NewGuid().ToString("N"));
        string elblPath = Path.Combine(Path.GetTempPath(), "EasyLabel-import-" + Guid.NewGuid().ToString("N") + TemplateStore.Extension);
        string zplPath = Path.Combine(Path.GetTempPath(), "EasyLabel-import-" + Guid.NewGuid().ToString("N") + TemplateStore.ZplExtension);
        try
        {
            var content = new LabelContent { Text = "IMPORT", ShowBarcode = false, ShowQr = false };
            var options = new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextOnly };
            using (RenderedLabel rendered = LabelRenderer.Render(LabelSpec.Label40x15, content, options))
            {
                string single = ZplBuilder.BuildLabel(LabelSpec.Label40x15, rendered, new PrintOptions(), "import", 1);
                string three = ZplBuilder.OverrideCopies(single, 3);
                Check(CountOf(three, "^PQ3\r\n") == 1, "override inserts pq", CountOf(three, "^PQ3").ToString());
                Check(CountOf(three, "^XA") == 1 && CountOf(three, "^XZ") == 1, "override keeps one format", "");
                Check(three.Length == single.Length + 6, "override only adds command", (three.Length - single.Length).ToString());

                string five = ZplBuilder.BuildLabel(LabelSpec.Label40x15, rendered, new PrintOptions(), "import", 5);
                string two = ZplBuilder.OverrideCopies(five, 2);
                Check(CountOf(two, "^PQ") == 1 && two.IndexOf("^PQ2\r\n", StringComparison.Ordinal) >= 0,
                    "override replaces pq", two.IndexOf("^PQ2\r\n", StringComparison.Ordinal).ToString());
                Check(two.IndexOf("^PQ5", StringComparison.Ordinal) < 0, "override drops old pq", "");

                string multi = single + single;
                Check(CountOf(ZplBuilder.OverrideCopies(multi, 4), "^PQ4\r\n") == 2, "override per format", "");
            }

            // 带参数的 ^PQ（^PQ3,0,1,Y）只改份数，后面的参数必须留着。
            string withArgs = ZplBuilder.OverrideCopies("^XA\r\n^PQ3,0,1,Y\r\n^XZ\r\n", 7);
            Check(withArgs.IndexOf("^PQ7,0,1,Y", StringComparison.Ordinal) >= 0, "override keeps pq params", withArgs.Replace("\r\n", "|"));

            // ---- 从任意路径读 .elbl：导入打印就是拿外部路径直接 Load ----
            var store = new TemplateStore(dir);
            LabelSpec spec = LabelSpec.CreateCustom(50, 25);
            var elblContent = new LabelContent
            {
                Text = "导入测试",
                ShowBarcode = true,
                BarcodeType = BarcodeType.Code128,
                BarcodeValue = "IMP-1",
                UseTextForBarcode = false
            };
            var elblOptions = new RenderOptions
            {
                Dpi = 203,
                LayoutMode = LayoutMode.TextBarcode,
                BarcodeType = BarcodeType.Code128,
                FontSizeMm = 2.6,
                TextAlign = TextAlign.Center
            };
            LabelTemplate template = LabelTemplate.Capture("导入测试", spec, elblOptions, elblContent, 2);
            string savedPath = store.Save(template);
            File.Copy(savedPath, elblPath, true);

            LabelTemplate loadedElbl = new TemplateStore(Path.Combine(dir, "elsewhere")).Load(elblPath);
            Check(loadedElbl != null && !loadedElbl.IsPrintableOnly, "import elbl loads template", elblPath);
            Check(loadedElbl.Text == "导入测试", "import elbl text", loadedElbl.Text);
            Check(loadedElbl.Copies == 2, "import elbl copies", loadedElbl.Copies.ToString());
            Check(Math.Abs(loadedElbl.GetSpec().WidthMm - 50) < 0.001 && Math.Abs(loadedElbl.GetSpec().HeightMm - 25) < 0.001,
                "import elbl size", loadedElbl.GetSpec().WidthMm + "x" + loadedElbl.GetSpec().HeightMm);

            // ---- 从任意路径读外部 .zpl：只能直发，份数按 ^PQ 识别 ----
            string rawZpl;
            using (RenderedLabel rendered = LabelRenderer.Render(spec, elblContent, elblOptions))
            {
                rawZpl = ZplBuilder.BuildLabel(spec, rendered, new PrintOptions(), "external", 3);
            }
            File.WriteAllText(zplPath, rawZpl, System.Text.Encoding.ASCII);

            LabelTemplate loadedZpl = new TemplateStore(Path.Combine(dir, "elsewhere2")).Load(zplPath);
            Check(loadedZpl.IsPrintableOnly, "import zpl printable only", "");
            Check(loadedZpl.ZplCopies == 3, "import zpl copies", loadedZpl.ZplCopies.ToString());
            Check(loadedZpl.RawZpl == rawZpl, "import zpl keeps raw text", "");
            Check(ZplTemplateFile.Inspect(loadedZpl.RawZpl).WidthDots > 0, "import zpl size readable", "");

            // 打印前会剥掉内嵌注释再改份数，这两步叠起来不能破坏指令。
            string printReady = ZplBuilder.OverrideCopies(ZplTemplateFile.StripMetadata(loadedZpl.RawZpl), 1);
            Check(printReady.IndexOf("^GFA,", StringComparison.Ordinal) >= 0 && CountOf(printReady, "^XA") == 1,
                "import print zpl intact", "");
            Check(printReady.IndexOf("^PQ3", StringComparison.Ordinal) < 0 && CountOf(printReady, "^PQ1") == 1,
                "import print zpl copies", CountOf(printReady, "^PQ").ToString());
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            try { if (File.Exists(elblPath)) File.Delete(elblPath); } catch { }
            try { if (File.Exists(zplPath)) File.Delete(zplPath); } catch { }
        }
    }

    private static void TestExcelImport()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples", "sample-data.xlsx");
        if (!File.Exists(path))
        {
            Check(false, "excel sample exists", path);
            return;
        }
        try
        {
            WorkbookData wb = ExcelImporter.LoadWorkbook(path);
            Check(wb.Sheets.Count > 0, "excel sheets", wb.Sheets.Count.ToString());
            SheetData sheet = wb.Sheets[0];
            Check(sheet.Rows.Count == 4, "excel rows", sheet.Rows.Count.ToString());
            Check(sheet.Rows[1][0] == "产品A", "excel chinese", sheet.Rows[1][0]);
            int textCol, barcodeCol, qrCol;
            ExcelImporter.SuggestMapping(sheet, true, out textCol, out barcodeCol, out qrCol);
            Check(textCol == 0 && barcodeCol == 1 && qrCol == 2, "excel mapping", textCol + "," + barcodeCol + "," + qrCol);
        }
        catch (Exception ex)
        {
            Check(false, "excel import", ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static void TestCsvImport()
    {
        string path = Path.Combine(_outDir, "sample.csv");
        File.WriteAllText(path, "文本,条码,二维码\r\n产品C,C-001,https://example.com/C\r\n", new System.Text.UTF8Encoding(true));
        try
        {
            WorkbookData wb = ExcelImporter.LoadWorkbook(path);
            SheetData sheet = wb.Sheets[0];
            Check(sheet.Rows.Count == 2 && sheet.Rows[1][1] == "C-001", "csv import", sheet.Rows.Count.ToString());
        }
        catch (Exception ex)
        {
            Check(false, "csv import", ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static void TestZpl()
    {
        var content = new LabelContent { Text = "ZPL TEST", ShowBarcode = false, ShowQr = false };
        var options = new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextOnly };
        using (RenderedLabel rendered = LabelRenderer.Render(LabelSpec.Label40x15, content, options))
        {
            string zpl = ZplBuilder.BuildLabel(LabelSpec.Label40x15, rendered, new PrintOptions(), "test");
            Check(zpl.StartsWith("^XA\r\n") && zpl.EndsWith("^XZ\r\n"), "zpl wrapper", "");
            Check(zpl.Contains("^PW320\r\n") && zpl.Contains("^LL120\r\n"), "zpl dimensions", "");
            Check(zpl.Contains("^GFA,4800,4800,40,"), "zpl gfa header", "");
            Check(zpl.Length > 9600, "zpl hex length", zpl.Length.ToString());
            File.WriteAllText(Path.Combine(_outDir, "sample-40x15.zpl"), zpl, System.Text.Encoding.ASCII);
        }
    }

    private static void TestTestPage()
    {
        try
        {
            using (RenderedLabel rendered = LabelRenderer.RenderTestPage(LabelSpec.Label40x15,
                new RenderOptions { Dpi = 203 }, "Test Printer"))
            {
                rendered.Bitmap.Save(Path.Combine(_outDir, "test-page-40x15.png"), ImageFormat.Png);
                Check(rendered.WidthDots == 320 && rendered.HeightDots == 120, "test page 40x15", rendered.WidthDots + "x" + rendered.HeightDots);
            }
            using (RenderedLabel rendered = LabelRenderer.RenderTestPage(LabelSpec.Label30x25,
                new RenderOptions { Dpi = 203 }, "Test Printer"))
            {
                rendered.Bitmap.Save(Path.Combine(_outDir, "test-page-30x25.png"), ImageFormat.Png);
                Check(rendered.WidthDots == 240 && rendered.HeightDots == 200, "test page 30x25", rendered.WidthDots + "x" + rendered.HeightDots);
            }
        }
        catch (Exception ex)
        {
            Check(false, "test page render", ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static void TestValidation()
    {
        var longBarcode = new LabelContent
        {
            Text = "x",
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = new string('9', 80)
        };
        var options = new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextBarcode };
        ValidationResult barcodeResult = LabelRenderer.Validate(LabelSpec.Label40x15, longBarcode, options);
        Check(!barcodeResult.IsValid, "long barcode rejected", barcodeResult.ErrorText);

        var longText = new LabelContent
        {
            Text = new string('中', 500)
        };
        ValidationResult textResult = LabelRenderer.Validate(LabelSpec.Label40x15, longText,
            new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextOnly });
        Check(!textResult.IsValid, "long text rejected", textResult.ErrorText);

        var invalidCode = LabelContentForBarcode("中文");
        ValidationResult codeResult = LabelRenderer.Validate(LabelSpec.Label40x15, invalidCode,
            new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.BarcodeOnly });
        Check(!codeResult.IsValid, "chinese in 1D rejected", codeResult.ErrorText);
    }

    private static LabelContent LabelContentForBarcode(string value)
    {
        return new LabelContent
        {
            ShowBarcode = true,
            BarcodeType = BarcodeType.Code128,
            BarcodeValue = value
        };
    }

    private static void TestFontSize()
    {
        var content = new LabelContent { Text = "测试" };
        using (RenderedLabel auto = LabelRenderer.Render(LabelSpec.Label40x15, content,
            new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextOnly }))
        {
            Check(auto.Info.Contains("6.5 mm"), "auto text size", auto.Info);
        }
        using (RenderedLabel large = LabelRenderer.Render(LabelSpec.Label40x15, content,
            new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextOnly, FontSizeMm = 7.0 }))
        {
            Check(large.Info.Contains("7.0 mm"), "explicit 7mm text", large.Info);
            Check(large.Warnings.Count == 0, "7mm no warning", string.Join("；", large.Warnings.ToArray()));
        }

        var barcodeContent = new LabelContent
        {
            Text = "产品A",
            ShowBarcode = true,
            BarcodeValue = "A-2026-001"
        };
        ValidationResult tooLarge = LabelRenderer.Validate(LabelSpec.Label40x15, barcodeContent,
            new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextBarcode, FontSizeMm = 6.0 });
        Check(tooLarge.Warnings.Any(w => w.Contains("自动缩小")), "font capped warning", tooLarge.WarningText);
    }

    private static void TestUpdates()
    {
        Check(UpdateService.CompareVersions("1.6.0", "1.5.1") > 0, "更新：1.6.0 比 1.5.1 新", "");
        Check(UpdateService.CompareVersions("v1.6.0", "1.6.0") == 0, "更新：v 前缀不影响比较", "");
        Check(UpdateService.CompareVersions("1.6", "1.6.0") == 0, "更新：1.6 与 1.6.0 等价", "");
        Check(UpdateService.CompareVersions("1.10.0", "1.9.9") > 0, "更新：按数字段比较而非字符串", "");
        Check(UpdateService.CompareVersions("1.6.0-beta", "1.6.0") < 0, "更新：预发布版低于正式版", "");
        Check(UpdateService.CompareVersions("1.5.1", "1.6.0") < 0, "更新：旧版本判定为不更新", "");
        Check(UpdateService.CompareVersions("1.6.0+build5", "1.6.0") == 0,
            "更新：构建元数据不影响版本比较", UpdateService.CompareVersions("1.6.0+build5", "1.6.0").ToString());

        const string manifest = @"{
  ""version"": ""1.6.0"",
  ""releaseDate"": ""2026-10-28"",
  ""url"": ""https://example.com/EasyLabel-1.6.0-update.zip"",
  ""sha256"": ""ABCDEF0123"",
  ""size"": 12345678,
  ""notes"": ""第一行\n第二行""
}";
        string error;
        UpdateInfo info = UpdateService.ParseManifest(manifest, out error);
        Check(info != null, "更新：解析自建 update.json", error ?? "");
        Check(info != null && info.Version == "1.6.0", "更新：清单版本号", info == null ? "" : info.Version);
        Check(info != null && info.Size == 12345678, "更新：清单包大小", info == null ? "" : info.Size.ToString());
        Check(info != null && info.Sha256 == "ABCDEF0123", "更新：清单校验值", info == null ? "" : info.Sha256);
        Check(info != null && info.Notes.Contains("第二行"), "更新：清单更新说明", "");

        const string github = @"{
  ""tag_name"": ""v2.0.0"",
  ""body"": ""GitHub 发布说明"",
  ""published_at"": ""2026-12-01T08:00:00Z"",
  ""assets"": [
    { ""name"": ""EasyLabel-2.0.0-win64.zip"", ""browser_download_url"": ""https://example.com/portable.zip"", ""size"": 100 },
    { ""name"": ""EasyLabel-2.0.0-update.zip"", ""browser_download_url"": ""https://example.com/update.zip"", ""size"": 90 }
  ]
}";
        UpdateInfo release = UpdateService.ParseManifest(github, out error);
        Check(release != null && release.Version == "2.0.0", "更新：解析 GitHub Releases",
            release == null ? error : release.Version);
        Check(release != null && release.DownloadUrl.EndsWith("update.zip"),
            "更新：GitHub 优先选 update 包", release == null ? "" : release.DownloadUrl);

        UpdateInfo broken = UpdateService.ParseManifest("not a json", out error);
        Check(broken == null && !string.IsNullOrEmpty(error), "更新：非法清单被拒绝", error);
        UpdateInfo empty = UpdateService.ParseManifest("{\"notes\":\"no version\"}", out error);
        Check(empty == null && !string.IsNullOrEmpty(error), "更新：缺版本号的清单被拒绝", error);

        Check(UpdateService.ResolveFeedUrl("") == UpdateService.DefaultFeedUrl, "更新：空地址回落到默认清单", "");
        Check(UpdateService.ResolveFeedUrl(" http://intranet/update.json ") == "http://intranet/update.json",
            "更新：自定义地址去空格", "");

        // 默认地址直接指向 GitHub 的 Release（不再依赖仓库里的 update.json）
        Check(UpdateService.DefaultFeedUrl.EndsWith("/releases/latest"),
            "更新：默认地址为 GitHub Release", UpdateService.DefaultFeedUrl);

        // 粘贴 GitHub 页面地址时自动换算成 API
        Check(UpdateService.ResolveFeedUrl("https://github.com/yuguod/EasyLabel") ==
              "https://api.github.com/repos/yuguod/EasyLabel/releases/latest",
            "更新：仓库主页换算为最新 Release", UpdateService.ResolveFeedUrl("https://github.com/yuguod/EasyLabel"));
        Check(UpdateService.ResolveFeedUrl("https://github.com/yuguod/EasyLabel/releases") ==
              "https://api.github.com/repos/yuguod/EasyLabel/releases/latest",
            "更新：发布页换算为最新 Release", UpdateService.ResolveFeedUrl("https://github.com/yuguod/EasyLabel/releases"));
        Check(UpdateService.ResolveFeedUrl("https://github.com/yuguod/EasyLabel/releases/tag/v1.6.0") ==
              "https://api.github.com/repos/yuguod/EasyLabel/releases/tags/v1.6.0",
            "更新：指定 Release 页面换算为对应版本", UpdateService.ResolveFeedUrl("https://github.com/yuguod/EasyLabel/releases/tag/v1.6.0"));
        Check(UpdateService.ResolveFeedUrl("github.com/yuguod/EasyLabel") ==
              "https://api.github.com/repos/yuguod/EasyLabel/releases/latest",
            "更新：省略协议的地址也能识别", UpdateService.ResolveFeedUrl("github.com/yuguod/EasyLabel"));
        Check(UpdateService.ResolveFeedUrl("https://api.github.com/repos/yuguod/EasyLabel/releases/latest") ==
              "https://api.github.com/repos/yuguod/EasyLabel/releases/latest",
            "更新：API 地址原样使用", "");
        Check(UpdateService.ResolveFeedUrl("https://intranet.local/feed.json") == "https://intranet.local/feed.json",
            "更新：内网清单原样使用", "");

        // 附件自带 digest 时直接作为校验值，大小取附件大小
        const string digestRelease = @"{
  ""tag_name"": ""v3.0.0"",
  ""body"": ""没有哈希的说明"",
  ""assets"": [
    { ""name"": ""EasyLabel-3.0.0-update.zip"", ""browser_download_url"": ""https://example.com/u.zip"",
      ""size"": 4242,
      ""digest"": ""sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"" }
  ]
}";
        UpdateInfo digest = UpdateService.ParseManifest(digestRelease, out error);
        Check(digest != null && digest.Size == 4242, "更新：GitHub 附件大小", digest == null ? "" : digest.Size.ToString());
        Check(digest != null && digest.Sha256.Length == 64, "更新：GitHub 附件 digest 作为校验值",
            digest == null ? "" : digest.Sha256);

        // 没有 digest 时从发布说明里取 SHA-256（publish.ps1 会把哈希写进正文）
        const string bodyHash = @"{ ""tag_name"": ""v3.1.0"",
  ""body"": ""说明\n\n`EasyLabel-3.1.0-update.zip` 的 SHA-256：`bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb`"",
  ""assets"": [ { ""name"": ""EasyLabel-3.1.0-update.zip"", ""browser_download_url"": ""https://example.com/u.zip"", ""size"": 10 } ] }";
        UpdateInfo fromBody = UpdateService.ParseManifest(bodyHash, out error);
        Check(fromBody != null && fromBody.Sha256 == new string('b', 64),
            "更新：发布说明里的 SHA-256 被采用", fromBody == null ? error : fromBody.Sha256);

        TestUpdateStaging();
        TestUpdateNetworkFallback();
        TestTpcl();
    }

    private static RenderedLabel MakeTpclLabel(int width, int height, int offsetX, int offsetY)
    {
        int stride = (width + 7) / 8;
        var packed = new byte[stride * height];
        for (int i = 0; i < packed.Length; i++) packed[i] = (byte)(i % 2 == 0 ? 0xFF : 0x00);
        return new RenderedLabel(null, packed, stride, width, height, LabelSpec.Label40x15, 300,
            LayoutMode.TextOnly, new List<string>(), "", offsetX, offsetY);
    }

    private static string Head(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string head = text.Length > 48 ? text.Substring(0, 48) : text;
        return head.Replace("\u001B", "<ESC>").Replace("\u000A", "<LF>").Replace("\u0000", "<NUL>");
    }

    private static byte[] AsciiBytes(string text)
    {
        return System.Text.Encoding.ASCII.GetBytes(text);
    }

    private static int IndexOfBytes(byte[] data, byte[] pattern)
    {
        if (data == null || pattern == null || pattern.Length == 0) return -1;
        for (int i = 0; i + pattern.Length <= data.Length; i++)
        {
            bool hit = true;
            for (int j = 0; j < pattern.Length; j++)
            {
                if (data[i + j] != pattern[j]) { hit = false; break; }
            }
            if (hit) return i;
        }
        return -1;
    }

    private static bool ContainsBytes(byte[] data, byte[] pattern)
    {
        return IndexOfBytes(data, pattern) >= 0;
    }

    /// <summary>东芝（TPCL）：命令结构、位图方向变换、语言与机型识别。</summary>
    private static void TestTpcl()
    {
        var print = new PrintOptions { Dpi = 300, Speed = 4, MediaType = MediaType.Gap };
        RenderedLabel label = MakeTpclLabel(16, 2, 0, 0);
        byte[] job = TpclBuilder.BuildLabel(LabelSpec.Label40x15, label, print, "tpcl", 3, true, ToshibaImageMode.Normal, 2.0);
        string text = System.Text.Encoding.ASCII.GetString(job);

        // [ESC]D：节距=15+2=17.0mm(0170)，有效印宽 40mm(0400)，有效印长 15mm(0150)
        Check(text.StartsWith("\u001BD0170,0400,0150\u000A\u0000\u001BC\u000A\u0000", StringComparison.Ordinal),
            "TPCL：先发标签尺寸 [ESC]D，间隙 2mm 计入走纸节距", Head(text));
        Check(text.StartsWith("\u001BC\u000A\u0000", StringComparison.Ordinal) == false, "TPCL：清缓冲不再排在最前", "");
        Check(ContainsBytes(job, AsciiBytes("\u001BSG;0000D,0000D,0016,0002,1,")),
            "TPCL：图形命令坐标/宽/高度补足 4 位/Hex 模式", Head(text));
        Check(ContainsBytes(job, new byte[] { 0xFF, 0x00, 0xFF, 0x00, 0x0A, 0x00 }),
            "TPCL：图形数据是原始二进制字节（不是 ASCII 十六进制）", "");
        Check(text.IndexOf("FF00FF00", StringComparison.Ordinal) < 0, "TPCL：不再输出 ASCII 十六进制文本", "");
        Check(text.Contains("\u001BXS;I,0003,0002C4200"), "TPCL：发行命令份数/间隙纸/速度/碳带", Head(text));
        Check(text.EndsWith("\u000A\u0000", StringComparison.Ordinal), "TPCL：以 LF NUL 结尾", "");
        Check(text.IndexOf("^XA", StringComparison.Ordinal) < 0, "TPCL：不混入 ZPL 指令", "");

        // 3 位高度（177 点）必须补成 "0177"：位数不对打印机直接报命令错误（ERROR 灯亮）
        byte[] tall = TpclBuilder.BuildLabel(LabelSpec.Label40x15, MakeTpclLabel(16, 177, 0, 0),
            print, "", 1, true, ToshibaImageMode.Normal, 2.0);
        byte[] tallHeader = AsciiBytes("\u001BSG;0000D,0000D,0016,0177,1,");
        int tallAt = IndexOfBytes(tall, tallHeader);
        Check(tallAt >= 0, "TPCL：三位高度补零到 4 位（0177）", "");
        // 数据长度 = ceil(16/8) × 177 = 354 字节，后接 LF NUL 与 XS 命令
        int xsAt = IndexOfBytes(tall, AsciiBytes("\u001BXS;"));
        Check(tallAt >= 0 && xsAt > tallAt && xsAt - (tallAt + tallHeader.Length) == 354 + 2,
            "TPCL：图形数据长度 = ceil(宽/8)×高（字节数不翻倍）",
            tallAt < 0 || xsAt < 0 ? "" : (xsAt - tallAt - tallHeader.Length).ToString());

        // 超过 9999 点的高度写成 5 位
        byte[] huge = TpclBuilder.BuildLabel(LabelSpec.Label40x15, MakeTpclLabel(16, 12000, 0, 0),
            print, "", 1, true, ToshibaImageMode.Normal, 2.0);
        Check(ContainsBytes(huge, AsciiBytes("\u001BSG;0000D,0000D,0016,12000,1,")),
            "TPCL：五位高度保持 5 位", "");

        // 连续纸 + 热敏：传感器 0、碳带 0
        var continuous = new PrintOptions { Dpi = 300, Speed = 4, MediaType = MediaType.Continuous };
        string passive = System.Text.Encoding.ASCII.GetString(
            TpclBuilder.BuildLabel(LabelSpec.Label40x15, label, continuous, "", 1, false, ToshibaImageMode.Normal, 2.0));
        Check(passive.StartsWith("\u001BD0150,0400,0150\u000A\u0000", StringComparison.Ordinal),
            "TPCL：连续纸不计间隙（节距=标签高度）", Head(passive));
        Check(passive.Contains("\u001BXS;I,0001,0000C4000"), "TPCL：连续纸无传感器且无碳带", Head(passive));

        // 标签尺寸各字段：宽固定 4 位；节距/长度 4 位；0.1 mm 定点
        string custom = System.Text.Encoding.ASCII.GetString(
            TpclBuilder.BuildLabel(LabelSpec.Label30x25, label, print, "", 1, true, ToshibaImageMode.Normal, 2.0));
        Check(custom.StartsWith("\u001BD0270,0300,0250\u000A\u0000", StringComparison.Ordinal),
            "TPCL：30×25 标签 + 2mm 间隙 → 节距 27.0/宽 30.0/长 25.0", Head(custom));

        // 异常间隙：负数按 0，超过 20mm 夹到 20mm
        string negativeGap = System.Text.Encoding.ASCII.GetString(
            TpclBuilder.BuildLabel(LabelSpec.Label40x15, label, print, "", 1, true, ToshibaImageMode.Normal, -5));
        Check(negativeGap.StartsWith("\u001BD0150,0400,0150", StringComparison.Ordinal), "TPCL：负间隙按 0", Head(negativeGap));
        string hugeGap = System.Text.Encoding.ASCII.GetString(
            TpclBuilder.BuildLabel(LabelSpec.Label40x15, label, print, "", 1, true, ToshibaImageMode.Normal, 50));
        Check(hugeGap.StartsWith("\u001BD0350,0400,0150", StringComparison.Ordinal), "TPCL：间隙上限 20mm", Head(hugeGap));

        // 偏移：正数写成点坐标，负数按 0（TPCL 的坐标不接受负数）
        string shifted = System.Text.Encoding.ASCII.GetString(
            TpclBuilder.BuildLabel(LabelSpec.Label40x15, MakeTpclLabel(16, 2, 10, 5), print, "", 1, true, ToshibaImageMode.Normal, 2.0));
        Check(shifted.Contains("\u001BSG;0010D,0005D,"), "TPCL：正偏移写成点坐标", Head(shifted));
        string negative = System.Text.Encoding.ASCII.GetString(
            TpclBuilder.BuildLabel(LabelSpec.Label40x15, MakeTpclLabel(16, 2, -7, -3), print, "", 1, true, ToshibaImageMode.Normal, 2.0));
        Check(negative.Contains("\u001BSG;0000D,0000D,"), "TPCL：负偏移按 0 处理", Head(negative));

        // 份数上限
        string many = System.Text.Encoding.ASCII.GetString(
            TpclBuilder.BuildLabel(LabelSpec.Label40x15, label, print, "", 12000, true, ToshibaImageMode.Normal, 2.0));
        Check(many.Contains("\u001BXS;I,9999,"), "TPCL：份数超过 9999 时截断", "");

        // 方向变换：宽 4 点、高 2 行，行尾有 4 位 padding
        var bits = new byte[] { 0xF0, 0x30 };
        byte[] flipped = TpclBuilder.Transform(bits, 1, 4, 2, ToshibaImageMode.FlipVertical);
        Check(flipped[0] == 0x30 && flipped[1] == 0xF0, "TPCL：上下翻转只反行序", flipped[0].ToString("X2") + flipped[1].ToString("X2"));
        byte[] rotated = TpclBuilder.Transform(bits, 1, 4, 2, ToshibaImageMode.Rotate180);
        Check(rotated[0] == 0xC0 && rotated[1] == 0xF0, "TPCL：旋转 180° 且 padding 位对齐", rotated[0].ToString("X2") + rotated[1].ToString("X2"));
        byte[] untouched = TpclBuilder.Transform(bits, 1, 4, 2, ToshibaImageMode.Normal);
        Check(ReferenceEquals(untouched, bits), "TPCL：正常方向不改点阵", "");

        // 语言/机型识别
        var toshiba = new AppSettings { PrinterName = "TOSHIBA B-462-TS22-CN-R", Language = PrinterLanguage.Auto };
        Check(toshiba.ResolvePrinterLanguage() == PrinterLanguage.Tpcl, "打印语言：东芝队列自动识别为 TPCL", toshiba.PrinterName);
        toshiba.Language = PrinterLanguage.Zpl;
        Check(toshiba.ResolvePrinterLanguage() == PrinterLanguage.Zpl, "打印语言：手动指定优先于自动识别", "");
        toshiba.Language = PrinterLanguage.Auto;

        byte[] built = LabelJobBuilder.Build(LabelSpec.Label40x15, label, print, "", 1, toshiba);
        Check(built.Length > 0 && built[0] == 0x1B, "打印语言：TPCL 作业按字节生成", built.Length + " 字节");
        Check(System.Text.Encoding.ASCII.GetString(built).StartsWith("\u001BD0170,0400,0150", StringComparison.Ordinal),
            "打印语言：TPCL 作业按设置里的间隙生成标签尺寸", "");
        Check(Math.Abs(new AppSettings().ToshibaGapMm - 2.0) < 0.001, "设置：东芝标签间隙默认 2 mm", "");
        Check(!LabelJobBuilder.CanSendRawZpl(toshiba), "打印语言：TPCL 下禁止直发 ZPL 文件", "");

        var zebra = new AppSettings { PrinterName = "ZDesigner ZT610-600dpi ZPL", Language = PrinterLanguage.Auto };
        byte[] zpl = LabelJobBuilder.Build(LabelSpec.Label40x15, label, print, "", 1, zebra);
        Check(System.Text.Encoding.ASCII.GetString(zpl).StartsWith("^XA", StringComparison.Ordinal),
            "打印语言：Zebra 队列仍生成 ZPL", "");
        Check(LabelJobBuilder.CanSendRawZpl(zebra), "打印语言：ZPL 下允许直发 ZPL 文件", "");

        Check(PrinterService.IsToshibaLike("TOSHIBA B-462-TS22-CN-R"), "打印机：识别东芝队列", "");
        Check(!PrinterService.IsToshibaLike("Technology Printer 200"), "打印机：不把 technology 误判为东芝", "");
        Check(PrinterService.GuessDpi("TOSHIBA B-462-TS22-CN-R") == "300", "打印机：从东芝型号识别 300 dpi", "");
    }

    /// <summary>后台自动下载的暂存目录：按版本分开、能识别、清理时不误删 ready-*。</summary>
    private static void TestUpdateStaging()
    {
        string ready = UpdateService.ReadyRoot("9.9.9");
        Check(ready.EndsWith("ready-9.9.9", StringComparison.OrdinalIgnoreCase), "更新：暂存目录按版本命名", ready);

        string found;
        Check(!UpdateService.TryGetStaged("9.9.9", out found), "更新：还没下载时判定为未就绪", found ?? "");

        Directory.CreateDirectory(ready);
        File.WriteAllText(Path.Combine(ready, "EasyLabel.exe"), "stub");
        Check(UpdateService.TryGetStaged("9.9.9", out found) && found == ready,
            "更新：有 EasyLabel.exe 才算就绪", found ?? "");
        Check(!UpdateService.TryGetStaged("9.9.8", out found), "更新：版本不同不认", found ?? "");

        // 启动清理会删一天以上的临时包，但不能删等待安装的 ready-*
        Directory.SetLastWriteTime(ready, DateTime.Now.AddDays(-5));
        UpdateService.CleanupAfterUpdate();
        Check(Directory.Exists(ready), "更新：启动清理保留 ready-* 暂存包", ready);

        // 清旧版本时不能误删“比保留版本更新”的待装包（它可能正等着下次启动安装）
        string newer = UpdateService.ReadyRoot("9.9.10");
        Directory.CreateDirectory(newer);
        File.WriteAllText(Path.Combine(newer, "EasyLabel.exe"), "stub");
        string older = UpdateService.ReadyRoot("9.9.1");
        Directory.CreateDirectory(older);
        File.WriteAllText(Path.Combine(older, "EasyLabel.exe"), "stub");
        UpdateService.PruneStaged("9.9.9");
        Check(Directory.Exists(ready), "更新：PruneStaged 保留指定版本", ready);
        Check(Directory.Exists(newer), "更新：PruneStaged 不删比保留版本新的包", newer);
        Check(!Directory.Exists(older), "更新：PruneStaged 删除更旧的包", older);
        Directory.Delete(newer, true);

        UpdateService.PruneStaged("");
        Check(!Directory.Exists(ready), "更新：清理旧版本暂存包", ready);

        // 版本号里有非法字符时也不会把路径写坏
        string weirdName = Path.GetFileName(UpdateService.ReadyRoot("1.2/3"));
        Check(weirdName.IndexOf('/') < 0 && weirdName.IndexOf('\\') < 0 && weirdName.Contains("1.2_3"),
            "更新：暂存目录名过滤非法字符", weirdName);
    }

    /// <summary>GitHub 无法直连时的加速节点与备用清单候选。</summary>
    private static void TestUpdateNetworkFallback()
    {
        // GitHub 系地址识别（决定能否套加速节点）
        Check(UpdateService.IsGitHubUrl("https://api.github.com/repos/yuguod/EasyLabel/releases/latest"),
            "更新：识别 GitHub API 地址", "");
        Check(UpdateService.IsGitHubUrl("https://github.com/yuguod/EasyLabel/releases/download/v1/x.zip"),
            "更新：识别 GitHub 附件地址", "");
        Check(UpdateService.IsGitHubUrl("https://raw.githubusercontent.com/yuguod/EasyLabel/main/update.json"),
            "更新：识别 raw 清单地址", "");
        Check(!UpdateService.IsGitHubUrl("https://intranet.local/update.json"),
            "更新：内网地址不当作 GitHub", "");

        // 默认配置：直连优先，随后是备用清单、jsDelivr 兜底与各加速节点版本
        List<string> feeds = UpdateService.FeedCandidates("");
        Check(feeds.Count > 5, "更新：默认生成多个清单候选", feeds.Count.ToString());
        Check(feeds.Count > 0 && feeds[0] == UpdateService.DefaultFeedUrl,
            "更新：首选为默认 GitHub Release", feeds.Count > 0 ? feeds[0] : "");
        Check(feeds.Contains(UpdateService.FallbackFeedUrl), "更新：候选包含 raw 备用清单", "");
        bool hasProxy = false;
        foreach (string u in feeds)
            if (u.StartsWith("https://ghproxy.net/", StringComparison.OrdinalIgnoreCase)) { hasProxy = true; break; }
        Check(hasProxy, "更新：候选包含加速节点版本", "");

        // 不会叠加双重加速前缀
        bool doublePrefix = false;
        foreach (string u in feeds)
            if (u.IndexOf("ghproxy.net/https://ghproxy.net", StringComparison.OrdinalIgnoreCase) >= 0) { doublePrefix = true; break; }
        Check(!doublePrefix, "更新：不叠加双重加速前缀", "");

        // 自定义 GitHub 地址：直连 + 加速节点，但不混入默认清单 / jsDelivr
        List<string> custom = UpdateService.FeedCandidates("https://github.com/yuguod/EasyLabel");
        Check(custom.Count >= 2, "更新：自定义 GitHub 地址也生成加速候选", custom.Count.ToString());
        Check(custom.Count > 0 && custom[0].IndexOf("api.github.com", StringComparison.OrdinalIgnoreCase) >= 0,
            "更新：自定义地址换算后直连优先", custom.Count > 0 ? custom[0] : "");
        Check(!custom.Contains("https://cdn.jsdelivr.net/gh/yuguod/EasyLabel@main/update.json"),
            "更新：自定义地址不混入 jsDelivr 兜底", "");

        // 内网地址只试自身
        List<string> intranet = UpdateService.FeedCandidates("https://intranet.local/update.json");
        Check(intranet.Count == 1 && intranet[0] == "https://intranet.local/update.json",
            "更新：内网清单只尝试自身", intranet.Count.ToString());

        // 下载地址：GitHub 附件追加加速节点，内网附件只自身
        List<string> downloads = UpdateService.DownloadCandidates(
            "https://github.com/yuguod/EasyLabel/releases/download/v1.6.0/EasyLabel-update.zip");
        Check(downloads.Count > 1, "更新：GitHub 附件生成加速下载候选", downloads.Count.ToString());
        Check(downloads.Count > 0 && downloads[0].StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase),
            "更新：下载直连优先", downloads.Count > 0 ? downloads[0] : "");
        List<string> intranetDl = UpdateService.DownloadCandidates("https://intranet.local/pkg.zip");
        Check(intranetDl.Count == 1, "更新：内网附件不套加速节点", intranetDl.Count.ToString());
    }

    private static void TestLabelary()
    {        TestLabelaryCase("labelary-40x15-203", LabelSpec.Label40x15, 203, "产品A", "A-2026-001", "https://example.com/A-001");
        TestLabelaryCase("labelary-30x25-203", LabelSpec.Label30x25, 203, "产品B", "20260001", "https://example.com/B-001");
        TestLabelaryCase("labelary-40x15-300", LabelSpec.Label40x15, 300, "产品A", "A-2026-001", "https://example.com/A-001");
        TestLabelaryCase("labelary-30x25-300", LabelSpec.Label30x25, 300, "产品B", "20260001", "https://example.com/B-001");
        TestLabelaryCase("labelary-40x15-600", LabelSpec.Label40x15, 600, "产品A", "A-2026-001", "https://example.com/A-001");
        TestLabelaryCase("labelary-30x20-600", LabelSpec.Label30x20, 600, "产品C", "C-2026-003", "https://example.com/C-003");
    }

    private static void TestLabelaryCase(string name, LabelSpec spec, int dpi, string text, string barcode, string qr)
    {
        try
        {
            var content = new LabelContent
            {
                Text = text,
                ShowBarcode = true,
                BarcodeType = BarcodeType.Code128,
                BarcodeValue = barcode,
                ShowQr = true,
                QrValue = qr,
                UseTextForQr = false
            };
            var options = new RenderOptions { Dpi = dpi, LayoutMode = LayoutMode.All, QrEcc = QrEcc.M };
            using (RenderedLabel rendered = LabelRenderer.Render(spec, content, options))
            {
                string zpl = ZplBuilder.BuildLabel(spec, rendered, new PrintOptions { Dpi = dpi }, name);
                File.WriteAllText(Path.Combine(_outDir, name + ".zpl"), zpl, System.Text.Encoding.ASCII);
                int dpmm = dpi == 203 ? 8 : (dpi == 300 ? 12 : 24);
                string url = "http://api.labelary.com/v1/printers/" + dpmm + "dpmm/labels/" +
                             (spec.WidthMm / 25.4).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + "x" +
                             (spec.HeightMm / 25.4).ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + "/0/";
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "POST";
                request.ContentType = "application/x-www-form-urlencoded";
                request.Accept = "image/png";
                request.Timeout = 30000;
                byte[] body = System.Text.Encoding.ASCII.GetBytes(zpl);
                request.ContentLength = body.Length;
                using (var stream = request.GetRequestStream()) stream.Write(body, 0, body.Length);
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    byte[] png = ms.ToArray();
                    File.WriteAllBytes(Path.Combine(_outDir, name + ".png"), png);
                    using (var img = Image.FromStream(new MemoryStream(png)))
                    {
                        int toleranceW = Math.Max(2, (int)(rendered.WidthDots * 0.02));
                        int toleranceH = Math.Max(2, (int)(rendered.HeightDots * 0.02));
                        Check(Math.Abs(img.Width - rendered.WidthDots) <= toleranceW &&
                              Math.Abs(img.Height - rendered.HeightDots) <= toleranceH,
                            "labelary " + name, img.Width + "x" + img.Height + " expected " + rendered.WidthDots + "x" + rendered.HeightDots);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Skip("labelary " + name, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>左/中/右三种对齐，文字墨迹的水平位置应依次右移。</summary>
    private static void TestTextAlign()
    {
        var content = new LabelContent { Text = "AB" };
        TextAlign[] aligns = { TextAlign.Left, TextAlign.Center, TextAlign.Right };
        string[] names = { "left", "center", "right" };
        int[] minX = new int[3];
        int[] maxX = new int[3];

        for (int i = 0; i < aligns.Length; i++)
        {
            var options = new RenderOptions
            {
                Dpi = 203,
                LayoutMode = LayoutMode.TextOnly,
                FontFamily = "Arial",
                FontSizeMm = 4,
                TextAlign = aligns[i]
            };
            using (RenderedLabel rendered = LabelRenderer.Render(LabelSpec.Label40x15, content, options))
            {
                rendered.Bitmap.Save(Path.Combine(_outDir, "align_" + names[i] + ".png"), ImageFormat.Png);
                InkBounds(rendered.Bitmap, out minX[i], out maxX[i]);
            }
        }

        Check(minX[0] < minX[1], "align left starts before center", minX[0] + " < " + minX[1]);
        Check(minX[1] < minX[2], "align center starts before right", minX[1] + " < " + minX[2]);
        Check(maxX[0] < maxX[1], "align left ends before center", maxX[0] + " < " + maxX[1]);
        Check(maxX[1] < maxX[2], "align right ends last", maxX[1] + " < " + maxX[2]);
        // 居中时左右留白应大致相等（半个字宽内）
        using (RenderedLabel rendered = LabelRenderer.Render(LabelSpec.Label40x15, content,
            new RenderOptions { Dpi = 203, LayoutMode = LayoutMode.TextOnly, FontFamily = "Arial", FontSizeMm = 4, TextAlign = TextAlign.Center }))
        {
            int left, right;
            InkBounds(rendered.Bitmap, out left, out right);
            int gapLeft = left;
            int gapRight = rendered.WidthDots - 1 - right;
            Check(Math.Abs(gapLeft - gapRight) <= 6, "align center is balanced", gapLeft + " vs " + gapRight);
        }
    }

    private static void InkBounds(Bitmap bmp, out int minX, out int maxX)
    {
        minX = int.MaxValue;
        maxX = -1;
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                Color c = bmp.GetPixel(x, y);
                if (c.R > 128 || c.G > 128 || c.B > 128) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
            }
        }
        if (maxX < 0) { minX = 0; maxX = 0; }
    }

    /// <summary>字体库：导入 → 列表/枚举/建字体 → 删除，全程在临时目录里。</summary>
    private static void TestFontLibrary()
    {
        string source = null;
        foreach (string candidate in new[] { "arial.ttf", "segoeui.ttf", "simhei.ttf", "calibri.ttf" })
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), candidate);
            if (File.Exists(path)) { source = path; break; }
        }
        if (source == null)
        {
            Skip("font library import", "系统字体目录里找不到可用的 ttf");
            return;
        }

        string tempDir = Path.Combine(_outDir, "fonts-test");
        try
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
        catch { }
        Directory.CreateDirectory(tempDir);

        FontLibrary.ResetForTests();
        FontLibrary.FontDirectory = tempDir;
        try
        {
            Check(FontLibrary.GetCustomFonts().Count == 0, "font library starts empty", "");

            CustomFontInfo info = FontLibrary.Import(source);
            Check(info != null && !string.IsNullOrEmpty(info.FamilyName), "font import returns family", info == null ? "" : info.DisplayName);
            Check(File.Exists(info.FilePath), "font file copied", info.FilePath);
            Check(FontLibrary.GetCustomFonts().Count == 1, "font library counts one", FontLibrary.GetCustomFonts().Count.ToString());
            Check(ContainsFamily(FontLibrary.GetFamilies(), info.FamilyName), "font family listed", info.FamilyName);

            using (Font font = FontLibrary.CreateFont(info.FamilyName, 48, false))
            {
                Check(font != null, "font created from library", font == null ? "" : font.Name);
            }

            // 用导入字体真正渲染一张，确认布局可用
            var options = new RenderOptions
            {
                Dpi = 203,
                LayoutMode = LayoutMode.TextOnly,
                FontFamily = info.FamilyName,
                FontSizeMm = 4
            };
            using (RenderedLabel rendered = LabelRenderer.Render(LabelSpec.Label40x15,
                new LabelContent { Text = "Font Test 字体" }, options))
            {
                Check(rendered.WidthDots > 0 && rendered.HeightDots > 0, "render with imported font",
                    rendered.WidthDots + "x" + rendered.HeightDots);
            }

            // 同名再导入应自动改名，不覆盖原文件
            CustomFontInfo second = FontLibrary.Import(source);
            Check(second.FileName != info.FileName, "duplicate import renamed", second.FileName);
            Check(FontLibrary.GetCustomFonts().Count == 2, "font library counts two", FontLibrary.GetCustomFonts().Count.ToString());

            Check(FontLibrary.Remove(info), "font file deleted", info.FilePath);
            Check(!File.Exists(info.FilePath), "font file gone from disk", info.FilePath);
            Check(FontLibrary.GetCustomFonts().Count == 1, "font library counts one after delete",
                FontLibrary.GetCustomFonts().Count.ToString());

            FontLibrary.Remove(second);
            Check(FontLibrary.GetCustomFonts().Count == 0, "font library empty again", "");
        }
        catch (Exception ex)
        {
            Check(false, "font library exception", ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            FontLibrary.ResetForTests();
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static bool ContainsFamily(IList<string> families, string family)
    {
        if (families == null || string.IsNullOrEmpty(family)) return false;
        foreach (string item in families)
        {
            if (string.Equals(item, family, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
