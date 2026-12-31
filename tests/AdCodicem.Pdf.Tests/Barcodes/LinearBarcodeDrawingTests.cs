using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>A linear code drawn on a page: its bars, its text, its background, and what is refused before any is drawn.</summary>
public class LinearBarcodeDrawingTests
{
    private static readonly PdfTextFont Helvetica = PdfTextFont.Standard(PdfStandardFont.Helvetica);
    private static readonly Code128 Code = Code128.Create("A");

    [Fact]
    public void The_bars_are_one_path_in_modules_from_the_text_up()
    {
        // 66 modules: ten, the start in B, the letter, its check, the stop, ten.
        Bars(LinearBarcodeStyle.CreateBuilder().HideText().Build()).Should().Equal(
            "q",
            "2 0 0 1 100 200 cm",
            "0 g",
            "10 0 2 40 re", "13 0 1 40 re", "16 0 1 40 re",
            "21 0 1 40 re", "23 0 1 40 re", "27 0 2 40 re",
            "32 0 1 40 re", "36 0 1 40 re", "38 0 2 40 re",
            "43 0 2 40 re", "48 0 3 40 re", "52 0 1 40 re", "54 0 2 40 re",
            "f",
            "Q");
    }

    [Fact]
    public void Bars_are_narrowed_by_half_on_each_side()
    {
        var lines = Bars(LinearBarcodeStyle.CreateBuilder().HideText().NarrowBars(0.2).Build());

        lines[3].Should().Be("10.1 0 1.8 40 re");
        lines[4].Should().Be("13.1 0 0.8 40 re");
    }

    [Fact]
    public void The_text_of_a_code_larger_than_a_text_goes_is_as_large_as_one_does()
    {
        // The bars of a banner no page holds, whose text would be of 1.25 billion points.
        var style = LinearBarcodeStyle.CreateBuilder().TextInFont(Helvetica).Build();
        var lines = GeneratedText.Content(page => page.DrawBarcode(Code, 0, 0, 2e10, 5e9, style));

        lines.Should().Contain(line => line.EndsWith(" 1000000000 Tf", StringComparison.Ordinal));
    }

    [Fact]
    public void The_text_is_centered_under_the_bars_within_the_height_and_in_their_color()
    {
        // The text is a quarter of the height, 10 points, and "A" is 6.67 points wide; the bars' middle is at 33 modules of 2 points.
        var lines = Bars(LinearBarcodeStyle.CreateBuilder().TextInFont(Helvetica).Colored(new PdfRgbColor(0, 0, 1)).Build());

        lines.Should().Contain("162.665 202.2 Td").And.Contain("(A) Tj").And.Contain("10 11 2 29 re");
        lines.Count(line => line == "0 0 1 rg").Should().Be(2);
    }

    [Fact]
    public void A_text_wider_than_the_bars_is_drawn_smaller_and_controls_as_spaces()
    {
        // In a narrow code the module sets the size; digits in pairs take less room as bars than as text.
        var code = Code128.Create("12345678901234567890");
        var style = LinearBarcodeStyle.CreateBuilder().TextInFont(Helvetica).Build();
        var lines = GeneratedText.Content(page => page.DrawBarcode(code, 0, 0, code.WidthAt(1), 400, style));
        var size = double.Parse(lines.Single(line => line.EndsWith(" Tf", StringComparison.Ordinal)).Split(' ')[1], CultureInfo.InvariantCulture);

        (20 * 0.556 * 10).Should().BeLessThan(code.Pattern.Width);
        size.Should().Be(10);

        // A hundred digits of 0.6 em are 600 modules wide at that size, over 585 of bars: 9.75 brings them back to their width.
        var wide = Code128.Create(new string('5', 100));
        var courier = LinearBarcodeStyle.CreateBuilder().TextInFont(PdfTextFont.Standard(PdfStandardFont.Courier)).Build();
        lines = GeneratedText.Content(page => page.DrawBarcode(wide, 0, 0, wide.WidthAt(1), 60, courier));
        lines.Should().Contain(line => line.EndsWith(" 9.75 Tf", StringComparison.Ordinal)).And.Contain("10 2.145 Td");

        lines = GeneratedText.Content(page => page.DrawBarcode(Code128.Create("a\n\x7F" + "b"), 0, 0, 200, 60, style));
        lines.Should().Contain("(a  b) Tj");
        lines = GeneratedText.Content(page => page.DrawBarcode(Code128.Create("a\x7F" + "b"), 0, 0, 200, 60, style));
        lines.Should().Contain("(a b) Tj");
    }

    [Fact]
    public void A_gs1_128_is_drawn_six_inches_and_a_half_wide_at_most_and_its_text_has_parentheses()
    {
        var code = Code128.Create(Gs1Data.Parse("(00)395011015300000011"));
        var style = LinearBarcodeStyle.CreateBuilder().TextInFont(Helvetica).Build();

        // 468 points; what rounding adds is let.
        GeneratedText.Content(page => page.DrawBarcode(code, 0, 0, 468.01, 100, style)).Should().Contain(@"(\(00\)395011015300000011) Tj");
        FluentActions.Invoking(() => GeneratedText.Content(page => page.DrawBarcode(code, 0, 0, 468.02, 100, style))).Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("width").WithMessage("This code is 468 points wide at most.*");

        // A Code 128 has no such bound.
        GeneratedText.Content(page => page.DrawBarcode(Code, 0, 0, 10_000, 100, style)).Should().NotBeEmpty();
    }

