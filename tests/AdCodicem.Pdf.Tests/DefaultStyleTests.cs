using System.Diagnostics;
using System.Globalization;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="DefaultStyle"/> reads of the default style of a free text.</summary>
public sealed class DefaultStyleTests
{
    [Theory]
    [InlineData("font-size:14pt", 14)]
    [InlineData(" Font-Size : 14PT ", 14)]
    [InlineData("font-size:14", 14)]
    [InlineData("font-size:16px", 12)]
    [InlineData("font-size:1in", 72)]
    [InlineData("font-size:2.54cm", 72)]
    [InlineData("font-size:25.4mm", 72)]
    [InlineData("font-size:1pc", 12)]
    [InlineData("font: 14.0pt Helv", 14)]
    [InlineData("font: Helv 14.0pt", 14)]
    [InlineData("font: 14pt/normal Helv", 14)]
    [InlineData("font: 700 14 Helv", 14)]
    [InlineData("font-size:9pt; font-size:14pt", 14)]
    public void A_size_is_read_in_points(string text, double size)
    {
        var style = DefaultStyle.Read(text);

        style.Size!.Value.Value.Should().BeApproximately(size, 1e-9);
        style.AsksMore.Should().BeFalse();
    }

    [Theory]
    [InlineData("font-size:1.2em")]
    [InlineData("font-size:120%")]
    [InlineData("font-size:large")]
    [InlineData("font-size:0")]
    [InlineData("font-size:-3pt")]
    [InlineData("font-size:1e3pt")]
    [InlineData("font-size:2000000000pt")]
    [InlineData("font-size:")]
    [InlineData("font-size:1.2.3pt")]
    [InlineData("font: 0pt Helv")]
    public void A_size_that_is_none_is_asked_for_and_not_read(string text)
    {
        var style = DefaultStyle.Read(text);

        style.Size.Should().BeNull();
        style.AsksMore.Should().BeTrue();
    }

    [Theory]
    [InlineData("font-weight:bold", 700, null)]
    [InlineData("font-weight:bolder", 700, null)]
    [InlineData("font-weight:lighter", 100, null)]
    [InlineData("font-weight:normal", 400, null)]
    [InlineData("font-weight:650", 650, null)]
    [InlineData("font-style:italic", null, PdfFontSlope.Italic)]
    [InlineData("font-style:oblique", null, PdfFontSlope.Oblique)]
    [InlineData("font-style:NORMAL", null, PdfFontSlope.Upright)]
    [InlineData("font: italic bold 12pt Arial", 700, PdfFontSlope.Italic)]
    [InlineData("font: Arial 300 oblique 12pt", 300, PdfFontSlope.Oblique)]
    [InlineData("font: normal normal 12pt Arial", 400, PdfFontSlope.Upright)]
    [InlineData("font-weight:bold;font: 12pt Arial", 400, PdfFontSlope.Upright)]
    [InlineData("font: 12pt Arial;font-weight:bold", 700, PdfFontSlope.Upright)]
    public void A_weight_and_a_slant_are_read(string text, int? weight, PdfFontSlope? slope)
    {
        var style = DefaultStyle.Read(text);

        style.Weight?.Value.Should().Be(weight);
        (style.Weight is null).Should().Be(weight is null);
        style.Slope.Should().Be(slope);
        style.AsksMore.Should().BeFalse();
    }

    [Theory]
    [InlineData("font-family:Arial", "Arial")]
    [InlineData("font-family: 'Times New Roman' , serif", "Times New Roman|serif")]
    [InlineData("font-family:\"A;b,c:d\"", "A;b,c:d")]
    [InlineData("font-family:'It\\'s \\\\'", "It's \\")]
    [InlineData("font-family:'a\\',b'", "a',b")]
    [InlineData("font-family:'\\'", "\\")]
    [InlineData("font: 'Arial' ,sans-serif 14.00pt", "Arial|sans-serif")]
    [InlineData("font: bold 12pt Times  New Roman,serif", "Times  New Roman|serif")]
    [InlineData("font: 12pt 'A''B' C", "A|B|C")]
    [InlineData("font-family:A;font-family:B", "B")]
    [InlineData("font-family:A;font: 12pt B", "B")]
    [InlineData("font-family:a,b,c,d,e,f,g,h,i,j", "a|b|c|d|e|f|g|h")]
    [InlineData("font-family:,,", "")]
    public void Families_are_read_in_order(string text, string families)
    {
        var style = DefaultStyle.Read(text);

        string.Join('|', style.Families).Should().Be(families);
        style.AsksMore.Should().BeFalse();
    }

    [Theory]
    [InlineData("color:#c00000", 0.7529, 0, 0)]
    [InlineData("color:#F0a", 1, 0, 0.6667)]
    [InlineData("color:rgb(255, 0 ,51)", 1, 0, 0.2)]
    [InlineData("color:RGB(100%,0%,300%)", 1, 0, 1)]
    [InlineData("color:rgb(300,-3,0)", 1, 0, 0)]
    [InlineData("color:rgb(-3,300,0)", 0, 1, 0)]
    [InlineData("color:Navy", 0, 0, 0.502)]
    [InlineData("color:#808080", 0.502, 0.502, 0.502)]
    [InlineData("color:black", 0, 0, 0)]
    public void A_color_is_read(string text, double red, double green, double blue)
    {
        var style = DefaultStyle.Read(text);

        var (r, g, b) = style.Color! switch
        {
            PdfGrayColor gray => (gray.Level, gray.Level, gray.Level),
            PdfRgbColor rgb => (rgb.Red, rgb.Green, rgb.Blue),
            PdfCmykColor => throw new UnreachableException(),
        };
        (style.Color is PdfGrayColor).Should().Be(red == green && green == blue);
        r.Should().BeApproximately(red, 1e-4);
        g.Should().BeApproximately(green, 1e-4);
        b.Should().BeApproximately(blue, 1e-4);
        style.AsksMore.Should().BeFalse();
    }

