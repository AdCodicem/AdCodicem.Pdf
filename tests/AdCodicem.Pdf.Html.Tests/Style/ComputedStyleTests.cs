using System.Globalization;
using System.Reflection;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>What the values of a property compute to where more than its units is in it, and what styles share.</summary>
public class ComputedStyleTests
{
    public static TheoryData<string> Longhands => [.. PropertyTable.All.OfType<LonghandProperty>().Select(property => property.Name).Order(StringComparer.Ordinal)];

    /// <summary>The generated members are written by the slot of the property: one that is off by one gives its neighbor's value.</summary>
    [Theory]
    [MemberData(nameof(Longhands))]
    public void The_member_of_a_property_gives_its_value(string name)
    {
        var property = (LonghandProperty)PropertyTable.Find(name)!;
        var style = new StyleBench().Resolve("");
        const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;

        var group = typeof(ComputedStyle).GetProperty(property.Group.ToString(), Internal)!.GetValue(style)!;
        var value = group.GetType().GetProperty(property.Id.ToString(), Internal)!.GetValue(group);

        value.Should().Be(value switch
        {
            Keyword => style[property.Group].KeywordAt(property.Slot),
            int => style[property.Group].IntegerAt(property.Slot),
            double when style[property.Id] is NumberValue => style[property.Group].NumberAt(property.Slot),
            double => style[property.Group].PixelsAt(property.Slot),
            _ => (object)style[property.Id],
        });
    }

    [Theory]

    // CSS Fonts 4, sections 2.5 and 2.2.1.
    [InlineData("font-size: xx-small", "font-size", "9px")]
    [InlineData("font-size: x-small", "font-size", "10px")]
    [InlineData("font-size: small", "font-size", "13px")]
    [InlineData("font-size: medium", "font-size", "16px")]
    [InlineData("font-size: large", "font-size", "18px")]
    [InlineData("font-size: x-large", "font-size", "24px")]
    [InlineData("font-size: xx-large", "font-size", "32px")]
    [InlineData("font-size: xxx-large", "font-size", "48px")]
    [InlineData("font-size: larger", "font-size", "24px")]
    [InlineData("font-size: smaller", "font-size", "16.666666666666668px")]
    [InlineData("font-size: 150%", "font-size", "30px")]
    [InlineData("font-size: 1.5em", "font-size", "30px")]
    [InlineData("font-size: 0", "font-size", "0px")]
    [InlineData("font-weight: bolder", "font-weight", "900")]
    [InlineData("font-weight: lighter", "font-weight", "400")]
    [InlineData("font-weight: normal", "font-weight", "400")]
    [InlineData("font-weight: 550.5", "font-weight", "550.5")]
    [InlineData("font-width: condensed", "font-width", "75")]
    [InlineData("font-stretch: ultra-expanded", "font-width", "200")]
    [InlineData("font-width: 62.5%", "font-width", "62.5")]
    [InlineData("line-height: 2", "line-height", "2")]
    [InlineData("line-height: 200%", "line-height", "40px")]
    [InlineData("line-height: 2em; font-size: 10px", "line-height", "20px")]
    [InlineData("line-height: normal", "line-height", "normal")]
    [InlineData("width: 1em; font-size: 10px", "width", "10px")]
    [InlineData("letter-spacing: normal", "letter-spacing", "0px")]
    [InlineData("letter-spacing: 1em; font-size: 10px", "letter-spacing", "10px")]

    // CSS Backgrounds 3, section 4.3: a border that is not drawn has no width.
    [InlineData("border: thin solid", "border-top-width", "1px")]
    [InlineData("border: medium solid", "border-top-width", "3px")]
    [InlineData("border: thick solid", "border-top-width", "5px")]
    [InlineData("border-left-width: 2px", "border-left-width", "0px")]
    [InlineData("border: 2px hidden", "border-right-width", "0px")]
    [InlineData("border: 2px dotted", "border-bottom-width", "2px")]
    [InlineData("outline: thick auto", "outline-width", "5px")]

    // CSS Display 3, section 2.7, and CSS 2, section 9.7.
    [InlineData("display: inline", "display", "inline")]
    [InlineData("display: inline; float: left", "display", "block")]
    [InlineData("display: inline-table; float: left", "display", "table")]
    [InlineData("display: inline-flex; position: absolute", "display", "flex")]
    [InlineData("display: inline-grid; position: fixed", "display", "grid")]
    [InlineData("display: table-cell; float: right", "display", "block")]
    [InlineData("display: list-item; float: right", "display", "list-item")]
    [InlineData("display: none; float: right", "display", "none")]
    [InlineData("display: contents; float: right", "display", "contents")]
    [InlineData("float: left; position: absolute", "float", "none")]
    [InlineData("float: left; position: relative", "float", "left")]

