using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>What the units of a font are worth where there is none yet, which the initial style is computed with.</summary>
public class LengthContextTests
{
    [Fact]
    public void Without_a_font_its_units_are_those_assumed_and_a_line_has_no_height()
    {
        var lengths = new LengthContext(new NoMeasures(), new CssSteps(int.MaxValue, SilentCssReport.Instance), 800, 1000) { FontSize = 10 };

        lengths.PixelsOf(LengthUnit.Ex).Should().Be(FontRatios.Assumed.XHeight * 10);
        lengths.PixelsOf(LengthUnit.Rch).Should().Be(FontRatios.Assumed.ZeroWidth * 10);
        lengths.PixelsOf(LengthUnit.Lh).Should().Be(0);
    }

    /// <summary>Is never asked.</summary>
    private sealed class NoMeasures : IFontMeasures
    {
        public FontRatios RatiosOf(FontGroup font, CssSteps steps) => throw new InvalidOperationException("There is no font.");
    }
}
