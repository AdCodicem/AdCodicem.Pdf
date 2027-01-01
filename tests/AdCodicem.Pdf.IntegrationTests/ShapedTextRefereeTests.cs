using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Tests.Text;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Text the HTML engine shaped — ligatures, kerning, digits in columns, small capitals and superiors real or imitated, spaced letters — is found as it was written by poppler and
/// by MuPDF, in fonts that are embedded, subsets, and map to Unicode.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class ShapedTextRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private const string Read = "import pymupdf, sys; sys.stdout.reconfigure(encoding='utf-8'); print(pymupdf.open(sys.argv[1])[0].get_text())";

    private static readonly string[] Written = [.. ShapedPage.Lines.Select(line => Plain(line.Text))];

    [Theory]
    [InlineData(PdfOutputVersion.Pdf17, true)]
    [InlineData(PdfOutputVersion.Pdf20, false)]
    public async Task Shaped_text_is_read_as_it_was_written(PdfOutputVersion version, bool compress)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf($"shaped-text-{version}.pdf");
        await File.WriteAllBytesAsync(path, ShapedPage.Draw(ShapedPage.Lines, new PdfGenerationOptions { Version = version, Compress = compress }).File, TestContext.Current.CancellationToken);

        var (exitCode, poppler, errors) = await referee.RunAsync("pdftotext", "-layout", referee.Map(path), "-");
        (exitCode, errors).Should().Be((0, string.Empty));
        Lines(poppler).Should().Equal(Written);

        (exitCode, var mupdf, errors) = await referee.RunAsync(PythonRefereeContainer.Python, "-I", "-c", Read, referee.Map(path));
        exitCode.Should().Be(0, errors);

        // Of a letter two glyphs draw, under an ActualText, MuPDF takes the width of the first, and a space for the rest.
        Lines(mupdf).Select(line => line.Replace("ß e", "ße", StringComparison.Ordinal)).Should().Equal(Written);

        (exitCode, var fonts, errors) = await referee.RunAsync("pdffonts", referee.Map(path));
        (exitCode, errors).Should().Be((0, string.Empty));

        // Two lines of heading, then Noto Sans, its Japanese sample, Liberation Serif and Liberation Sans Bold.
        Lines(fonts)[2..].Should().HaveCount(4).And.OnlyContain(line => line.Contains(" Identity-H yes yes yes ", StringComparison.Ordinal) && line[6] == '+');
    }

    private static string[] Lines(string text) => [.. text.Split(['\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries).Select(Plain).Where(line => line.Length > 0)];

    /// <summary>A text with one space for any white space, which each engine gives by its own measure, and its marks composed.</summary>
    private static string Plain(string text) => string.Join(' ', text.Normalize(NormalizationForm.FormC).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