    // CSS Overflow 3, section 3.1.
    [InlineData("overflow: hidden visible", "overflow-y", "auto")]
    [InlineData("overflow: visible hidden", "overflow-x", "auto")]
    [InlineData("overflow: clip hidden", "overflow-x", "hidden")]
    [InlineData("overflow: clip visible", "overflow-x", "clip")]
    [InlineData("overflow: clip visible", "overflow-y", "visible")]

    // CSS Text 3, section 6.1.
    [InlineData("text-align: match-parent", "text-align", "right")]
    [InlineData("text-align-last: match-parent", "text-align-last", "auto")]
    public void A_value_is_computed_as_its_property_says(string declarations, string property, string expected)
    {
        var bench = new StyleBench();
        var parent = bench.Resolve("font-size: 20px; line-height: 1.5; font-weight: 600; direction: rtl; text-align: start", bench.Resolve(""));

        bench.Resolve(declarations, parent).ValueOf(property).Should().Be(expected);
    }

    [Theory]
    [InlineData("rtl", "start", "right")]
    [InlineData("rtl", "end", "left")]
    [InlineData("ltr", "start", "left")]
    [InlineData("ltr", "end", "right")]
    [InlineData("ltr", "center", "center")]
    public void The_side_a_parent_is_aligned_to_is_kept(string direction, string align, string expected)
    {
        var bench = new StyleBench();
        var parent = bench.Resolve($"direction: {direction}; text-align: {align}");

        bench.Resolve("direction: ltr; text-align: match-parent", parent).ValueOf("text-align").Should().Be(expected);
    }

    [Fact]
    public void An_aligned_root_has_no_parent_to_match() => StyleBench.Compute("text-align: match-parent", "text-align").Should().Be("left");

    [Theory]
    [InlineData("", 400, 700)]
    [InlineData("font-weight: 300", 100, 400)]
    [InlineData("font-weight: 50", 50, 400)]
    [InlineData("font-weight: 549", 100, 700)]
    [InlineData("font-weight: 550", 400, 900)]
    [InlineData("font-weight: 750", 700, 900)]
    [InlineData("font-weight: 950", 700, 950)]
    public void A_weight_steps_from_its_parents(string parent, double lighter, double bolder)
    {
        var bench = new StyleBench();
        var from = bench.Resolve(parent);

        if (parent.Length > 0)
        {
            bench.Resolve("font-weight: lighter", from).Font.FontWeight.Should().Be(lighter);
        }

        bench.Resolve("font-weight: bolder", from).Font.FontWeight.Should().Be(bolder);
    }

    [Theory]
    [InlineData("", "display: contents", "block")]
    [InlineData("", "inline", "block")]
    [InlineData("", "inline-flex", "flex")]
    [InlineData("", "none", "none")]
    [InlineData("display: flex", "inline", "block")]
    [InlineData("display: inline-grid", "inline-block", "block")]
    [InlineData("display: grid", "", "block")]
    [InlineData("display: block", "inline-block", "inline-block")]
    [InlineData("display: none", "inline", "inline")]
    public void The_root_and_the_items_of_a_flexible_box_are_blocks(string parent, string display, string expected)
    {
        var bench = new StyleBench();
        var declarations = display.Length == 0 ? "" : $"display: {display}";

        // Without a parent, the element is the root.
        bench.Resolve(declarations, parent.Length == 0 ? null : bench.Resolve($"{parent}", bench.Resolve(""))).ValueOf("display").Should().Be(expected);
    }

    [Theory]
    [InlineData("display: flex", "color: red", "block")]
    [InlineData("display: inline-grid", "display: inline-table", "table")]
    [InlineData("display: block", "color: red", "inline")]
    public void The_children_of_an_element_without_a_box_are_items_of_the_box_around_it(string around, string declarations, string expected)
    {
        var bench = new StyleBench();
        var parent = bench.Resolve("display: contents", bench.Resolve("display: contents", bench.Resolve(around)));

        bench.Resolve(declarations, parent).ValueOf("display").Should().Be(expected);
    }

    [Theory]
    [InlineData("justify-items: legacy left", "justify-items: legacy", "legacy left")]
    [InlineData("justify-items: legacy left", "", "legacy left")]
    [InlineData("justify-items: legacy left", "color: red", "legacy left")]
    [InlineData("justify-items: left", "justify-items: legacy", "normal")]
    [InlineData("justify-items: legacy left", "justify-items: normal", "normal")]
    public void A_legacy_alignment_is_handed_down(string parent, string declarations, string expected)
    {
        var bench = new StyleBench();

        bench.Resolve(declarations, bench.Resolve(parent)).ValueOf("justify-items").Should().Be(expected);
    }

