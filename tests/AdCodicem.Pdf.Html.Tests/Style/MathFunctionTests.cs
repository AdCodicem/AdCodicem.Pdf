using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Tests;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>The math functions of CSS Values 4, section 10. The answers of the tables are Chromium's, in the six figures it writes.</summary>
public partial class MathFunctionTests
{
    [Theory]
    [InlineData("calc(1px + 2em)", "33px")]
    [InlineData("calc(2 * 3px)", "6px")]
    [InlineData("calc(1px*2 + 3px)", "5px")]
    [InlineData("calc((1px + 2px) * 3)", "9px")]
    [InlineData("calc(1px - (2px - 3px))", "2px")]
    [InlineData("calc(1px - -2px)", "3px")]
    [InlineData("calc(((1px)))", "1px")]
    [InlineData("calc(calc(1px) + 2px)", "3px")]
    [InlineData("calc( 1px + 2px )", "3px")]
    [InlineData("calc(1px + 2px", "3px")]
    [InlineData("CALC(1px)", "1px")]
    [InlineData("calc(6px / 2 / 3)", "1px")]
    [InlineData("calc(1px / 2px * 3px)", "1.5px")]
    [InlineData("calc(1em / 1px * 1px)", "16px")]
    [InlineData("calc(2 / (1 + 1) * 1px)", "1px")]
    [InlineData("min(10px, 1em, 5vw)", "10px")]
    [InlineData("min(10px)", "10px")]
    [InlineData("max(10px, 2em, 5vw)", "40px")]
    [InlineData("max(calc(1px + 1px), 1px + 2px)", "3px")]
    [InlineData("clamp(10px, 5vw, 100px)", "40px")]
    [InlineData("clamp(10px, 5px, 1px)", "10px")]
    [InlineData("clamp(none, 5px, 1px)", "1px")]
    [InlineData("clamp(1px, 5px, none)", "5px")]
    [InlineData("round(15px, 10px)", "20px")]
    [InlineData("round(up, 11px, 10px)", "20px")]
    [InlineData("round(down, 19px, 10px)", "10px")]
    [InlineData("round(to-zero, 19px, 10px)", "10px")]
    [InlineData("round(nearest, 14px, 10px)", "10px")]
    [InlineData("mod(18px, 5px)", "3px")]
    [InlineData("mod(-18px, 5px)", "2px")]
    [InlineData("rem(18px, -5px)", "3px")]
    [InlineData("calc(sin(30deg) * 10px)", "5px")]
    [InlineData("calc(cos(60deg) * 10px)", "5px")]
    [InlineData("calc(tan(45deg) * 10px)", "10px")]
    [InlineData("calc(asin(1) / 1deg * 1px)", "90px")]
    [InlineData("calc(acos(0) / 1deg * 1px)", "90px")]
    [InlineData("calc(atan(1) / 1deg * 1px)", "45px")]
    [InlineData("calc(atan2(1, 1) / 1deg * 1px)", "45px")]
    [InlineData("calc(atan2(1px, 1px) / 1deg * 1px)", "45px")]
    [InlineData("calc(pow(2, 3) * 1px)", "8px")]
    [InlineData("calc(sqrt(16) * 1px)", "4px")]
    [InlineData("hypot(3px, 4px)", "5px")]
    [InlineData("calc(log(8, 2) * 1px)", "3px")]
    [InlineData("calc(log(e) * 1px)", "1px")]
    [InlineData("calc(exp(0) * 1px)", "1px")]
    [InlineData("abs(-5px)", "5px")]
    [InlineData("calc(sign(5px) * 1px)", "1px")]
    [InlineData("calc(pi * 1px)", "3.14159px")]
    [InlineData("calc(PI * 1px)", "3.14159px")]
    [InlineData("calc(50% + 50%)", "100%")]
    [InlineData("calc(100% - 10px)", "calc(100% + -10px)")]
    [InlineData("min(10px, 5%)", "min(10px, 5%)")]
    public void A_length_is_worked_out(string value, string expected) => Compute($"width: {value}", "width").Should().Be(expected);