    [Fact]
    public void A_background_lies_under_the_whole_code()
    {
        var lines = Bars(LinearBarcodeStyle.CreateBuilder().HideText().OnBackground(PdfColor.White).Build());

        lines[..5].Should().Equal("q", "1 g", "100 200 132 40 re", "f", "Q");
        Bars(LinearBarcodeStyle.CreateBuilder().HideText().WithoutBackground().Build()).Should().Equal(Bars(LinearBarcodeStyle.CreateBuilder().HideText().Build()));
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

        static byte[] Draw() => GeneratedText.Generate(document =>
        {
            var page = document.AddPage(PdfPageSize.A4);
            page.DrawBarcode(Code128.Create("ABC-000123"), 40.5, 60.25, 133.3, 40.7, style => style.OnBackground(PdfColor.White).NarrowBars(0.15));
            page.DrawBarcode(Ean13.Create("4006381333931"), 40.5, 160.25, 106.3, 60.7);
            page.DrawBarcode(UpcA.Create("036000291452"), 40.5, 260.25, 106.3, 60.7);
        }).File;
    }

    [Fact]
    public void What_cannot_be_drawn_is_refused_by_the_name_of_its_argument_and_leaves_the_page_as_it_was()
    {
        GeneratedText.Content(page =>
        {
            foreach (var bad in new[] { double.NaN, double.PositiveInfinity, -1e39 })
            {
                Refuses("x", () => page.DrawBarcode(Code, bad, 0, 132, 40));
                Refuses("y", () => page.DrawBarcode(Code, 0, bad, 132, 40));
                Refuses("width", () => page.DrawBarcode(Code, 0, 0, bad, 40));
                Refuses("height", () => page.DrawBarcode(Code, 0, 0, 132, bad));
            }

            foreach (var bad in new[] { 0, -5, 1e39 })
            {
                Refuses("width", () => page.DrawBarcode(Code, 0, 0, bad, 40));
                Refuses("height", () => page.DrawBarcode(Code, 0, 0, 132, bad));
            }

            Refuses("width", () => page.DrawBarcode(Code, 0, 0, 0.065, 40));
            Refuses("width", () => page.DrawBarcode(Code, 3e38, 0, 3e38, 40));
            Refuses("height", () => page.DrawBarcode(Code, 0, 3e38, 132, 3e38));
            FluentActions.Invoking(() => page.DrawBarcode((LinearBarcode)null!, 0, 0, 132, 40)).Should().Throw<ArgumentNullException>().WithParameterName("code");
            FluentActions.Invoking(() => page.DrawBarcode(Code, 0, 0, 132, 40, (Action<LinearBarcodeStyleBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("style");
            FluentActions.Invoking(() => ((IPdfCanvas)null!).DrawBarcode(Code, 0, 0, 132, 40)).Should().Throw<ArgumentNullException>().WithParameterName("canvas");
        }).Should().BeEmpty();

        static void Refuses(string name, Action draw) => draw.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(name);
    }

    [Fact]
    public void The_measures_go_as_far_as_the_numbers_of_a_file_and_no_farther()
    {
        const double Farthest = float.MaxValue;
        var bars = LinearBarcodeStyle.CreateBuilder().HideText().Build();

        GeneratedText.Content(page =>
        {
            // The first and the last value of each measure are drawn.
            page.DrawBarcode(Code, -Farthest, -Farthest, 132, 40, bars);
            page.DrawBarcode(Code, 0, 0, Farthest, Farthest, bars);
            page.DrawBarcode(Code, 0, 0, 0.066, 0.001, bars);
        }).Count(line => line == "f").Should().Be(3);

        GeneratedText.Content(page =>
        {
            // Without a text, nothing else than the measures refuses these.
            Refuses("x", () => page.DrawBarcode(Code, -1e39, 0, 132, 40, bars));
            Refuses("y", () => page.DrawBarcode(Code, 0, -1e39, 132, 40, bars));
            Refuses("width", () => page.DrawBarcode(Code, -Farthest, 0, 1.5 * Farthest, 40, bars));
            Refuses("height", () => page.DrawBarcode(Code, 0, -Farthest, 132, 1.5 * Farthest, bars));
        }).Should().BeEmpty();

        static void Refuses(string name, Action draw) => draw.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(name);
    }

    [Fact]
    public void A_code_is_drawn_in_a_form_and_in_a_stamp()
    {
        var (file, _) = GeneratedText.Generate(document =>
        {
            var form = document.AddForm(new PdfRectangle(0, 0, 132, 40), canvas => canvas.DrawBarcode(Code, 0, 0, 132, 40));
            document.AddPage(PdfPageSize.A4).Content.DrawForm(form);
        });
        using var document = new PdfReader().Open(file, cancellationToken: TestContext.Current.CancellationToken);
        new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Drawing(132, 40, canvas => canvas.DrawBarcode(Code, 0, 0, 132, 40)).Build());

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        Contents(written.Pages[(PdfPageIndex)0].Resources).Count(content => content.Contains("10 11 2 29 re", StringComparison.Ordinal)).Should().Be(2);

        // The stamp's drawing is a form within the form that places it.
        static IEnumerable<string> Contents(PdfDictionary? resources) =>
            resources?.GetDictionary(PdfName.XObject) is not { } forms ? [] : forms.Keys.Select(name => (PdfStream)forms.Get(name)!).SelectMany(form =>
                Contents(form.Dictionary.GetDictionary(PdfName.Resources)).Prepend(Encoding.Latin1.GetString(form.Decode().Span)));
    }

    private static string[] Bars(LinearBarcodeStyle style) => GeneratedText.Content(page => page.DrawBarcode(Code, 100, 200, 132, 40, style));
}
