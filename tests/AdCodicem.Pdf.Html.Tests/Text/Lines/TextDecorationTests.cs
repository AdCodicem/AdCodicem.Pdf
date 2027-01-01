using System.Globalization;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>The lines drawn along a text. The letters of the texts here go 14 pixels up and 3 down.</summary>
public sealed class TextDecorationTests
{
    /// <summary>Each is said by its kind, its style, its color, its top from where the letters stand, and its thickness.</summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("text-decoration: underline", "Underline Solid rgb(0, 0, 0) 1 1.6")]
    [InlineData("text-decoration: overline", "Overline Solid rgb(0, 0, 0) -14 1.6")]
    [InlineData("text-decoration: line-through", "LineThrough Solid rgb(0, 0, 0) -5.47 1.6")]
    [InlineData("text-decoration: line-through overline underline", "Underline Solid rgb(0, 0, 0) 1 1.6, Overline Solid rgb(0, 0, 0) -14 1.6, LineThrough Solid rgb(0, 0, 0) -5.47 1.6")]
    [InlineData("text-decoration: line-through overline", "Overline Solid rgb(0, 0, 0) -14 1.6, LineThrough Solid rgb(0, 0, 0) -5.47 1.6")]
    [InlineData("text-decoration: underline wavy #ff0000", "Underline Wavy rgb(255, 0, 0) 1 1.6")]
    [InlineData("color: #00ff00; text-decoration: underline dotted", "Underline Dotted rgb(0, 255, 0) 1 1.6")]
    [InlineData("text-decoration: underline 4px", "Underline Solid rgb(0, 0, 0) 2 4")]
    [InlineData("text-decoration: underline 0", "Underline Solid rgb(0, 0, 0) 1 0")]
    [InlineData("text-decoration: underline 25%", "Underline Solid rgb(0, 0, 0) 2 4")]
    [InlineData("text-decoration: underline 1%", "Underline Solid rgb(0, 0, 0) 1 1")]
    [InlineData("text-decoration: underline calc(10% + 1px)", "Underline Solid rgb(0, 0, 0) 2 2.59")]
    [InlineData("text-decoration: underline from-font", "Underline Solid rgb(0, 0, 0) 1 0.78")]
    [InlineData("text-decoration: underline; text-underline-offset: 5px", "Underline Solid rgb(0, 0, 0) 5 1.6")]
    [InlineData("text-decoration: underline; text-underline-offset: 50%", "Underline Solid rgb(0, 0, 0) 8 1.6")]
    [InlineData("text-decoration: underline; text-underline-offset: calc(50% - 1px)", "Underline Solid rgb(0, 0, 0) 7 1.6")]
    [InlineData("text-decoration: underline; text-underline-position: under", "Underline Solid rgb(0, 0, 0) 3 1.6")]
    [InlineData("text-decoration: underline; text-underline-position: under left; text-underline-offset: 2px", "Underline Solid rgb(0, 0, 0) 5 1.6")]
    [InlineData("text-decoration: underline; text-underline-position: from-font", "Underline Solid rgb(0, 0, 0) 0.96 1.6")]
    [InlineData("text-decoration: underline; text-underline-position: from-font; text-underline-offset: 2px", "Underline Solid rgb(0, 0, 0) 2.96 1.6")]
    public void A_text_has_the_lines_its_style_asks_for(string style, string lines) => Say($"<span style=\"{style}\">a</span>").Should().Be(lines);

