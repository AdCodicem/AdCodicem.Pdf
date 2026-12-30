using System.Globalization;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>A matrix code drawn on a page: where its modules are, and what is refused before any is drawn.</summary>
public class MatrixBarcodeDrawingTests
{
    private static readonly QrCode Code = QrCode.Create("01234567");

    [Fact]
    public void A_code_is_drawn_from_its_bottom_left_corner_in_modules()
    {
        // 29 modules of two points, the finder pattern of the top left corner four from the left and four from the top.
        var lines = GeneratedText.Content(page => page.DrawBarcode(Code, 100, 200, 58, style => style.OnBackground(PdfColor.White)));

        lines[..6].Should().Equal("q", "2 0 0 2 100 200 cm", "1 g", "0 0 29 29 re", "f", "0 g");
        lines[6].Should().Be("4 24 7 1 re");
        lines[^2..].Should().Equal("f", "Q");
        lines.Count(line => line == "f").Should().Be(2);
    }

    [Fact]
    public void A_data_matrix_is_drawn_with_a_quiet_zone_of_one_module()
    {
        var code = DataMatrix.Create("0123456789", options => options.AsRectangle());
        var lines = GeneratedText.Content(page => page.DrawBarcode(code, 100, 200, 40, style => style.OnBackground(PdfColor.White)));

        // 8 by 18 modules, and one around: its left side is solid from the bottom to the top.
        (code.HeightForWidth(40), code.WidthAt(2)).Should().Be((20, 40));
        lines[..6].Should().Equal("q", "2 0 0 2 100 200 cm", "1 g", "0 0 20 10 re", "f", "0 g");
        lines.Should().Contain("1 1 18 1 re").And.NotContain(line => line.StartsWith("0 ") && line.EndsWith(" re") && line != "0 0 20 10 re");
    }

    [Theory]
    [InlineData("fr-FR")]
    [InlineData("de-CH")]
    [InlineData("ar-SA")]
    public void The_same_code_gives_the_same_bytes_in_every_culture(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        var expected = Draw();

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Draw().Should().Equal(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        static byte[] Draw() => GeneratedText.Generate(document => document.AddPage(PdfPageSize.A4)
            .DrawBarcode(QrCode.Create("Facture n° 2026-118"), 40.5, 60.25, 77.7, style => style.OnBackground(PdfColor.White).NarrowBars(0.15))).File;
    }

    [Fact]
    public void The_measures_go_as_far_as_the_numbers_of_a_file_and_no_farther()
    {
        const double Farthest = float.MaxValue;

        GeneratedText.Content(page =>
        {
            page.DrawBarcode(Code, -Farthest, -Farthest, 58);
            page.DrawBarcode(Code, 0, 0, Farthest);
            page.DrawBarcode(Code, 0, 0, 0.029);
        }).Count(line => line == "f").Should().Be(3);

        GeneratedText.Content(page =>
        {
            foreach (var bad in new[] { double.NaN, double.PositiveInfinity, -1e39 })
            {
                Refuses("x", () => page.DrawBarcode(Code, bad, 0, 58));
                Refuses("y", () => page.DrawBarcode(Code, 0, bad, 58));
                Refuses("width", () => page.DrawBarcode(Code, 0, 0, bad));
            }

            foreach (var bad in new[] { 0, -5, 0.028, 1e39 })
            {
                Refuses("width", () => page.DrawBarcode(Code, 0, 0, bad));
            }

            // Its right edge alone is too far, then its top.
            Refuses("width", () => page.DrawBarcode(Code, 3e38, 0, 3e38));
            Refuses("width", () => page.DrawBarcode(Code, 0, 3e38, 3e38));
        }).Should().BeEmpty();

        static void Refuses(string name, Action draw) => draw.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(name);
    }
}
