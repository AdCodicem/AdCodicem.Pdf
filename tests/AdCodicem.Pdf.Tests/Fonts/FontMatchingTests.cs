using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>Which face of a family a style takes: the steps of CSS Fonts 4, 5.2, one by one.</summary>
public class FontMatchingTests
{
    // Width is given as OS/2 has it, from 1, ultra condensed, to 9, ultra expanded; 5 is normal.
    [Theory]
    [InlineData(100, new[] { 3, 4, 5, 6 }, 5)]
    [InlineData(100, new[] { 3, 4, 6 }, 4)]
    [InlineData(100, new[] { 7, 6, 9 }, 6)]
    [InlineData(75, new[] { 1, 2, 4, 5 }, 2)]
    [InlineData(75, new[] { 5, 4, 9 }, 4)]
    [InlineData(125, new[] { 6, 9, 5 }, 9)]
    [InlineData(125, new[] { 4, 5, 6 }, 6)]
    [InlineData(112.5, new[] { 1, 6, 7 }, 6)]
    public void The_nearest_width_is_taken_narrower_first_for_a_normal_or_a_narrow_one_and_wider_first_for_a_wide_one(double asked, int[] held, int expected)
    {
        var registry = RegistryOf([.. held.Select(width => FaceFile.Of("Test", "a", width: width))]);

        FaceOf(registry, style => style.OfWidth((PdfFontWidth)asked)).Should().BeSameAs(registry.Faces[Array.IndexOf(held, expected)]);
    }

    [Theory]
    [InlineData(PdfFontSlope.Upright, new[] { 0x200, 1, 0 }, 0)]
    [InlineData(PdfFontSlope.Upright, new[] { 1, 0x200 }, 0x200)]
    [InlineData(PdfFontSlope.Italic, new[] { 0, 0x200, 1 }, 1)]
    [InlineData(PdfFontSlope.Italic, new[] { 0, 0x200 }, 0x200)]
    [InlineData(PdfFontSlope.Oblique, new[] { 0, 1, 0x200 }, 0x200)]
    [InlineData(PdfFontSlope.Oblique, new[] { 0, 1 }, 1)]
    public void The_slope_asked_is_taken_then_the_other_way_to_lean_before_an_upright_face(PdfFontSlope asked, int[] held, int expected)
    {
        var registry = RegistryOf([.. held.Select(selection => FaceFile.Of("Test", "a", selection: selection))]);

        var style = PdfTextStyle.Default with { Font = PdfTextFont.OfFamily((PdfFontFamily)"Test"), Slope = asked };
        registry.Resolve("a", style)[0].Face.Should().BeSameAs(registry.Faces[Array.IndexOf(held, expected)]);
    }

    [Theory]
    [InlineData(400, new[] { 300, 500, 600 }, 500)]
    [InlineData(400, new[] { 200, 300, 600 }, 300)]
    [InlineData(400, new[] { 900, 700, 600 }, 600)]
    [InlineData(500, new[] { 300, 400, 600 }, 400)]
    [InlineData(500, new[] { 700, 600 }, 600)]
    [InlineData(450, new[] { 400, 460, 500, 600 }, 460)]
    [InlineData(450, new[] { 400, 501 }, 400)]
    [InlineData(300, new[] { 100, 200, 400 }, 200)]
    [InlineData(300, new[] { 700, 400 }, 400)]
    [InlineData(700, new[] { 600, 800, 900 }, 800)]
    [InlineData(700, new[] { 300, 400, 600 }, 600)]
    [InlineData(501, new[] { 500, 900 }, 900)]
    [InlineData(399, new[] { 300, 400 }, 300)]
    public void The_nearest_weight_is_taken_on_the_side_css_looks_at_first(int asked, int[] held, int expected)
    {
        var registry = RegistryOf([.. held.Select(weight => FaceFile.Of("Test", "a", weight))]);

        FaceOf(registry, style => style.OfWeight((PdfFontWeight)asked)).Weight.Value.Should().Be(expected);
    }

