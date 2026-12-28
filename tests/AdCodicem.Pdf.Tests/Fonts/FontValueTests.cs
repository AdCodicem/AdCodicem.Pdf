using AdCodicem.Pdf.Fonts;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>The value objects that name a face (ADR 72): <see cref="PdfFontFamily"/>, <see cref="PdfFontWeight"/> and <see cref="PdfFontWidth"/>.</summary>
public class FontValueTests
{
    [Fact]
    public void A_family_is_one_whatever_its_case_and_the_space_around_it()
    {
        var family = PdfFontFamily.Create("  Noto Sans ");

        family.Value.Should().Be("Noto Sans");
        family.Should().Be(PdfFontFamily.Create("NOTO SANS")).And.NotBe(PdfFontFamily.Create("Noto Serif"));
        family.GetHashCode().Should().Be(PdfFontFamily.Create("noto sans").GetHashCode());
        ((PdfFontFamily)"Noto Sans").Should().Be(family);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Noto\nSans")]
    [InlineData("Noto\0Sans")]
    public void A_family_without_a_name_or_with_a_control_character_is_refused(string name)
    {
        PdfFontFamily.TryCreate(name, out _).Should().BeFalse();
        FluentActions.Invoking(() => PdfFontFamily.Create(name)).Should().Throw<ValueObjectException>();
    }

    [Fact]
    public void The_generic_families_are_css_s()
    {
        new[] { PdfFontFamily.Serif, PdfFontFamily.SansSerif, PdfFontFamily.Monospace }.Select(family => family.Value)
            .Should().Equal("serif", "sans-serif", "monospace");
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(450, true)]
    [InlineData(1000, true)]
    [InlineData(0, false)]
    [InlineData(1001, false)]
    [InlineData(-400, false)]
    public void A_weight_is_from_1_to_1000(int value, bool accepted)
    {
        PdfFontWeight.TryCreate(value, out var weight).Should().Be(accepted);

        if (accepted)
        {
            int read = weight;
            read.Should().Be(value);
            ((PdfFontWeight)value).Should().Be(weight);
        }
    }

    [Fact]
    public void The_named_weights_are_css_s_nine_in_order()
    {
        PdfFontWeight[] named =
        [
            PdfFontWeight.Thin, PdfFontWeight.ExtraLight, PdfFontWeight.Light, PdfFontWeight.Regular, PdfFontWeight.Medium,
            PdfFontWeight.SemiBold, PdfFontWeight.Bold, PdfFontWeight.ExtraBold, PdfFontWeight.Black,
        ];

        named.Select(weight => weight.Value).Should().Equal(100, 200, 300, 400, 500, 600, 700, 800, 900);
        named.Should().BeInAscendingOrder();
    }

    [Theory]
    [InlineData(0.5, true)]
    [InlineData(100, true)]
    [InlineData(1000, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    public void A_width_is_a_percentage_above_zero(double value, bool accepted)
    {
        PdfFontWidth.TryCreate(value, out var width).Should().Be(accepted);

        if (accepted)
        {
            width.Value.Should().Be(value);
        }
    }

    [Fact]
    public void The_named_widths_are_css_s_nine_in_order()
    {
        PdfFontWidth[] named =
        [
            PdfFontWidth.UltraCondensed, PdfFontWidth.ExtraCondensed, PdfFontWidth.Condensed, PdfFontWidth.SemiCondensed, PdfFontWidth.Normal,
            PdfFontWidth.SemiExpanded, PdfFontWidth.Expanded, PdfFontWidth.ExtraExpanded, PdfFontWidth.UltraExpanded,
        ];

        named.Select(width => width.Value).Should().Equal(50, 62.5, 75, 87.5, 100, 112.5, 125, 150, 200);
    }
}