    [Theory]
    [InlineData("round(to-zero, -19px, 10px)", "-10px")]
    [InlineData("round(-15px, 10px)", "-10px")]
    [InlineData("round(up, -11px, 10px)", "-10px")]
    [InlineData("round(down, -11px, 10px)", "-20px")]
    [InlineData("mod(18px, -5px)", "-2px")]
    [InlineData("rem(-18px, 5px)", "-3px")]
    [InlineData("calc(sign(-5px) * 1px)", "-1px")]
    [InlineData("calc(1px + -2px)", "-1px")]
    public void A_margin_may_be_negative(string value, string expected) => StyleBench.Compute($"margin-left: {value}", "margin-left").Should().Be(expected);

    /// <summary>What a calculation gives is not brought to the unit of the layout: it is what the same length written plainly is.</summary>
    [Theory]
    [InlineData("letter-spacing", "0.02px")]
    [InlineData("stroke-width", "0.001px")]
    [InlineData("width", "10.01px")]
    [InlineData("font-size", "10.01px")]
    [InlineData("margin-left", "-0.3px")]
    public void A_calculation_of_a_length_is_that_length(string property, string length) => StyleBench.Compute($"{property}: calc({length})", property).Should().Be(length);


    [Theory]
    [InlineData("calc()")]
    [InlineData("calc(1px+2em)")]
    [InlineData("calc(1px +2em)")]
    [InlineData("calc(2*1px+3px)")]
    [InlineData("calc(1px + )")]
    [InlineData("calc(- 1px)")]
    [InlineData("calc(1px 2px)")]
    [InlineData("calc(1px, 2px)")]
    [InlineData("calc(3px * 2px)")]
    [InlineData("calc(6 / 2px)")]
    [InlineData("calc(1px + 1)")]
    [InlineData("calc(1)")]
    [InlineData("calc(0)")]
    [InlineData("calc(1deg)")]
    [InlineData("calc(1foo)")]
    [InlineData("min()")]
    [InlineData("min(1px,,2px)")]
    [InlineData("max(1px, 2)")]
    [InlineData("clamp(1px, 2px)")]
    [InlineData("clamp(1px, none, 2px)")]
    [InlineData("round(12px)")]
    [InlineData("round(sideways, 12px, 1px)")]
    [InlineData("round(1px, 1deg)")]
    [InlineData("mod(1px)")]
    [InlineData("hypot(3px, 4)")]
    [InlineData("sqrt(4px)")]
    [InlineData("calc(sin(1px) * 1px)")]
    [InlineData("calc(log(1, 2, 3) * 1px)")]
    [InlineData("calc(unknown * 1px)")]
    [InlineData("calc(url(a) * 1px)")]
    public void What_is_no_length_is_refused(string value)
    {
        var bench = new StyleBench();

        bench.Read($"width: {value}").Should().BeEmpty();
        bench.Findings.All.Should().ContainSingle();
    }

    [Theory]

    // Section 10.9 and 10.12: what is no number is zero, and what is out of range is brought in it.
    [InlineData("width: calc(NaN * 1px)", "width", "0px")]
    [InlineData("width: calc(NaN * 1%)", "width", "0%")]
    [InlineData("margin-left: calc(1em * 0 / 0)", "margin-left", "0px")]
    [InlineData("font-size: calc(NaN * 1em)", "font-size", "0px")]
    [InlineData("font-size: calc(infinity * 1% - infinity * 1%)", "font-size", "0px")]
    [InlineData("line-height: calc(NaN * 1%)", "line-height", "0px")]
    [InlineData("width: calc(0px / 0)", "width", "0px")]
    [InlineData("width: calc(-infinity * 1px)", "width", "0px")]
    [InlineData("width: calc(-10px / 0)", "width", "0px")]
    [InlineData("width: calc(infinity * 1px)", "width", "33554431px")]
    [InlineData("margin-left: calc(-infinity * 1px)", "margin-left", "-33554431px")]
    [InlineData("width: 1e300px", "width", "33554431px")]
    [InlineData("z-index: 99999999999", "z-index", "2147483647")]
    [InlineData("z-index: -99999999999", "z-index", "-2147483648")]
    [InlineData("width: calc(1px - 2px)", "width", "0px")]
    [InlineData("z-index: calc(1.5)", "z-index", "2")]
    [InlineData("z-index: calc(2.4)", "z-index", "2")]
    [InlineData("z-index: calc(-1.5)", "z-index", "-1")]
    [InlineData("orphans: calc(-5)", "orphans", "1")]
    [InlineData("opacity: calc(1 / 4)", "opacity", "0.25")]
    [InlineData("opacity: 200%", "opacity", "1")]
    [InlineData("font-weight: calc(2000)", "font-weight", "1000")]
    [InlineData("font-weight: clamp(400, calc(100vw / 1px), 900)", "font-weight", "800")]
    [InlineData("font-weight: calc(-1em / 1px)", "font-weight", "1")]
    [InlineData("font-size: 20px; font-weight: calc(1em / 1px * 30)", "font-weight", "600")]
    [InlineData("font: calc(400 * sign(1em)) 10px serif", "font-weight", "400")]
    [InlineData("font-width: calc(50% * sign(1em))", "font-width", "50")]
    [InlineData("font-stretch: calc(-50% * sign(1em))", "font-width", "0")]
    [InlineData("line-height: calc(1 + 0.5)", "line-height", "1.5")]
    [InlineData("line-height: calc(50% + 1px)", "line-height", "9px")]
    [InlineData("font-size: calc(1em + 10%)", "font-size", "17.6px")]
    [InlineData("width: calc(1px / 3)", "width", "0.333333px")]
    public void A_result_is_brought_in_the_range_of_its_property(string declaration, string property, string expected) =>
        Compute(declaration, property).Should().Be(expected);

