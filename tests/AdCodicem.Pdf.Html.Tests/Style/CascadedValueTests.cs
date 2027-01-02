using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>What the keywords every property takes give, which declaration a property has its value from, and what goes back in the cascade (CSS Cascade 5, section 7.3).</summary>
public class CascadedValueTests
{
    private static readonly CascadeLevel Engine = new(CascadeOrigin.UserAgent, 0);
    private static readonly CascadeLevel First = new(CascadeOrigin.Author, 1);
    private static readonly CascadeLevel Second = new(CascadeOrigin.Author, 2);
    private static readonly CascadeLevel Unlayered = new(CascadeOrigin.Author, 3);

    [Theory]
    [InlineData("", "color", "rgb(1, 2, 3)")]
    [InlineData("", "margin-left", "0px")]
    [InlineData("color: inherit", "color", "rgb(1, 2, 3)")]
    [InlineData("color: unset", "color", "rgb(1, 2, 3)")]
    [InlineData("color: initial", "color", "rgb(0, 0, 0)")]
    [InlineData("color: currentcolor", "color", "rgb(1, 2, 3)")]
    [InlineData("color: InHerit", "color", "rgb(1, 2, 3)")]
    [InlineData("margin-left: inherit", "margin-left", "13px")]
    [InlineData("margin-left: unset", "margin-left", "0px")]
    [InlineData("margin: inherit", "margin-left", "13px")]
    [InlineData("margin-left: 1px; margin-left: 2px", "margin-left", "2px")]
    [InlineData("margin-left: 1px !important; margin-left: 2px", "margin-left", "1px")]
    [InlineData("margin-left: 1px; margin: 2px", "margin-left", "2px")]
    [InlineData("margin: 2px; margin-left: 1px", "margin-left", "1px")]
    [InlineData("margin: 2px inherit", "margin-left", "0px")]

    // All but the direction and custom properties.
    [InlineData("margin-left: 1px; all: unset", "margin-left", "0px")]
    [InlineData("all: unset; margin-left: 1px", "margin-left", "1px")]
    [InlineData("margin-left: 1px !important; all: unset", "margin-left", "1px")]
    [InlineData("all: inherit", "margin-left", "13px")]
    [InlineData("all: initial", "color", "rgb(0, 0, 0)")]
    [InlineData("direction: rtl; all: initial", "direction", "rtl")]
    [InlineData("unicode-bidi: isolate; all: initial", "unicode-bidi", "isolate")]
    [InlineData("--a: 3px; all: initial; margin-left: var(--a)", "margin-left", "3px")]
    public void A_property_has_the_value_of_its_last_declaration(string declarations, string property, string expected)
    {
        var bench = new StyleBench();

        bench.Resolve(declarations, bench.Resolve("color: rgb(1, 2, 3); margin-left: 13px")).ValueOf(property).Should().Be(expected);
    }

    [Theory]
    [InlineData("margin-inline-start: 5px", "margin-left", "5px")]
    [InlineData("direction: rtl; margin-inline-start: 5px", "margin-right", "5px")]
    [InlineData("margin-inline-start: 5px; direction: rtl", "margin-right", "5px")]
    [InlineData("margin-left: 1px; margin-inline-start: 5px", "margin-left", "5px")]
    [InlineData("margin-inline-start: 5px; margin-left: 1px", "margin-left", "1px")]
    [InlineData("direction: rtl; margin-left: 1px; margin-inline-end: 5px", "margin-left", "5px")]
    [InlineData("direction: rtl; margin-inline-start: 5px; margin-left: 1px", "margin-left", "1px")]
    [InlineData("margin-inline: 1px 2px", "margin-right", "2px")]
    [InlineData("margin-inline: 3px", "margin-right", "3px")]
    [InlineData("margin-block: 1px 2px", "margin-bottom", "2px")]
    [InlineData("direction: rtl; padding-inline: 1px 2px", "padding-right", "1px")]
    [InlineData("inline-size: 5px", "width", "5px")]
    [InlineData("block-size: 5px", "height", "5px")]
    [InlineData("min-inline-size: 5px", "min-width", "5px")]
    [InlineData("max-block-size: 5px", "max-height", "5px")]
    [InlineData("inset-block-start: 5px", "top", "5px")]
    [InlineData("direction: rtl; inset-inline: 1px 2px", "left", "2px")]
    [InlineData("border-inline-start: 2px solid", "border-left-width", "2px")]
    [InlineData("direction: rtl; border-inline-start-color: lime", "border-right-color", "rgb(0, 255, 0)")]
    [InlineData("border-block: 2px solid", "border-bottom-width", "2px")]
    [InlineData("border-start-end-radius: 2px", "border-top-right-radius", "2px 2px")]
    [InlineData("direction: rtl; border-start-end-radius: 2px", "border-top-left-radius", "2px 2px")]
    [InlineData("direction: rtl; border-end-start-radius: 2px", "border-bottom-right-radius", "2px 2px")]
    public void A_logical_property_stands_for_a_physical_one(string declarations, string property, string expected) =>
        StyleBench.Compute(declarations, property).Should().Be(expected);