    [Fact]
    public void Elements_of_equal_styles_share_their_groups()
    {
        var bench = new StyleBench();
        var parent = bench.Resolve("color: lime");
        var first = bench.Resolve("margin: 1px 2px; font: bold 12px serif; border: 1px solid red", parent);
        var second = bench.Resolve("border: 1px solid #f00; font: 700 9pt/normal serif; margin-inline: 2px; margin-block: 1px", parent);
        var third = bench.Resolve("", parent);

        for (var group = 0; group < ComputedStyle.GroupCount; group++)
        {
            var id = (StyleGroupId)group;
            second[id].Should().BeSameAs(first[id], id.ToString());
            third[id].Should().BeSameAs(PropertyTable.GetLonghand(PropertyTable.MembersOf(id)[0]).IsInherited ? parent[id] : bench.Resolver.Initial[id], id.ToString());
        }
    }

    [Fact]
    public void The_initial_style_has_the_initial_value_of_every_property()
    {
        var bench = new StyleBench();
        var parent = bench.Resolve("color: lime; font-size: 3px; width: 2px");
        var style = bench.Resolve("all: initial; direction: initial; unicode-bidi: initial", parent);

        for (var property = 0; property < PropertyTable.LonghandCount; property++)
        {
            style[(PropertyId)property].Should().Be(bench.Resolver.Initial[(PropertyId)property], ((PropertyId)property).ToString());
        }
    }

    [Fact]
    public void A_color_is_found_through_currentcolor()
    {
        var style = new StyleBench().Resolve("color: lime; background-color: currentcolor; border-color: red");

        style.ColorOf(style.Background.BackgroundColor).Should().Be(new ColorValue(0, 255, 0));
        style.ColorOf(style.Border.BorderTopColor).Should().Be(new ColorValue(255, 0, 0));
    }

    [Fact]
    public void The_root_is_known_to_every_element()
    {
        var bench = new StyleBench();
        var root = bench.Resolve("font-size: 10px");
        var child = bench.Resolve("font-size: 50px", root);

        child.Root.Should().BeSameAs(root);
        bench.Resolve("", child).Root.Should().BeSameAs(root);
    }

    [Theory]
    [InlineData("color: hsl(-90 100% 50%)", "color", "rgb(128, 0, 255)")]
    [InlineData("color: hsl(none none 50%)", "color", "rgb(128, 128, 128)")]
    [InlineData("color: hsl(0 200% 75%)", "color", "rgb(255, 64, 64)")]
    [InlineData("color: hsl(0, 200%, 75%)", "color", "rgb(255, 128, 128)")]
    [InlineData("color: hsl(120 150 20)", "color", "rgb(0, 128, 0)")]
    [InlineData("color: hsl(0 -50% 50%)", "color", "rgb(128, 128, 128)")]
    [InlineData("color: hsl(0 200% 120%)", "color", "rgb(255, 255, 255)")]
    [InlineData("color: hsl(0 200% -20%)", "color", "rgb(0, 0, 0)")]
    [InlineData("font: small monospace", "font-size", "12px")]
    [InlineData("font: x-large monospace", "font-size", "20px")]
    [InlineData("font: xx-large monospace", "font-size", "26px")]
    [InlineData("font: xxx-large monospace", "font-size", "39px")]
    [InlineData("font-size: small", "font-size", "13px")]
    [InlineData("font-variant: none", "font-variant-ligatures", "none")]
    [InlineData("font-variant: small-caps sub ruby ordinal", "font-variant-caps", "small-caps")]
    [InlineData("font-variant: small-caps sub ruby ordinal", "font-variant-position", "sub")]
    [InlineData("font-variant: small-caps sub ruby ordinal", "font-variant-east-asian", "ruby")]
    [InlineData("font-variant: small-caps sub ruby ordinal", "font-variant-numeric", "ordinal")]
    [InlineData("font-feature-settings: 'smcp' off, 'kern' on", "font-feature-settings", "\"smcp\" 0, \"kern\" 1")]
    [InlineData("font-family: fantasy, system-ui, cursive, ui-serif, ui-rounded, math", "font-family", "fantasy, system-ui, cursive, ui-serif, ui-rounded, math")]
    [InlineData("stroke-dasharray: 1 2, 3%", "stroke-dasharray", "1px, 2px, 3%")]
    [InlineData("stroke-dasharray: none", "stroke-dasharray", "none")]
    [InlineData("opacity: calc(0.5 * sign(1em))", "opacity", "0.5")]
    [InlineData("opacity: calc(5 * sign(1em))", "opacity", "1")]
    [InlineData("stroke-width: calc(5 * sign(1em))", "stroke-width", "5px")]
    [InlineData("x: calc(5 * sign(1em))", "x", "5px")]
    [InlineData("y: calc(5 * sign(1em))", "y", "5px")]
    [InlineData("cx: calc(5 * sign(1em))", "cx", "5px")]
    [InlineData("cy: calc(5 * sign(1em))", "cy", "5px")]
    [InlineData("r: calc(5 * sign(1em))", "r", "5px")]
    [InlineData("rx: calc(5 * sign(1em))", "rx", "5px")]
    [InlineData("ry: calc(5 * sign(1em))", "ry", "5px")]
    [InlineData("stroke-dashoffset: calc(5 * sign(1em))", "stroke-dashoffset", "5px")]
    [InlineData("stroke-dasharray: calc(5 * sign(1em)) 2", "stroke-dasharray", "5px, 2px")]
    [InlineData("text-shadow: 1em 1px", "text-shadow", "currentcolor 16px 1px 0px")]
    [InlineData("counter-reset: \\31 a", "counter-reset", "\\31 a 0")]
    [InlineData("counter-reset: -\\31 a", "counter-reset", "-\\31 a 0")]
    [InlineData("grid-area: a", "grid-column-end", "a")]
    [InlineData("grid-row: 2", "grid-row-end", "auto")]
    public void A_value_is_computed_as_browsers_do(string declarations, string property, string expected) => StyleBench.Compute(declarations, property).Should().Be(expected);