    [Fact]
    public void A_width_counts_before_a_slope_and_a_slope_before_a_weight()
    {
        var registry = RegistryOf(
            FaceFile.Of("Test", "a", 700, 3, selection: 1),
            FaceFile.Of("Test", "a", 700),
            FaceFile.Of("Test", "a", 100, selection: 1));

        FaceOf(registry, style => style.Bold().Italic()).Should().BeSameAs(registry.Faces[2]);
        FaceOf(registry, style => style.Bold()).Should().BeSameAs(registry.Faces[1]);
        FaceOf(registry, style => style.OfWidth(PdfFontWidth.Condensed)).Should().BeSameAs(registry.Faces[0]);
    }

    [Theory]
    [InlineData(700, 400, true)]
    [InlineData(600, 599, true)]
    [InlineData(599, 400, false)]
    [InlineData(900, 600, false)]
    public void A_bold_is_imitated_where_the_family_has_no_bold_face(int asked, int held, bool isImitated)
    {
        var registry = RegistryOf(FaceFile.Of("Test", "a", held));
        var style = Test.OfWeight((PdfFontWeight)asked);

        registry.Resolve("a", style.Build())[0].SynthesizesBold.Should().Be(isImitated);
        registry.Resolve("a", style.RefuseSynthesis().Build())[0].SynthesizesBold.Should().BeFalse();
    }

    [Fact]
    public void A_leaning_face_is_imitated_where_the_family_has_none()
    {
        var upright = RegistryOf(FaceFile.Of("Test", "a"));
        var leaning = RegistryOf(FaceFile.Of("Test", "a", selection: 1));

        upright.Resolve("a", Test.Italic().Build())[0].Should().Match<PdfFontRun>(run => run.SynthesizesOblique && !run.SynthesizesBold);
        upright.Resolve("a", Test.Oblique().Build())[0].SynthesizesOblique.Should().BeTrue();
        upright.Resolve("a", Test.Upright().Build())[0].SynthesizesOblique.Should().BeFalse();
        upright.Resolve("a", Test.Italic().RefuseSynthesis().Build())[0].SynthesizesOblique.Should().BeFalse();
        leaning.Resolve("a", Test.Oblique().Build())[0].SynthesizesOblique.Should().BeFalse();
        leaning.Resolve("a", Test.Upright().Build())[0].SynthesizesOblique.Should().BeFalse();
    }

    [Fact]
    public void A_face_that_says_it_is_regular_and_bold_both_is_the_bold_one()
    {
        // Two bold faces of Noto state the weight 400, and are bold in OS/2 and in head (#1254).
        var registry = RegistryOf(FaceFile.Of("Test", "a", 400), FaceFile.Of("Test", "a", 400, selection: 0x20, style: 1));

        registry.Faces.Select(face => face.Weight).Should().Equal(PdfFontWeight.Regular, PdfFontWeight.Bold);
        registry.Diagnostics.Should().BeEmpty();
        registry.Resolve("a", Test.Bold().Build()).Should().ContainSingle()
            .Which.Should().Match<PdfFontRun>(run => run.Face == registry.Faces[1] && !run.SynthesizesBold);
    }

    [Theory]
    [InlineData(400, 0x20, 0)]
    [InlineData(400, 0, 1)]
    [InlineData(300, 0x20, 1)]
    [InlineData(600, 0x20, 1)]
    public void A_weight_that_one_table_alone_contradicts_or_that_is_no_regular_one_stands(int weight, int selection, int style)
    {
        RegistryOf(FaceFile.Of("Test", "a", weight, selection: selection, style: style)).Faces[0].Weight.Value.Should().Be(weight);
    }

    private static PdfTextStyleBuilder Test => PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Test");

    private static PdfFontRegistry RegistryOf(params FontFile[] fonts) => new(options =>
    {
        foreach (var font in fonts)
        {
            options.AddFont(font.ToArray());
        }
    });

    private static PdfFontFace FaceOf(PdfFontRegistry registry, Func<PdfTextStyleBuilder, PdfTextStyleBuilder> style) =>
        registry.Resolve("a", style(Test).Build()).Should().ContainSingle().Which.Face;
}
