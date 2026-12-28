using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M08's seventh slice: a document that draws the glyphs HarfBuzz placed passes <c>qpdf --check</c>, poppler and MuPDF extract the exact text of its
/// ligatures, marks and characters past the first plane, and <c>pdffonts</c> says that each font is embedded, a subset, and maps to Unicode.
/// </summary>
[Collection(RefereeCollection.Name)]
public class GlyphRunRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Theory]
    [InlineData(PdfOutputVersion.Pdf17, true, 0)]
    [InlineData(PdfOutputVersion.Pdf17, false, 0)]
    [InlineData(PdfOutputVersion.Pdf20, true, 0.3)]
    public async Task Shaped_text_extracts_as_it_was_written_from_fonts_embedded_as_subsets(PdfOutputVersion version, bool compress, double spacing)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var shaped = new ShapedRuns();
        var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"glyph-runs-{version}-{compress}.pdf"));
        var style = PdfTextStyle.CreateBuilder().OfSize(12).SpaceCharactersBy(spacing).Build();
        await File.WriteAllBytesAsync(path, Generate(shaped, new PdfGenerationOptions { Version = version, Compress = compress }, style), TestContext.Current.CancellationToken);

        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        (check, stderr).Should().Be((0, string.Empty), stdout);

        // The page draws the runs, and a form it shows draws them again.
        string[] drawn = [.. shaped.Runs.Select(run => run.Text), .. shaped.Runs.Select(run => run.Text)];
        var (poppler, repairs) = await new PopplerReferee(referee).TextAsync(path);
        repairs.Should().BeEmpty();
        Lines(poppler!).Should().Equal(drawn.Select(Spaced));

        var (exitCode, mupdf, errors) = await referee.RunAsync("mutool", "draw", "-F", "txt", referee.Map(path));
        (exitCode, errors).Should().Be((0, string.Empty));
        Lines(mupdf).Should().Equal(drawn.Select(Spaced));

        (exitCode, var fonts, errors) = await referee.RunAsync("pdffonts", referee.Map(path));
        (exitCode, errors).Should().Be((0, string.Empty));

        // Two lines of heading, then one a font: its name, type, encoding, and whether it is embedded, a subset and mapped to Unicode.
        Lines(fonts)[2..].Should().HaveCount(4)
            .And.OnlyContain(line => line.Contains(" Identity-H       yes yes yes ", StringComparison.Ordinal))
            .And.OnlyContain(line => line[6] == '+');
        Lines(fonts)[2..].Count(line => line.Contains("CID TrueType", StringComparison.Ordinal)).Should().Be(2);
        Lines(fonts)[2..].Count(line => line.Contains("CID Type 0C", StringComparison.Ordinal)).Should().Be(2);
    }

    /// <summary>Draws every run on a page, a line each, then all of them again in a form the page shows.</summary>
    internal static byte[] Generate(ShapedRuns shaped, PdfGenerationOptions options, PdfTextStyle style)
    {
        using var file = new MemoryStream();
        var document = new GeneratedDocument(file, options, shaped);
        var form = document.AddForm(new PdfRectangle(0, 0, 595, 400), canvas => Draw(canvas, shaped, style));
        var page = document.AddPage(PdfPageSize.A4);
        page.Content.Save().Transform(1, 0, 0, 1, 0, 420);
        Draw(page, shaped, style);
        page.Content.Restore().DrawForm(form);
        document.Finish(cancellationToken: TestContext.Current.CancellationToken).Diagnostics.Should().BeEmpty();
        return file.ToArray();
    }

    private static void Draw(IPdfCanvas canvas, ShapedRuns shaped, PdfTextStyle style)
    {
        for (var i = 0; i < shaped.Runs.Count; i++)
        {
            canvas.DrawGlyphs(shaped.Runs[i], 72, 380 - (i * 30), style);
        }
    }

    private static string[] Lines(string text) => [.. text.Split(['\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Spaced)];

    /// <summary>A text with any white space as a space, as both engines may give it.</summary>
    private static string Spaced(string text) => string.Concat(text.Select(character => char.IsWhiteSpace(character) ? ' ' : character));
}
