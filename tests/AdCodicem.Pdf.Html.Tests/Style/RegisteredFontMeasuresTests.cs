using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>What units of a font are worth with the fonts an application registered, here Liberation's.</summary>
public class RegisteredFontMeasuresTests
{
    private static readonly PdfFontRegistry Fonts = new(builder => builder.AddLiberationFonts());

    [Theory]
    [InlineData("serif", "ch", 50)]
    [InlineData("monospace", "ch", 60)]
    [InlineData("sans-serif", "ch", 55.6)]
    [InlineData("ui-sans-serif", "ch", 55.6)]
    [InlineData("system-ui", "ch", 55.6)]
    [InlineData("\"Nowhere\", monospace", "ch", 60)]
    [InlineData("Nowhere, cursive, monospace", "ch", 60)]
    [InlineData("cursive", "ch", 50)]
    [InlineData("\" \", monospace", "ch", 60)]
    [InlineData("\"serif\", monospace", "ch", 60)]
    [InlineData("\"Sans-Serif\", monospace", "ch", 60)]
    [InlineData("\" serif\", monospace", "ch", 60)]
    [InlineData("\"monospace\", sans-serif", "ch", 55.6)]
    [InlineData("\"cursive\", monospace", "ch", 60)]
    [InlineData("\"Liberation Mono\"", "ch", 60)]
    [InlineData("\"a\\1 b\", monospace", "ch", 60)]
    [InlineData("sans-serif", "rlh", 114.9)]
    [InlineData("sans-serif", "ex", 52.8)]
    [InlineData("serif", "ex", 45.9)]
    [InlineData("sans-serif", "cap", 68.8)]
    [InlineData("sans-serif", "ic", 100)]
    [InlineData("sans-serif", "lh", 114.9)]
    [InlineData("serif", "rch", 50)]
    public void A_unit_is_of_the_font_an_element_has(string family, string unit, double expected)
    {
        var bench = new StyleBench(fonts: new RegisteredFontMeasures(Fonts));
        var style = bench.Resolve($"font: 100px/normal {family}; width: 1{unit}");

        ((LengthValue)style.Box.Width).Pixels.Should().BeApproximately(expected, 0.6);
    }

    [Theory]
    [InlineData("", "Regular")]
    [InlineData("font-weight: 700", "Bold")]
    [InlineData("font-style: italic", "Italic")]
    [InlineData("font-style: oblique", "Italic")]
    [InlineData("font-style: oblique 10deg", "Italic")]
    [InlineData("font-style: oblique 0deg", "Regular")]
    [InlineData("font-weight: 700; font-style: italic; font-width: 0%", "Bold Italic")]
    [InlineData("font-weight: clamp(400, calc(100vw / 1px), 900); font-width: calc(infinity * 1% * sign(1em))", "Bold")]
    public void A_face_is_asked_for_as_the_style_says(string declarations, string expected)
    {
        var font = RegisteredFontMeasures.ToTextFont(new StyleBench().Resolve($"font-family: serif; {declarations}").Font);

        Fonts.Resolve("x", font).Should().ContainSingle().Which.Face.StyleName.Should().Be(expected);
    }

    [Fact]
    public void A_font_is_measured_once_whatever_its_size()
    {
        var fonts = Substitute.For<IPdfFontRegistry>();
        fonts.Resolve(default!, default!).ReturnsForAnyArgs(call => Fonts.Resolve(call.Arg<string>(), call.Arg<PdfFamilyTextFont>()));
        fonts.Measure(default!, default!).ReturnsForAnyArgs(40);
        var bench = new StyleBench(fonts: new RegisteredFontMeasures(fonts));

        for (var size = 1; size < 20; size++)
        {
            bench.Resolve($"font-family: serif; font-size: {size}px; width: 1ch");
        }

        fonts.ReceivedWithAnyArgs(1).Measure(default!, default!);
    }

    /// <summary>A weight is asked for without its fraction, and an angle of slope as one that slopes.</summary>
    [Fact]
    public void Fonts_that_are_asked_for_alike_are_measured_once()
    {
        var fonts = Substitute.For<IPdfFontRegistry>();
        fonts.Resolve(default!, default!).ReturnsForAnyArgs(call => Fonts.Resolve(call.Arg<string>(), call.Arg<PdfFamilyTextFont>()));
        fonts.Measure(default!, default!).ReturnsForAnyArgs(40);
        var bench = new StyleBench(fonts: new RegisteredFontMeasures(fonts));

        for (var index = 1; index < 20; index++)
        {
            bench.Resolve($"font-family: serif; font-weight: {500 + (index / 100d)}; font-style: oblique {index}deg; width: 1ch");
        }

        fonts.ReceivedWithAnyArgs(1).Measure(default!, default!);
    }