    [Fact]
    public void A_logical_property_follows_an_inherited_direction()
    {
        var bench = new StyleBench();

        bench.Resolve("margin-inline-start: 5px", bench.Resolve("direction: rtl")).ValueOf("margin-right").Should().Be("5px");
        bench.Resolve("margin-inline-start: 5px; direction: initial", bench.Resolve("direction: rtl")).ValueOf("margin-left").Should().Be("5px");
    }

    [Theory]

    // To the engine's own stylesheet, past every layer.
    [InlineData("revert", "", "", "1px")]
    [InlineData("", "revert", "", "1px")]
    [InlineData("2px", "3px", "revert", "1px")]
    [InlineData("revert", "3px", "", "3px")]

    // To the layer before.
    [InlineData("revert-layer", "", "", "1px")]
    [InlineData("2px", "revert-layer", "", "2px")]
    [InlineData("2px", "3px", "revert-layer", "3px")]
    [InlineData("2px", "revert-layer", "revert-layer", "2px")]
    [InlineData("revert-layer", "revert-layer", "revert-layer", "1px")]
    [InlineData("revert", "revert-layer", "revert-layer", "1px")]
    [InlineData("2px", "4px; margin-left: revert-layer", "", "2px")]

    // By another way: every property, a logical one, a variable.
    [InlineData("2px", "; all: revert-layer", "", "2px")]
    [InlineData("2px", "; all: revert", "", "1px")]
    [InlineData("2px", "; margin-inline-start: revert-layer", "", "2px")]
    [InlineData("2px", "; margin: revert-layer", "", "2px")]
    [InlineData("2px", "var(--none, revert-layer)", "", "2px")]
    [InlineData("var(--none, 2px)", "var(--none, revert-layer)", "", "2px")]
    [InlineData("2px", "var(--none, revert)", "", "1px")]
    [InlineData("; all: inherit", "revert-layer", "", "9px")]
    public void A_declaration_goes_back_in_the_cascade(string first, string second, string unlayered, string expected)
    {
        var bench = new StyleBench();
        var style = bench.Resolve(
            bench.Resolve("margin-left: 9px"),
            (Engine, "margin-left: 1px"),
            (First, Declare(first)),
            (Second, Declare(second)),
            (Unlayered, Declare(unlayered)));

        style.ValueOf("margin-left").Should().Be(expected);

        static string Declare(string value) => value is [] or [';', ..] ? value : $"margin-left: {value}";
    }

    [Theory]
    [InlineData("margin-left: 5px", "margin-left: revert-layer !important", "5px")]
    [InlineData("margin-left: 5px !important", "margin-left: 6px !important", "5px")]
    [InlineData("margin-left: revert-layer !important", "margin-left: 6px", "1px")]
    [InlineData("margin-left: revert-layer !important; margin-left: 5px", "margin-left: 6px", "1px")]
    [InlineData("margin-left: revert !important", "margin-left: 6px", "1px")]
    public void Importance_turns_the_layers_round(string first, string second, string expected)
    {
        var bench = new StyleBench();

        bench.Resolve(null, (Engine, "margin-left: 1px"), (First, first), (Second, second)).ValueOf("margin-left").Should().Be(expected);
    }

    /// <summary>What is between the normal and the important levels of a layer goes with it, for a custom property as for the others, and what is before stays.</summary>
    [Theory]
    [InlineData("--a: revert-layer !important", "first")]
    [InlineData("--a: revert !important", null)]
    public void An_important_custom_property_goes_back_past_what_is_after_its_layer(string second, string? expected) =>
        (new StyleBench().Resolve(null, (First, "--a: first"), (Second, second), (Unlayered, "--a: third; --a: fourth !important")).CustomProperties.Find("--a")?.Text)
            .Should().Be(expected);

    [Theory]
    [InlineData("revert", "red")]
    [InlineData("revert-layer", "green")]
    [InlineData("initial", null)]
    [InlineData("unset", "blue")]
    [InlineData("inherit", "blue")]
    public void A_custom_property_goes_back_as_another(string keyword, string? expected)
    {
        var bench = new StyleBench();
        var style = bench.Resolve(bench.Resolve("--a: blue"), (Engine, "--a: red"), (First, "--a: green"), (Second, $"--a: {keyword}"));

        style.CustomProperties.Find("--a")?.Text
            .Should().Be(expected);
        (style.CustomProperties.Find("--a") is null).Should().Be(expected is null);
    }

    [Fact]
    public void What_the_engine_reverts_is_what_nothing_declares()
    {
        var bench = new StyleBench();
        var parent = bench.Resolve("color: lime; margin-left: 9px");

        bench.Resolve(parent, (Engine, "color: red; color: revert; margin-left: revert")).ValueOf("color").Should().Be("rgb(0, 255, 0)");
        bench.Resolve(parent, (Engine, "margin-left: 1px; margin-left: revert-layer")).ValueOf("margin-left").Should().Be("0px");
    }
}
