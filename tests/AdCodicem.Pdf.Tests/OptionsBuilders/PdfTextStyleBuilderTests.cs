using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfTextStyleBuilderTests() : OptionsBuilderTests<PdfTextStyle, PdfTextStyleBuilder>(
[
    new("InFamily", builder => builder.InFamily(PdfFontFamily.Create("Lato"), PdfFontFamily.Serif), options => options with
    {
        Font = options.Font is PdfFamilyTextFont { Weight: var weight, Width: var width, Slope: var slope, SynthesizeStyles: var synthesizes }
            ? new PdfFamilyTextFont(PdfFontFamily.Create("Lato"), PdfFontFamily.Serif) { Weight = weight, Width = width, Slope = slope, SynthesizeStyles = synthesizes }
            : new PdfFamilyTextFont(PdfFontFamily.Create("Lato"), PdfFontFamily.Serif),
    }),
    new("OfSize", builder => builder.OfSize(9.5), options => options with { Size = (PdfLength)9.5 }),
    new("Regular", builder => builder.Regular(), options => Asking(options, font => font with { Weight = PdfFontWeight.Regular }, PdfStandardFont.TimesRoman)),
    new("Bold", builder => builder.Bold(), options => Asking(options, font => font with { Weight = PdfFontWeight.Bold }, PdfStandardFont.TimesBold)),
    .. Named<PdfFontWeight>().Select(weight => new Verb("OfWeight", builder => builder.OfWeight(weight), options => Asking(options, font => font with { Weight = weight }, weight == PdfFontWeight.Bold ? PdfStandardFont.TimesBold : PdfStandardFont.TimesRoman))
    {
        IsTaken = options => options.Font is PdfFamilyTextFont || weight == PdfFontWeight.Regular || weight == PdfFontWeight.Bold,
    }),
    new("Upright", builder => builder.Upright(), options => Asking(options, font => font with { Slope = PdfFontSlope.Upright }, PdfStandardFont.TimesRoman)),
    new("Italic", builder => builder.Italic(), options => Asking(options, font => font with { Slope = PdfFontSlope.Italic }, PdfStandardFont.TimesItalic)),
    new("Oblique", builder => builder.Oblique(), options => Asking(options, font => font with { Slope = PdfFontSlope.Oblique }, PdfStandardFont.TimesItalic)),
    .. Named<PdfFontWidth>().Select(width => new Verb("OfWidth", builder => builder.OfWidth(width), options => Asking(options, font => font with { Width = width }, PdfStandardFont.TimesRoman))
    {
        IsTaken = options => options.Font is PdfFamilyTextFont || width == PdfFontWidth.Normal,
    }),
    new("Colored", builder => builder.Colored(new PdfRgbColor(1, 0, 0)), options => options with { Color = new PdfRgbColor(1, 0, 0) }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), options => options with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), options => options with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("SpaceCharactersBy", builder => builder.SpaceCharactersBy(-0.1), options => options with { CharacterSpacing = -0.1 }),
    new("SpaceWordsBy", builder => builder.SpaceWordsBy(2), options => options with { WordSpacing = 2 }),
    new("ScaleHorizontallyTo", builder => builder.ScaleHorizontallyTo(80), options => options with { HorizontalScale = 80 }),
    new("Filled", builder => builder.Filled(), options => options with { Painting = PdfTextPainting.Filled }),
    new("Outlined", builder => builder.Outlined(), options => options with { Painting = PdfTextPainting.Outlined }),
    new("Invisible", builder => builder.Invisible(), options => options with { Painting = PdfTextPainting.Invisible }),
    new("SynthesizeStyles", builder => builder.SynthesizeStyles(), options => Asking(options, font => font with { SynthesizeStyles = true }, PdfStandardFont.TimesRoman)) { IsTaken = options => options.Font is PdfFamilyTextFont },
    new("RefuseSynthesis", builder => builder.RefuseSynthesis(), options => Asking(options, font => font with { SynthesizeStyles = false }, PdfStandardFont.TimesRoman)) { IsTaken = options => options.Font is PdfFamilyTextFont },
    new("InLanguage", builder => builder.InLanguage((PdfLanguage)"fr-FR"), options => options with { Language = (PdfLanguage)"fr-FR" }),
    new("WithoutLanguage", builder => builder.WithoutLanguage(), options => options with { Language = null }),

    // Last: it refuses some of the verbs above.
    new("UseStandardFont", builder => builder.UseStandardFont(PdfStandardFont.TimesRoman), options => options with { Font = PdfTextFont.Standard(PdfStandardFont.TimesRoman) }),
])
{
    protected override PdfTextStyleBuilder Create() => PdfTextStyle.CreateBuilder();

    protected override PdfTextStyle Defaults => PdfTextStyle.Default;

    protected override PdfTextStyleBuilder ToBuilder(PdfTextStyle options) => options.ToBuilder();

    protected override PdfTextStyle Build(PdfTextStyleBuilder builder) => builder.Build();

    /// <summary>The values a value object names.</summary>
    private static IEnumerable<T> Named<T>() =>
        typeof(T).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static).Where(field => field.FieldType == typeof(T)).Select(field => (T)field.GetValue(null)!);

    /// <summary>What a verb of the font makes of a style: the same families asked for something else, or <paramref name="standard"/>, of Times-Roman's family.</summary>
    private static PdfTextStyle Asking(PdfTextStyle options, Func<PdfFamilyTextFont, PdfFamilyTextFont> asks, PdfStandardFont standard) => options with
    {
        Font = options.Font switch
        {
            PdfFamilyTextFont font => asks(font),
            PdfStandardTextFont => PdfTextFont.Standard(standard),
        },
    };

    [Theory]
    [InlineData("Helvetica", "Helvetica-Bold", "Helvetica-Oblique", "Helvetica-BoldOblique")]
    [InlineData("Times-Roman", "Times-Bold", "Times-Italic", "Times-BoldItalic")]
    [InlineData("Courier", "Courier-Bold", "Courier-Oblique", "Courier-BoldOblique")]
    public void A_standard_font_is_exchanged_for_the_one_of_its_family_that_is_as_asked(string regular, string bold, string leaning, string both)
    {
        foreach (var start in new[] { regular, bold, leaning, both })
        {
            var (isBold, isLeaning) = (start == bold || start == both, start == leaning || start == both);

            FontAfter(start, style => style.Bold()).Should().Be(isLeaning ? both : bold);
            FontAfter(start, style => style.OfWeight(PdfFontWeight.Bold)).Should().Be(isLeaning ? both : bold);
            FontAfter(start, style => style.Regular()).Should().Be(isLeaning ? leaning : regular);
            FontAfter(start, style => style.OfWeight(PdfFontWeight.Regular)).Should().Be(isLeaning ? leaning : regular);
            FontAfter(start, style => style.Italic()).Should().Be(isBold ? both : leaning);
            FontAfter(start, style => style.Oblique()).Should().Be(isBold ? both : leaning);
            FontAfter(start, style => style.Upright()).Should().Be(isBold ? bold : regular);
            FontAfter(start, style => style.OfWidth(PdfFontWidth.Normal)).Should().Be(start);
        }
    }

    [Theory]
    [InlineData("Symbol")]
    [InlineData("ZapfDingbats")]
    public void A_font_of_symbols_is_regular_and_upright_alone(string name)
    {
        FontAfter(name, style => style.Regular().Upright().OfWeight(PdfFontWeight.Regular).OfWidth(PdfFontWidth.Normal)).Should().Be(name);
        Refuses(name, style => style.Bold(), "one face");
        Refuses(name, style => style.OfWeight(PdfFontWeight.Bold), "one face");
        Refuses(name, style => style.Italic(), "one face");
        Refuses(name, style => style.Oblique(), "one face");
    }

    [Fact]
    public void What_no_standard_font_is_is_refused_with_what_to_do()
    {
        Refuses("Helvetica", style => style.OfWeight(PdfFontWeight.SemiBold), "no weight 600: InFamily");
        Refuses("Symbol", style => style.OfWeight(PdfFontWeight.Light), "one face");
        Refuses("Helvetica", style => style.OfWidth(PdfFontWidth.Condensed), "normal width alone: InFamily");
        Refuses("Helvetica", style => style.SynthesizeStyles(), "after InFamily");
        Refuses("Helvetica", style => style.RefuseSynthesis(), "after InFamily");
        FluentActions.Invoking(() => Of("Helvetica").OfWeight(default)).Should().Throw<ArgumentException>().WithParameterName("weight");
        FluentActions.Invoking(() => Of("Helvetica").OfWidth(default)).Should().Throw<ArgumentException>().WithParameterName("width");
    }

    [Fact]
    public void A_standard_font_replaces_what_was_said_of_the_font_before_it_and_a_family_starts_anew_after_one()
    {
        PdfTextStyle.CreateBuilder().Bold().Italic().UseStandardFont(PdfStandardFont.Helvetica).Build().Font.Should().Be(PdfTextFont.Standard(PdfStandardFont.Helvetica));
        PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.HelveticaBold).InFamily(PdfFontFamily.Serif).Build().Font.Should().Be(PdfTextFont.OfFamily(PdfFontFamily.Serif));
        PdfTextStyle.CreateBuilder().Bold().RefuseSynthesis().InFamily(PdfFontFamily.Serif).Build().Font.Should()
            .Be(PdfTextFont.OfFamily(PdfFontFamily.Serif) with { Weight = PdfFontWeight.Bold, SynthesizeStyles = false });
    }

    [Fact]
    public void A_font_of_families_says_the_face_it_asks_for()
    {
        var font = PdfTextFont.OfFamily((PdfFontFamily)"Inter", PdfFontFamily.Serif);

        font.ToString().Should().Be("Inter, serif (weight 400, width 100, Upright, synthesized)");
        (font with { Weight = PdfFontWeight.Bold, Width = PdfFontWidth.SemiCondensed, Slope = PdfFontSlope.Italic, SynthesizeStyles = false }).ToString()
            .Should().Be("Inter, serif (weight 700, width 87.5, Italic, not synthesized)");
    }

    [Fact]
    public void Two_fonts_are_equal_where_they_ask_the_same_families_for_the_same_face()
    {
        var font = PdfTextFont.OfFamily(PdfFontFamily.Serif);
        PdfFamilyTextFont[] others =
        [
            PdfTextFont.OfFamily(PdfFontFamily.SansSerif),
            font with { Weight = PdfFontWeight.Bold },
            font with { Width = PdfFontWidth.Condensed },
            font with { Slope = PdfFontSlope.Italic },
            font with { SynthesizeStyles = false },
        ];

        PdfTextFont.OfFamily(PdfFontFamily.Serif).Should().Be(font).And.Subject.GetHashCode().Should().Be(font.GetHashCode());
        others.Should().NotContain(font).And.OnlyHaveUniqueItems();
        others.Append(font).Select(other => other.GetHashCode()).Should().OnlyHaveUniqueItems();
    }

    private static PdfTextStyleBuilder Of(string standard) => PdfTextStyle.CreateBuilder().UseStandardFont((PdfStandardFont)standard);

    private static string FontAfter(string standard, Func<PdfTextStyleBuilder, PdfTextStyleBuilder> says) => says(Of(standard)).Build().Font.ToString();

    private static void Refuses(string standard, Func<PdfTextStyleBuilder, PdfTextStyleBuilder> says, string message)
    {
        var builder = Of(standard);

        FluentActions.Invoking(() => says(builder)).Should().Throw<InvalidOperationException>().WithMessage($"The standard font {standard}*{message}*");
        builder.Build().Font.ToString().Should().Be(standard, "what is refused changes nothing");
    }

    [Fact]
    public void The_families_of_a_font_are_named_in_order_one_at_least()
    {
        var families = new PdfFamilyTextFont((PdfFontFamily)"Lato", PdfFontFamily.Serif);

        families.Families.Should().Equal((PdfFontFamily)"Lato", PdfFontFamily.Serif);
        FluentActions.Invoking(() => new PdfFamilyTextFont()).Should().Throw<ArgumentException>().WithParameterName("families").WithMessage("*one family at least*");
        FluentActions.Invoking(() => new PdfFamilyTextFont(PdfFontFamily.Serif, default)).Should().Throw<ArgumentException>().WithParameterName("families").WithMessage("*names none*");
    }
}