    /// <summary>A color is settled before the fonts are, and takes no unit of theirs.</summary>
    [Theory]
    [InlineData("color: hsl(calc(1deg * sign(1em)) 1% 50%)")]
    [InlineData("color: hsl(0 calc(1% * sign(1em)) 50%)")]
    [InlineData("color: hsl(0 1% calc(50% * sign(1em)))")]
    [InlineData("color: rgb(calc(1 * sign(1em)) 0 0)")]
    [InlineData("color: rgb(0 calc(1 * sign(1em)) 0)")]
    [InlineData("color: rgb(0 0 calc(1 * sign(1em)))")]
    [InlineData("color: \\61 VeryLongNameThatIsNoColorAndThatNoKeywordOfTheLanguageIsAsLongAsSoThatItIsNotEvenLookedForAmongThem")]
    [InlineData("font-variant: bogus")]
    [InlineData("font-synthesis: bogus")]
    [InlineData("grid-template: 1px / bogus")]
    [InlineData("grid-template: 1px 'a'")]
    [InlineData("counter-reset: default 1")]
    [InlineData("counter-reset: initial 1")]
    [InlineData("counter-reset: 3")]
    [InlineData("text-shadow: 1px 1px,")]
    public void A_value_its_property_does_not_take_is_reported_and_left_out(string declaration)
    {
        var bench = new StyleBench();

        bench.Read(declaration).Should().BeEmpty();
        bench.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssValueUnsupported);
    }

    [Fact]
    public void A_declaration_taken_back_gives_way_to_that_of_the_level_under_it()
    {
        var style = new StyleBench().Resolve(
            parent: null,
            (new CascadeLevel(CascadeOrigin.UserAgent, 1), "color: red; --a: 1"),
            (new CascadeLevel(CascadeOrigin.Author, 1), "color: revert"));

        style.ValueOf("color").Should().Be("rgb(255, 0, 0)");
    }

    [Fact]
    public void Values_are_compared_by_what_they_are()
    {
        static StyleValue[] Values(double number) =>
        [
            new RelativeLengthValue(number, LengthUnit.Em), new AngleValue(number), new TimeValue(number), new ResolutionValue(number), new FlexibleValue(number),
            new ListValue(ListSeparator.Space, new NumberValue(number)), new LineNamesValue([number.ToString(CultureInfo.InvariantCulture)]),
        ];

        foreach (var (value, same, other) in Values(1).Zip(Values(1), Values(2)))
        {
            new StyleGroup([value]).Equals((object)new StyleGroup([same])).Should().BeTrue();
            new StyleGroup([value]).Equals((object)new StyleGroup([other])).Should().BeFalse();
            value.GetHashCode().Should().Be(same.GetHashCode());
            value.Equals(other).Should().BeFalse();
        }

        new StyleGroup([]).Equals((object)string.Empty).Should().BeFalse();
        new ListValue(ListSeparator.Space).Equals((ListValue?)null).Should().BeFalse();
        new LineNamesValue([]).Equals((LineNamesValue?)null).Should().BeFalse();
    }

    /// <summary>The next value is read as if none had been.</summary>
    [Fact]
    public void A_value_of_thousands_of_parts_is_read_and_so_is_the_one_after()
    {
        var families = string.Join(", ", Enumerable.Range(0, 10_000).Select(index => string.Create(CultureInfo.InvariantCulture, $"f{index}")));
        var bench = new StyleBench();
        var style = bench.Resolve($"font-family: {families}; margin: 1px 2px");

        style.ValueOf("font-family").Should().Be(families);
        style.ValueOf("margin-right").Should().Be("2px");
        bench.Findings.All.Should().BeEmpty();
    }
}