    [Theory]
    [InlineData("1in", "96px")]
    [InlineData("2.54cm", "96px")]
    [InlineData("25.4mm", "96px")]
    [InlineData("101.6q", "96px")]
    [InlineData("72pt", "96px")]
    [InlineData("6pc", "96px")]
    [InlineData("10PX", "10px")]
    [InlineData("2em", "40px")]
    [InlineData("2rem", "20px")]
    [InlineData("2ex", "20px")]
    [InlineData("2rex", "10px")]
    [InlineData("2ch", "20px")]
    [InlineData("2rch", "10px")]
    [InlineData("2cap", "28px")]
    [InlineData("2rcap", "14px")]
    [InlineData("2ic", "40px")]
    [InlineData("2ric", "20px")]
    [InlineData("2lh", "60px")]
    [InlineData("2rlh", "24px")]
    [InlineData("10vw", "80px")]
    [InlineData("10vh", "100px")]
    [InlineData("10vmin", "80px")]
    [InlineData("10vmax", "100px")]
    [InlineData("10vi", "80px")]
    [InlineData("10vb", "100px")]
    [InlineData("10svw", "80px")]
    [InlineData("10lvh", "100px")]
    [InlineData("10dvmin", "80px")]
    public void A_unit_is_worth_its_length(string value, string expected)
    {
        var bench = new StyleBench();
        var root = bench.Resolve("font-size: 10px");

        bench.Resolve($"font-size: 20px; line-height: 1.5; width: {value}", root).ValueOf("width").Should().Be(expected);
        bench.Resolve($"font-size: 20px; line-height: 1.5; width: calc(1 * {value})", root).ValueOf("width").Should().Be(expected);
    }

    [Fact]
    public void Simplification_does_not_change_the_value() => Check.One(Campaign.Properties, Prop.ForAll(Expressions().ToArbitrary(), expression =>
    {
        var bench = new StyleBench();
        var expected = expression.PixelsOf(200);
        var value = bench.Resolve($"margin-left: calc({expression.Text}); font-size: 10px").Box.MarginLeft;
        var pixels = value switch
        {
            LengthValue length => length.Pixels,
            PercentageValue share => share.Percent * 2,
            MathValue math => math.PixelsOf(200),
            _ => double.NaN,
        };

        return (Math.Abs(pixels - expected) <= (1 / 64.0) + (Math.Abs(expected) * 1e-9)).Label($"{expression.Text}: {pixels} instead of {expected}");
    }));

