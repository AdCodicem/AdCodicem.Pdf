using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The fonts a document embeds, held to veraPDF's clauses on fonts: those of PDF/A-1b, PDF/A-2u and PDF/UA-1. The rest of those profiles is M14's and M15's.</summary>
[Collection(VeraPdfCollection.Name)]
public class VeraPdfFontRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    [Theory]
    [InlineData("1b", "6.3.")]
    [InlineData("2u", "6.2.11.")]
    [InlineData("ua1", "7.21.")]
    public async Task The_fonts_of_shaped_text_fail_no_clause_on_fonts(string profile, string clause)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var options = new PdfGenerationOptions { Compress = false, Target = profile == "1b" ? ConformanceTarget.PdfA1b : ConformanceTarget.None };
        var path = output.PathOf($"glyph-runs-{profile}.pdf");
        await File.WriteAllBytesAsync(
            path, GlyphRunRefereeTests.Generate(new ShapedRuns(), options, PdfTextStyle.CreateBuilder().OfSize(12).Build()), TestContext.Current.CancellationToken);

        var failed = await _veraPdf.FailedRulesAsync(path, profile);

        failed.Should().NotBeEmpty("the document claims nothing, which each profile asks of it");
        failed.Where(rule => rule.Key.StartsWith(clause, StringComparison.Ordinal)).Should().BeEmpty();
    }
}
