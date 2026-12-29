using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds the fonts a generated document embeds to what it draws of them: pikepdf reads its pages, fontTools the glyphs, and the OpenType Sanitizer each font.</summary>
[Collection(PythonRefereeCollection.Name)]
public class EmbeddedFontRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public Task Each_font_a_document_of_shaped_runs_embeds_is_sound_and_holds_the_glyphs_drawn_and_no_other() =>
        ShouldHoldWhatIsDrawnAsync("embedded-runs.pdf", () => GlyphRunRefereeTests.Generate(new ShapedRuns(), PdfGenerationOptions.Default, PdfTextStyle.CreateBuilder().OfSize(12).Build()));

    [Fact]
    public Task Each_font_the_acceptance_document_embeds_is_sound_and_holds_the_glyphs_drawn_and_no_other() =>
        ShouldHoldWhatIsDrawnAsync("embedded-acceptance.pdf", () => GeneratedSample.Generate(PdfGenerationOptions.Default, GeneratedSample.Missing).File);

    private async Task ShouldHoldWhatIsDrawnAsync(string name, Func<byte[]> generate)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf(name);
        await File.WriteAllBytesAsync(path, generate(), TestContext.Current.CancellationToken);

        var fonts = await new FontReferee(referee, output).EmbeddedAsync(path);

        fonts.Should().HaveCount(4);
        fonts.Should().AllSatisfy(font => font.Value.Should().BeEmpty(font.Key));
    }
}
