using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M08's acceptance on the document it generates (<see cref="GeneratedSample"/>): two engines that share nothing extract the exact text, its
/// fonts are embedded and cut down, a character none has is said and still extracts, and the same calls give the same bytes.
/// </summary>
[Collection(RefereeCollection.Name)]
public class CorpusTextTests(RefereeContainer referee, RefereeOutput output)
{
    [Theory]
    [InlineData(PdfOutputVersion.Pdf17)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public async Task Generated_text_extracts_exactly_as_written(PdfOutputVersion version)
    {
        var (file, report) = GeneratedSample.Generate(new PdfGenerationOptions { Version = version });

        report.Diagnostics.Should().OnlyContain(said => said.Diagnostic.Code == PdfDiagnosticCode.TextFallbackUsed && said.Diagnostic.Severity == PdfDiagnosticSeverity.Information);
        string.Join('\n', report.Diagnostics.Select(said => said.Diagnostic.Message)).Should().ContainAll("U+0416", "U+6771", "U+20BB7", "U+1D538").And.NotContain("U+0050");

        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = await WriteAsync($"acceptance-{version}.pdf", file);
        await ShouldExtractAsync(path, GeneratedSample.Lines);
    }

    /// <summary>
    /// The text the generated document is held to is the one three producers' renderings of it give, line for line, so that nothing asked of
    /// ours is out of their reach. MuPDF takes apart the lines LibreOffice changes font in and the Japanese one of WeasyPrint, and is asked
    /// for the characters alone in both.
    /// </summary>
    [Theory]
    [InlineData("chromium", true)]
    [InlineData("libreoffice", false)]
    [InlineData("weasyprint", false)]
    public async Task Other_producers_renderings_of_the_same_text_extract_to_it(string producer, bool whole)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = Corpus.PathOf($"documents/report/{producer}-typography-fr.pdf");

        await ShouldExtractAsync(path, GeneratedSample.Lines, whole);
    }

    [Fact]
    public async Task Every_generated_font_is_embedded_and_subset()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = await WriteAsync("acceptance-fonts.pdf", GeneratedSample.Generate(PdfGenerationOptions.Default).File);

        var (exitCode, fonts, errors) = await referee.RunAsync("pdffonts", referee.Map(path));

        (exitCode, errors).Should().Be((0, string.Empty));
        Lines(fonts)[2..].Should().HaveCount(4)
            .And.OnlyContain(line => line.Contains(" Identity-H       yes yes yes ", StringComparison.Ordinal) && line[6] == '+');
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_uncovered_character_is_reported_and_extracts(bool underPdfA)
    {
        var options = new PdfGenerationOptions { Target = underPdfA ? ConformanceTarget.PdfA2u : ConformanceTarget.None };
        var (file, report) = GeneratedSample.Generate(options, GeneratedSample.Missing);

        report.Diagnostics.Where(said => said.Diagnostic.Code == PdfDiagnosticCode.TextCodePointNotCovered).Should().ContainSingle()
            .Which.Diagnostic.Message.Should().Contain("U+0E01");

        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = await WriteAsync($"acceptance-missing-{underPdfA}.pdf", file);
        await ShouldExtractAsync(path, [.. GeneratedSample.Lines, GeneratedSample.Missing]);
    }

    [Theory]
    [InlineData(PdfOutputVersion.Pdf17)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public void Generation_is_deterministic(PdfOutputVersion version)
    {
        var options = new PdfGenerationOptions { Version = version };

        GeneratedSample.Generate(options, GeneratedSample.Missing).File.Should().Equal(GeneratedSample.Generate(options, GeneratedSample.Missing, reversed: true).File);
    }

    private static string[] Lines(string text) => [.. text.Split(['\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Spaced)];

    /// <summary>A text with any white space as a space, as both engines may give it.</summary>
    private static string Spaced(string text) => string.Concat(text.Select(character => char.IsWhiteSpace(character) ? ' ' : character));

    private async Task<string> WriteAsync(string name, byte[] file)
    {
        var path = output.PathOf(name);
        await File.WriteAllBytesAsync(path, file, TestContext.Current.CancellationToken);
        return path;
    }

    private async Task ShouldExtractAsync(string path, IReadOnlyList<string> lines, bool whole = true)
    {
        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        (check, stderr).Should().Be((0, string.Empty), stdout);

        var (poppler, repairs) = await new PopplerReferee(referee).TextAsync(path);
        repairs.Should().BeEmpty();
        Lines(poppler!).Should().Equal(lines.Select(Spaced));

        var (exitCode, mupdf, errors) = await referee.RunAsync("mutool", "draw", "-F", "txt", referee.Map(path));
        exitCode.Should().Be(0, errors);

        if (whole)
        {
            Lines(mupdf).Should().Equal(lines.Select(Spaced));
            return;
        }

        Shown(mupdf).Should().Equal(Shown(string.Concat(lines)));
    }

    /// <summary>The characters of a text but its white space, in the order of their code points.</summary>
    private static IEnumerable<int> Shown(string text) => text.EnumerateRunes().Where(rune => !Rune.IsWhiteSpace(rune)).Select(rune => rune.Value).Order();
}