    /// <summary>The line of a box goes on over all that is in it, at one place, whatever the size or the height of that.</summary>
    [Theory]
    [InlineData("<u>a<sup style=\"font-size: 8px; vertical-align: 5px\">b</sup></u>", "Underline Solid rgb(0, 0, 0) 1 1.6|Underline Solid rgb(0, 0, 0) 6 1.6")]
    [InlineData("<u>a<s>b</s></u>", "Underline Solid rgb(0, 0, 0) 1 1.6|Underline Solid rgb(0, 0, 0) 1 1.6, LineThrough Solid rgb(0, 0, 0) -5.47 1.6")]
    [InlineData("<u>a<b style=\"text-decoration: underline #ff0000; vertical-align: -4px\">b</b></u>", "Underline Solid rgb(0, 0, 0) 1 1.6|Underline Solid rgb(0, 0, 0) -3 1.6, Underline Solid rgb(255, 0, 0) 1 1.6")]
    [InlineData("<div style=\"width: 1px\"><u>a b<sup style=\"vertical-align: 5px\">c</sup> d</u></div>", "Underline Solid rgb(0, 0, 0) 1 1.6|Underline Solid rgb(0, 0, 0) 1 1.6|Underline Solid rgb(0, 0, 0) 6 1.6|Underline Solid rgb(0, 0, 0) 1 1.6")]
    [InlineData("<div style=\"width: 1px\"><u>a <span style=\"vertical-align: 5px\">b c d</span> e</u></div>", "Underline Solid rgb(0, 0, 0) 1 1.6|Underline Solid rgb(0, 0, 0) 6 1.6|Underline Solid rgb(0, 0, 0) 6 1.6|Underline Solid rgb(0, 0, 0) 6 1.6|Underline Solid rgb(0, 0, 0) 1 1.6")]
    [InlineData("<span style=\"vertical-align: top\">a<u>b</u></span>", "|Underline Solid rgb(0, 0, 0) 1 1.6")]
    public void The_line_of_a_box_goes_on_over_what_is_in_it(string text, string lines) => Say("<style>u { text-decoration: underline } s { text-decoration: line-through }</style>" + text).Should().Be(lines);

    [Theory]
    [InlineData("<div style=\"text-decoration: underline\">a<p>b</p></div>", "Underline Solid rgb(0, 0, 0) 1 1.6|Underline Solid rgb(0, 0, 0) 1 1.6")]
    [InlineData("<div style=\"text-decoration: underline\"><p style=\"text-decoration: overline\">b</p></div>", "Underline Solid rgb(0, 0, 0) 1 1.6, Overline Solid rgb(0, 0, 0) -14 1.6")]
    [InlineData("<div style=\"text-decoration: underline\"><p style=\"display: contents\">b</p></div>", "Underline Solid rgb(0, 0, 0) 1 1.6")]
    [InlineData("<div style=\"text-decoration: underline\"><p data-before=\"content: 'x'; display: block\">b</p></div>", "Underline Solid rgb(0, 0, 0) 1 1.6|Underline Solid rgb(0, 0, 0) 1 1.6")]
    public void The_line_of_a_block_is_drawn_along_all_its_text(string body, string lines) => Say(body).Should().Be(lines);

    /// <summary>What is in a line as a character is, or out of the flow, has none of the lines around it.</summary>
    [Theory]
    [InlineData("display: inline-block")]
    [InlineData("display: inline-flex")]
    [InlineData("display: inline-grid")]
    [InlineData("display: inline-table")]
    [InlineData("float: left")]
    [InlineData("position: absolute")]
    public void The_line_of_a_block_is_not_drawn_along_what_stands_on_its_own(string style) => Say($"<div style=\"text-decoration: underline\"><p style=\"{style}\">b</p></div>").Should().MatchRegex("^\\|?$");

    /// <summary>A text in another font than that of its style makes its line as high as both, where the height of a line is left to the font.</summary>
    [Theory]
    [InlineData("line-height: normal", 24.0)]
    [InlineData("line-height: 1", 16.0)]
    public void A_line_has_room_for_the_font_its_letters_are_in(string style, double height)
    {
        using var bench = new LineBench();

        bench.LinesIn($"<div style=\"{style}\">日本</div>")[0].Fragment.Height.Pixels.Should().BeApproximately(height, 1);
    }

    private static string Say(string body)
    {
        using var bench = new LineBench();

        return string.Join('|', bench.LinesIn(body).SelectMany(static line => TextsOf(line.Fragment)).Select(static text => string.Join(", ", text.ReadDecorations().Select(static line =>
            string.Create(CultureInfo.InvariantCulture, $"{line.Kind} {line.Style} {line.Color} {line.Top:0.##} {line.Thickness:0.##}")))));
    }

    private static IEnumerable<TextFragment> TextsOf(Fragment fragment) => fragment is TextFragment text ? [text] : fragment.Children.SelectMany(static child => TextsOf(child.Fragment));
}