    /// <summary>Makes sums of lengths and shares, an em being 10 pixels, each with what it is worth by the plain reading of it.</summary>
    private static Gen<Expression> Expressions()
    {
        var number = Gen.Choose(-400, 400).Select(quarters => quarters / 4.0);

        return Gen.Sized(size => Length(Math.Min(size, 12)));

        Gen<Expression> Length(int size)
        {
            var leaf = Gen.OneOf(
                number.Select(n => new Expression(Invariant($"{n}px"), _ => n)),
                number.Select(n => new Expression(Invariant($"{n}em"), _ => 10 * n)),
                number.Select(n => new Expression(Invariant($"{n}%"), whole => n * whole / 100)));

            if (size < 2)
            {
                return leaf;
            }

            var part = Length(size / 2);
            var pair = part.SelectMany(left => part.Select(right => (Left: left, Right: right)));

            return Gen.OneOf(
                leaf,
                pair.Select(two => new Expression($"({two.Left.Text} + {two.Right.Text})", whole => two.Left.PixelsOf(whole) + two.Right.PixelsOf(whole))),
                pair.Select(two => new Expression($"({two.Left.Text} - ({two.Right.Text}))", whole => two.Left.PixelsOf(whole) - two.Right.PixelsOf(whole))),
                part.SelectMany(left => number.Select(n => new Expression(Invariant($"({left.Text}) * {n}"), whole => left.PixelsOf(whole) * n))),
                part.Select(left => new Expression($"({left.Text}) / 4", whole => left.PixelsOf(whole) / 4)),
                pair.Select(two => new Expression($"min({two.Left.Text}, {two.Right.Text})", whole => Math.Min(two.Left.PixelsOf(whole), two.Right.PixelsOf(whole)))),
                pair.Select(two => new Expression($"max({two.Left.Text}, {two.Right.Text})", whole => Math.Max(two.Left.PixelsOf(whole), two.Right.PixelsOf(whole)))),
                part.Select(left => new Expression($"abs({left.Text})", whole => Math.Abs(left.PixelsOf(whole)))));
        }
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private sealed record Expression(string Text, Func<double, double> PixelsOf)
    {
        public override string ToString() => Text;
    }

    [Theory]
    [InlineData(511, true)]
    [InlineData(1_023, true)]
    [InlineData(1_024, false)]
    public void A_calculation_that_waits_for_its_box_has_so_many_steps_at_most(int shares, bool isRead)
    {
        var bench = new StyleBench();
        var style = bench.Resolve($"width: max({string.Join(',', Enumerable.Range(1, shares).Select(index => $"{index}%"))}); height: max({string.Join(',', Enumerable.Range(1, 5_000).Select(index => $"{index}px"))})");

        (style.ValueOf("width") != "auto").Should().Be(isRead);
        style.ValueOf("height").Should().Be("5000px");
        bench.Findings.All.Should().HaveCount(isRead ? 0 : 1);
    }

    [Theory]
    [InlineData("calc(", "1px", ")", true)]
    [InlineData("(", "1px", ")", true)]
    [InlineData("min(9px, ", "1px", ")", true)]
    [InlineData("min(1em, ", "1%", ")", false)]
    [InlineData("calc(1% + 1 * ", "1px", ")", true)]
    [InlineData("calc(-1 * ", "1%", ")", true)]
    [InlineData("calc(1em - ", "1%", ")", true)]
    [InlineData("round(1%, ", "1px", ")", false)]
    public void A_calculation_as_deep_as_it_is_long_costs_no_stack(string opening, string inner, string closing, bool isShortOnceRead)
    {
        const int Depth = 50_000;
        var used = ThreadCpuTime.Used;
        var text = new StringBuilder("margin-left: calc(").Insert("margin-left: calc(".Length, opening, Depth).Append(inner).Insert(18 + (Depth * opening.Length) + inner.Length, closing, Depth).Append(')');
        var bench = new StyleBench();
        var style = bench.Resolve(text.ToString());

        // What is left to work out for each box, when it is as long as what was written, is refused.
        (style.ValueOf("margin-left") != "0px").Should().Be(isShortOnceRead);
        bench.Findings.All.Select(finding => finding.Code).Should().Equal(isShortOnceRead ? [] : [PdfDiagnosticCode.CssValueUnsupported]);
        style.Box.MarginLeft.GetHashCode().Should().Be(new StyleBench().Resolve(text.ToString()).Box.MarginLeft.GetHashCode());
        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData("clamp(none, 2px, 3px)", "2px")]
    [InlineData("clamp(1px, 2px, none )", "2px")]
    [InlineData("clamp(none, 2px, none", "2px")]
    [InlineData("clamp(1px, 2px, none + 3px)", "auto")]
    [InlineData("clamp(1px, 2px, none, 3px)", "auto")]
    [InlineData("clamp(none, none, none, 1px, 2px)", "auto")]
    public void A_bound_that_is_none_stands_alone(string width, string expected) => StyleBench.Compute($"width: {width}", "width").Should().Be(expected);

    [Theory]
    [InlineData("transform: rotate(1e308turn)", "transform")]
    [InlineData("grid-template-columns: 1e308fr", "grid-template-columns")]
    public void No_number_is_infinite_once_it_is_in_the_unit_of_its_kind(string declaration, string property) =>
        StyleBench.Compute(declaration, property).Should().NotContain("Infinity").And.NotContain("\u221E");

    [Theory]
    [InlineData("min(1em, 2%)")]
    [InlineData("max(1em, 2%)")]
    [InlineData("clamp(1px, 2%, 1em)")]
    [InlineData("round(3%, 5px)")]
    [InlineData("round(up, 3%, 5px)")]
    [InlineData("round(down, 3%, 5px)")]
    [InlineData("round(to-zero, 3%, 5px)")]
    [InlineData("mod(3%, 5px)")]
    [InlineData("rem(-3%, 5px)")]
    [InlineData("abs(3% - 50px)")]
    [InlineData("calc(1px * sign(3% - 50px))")]
    [InlineData("calc(1px * sin(sign(3% - 50px)))")]
    [InlineData("calc(1px * cos(sign(3% - 50px)))")]
    [InlineData("calc(1px * tan(sign(3% - 50px)))")]
    [InlineData("calc(1px * sin(45deg * sign(3% - 50px)))")]
    [InlineData("calc(1px * cos(asin(0.4 * sign(3% - 50px))))")]
    [InlineData("calc(1px * sin(acos(0.4 * sign(3% - 50px))))")]
    [InlineData("calc(1px * sin(atan(0.4 * sign(3% - 50px))))")]
    [InlineData("calc(1px * tan(atan2(3% - 50px, 5px)))")]
    [InlineData("calc(1px * pow(3 + sign(3% - 50px), 3))")]
    [InlineData("calc(1px * sqrt(3 + sign(3% - 50px)))")]
    [InlineData("hypot(3%, 5px)")]
    [InlineData("calc(1px * log(3 + sign(3% - 50px)))")]
    [InlineData("calc(1px * log(3 + sign(3% - 50px), 2))")]
    [InlineData("calc(1px * exp(sign(3% - 50px)))")]
    [InlineData("calc(1px / (3 + sign(3% - 50px)))")]
    [InlineData("min(3%, infinity * 1px)")]
    [InlineData("max(3%, -infinity * 1px)")]
    [InlineData("max(3%, NaN * 1px)")]
    public void A_function_is_written_as_it_is_read(string function)
    {
        var bench = new StyleBench("@property --l { syntax: '<length-percentage>'; inherits: false; initial-value: 7px }");
        var style = bench.Resolve($"--l: {function}; margin-left: {function}; margin-right: var(--l)");

        style.Box.MarginLeft.Should().BeOfType<MathValue>();

        foreach (var whole in new[] { 0, 100, 1_000, 10_000 })
        {
            ((MathValue)style.Box.MarginRight).PixelsOf(whole).Should().Be(((MathValue)style.Box.MarginLeft).PixelsOf(whole), "of {0}", whole);
        }

        bench.Findings.All.Should().BeEmpty();
    }

    [Fact]
    public void A_share_that_comes_out_under_what_its_property_takes_is_brought_to_it()
    {
        ((MathValue)new StyleBench().Resolve("width: calc(1% - 50px)").Box.Width).PixelsOf(100).Should().Be(0);
        StyleBench.Compute("line-height: calc(1% - 50px)", "line-height").Should().Be("0px");
        ((MathValue)new StyleBench().Resolve("width: calc(1% + 1e30px)").Box.Width).PixelsOf(100).Should().Be(StyleValue.MaxPixels);
        ((MathValue)new StyleBench().Resolve("margin-left: calc(1% - 1e30px)").Box.MarginLeft).PixelsOf(100).Should().Be(-StyleValue.MaxPixels);
    }

    /// <summary>What is worked out waits on the stack up to thirty-two values, and elsewhere past them.</summary>
    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(200)]
    public void A_calculation_may_hold_any_number_of_values_while_it_works_out_others(int count)
    {
        // One in the other, or they would be made one.
        var function = $"{string.Concat(Enumerable.Range(1, count - 1).Select(index => index % 2 == 0 ? "max(1%, " : "min(9%, "))}3%{new string(')', count - 1)}";

        ((MathValue)new StyleBench().Resolve($"width: {function}").Box.Width).PixelsOf(100).Should().Be(3);
    }

    /// <summary>The steps of section 10.3, for a value and for a step without end.</summary>
    [Theory]
    [InlineData("round(5.5)", "6")]
    [InlineData("round(5, 0)", "0")]
    [InlineData("round(NaN, 5)", "0")]
    [InlineData("round(5, NaN)", "0")]
    [InlineData("round(infinity, infinity)", "0")]
    [InlineData("round(infinity, 5)", "2147483647")]
    [InlineData("round(5, infinity)", "0")]
    [InlineData("round(up, 5, infinity)", "2147483647")]
    [InlineData("round(up, -5, infinity)", "0")]
    [InlineData("round(down, 5, infinity)", "0")]
    [InlineData("round(down, -5, infinity)", "-2147483648")]
    [InlineData("sign(0)", "0")]
    [InlineData("sign(-3)", "-1")]
    [InlineData("sign(NaN)", "0")]
    public void A_number_is_rounded_or_signed_at_its_ends(string value, string expected) => StyleBench.Compute($"order: {value}", "order").Should().Be(expected);

    [Theory]
    [InlineData("clamp(none, 5px, none)", "5px")]
    [InlineData("clamp(7px, 5px, none)", "7px")]
    [InlineData("calc(1px * sin(90deg * sign(1em)))", "1px")]
    [InlineData("calc(1px * cos(180deg * sign(1em)))", "0px")]
    [InlineData("calc(1px * tan(45deg * sign(1em)))", "1px")]
    public void A_function_of_what_depends_on_the_font_is_worked_out_with_it(string value, string expected) =>
        Compute($"width: {value}", "width").Should().Be(expected);

    [Theory]
    [InlineData("calc(1px + 1s + 1px)")]
    [InlineData("calc(1px +")]
    [InlineData("calc(1px + 1")]
    [InlineData("clamp(none, 5px)")]
    [InlineData("clamp(5px, none)")]
    [InlineData("clamp(none, none)")]
    [InlineData("clamp(none, 1px, 2px, 3px)")]
    [InlineData("clamp(none, 1px, 2px, none)")]
    [InlineData("round(auto, 5px, 2px)")]
    [InlineData("calc(1px * asin(1px))")]
    [InlineData("calc(1px * exp(1px))")]
    [InlineData("calc(1px * sqrt(1px))")]
    [InlineData("calc(1px * pow(1px, 2))")]
    [InlineData("calc(1px * sin(1px))")]
    public void A_function_of_the_wrong_values_is_none(string value)
    {
        var bench = new StyleBench();

        bench.Resolve($"width: {value}").ValueOf("width").Should().Be("auto");
        bench.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssValueUnsupported);
    }

    [Theory]
    [InlineData(MathUnit.Number, "calc(2)")]
    [InlineData(MathUnit.Pixels, "calc(2px)")]
    [InlineData(MathUnit.Percent, "calc(2%)")]
    [InlineData(MathUnit.Degrees, "calc(2deg)")]
    [InlineData(MathUnit.Seconds, "calc(2s)")]
    [InlineData(MathUnit.Dots, "calc(2dppx)")]
    internal void A_calculation_of_one_value_is_written_with_its_unit(MathUnit unit, string expected)
    {
        var expression = MathExpression.Of(MathNode.Of(2, unit));

        var text = new StringBuilder();
        expression.WriteTo(text);

        text.ToString().Should().Be(expected);
        MathType.Of(unit).Unit.Should().Be(unit);
        expression.Equals((object)MathExpression.Of(MathNode.Of(2, unit))).Should().BeTrue();
        expression.Equals((object)MathExpression.Of(MathNode.Of(3, unit))).Should().BeFalse();
        expression.Equals((object)expected).Should().BeFalse();
    }

    private static string Compute(string declarations, string property) =>
        Figures.Replace(StyleBench.Compute(declarations, property), number => double.Parse(number.Value, CultureInfo.InvariantCulture).ToString("G6", CultureInfo.InvariantCulture));

    [GeneratedRegex(@"\d+\.\d+")]
    private static partial Regex Figures { get; }
}
