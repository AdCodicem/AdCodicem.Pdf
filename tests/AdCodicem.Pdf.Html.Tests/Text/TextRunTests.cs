using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Html.Tests.Text;

public sealed class TextRunTests
{
    [Fact]
    public void What_was_imitated_is_reported_once_for_each_face()
    {
        var (_, report) = ShapedPage.Draw([.. ShapedPage.Lines, .. ShapedPage.Lines]);

        report.Diagnostics.Where(said => said.Diagnostic.Code == PdfDiagnosticCode.TextStyleSynthesized).Select(said => said.Diagnostic.Message).Should().BeEquivalentTo(
            "The font NotoSans-Regular is drawn bolder than it is, for a style that asks for a bold it is not.",
            "The font NotoSans-Regular is drawn slanted, for a style that asks for an italic or an oblique it is not.",
            "The font LiberationSerif has no small capitals: its capitals are drawn smaller, for a style that asks for some.",
            "The font LiberationSerif lacks a superior or an inferior character: those it has are drawn smaller and moved, for a style that asks for one.");
    }

    [Fact]
    public void A_font_the_style_does_not_ask_for_is_reported_with_what_it_draws()
    {
        var (_, report) = ShapedPage.Draw([("a\u6771 \u4EAC", "font: 12px 'Noto Sans'")]);

        report.Diagnostics.Should().ContainSingle(said => said.Diagnostic.Code == PdfDiagnosticCode.TextFallbackUsed).Which.Diagnostic.Message.Should().Contain("NotoSansCJKjp-Regular").And.Contain("U+6771").And.NotContain("U+0020");
    }

    [Fact]
    public void A_run_is_as_large_as_css_says_and_as_far_over_the_line()
    {
        var content = ContentOf(("12", "font: 20px serif; font-variant-position: super; letter-spacing: 2px"));

        // 20 pixels are 15 points: 1331 and 928 of 2048 units are the size and the rise Liberation gives.
        content.Should().Contain(FormattableString.Invariant($" {15 * 1331 / 2048d:0.####} Tf")).And.Contain("1.5 Tc").And.Contain(FormattableString.Invariant($"72 {780 + (15 * 928 / 2048d):0.####} Td"));
    }

    [Theory]
    [InlineData("font: 0px serif")]
    [InlineData("font: 0.0000001px serif")]
    public void A_text_of_no_size_draws_nothing(string style) => ContentOf(("abc", style)).Should().NotContain("BT");

    private static string ContentOf((string Text, string Style) line)
    {
        var (file, _) = ShapedPage.Draw([line], new PdfGenerationOptions { Compress = false });
        using var document = new PdfReader().Open(file, cancellationToken: TestContext.Current.CancellationToken);

        return document.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents) is PdfStream content ? Encoding.Latin1.GetString(content.Decode().Span) : "";
    }
}
