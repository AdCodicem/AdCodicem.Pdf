using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The fonts a document embeds, held to veraPDF's clauses on fonts: those of PDF/A-1b, PDF/A-2u and PDF/UA-1. The rest of those profiles is M14's and M15's.</summary>
[Collection(VeraPdfCollection.Name)]
public class VeraPdfFontRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    [Theory]
    [InlineData("1b", "6.3.", false)]
    [InlineData("2u", "6.2.11.", false)]
    [InlineData("ua1", "7.21.", false)]
    [InlineData("1b", "6.3.", true)]
    [InlineData("2u", "6.2.11.", true)]
    [InlineData("ua1", "7.21.", true)]
    public async Task The_fonts_of_shaped_text_and_of_a_stamp_drawn_with_none_registered_fail_no_clause_on_fonts(string profile, string clause, bool isStamp)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var options = new PdfGenerationOptions { Compress = false, Target = profile == "1b" ? ConformanceTarget.PdfA1b : ConformanceTarget.None };
        var path = output.PathOf(isStamp ? $"stamp-{profile}.pdf" : $"glyph-runs-{profile}.pdf");
        var document = isStamp ? Stamp.Generate(options) : GlyphRunRefereeTests.Generate(new ShapedRuns(), options, PdfTextStyle.CreateBuilder().OfSize(12).Build());
        await File.WriteAllBytesAsync(path, document, TestContext.Current.CancellationToken);

        var failed = await _veraPdf.FailedRulesAsync(path, profile);

        failed.Should().NotBeEmpty("the document claims nothing, which each profile asks of it");
        failed.Where(rule => rule.Key.StartsWith(clause, StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("2u", "6.2.11.")]
    [InlineData("ua1", "7.21.")]
    public async Task The_fonts_of_drawn_text_fail_no_clause_on_fonts_nor_does_a_character_none_has(string profile, string clause)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var options = new PdfGenerationOptions { Compress = false, Target = profile == "2u" ? ConformanceTarget.PdfA2u : ConformanceTarget.PdfUA1 };
        var path = output.PathOf($"drawn-text-{profile}.pdf");
        await File.WriteAllBytesAsync(path, GeneratedSample.Generate(options, GeneratedSample.Missing).File, TestContext.Current.CancellationToken);

        var failed = await _veraPdf.FailedRulesAsync(path, profile);

        failed.Should().NotBeEmpty("the document claims nothing, which each profile asks of it");
        failed.Where(rule => rule.Key.StartsWith(clause, StringComparison.Ordinal)).Should().BeEmpty();
    }
}