    /// <summary>A font takes 32 steps for each of its families, and some for itself: twice those allowed are enough for two families, and not for three.</summary>
    [Theory]
    [InlineData("a, b", true)]
    [InlineData("a, b, c", false)]
    public void A_font_is_measured_as_long_as_there_are_steps(string families, bool isMeasured)
    {
        var fonts = Substitute.For<IPdfFontRegistry>();
        fonts.Resolve(default!, default!).ReturnsForAnyArgs(call => Fonts.Resolve(call.Arg<string>(), call.Arg<PdfFamilyTextFont>()));
        fonts.Measure(default!, default!).ReturnsForAnyArgs(40);
        var measures = new RegisteredFontMeasures(fonts);
        var font = new StyleBench().Resolve($"font-family: {families}").Font;

        var ratios = measures.RatiosOf(font, new CssSteps(72, SilentCssReport.Instance));

        (ratios != FontRatios.Assumed).Should().Be(isMeasured);
        measures.RatiosOf(font, new CssSteps(1_000, SilentCssReport.Instance)).Should().NotBe(FontRatios.Assumed, "what was assumed is not kept");
    }

    /// <summary>The families past those asked for cost nothing: 64 and the font itself take 2,080 steps, and twice 1,050 are enough for them.</summary>
    [Fact]
    public void Families_that_are_not_asked_for_take_no_steps()
    {
        var measures = new RegisteredFontMeasures(Fonts);
        var font = new StyleBench().Resolve($"font-family: serif{string.Concat(Enumerable.Range(0, 500).Select(index => $", a{index}"))}").Font;

        measures.RatiosOf(font, new CssSteps(1_050, SilentCssReport.Instance)).Should().NotBe(FontRatios.Assumed);
    }

    [Fact]
    public void What_a_font_does_not_say_is_assumed()
    {
        var fonts = Substitute.For<IPdfFontRegistry>();
        fonts.Resolve(default!, default!).ReturnsForAnyArgs(call => [new PdfFontRun(Fonts.Faces[0], .., IsMissing: call.Arg<string>() != " ")]);
        var bench = new StyleBench(fonts: new RegisteredFontMeasures(fonts));

        bench.Resolve("font-size: 100px; width: 1ch").ValueOf("width").Should().Be("50px");
        bench.Resolve("font-size: 100px; width: 1ic").ValueOf("width").Should().Be("100px");
    }

    [Fact]
    public void The_measures_of_fonts_are_forgotten_once_there_are_too_many()
    {
        var registry = Substitute.For<IPdfFontRegistry>();
        registry.Resolve(Arg.Any<string>(), Arg.Any<PdfFamilyTextFont>()).Returns(call => Fonts.Resolve(call.ArgAt<string>(0), call.ArgAt<PdfFamilyTextFont>(1)));
        registry.Measure(Arg.Any<string>(), Arg.Any<PdfTextStyle>()).Returns(1);
        var bench = new StyleBench(fonts: new RegisteredFontMeasures(registry));

        int Ask(int family)
        {
            registry.ClearReceivedCalls();
            bench.Resolve($"font-family: family-{family}; width: 1ex");

            return registry.ReceivedCalls().Count();
        }

        Ask(0).Should().BePositive();
        Ask(0).Should().Be(0, "it is kept");

        for (var family = 1; family <= RegisteredFontMeasures.MostKept; family++)
        {
            Ask(family);
        }

        Ask(0).Should().BePositive("it was forgotten with the others");
    }

    [Fact]
    public void A_font_is_asked_for_once_for_all_the_values_of_an_element_and_that_of_the_root_once_for_all_elements()
    {
        var fonts = new CountedMeasures();
        var bench = new StyleBench(fonts: fonts);
        var root = bench.Resolve("font-size: 20px; grid-template-rows: 1lh 2lh 1ex 2ex 1rlh");
        fonts.Count.Should().BeInRange(1, 2);
        fonts.Count = 0;

        for (var index = 1; index <= 20; index++)
        {
            bench.Resolve($"width: {index}rch; height: {index}rlh; margin-left: {index}rex", root);
        }

        fonts.Count.Should().Be(2);
    }

    /// <summary>Counts how many times a font is asked for.</summary>
    private sealed class CountedMeasures : IFontMeasures
    {
        internal int Count { get; set; }

        public FontRatios RatiosOf(FontGroup font, CssSteps steps)
        {
            Count++;

            return FontRatios.Assumed;
        }
    }

    [Fact]
    public void The_families_past_the_most_there_may_be_are_not_asked_for()
    {
        var names = string.Join(", ", Enumerable.Range(1, RegisteredFontMeasures.MostFamilies + 1).Select(index => $"f{index}"));
        var font = RegisteredFontMeasures.ToTextFont(new StyleBench().Resolve($"font-family: {names}").Font);

        font.Families.Should().HaveCount(RegisteredFontMeasures.MostFamilies).And.Contain((PdfFontFamily)"f64");
    }

    [Theory]
    [InlineData("", "f")]
    [InlineData("\"", "1")]
    public void A_name_no_font_has_for_its_length_is_not_asked_for(string quote, string letter)
    {
        var longest = string.Concat(Enumerable.Repeat(letter, 256));
        var font = RegisteredFontMeasures.ToTextFont(new StyleBench().Resolve($"font-family: {quote}{longest}{quote}, {quote}{longest}g{quote}, serif").Font);

        font.Families.Should().Equal((PdfFontFamily)longest, PdfFontFamily.Serif);
    }
}
