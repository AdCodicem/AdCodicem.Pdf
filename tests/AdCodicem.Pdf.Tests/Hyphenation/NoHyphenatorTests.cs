using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Tests.Hyphenation;

/// <summary>Options that hyphenate nothing name a hyphenator, which cuts no word and refuses what any other does.</summary>
public class NoHyphenatorTests
{
    [Fact]
    public void Hyphenating_nothing_is_told_apart_from_naming_no_hyphenator()
    {
        var nothing = PdfRenderOptions.CreateBuilder().HyphenateNothing().Build();

        PdfRenderOptions.Default.Hyphenator.Should().BeNull();
        nothing.Hyphenator.Should().NotBeNull();
        nothing.Should().Be(PdfRenderOptions.CreateBuilder().HyphenateNothing().Build()).And.NotBe(PdfRenderOptions.Default);
        nothing.Hyphenator!.Supports((PdfLanguage)"fr").Should().BeFalse();
        nothing.Hyphenator.Hyphenate("signature", (PdfLanguage)"fr", new int[9]).Should().Be(0);
    }

    [Fact]
    public void No_language_and_a_short_buffer_are_refused()
    {
        var nothing = NoHyphenator.Instance;

#pragma warning disable VO0010 // The default value is what is refused.
        FluentActions.Invoking(() => nothing.Supports(default)).Should().Throw<ArgumentException>().WithParameterName("language");
        FluentActions.Invoking(() => nothing.Hyphenate("a", default, new int[1])).Should().Throw<ArgumentException>().WithParameterName("language");
#pragma warning restore VO0010
        FluentActions.Invoking(() => nothing.Hyphenate("signature", (PdfLanguage)"fr", new int[8])).Should().Throw<ArgumentException>().WithParameterName("positions");
    }
}