    [Theory]
    [InlineData("text-align:left", PdfTextAlignment.Left)]
    [InlineData("text-align:CENTER", PdfTextAlignment.Center)]
    [InlineData("text-align:right", PdfTextAlignment.Right)]
    [InlineData("color:red", null)]
    public void An_alignment_is_read(string text, PdfTextAlignment? alignment) => DefaultStyle.Read(text).Alignment.Should().Be(alignment);

    [Theory]
    [InlineData("color:#12345")]
    [InlineData("color:#12")]
    [InlineData("color:#gggggg")]
    [InlineData("color:rgb(1,2)")]
    [InlineData("color:rgb(1,2,3,4)")]
    [InlineData("color:rgb(1,2,x)")]
    [InlineData("color:rgb(1,x,3)")]
    [InlineData("color:rgb(x%,2,3)")]
    [InlineData("color:rgb(1,2,3")]
    [InlineData("color:rgb(1,2,33")]
    [InlineData("color:rgb(NaN,2,3)")]
    [InlineData("color:rebeccapurple")]
    [InlineData("text-align:justify")]
    [InlineData("text-decoration:underline")]
    [InlineData("margin:0 0 3pt")]
    [InlineData("text-valign:middle")]
    [InlineData("margin:top")]
    [InlineData("font-weight:0")]
    [InlineData("font-weight:1001")]
    [InlineData("font-weight:heavy")]
    [InlineData("font-style:oblique 10deg")]
    [InlineData("font-family:'Arial")]
    [InlineData("font-family:'")]
    [InlineData("font-family:'a\nb'")]
    [InlineData("font: 12pt / 14pt Arial")]
    [InlineData("nothing")]
    public void What_is_not_read_is_asked_for(string text) => DefaultStyle.Read(text).AsksMore.Should().BeTrue();

    /// <summary>The height of a line is told apart: Acrobat writes one in each rich text.</summary>
    [Theory]
    [InlineData("font: 12pt/14pt Arial", true)]
    [InlineData("font: 12pt/normal Arial", false)]
    [InlineData("line-height:14pt", true)]
    [InlineData("line-height:normal", false)]
    [InlineData("line-height:14pt;line-height:normal", false)]
    [InlineData("line-height:14pt;font: 12pt Arial", false)]
    public void The_height_of_a_line_is_asked_for(string text, bool isAsked) =>
        DefaultStyle.Read(text).Should().Match<DefaultStyle>(style => style.AsksHeight == isAsked && !style.AsksMore);

    [Theory]
    [InlineData("")]
    [InlineData(" ;; ")]
    [InlineData("text-decoration:none;font-stretch:Normal;margin:0pt 0 0px;line-height:normal;height:auto;-xfa-tab:3")]
    [InlineData("vertical-align:top;text-valign:TOP")]
    public void What_says_nothing_of_the_words_is_passed_over(string text) =>
        DefaultStyle.Read(text).Should().Match<DefaultStyle>(style => !style.AsksMore && style.Size == null && style.Color == null && style.Families.Count == 0);

    [Fact]
    public void A_family_whose_name_is_longer_than_any_is_asked_for_and_not_read()
    {
        DefaultStyle.Read("font-family:" + new string('a', 127)).Families.Should().ContainSingle();
        DefaultStyle.Read("font-family:" + new string('a', 128)).Should().Match<DefaultStyle>(style => style.Families.Count == 0 && style.AsksMore);
    }

    /// <summary>A string of any characters is read to its end, and says the same whatever the culture.</summary>
    [Fact]
    public void Any_text_is_read_alike_in_every_culture()
    {
        var parts = Gen.Elements("font", "FONT-FAMILY", "font-size", "color", "text-align", ":", ";", "'", "\"", "\\", ",", " ", "\t", "/", "#", "rgb(", ")", "1.5pt", "italic", "ıİ", "a", "%", "-", "700", "\0");
        var culture = CultureInfo.CurrentCulture;

        try
        {
            Check.One(Config.QuickThrowOnFailure.WithMaxTest(2000), Prop.ForAll(parts.ListOf().Select(static text => string.Concat(text)).ToArbitrary(), static text =>
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                var turkish = DefaultStyle.Read(text);
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                var invariant = DefaultStyle.Read(text);

                turkish.Families.Should().Equal(invariant.Families);
                (turkish.Size, turkish.Weight, turkish.Slope, turkish.Color, turkish.Alignment, turkish.AsksMore)
                    .Should().Be((invariant.Size, invariant.Weight, invariant.Slope, invariant.Color, invariant.Alignment, invariant.AsksMore));
            }));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>One pass whatever the text: each of these would be quadratic if a part were looked for from the start again.</summary>
    [Theory]
    [InlineData("font:a ")]
    [InlineData("'")]
    [InlineData("font:'a',")]
    [InlineData(";")]
    [InlineData("font-family:a,")]
    [InlineData("\\'\"")]
    [InlineData("1")]
    public void A_text_of_megabytes_is_read_once(string part)
    {
        var text = "font:" + string.Concat(Enumerable.Repeat(part, 2_000_000 / part.Length));

        DefaultStyle.Read(text).Families.Count.Should().BeLessThanOrEqualTo(8);
    }
}
