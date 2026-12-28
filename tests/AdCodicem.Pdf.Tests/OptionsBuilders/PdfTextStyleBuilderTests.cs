using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfTextStyleBuilderTests() : OptionsBuilderTests<PdfTextStyle, PdfTextStyleBuilder>(
[
    new("InFamily", builder => builder.InFamily(PdfFontFamily.Create("Lato"), PdfFontFamily.Serif), options => options with { Font = PdfTextFont.OfFamily(PdfFontFamily.Create("Lato"), PdfFontFamily.Serif) }),
    new("UseStandardFont", builder => builder.UseStandardFont(PdfStandardFont.TimesRoman), options => options with { Font = PdfTextFont.Standard(PdfStandardFont.TimesRoman) }),
    new("OfSize", builder => builder.OfSize(9.5), options => options with { Size = 9.5 }),
    new("Regular", builder => builder.Regular(), options => options with { Weight = PdfFontWeight.Regular }),
    new("Bold", builder => builder.Bold(), options => options with { Weight = PdfFontWeight.Bold }),
    .. Named<PdfFontWeight>().Select(weight => new Verb("OfWeight", builder => builder.OfWeight(weight), options => options with { Weight = weight })),
    new("Upright", builder => builder.Upright(), options => options with { Slope = PdfFontSlope.Upright }),
    new("Italic", builder => builder.Italic(), options => options with { Slope = PdfFontSlope.Italic }),
    new("Oblique", builder => builder.Oblique(), options => options with { Slope = PdfFontSlope.Oblique }),
    .. Named<PdfFontWidth>().Select(width => new Verb("OfWidth", builder => builder.OfWidth(width), options => options with { Width = width })),
    new("Colored", builder => builder.Colored(new PdfRgbColor(1, 0, 0)), options => options with { Color = new PdfRgbColor(1, 0, 0) }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), options => options with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), options => options with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("SpaceCharactersBy", builder => builder.SpaceCharactersBy(-0.1), options => options with { CharacterSpacing = -0.1 }),
    new("SpaceWordsBy", builder => builder.SpaceWordsBy(2), options => options with { WordSpacing = 2 }),
    new("ScaleHorizontallyTo", builder => builder.ScaleHorizontallyTo(80), options => options with { HorizontalScale = 80 }),
    new("Filled", builder => builder.Filled(), options => options with { Painting = PdfTextPainting.Filled }),
    new("Outlined", builder => builder.Outlined(), options => options with { Painting = PdfTextPainting.Outlined }),
    new("Invisible", builder => builder.Invisible(), options => options with { Painting = PdfTextPainting.Invisible }),
    new("SynthesizeStyles", builder => builder.SynthesizeStyles(), options => options with { SynthesizeStyles = true }),
    new("RefuseSynthesis", builder => builder.RefuseSynthesis(), options => options with { SynthesizeStyles = false }),
    new("InLanguage", builder => builder.InLanguage("fr-FR"), options => options with { Language = "fr-FR" }),
    new("WithoutLanguage", builder => builder.WithoutLanguage(), options => options with { Language = null }),
])
{
    protected override PdfTextStyleBuilder Create() => PdfTextStyle.CreateBuilder();

    protected override PdfTextStyle Defaults => PdfTextStyle.Default;

    protected override PdfTextStyleBuilder ToBuilder(PdfTextStyle options) => options.ToBuilder();

    protected override PdfTextStyle Build(PdfTextStyleBuilder builder) => builder.Build();

    /// <summary>The values a value object names.</summary>
    private static IEnumerable<T> Named<T>() =>
        typeof(T).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).Where(field => field.FieldType == typeof(T)).Select(field => (T)field.GetValue(null)!);

    [Fact]
    public void The_families_of_a_font_are_named_in_order_one_at_least()
    {
        var families = new PdfFamilyTextFont((PdfFontFamily)"Lato", PdfFontFamily.Serif);

        families.Families.Should().Equal((PdfFontFamily)"Lato", PdfFontFamily.Serif);
        families.ToString().Should().Be("Lato, serif");
        FluentActions.Invoking(() => new PdfFamilyTextFont()).Should().Throw<ArgumentException>().WithParameterName("families").WithMessage("*one family at least*");
        FluentActions.Invoking(() => new PdfFamilyTextFont(PdfFontFamily.Serif, default)).Should().Throw<ArgumentException>().WithParameterName("families").WithMessage("*names none*");
    }
}
