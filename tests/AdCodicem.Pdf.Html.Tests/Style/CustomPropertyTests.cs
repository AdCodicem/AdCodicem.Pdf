using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>
/// Variables (CSS Custom Properties 1) and registered properties (CSS Properties and Values 1), in an element whose parent is the one of
/// <see cref="Parent"/>. Each answer of the two tables is Chromium's.
/// </summary>
public class CustomPropertyTests
{
    private const string Parent = "font-size: 20px; line-height: 1.5; color: rgb(1, 2, 3); --p: rgb(9, 9, 9); --l: 77px; --n: 88px; margin-left: 13px";

    private const string Registrations =
        """
        @property --l { syntax: "<length>"; inherits: true; initial-value: 4px }
        @property --m { syntax: "<length>"; inherits: true; initial-value: 6px }
        @property --n { syntax: "<length>"; inherits: false; initial-value: 5px }
        @property --k { syntax: "<length>"; inherits: true; initial-value: 5px }
        @property --i { syntax: "<integer>"; inherits: true; initial-value: 0 }
        @property --c { syntax: "<color>"; inherits: true; initial-value: blue }
        """;

    [Theory]

    // What a variable is, and is not.
    [InlineData("--a: lime; color: var(--a)", "color", "rgb(0, 255, 0)")]
    [InlineData("--A: lime; --a: blue; color: VAR(--A)", "color", "rgb(0, 255, 0)")]
    [InlineData(@"--\61: lime; color: var(--a)", "color", "rgb(0, 255, 0)")]
    [InlineData("--a: lime !important; --a: blue; color: var(--a)", "color", "rgb(0, 255, 0)")]
    [InlineData("--a: /**/ lime /**/; color: var(--a)", "color", "rgb(0, 255, 0)")]
    [InlineData("color: var(--p)", "color", "rgb(9, 9, 9)")]
    [InlineData("--p: lime; color: var(--p)", "color", "rgb(0, 255, 0)")]
    [InlineData("--a: var(--p); --p: lime; color: var(--a)", "color", "rgb(0, 255, 0)")]
    [InlineData("--a: {x}; color: lime; color: var(--a)", "color", "rgb(1, 2, 3)")]
    [InlineData("color: lime; color: var(a)", "color", "rgb(0, 255, 0)")]
    [InlineData("color: lime; color: var(--p lime)", "color", "rgb(0, 255, 0)")]
    [InlineData("color: lime; color: var()", "color", "rgb(0, 255, 0)")]
    [InlineData("--p: lime; --p: ) ; color: var(--p)", "color", "rgb(0, 255, 0)")]
    [InlineData("color: lime; color: var(--p, !)", "color", "rgb(0, 255, 0)")]

    // Tokens are put in, and not text.
    [InlineData("--a: 1; margin-left: var(--a)px", "margin-left", "0px")]
    [InlineData("--a: -; margin-left: calc(5px var(--a) 2px)", "margin-left", "3px")]
    [InlineData("--a: 10px; width: calc(var(--a) * 2)", "width", "20px")]
    [InlineData("width: var(--a); --a: calc(1px", "width", "1px")]
    [InlineData("content: var(--a); --a: \"x", "content", "\"x\"")]
    [InlineData("--a: 1, 2; transform: scale(var(--a))", "transform", "scale(1, 2)")]
    [InlineData("--a: solid; border: 1px var(--a) red", "border-top-style", "solid")]
    [InlineData("--a: 10px 20px; padding: var(--a)", "padding-left", "20px")]
    [InlineData("--a: var(--b) var(--b); --b: 3px; margin: var(--a)", "margin-left", "3px")]

    // What has no value.
    [InlineData("color: lime; color: var(--none)", "color", "rgb(1, 2, 3)")]
    [InlineData("margin-left: 3px; margin-left: var(--none)", "margin-left", "0px")]
    [InlineData("--a: ; color: var(--a)", "color", "rgb(1, 2, 3)")]
    [InlineData("--a:; color: var(--a) lime", "color", "rgb(0, 255, 0)")]
    [InlineData("--a:; width: var(--a, 5px)", "width", "auto")]
    [InlineData("--a: foo; border: 1px solid red; border: var(--a)", "border-top-style", "none")]
    [InlineData("--a: initial; color: var(--a, lime)", "color", "rgb(0, 255, 0)")]
    [InlineData("--p: initial; color: var(--p, lime)", "color", "rgb(0, 255, 0)")]
    [InlineData("--p: unset; color: var(--p, lime)", "color", "rgb(9, 9, 9)")]
    [InlineData("--a: var(--none, initial); color: var(--a, lime)", "color", "rgb(0, 255, 0)")]

    // Fallbacks.
    [InlineData("color: var(--none, lime)", "color", "rgb(0, 255, 0)")]
    [InlineData("color: var(--none, var(--p))", "color", "rgb(9, 9, 9)")]
    [InlineData("color: var(--none, var(--other, teal))", "color", "rgb(0, 128, 128)")]
    [InlineData("color: var(--none,)", "color", "rgb(1, 2, 3)")]
    [InlineData("color: var(--none,) lime", "color", "rgb(0, 255, 0)")]
    [InlineData("--p: lime; color: var(--p,)", "color", "rgb(0, 255, 0)")]
    [InlineData("margin-left: var(--none, inherit)", "margin-left", "13px")]
    [InlineData("margin: var(--none, 1px inherit)", "margin-left", "0px")]
    [InlineData("font: var(--none, italic 12px/2 serif)", "font-size", "12px")]
    [InlineData("margin-left: 1em; font-size: var(--none, 2em)", "margin-left", "40px")]
    [InlineData("direction: var(--none, rtl); margin-inline-start: 5px", "margin-right", "5px")]

    // Cycles: what is in one has no value, and what only asks for it has its fallback. A fallback that is not used asks for nothing.
    [InlineData("--a: var(--a); color: var(--a, lime)", "color", "rgb(0, 255, 0)")]
    [InlineData("--a: var(--a, 1px); width: var(--a, 9px)", "width", "9px")]
    [InlineData("--a: var(--b, blue); --b: var(--a); color: var(--a, lime)", "color", "rgb(0, 255, 0)")]
    [InlineData("--x: var(--a, lime); --a: var(--b); --b: var(--a); color: var(--x)", "color", "rgb(0, 255, 0)")]
    [InlineData("--a: var(--b, 1px); --b: var(--c); --c: var(--b); width: var(--a, 9px)", "width", "1px")]
    [InlineData("--a: var(--x, var(--a)); --x: lime; color: var(--a, blue)", "color", "rgb(0, 255, 0)")]
    [InlineData("--a: var(--x, var(--a)); color: var(--a, lime)", "color", "rgb(0, 255, 0)")]

    // A variable that gives every property.
    [InlineData("all: var(--none, initial)", "font-size", "16px")]
    [InlineData("all: var(--none, unset)", "font-size", "20px")]
    [InlineData("margin-left: 1px; all: var(--none, unset)", "margin-left", "0px")]
    public void A_variable_stands_for_its_value(string declarations, string property, string expected)
    {
        var bench = new StyleBench();

        bench.Resolve(declarations, bench.Resolve(Parent)).ValueOf(property).Should().Be(expected);
    }

    [Theory]
    [InlineData("--l: 2em; width: var(--l)", "width", "40px")]
    [InlineData("--l: 2em; font-size: 40px; width: var(--l)", "width", "80px")]
    [InlineData("--l: calc(1px + 1em); width: var(--l)", "width", "21px")]
    [InlineData("--l: 1px; --m: var(--l); width: var(--m)", "width", "1px")]
    [InlineData("--l: var(--k); --k: 1lh; line-height: 2; width: var(--l)", "width", "40px")]
    [InlineData("--i: calc(1 + 1); z-index: var(--i)", "z-index", "2")]
    [InlineData("--c: currentcolor; color: lime; background-color: var(--c)", "background-color", "currentcolor")]

    // What the syntax does not take is as if nothing was declared.
    [InlineData("width: var(--l)", "width", "77px")]
    [InlineData("width: var(--n)", "width", "5px")]
    [InlineData("width: var(--m)", "width", "6px")]
    [InlineData("--l: bogus; width: var(--l)", "width", "77px")]
    [InlineData("--l: 10%; width: var(--l)", "width", "77px")]
    [InlineData("--l: var(--none); width: var(--l)", "width", "77px")]
    [InlineData("--i: 1.5; z-index: var(--i)", "z-index", "0")]
    [InlineData("--l: initial; width: var(--l)", "width", "4px")]
    [InlineData("--l: unset; width: var(--l)", "width", "77px")]
    [InlineData("--n: unset; width: var(--n)", "width", "5px")]
    [InlineData("--n: inherit; width: var(--n)", "width", "88px")]
    [InlineData("--l: var(--m); --m: var(--l); width: var(--l, 7px)", "width", "77px")]

    // A font given by what is in its own units.
    [InlineData("--l: 2em; font-size: var(--l)", "font-size", "20px")]
    [InlineData("--l: 2em; font-size: var(--l, 10px)", "font-size", "20px")]
    [InlineData("--l: 2em; font-size: var(--l); width: var(--l)", "width", "77px")]
    [InlineData("--x: var(--l); --l: 2em; font-size: var(--x, 10px); height: var(--x, 3px)", "height", "3px")]
    [InlineData("--k: 1lh; font-size: var(--k, 10px); width: var(--k)", "width", "5px")]
    [InlineData("--k: 1lh; line-height: var(--k, 10px); width: var(--k)", "width", "5px")]
    [InlineData("--l: 2em; font-size: var(--l); font-size: 30px; width: var(--l)", "width", "60px")]
    [InlineData("--l: 2em; font-weight: var(--l, 900)", "font-weight", "400")]
    [InlineData("--l: 2em; letter-spacing: var(--l)", "letter-spacing", "40px")]
    [InlineData("--u: 2em; font-size: var(--u); width: var(--u)", "width", "80px")]
    public void A_registered_property_has_a_value_of_its_syntax(string declarations, string property, string expected)
    {
        var bench = new StyleBench(Registrations);

        bench.Resolve(declarations, bench.Resolve(Parent)).ValueOf(property).Should().Be(expected);
    }

    [Fact]
    public void A_root_font_given_by_its_own_unit_has_no_value()
    {
        var bench = new StyleBench(Registrations);

        bench.Resolve("--l: 2rem; font-size: var(--l, 10px)").ValueOf("font-size").Should().Be("16px");
        bench.Resolve("--l: 2rem; font-size: 10px; width: var(--l)").ValueOf("width").Should().Be("20px");
        bench.Resolve("--l: 2rem; font-size: var(--l)", bench.Resolve("font-size: 10px")).ValueOf("font-size").Should().Be("20px");
    }

    [Theory]
    [InlineData("""@property --l { syntax: "<length>"; inherits: true }""")]
    [InlineData("""@property --l { syntax: "<length>"; initial-value: 4px }""")]
    [InlineData("""@property --l { inherits: true; initial-value: 4px }""")]
    [InlineData("""@property --l { syntax: "<length>"; inherits: true; initial-value: 4em }""")]
    [InlineData("""@property --l { syntax: "<length>"; inherits: true; initial-value: red }""")]
    [InlineData("""@property --l { syntax: "<length>"; inherits: true; initial-value: var(--m) }""")]
    [InlineData("""@property --l { syntax: "<lenght>"; inherits: true; initial-value: 4px }""")]
    [InlineData("""@property --l { syntax: "<length"; inherits: true; initial-value: 4px }""")]
    [InlineData("""@property --l { syntax: "<length> |"; inherits: true; initial-value: 4px }""")]
    [InlineData("""@property --l { syntax: "<length> <length>"; inherits: true; initial-value: 4px 4px }""")]
    [InlineData("""@property --l { syntax: "inherit"; inherits: true; initial-value: inherit }""")]
    [InlineData("""@property --l { syntax: "<transform-list>+"; inherits: true; initial-value: scale(2) }""")]
    [InlineData("""@property --l { syntax: ""; inherits: true; initial-value: 4px }""")]
    [InlineData("""@property --l { syntax: length; inherits: true; initial-value: 4px }""")]
    [InlineData("""@property --l { syntax: "<length>"; inherits: maybe; initial-value: 4px }""")]
    [InlineData("""@property l { syntax: "<length>"; inherits: true; initial-value: 4px }""")]
    [InlineData("""@property --l --m { syntax: "<length>"; inherits: true; initial-value: 4px }""")]
    public void A_rule_that_is_not_valid_registers_nothing(string rule) =>
        new StyleBench(rule).Resolve("width: var(--l, 1px)").ValueOf("width").Should().Be("1px");

    [Theory]
    [InlineData("*", "red 4px", "red 4px", null)]
    [InlineData(" * ", "", "red 4px", null)]
    [InlineData("<length> | auto", "auto", "4px", "4%")]
    [InlineData("length | <length> | <length>+", "length", "1px 2px", "4%")]
    [InlineData("a | a+", "a", "a a", "b")]
    [InlineData("<length>+", "1px", "1px 2px", "1px, 2px")]
    [InlineData("<length>#", "1px", "1px, 2px", "1px 2px")]
    [InlineData("big | small", "big", "small", "medium")]
    [InlineData("<transform-list>", "scale(2)", "scale(2) scale(3)", "2")]
    [InlineData("<transform-function>", "scale(2)", "scale(3)", "scale(2) scale(3)")]
    [InlineData("<custom-ident>", "x", "y", "2")]
    [InlineData("<number> | <percentage>", "1", "50%", "1px")]
    [InlineData("<angle>", "1deg", "2deg", "0")]
    [InlineData("<time>", "1s", "2s", "0")]
    [InlineData("<resolution>", "1dppx", "2dppx", "0")]
    [InlineData("<string>", "\"a\"", "\"b\"", "a")]
    [InlineData("<url>", "url(\"a\")", "url(\"b\")", "\"a\"")]
    [InlineData("<image>", "url(\"a\")", "url(\"b\")", "red")]
    [InlineData("<length-percentage>", "1px", "calc(1% + 1px)", "1")]
    public void A_syntax_takes_what_it_names(string syntax, string initial, string taken, string? refused)
    {
        var bench = new StyleBench($"@property --l {{ syntax: \"{syntax}\"; inherits: true; initial-value: {initial} }}");

        bench.Resolve("").CustomProperties.Find("--l")?.Text.Should().Be(initial);
        bench.Resolve($"--l: {taken}").CustomProperties.Find("--l")?.Text.Should().Be(taken);

        if (refused is not null)
        {
            bench.Resolve($"--l: {refused}").CustomProperties.Find("--l")?.Text.Should().Be(initial);
        }
    }

    [Fact]
    public void A_cycle_is_reported_where_it_is_written()
    {
        var bench = new StyleBench();
        bench.Resolve("--a: var(--b);\n--b: var(--a);\n--c: var(--a, 1px);\nwidth: var(--c)");

        bench.Findings.All.Should().OnlyContain(one => one.Code == PdfDiagnosticCode.CssCustomPropertyCycle && one.Severity == PdfDiagnosticSeverity.Warning);
        bench.Findings.All.Select(one => (one.Line, one.Column)).Should().BeEquivalentTo([(1, 1), (2, 1)]);
    }

    [Fact]
    public void A_declaration_its_variables_make_invalid_is_reported_once_for_all_elements()
    {
        var bench = new StyleBench();
        var declarations = bench.Read("color: lime;\nwidth: var(--p)").ConvertAll(one => new CascadedDeclaration(one, new CascadeLevel(CascadeOrigin.Author, 1)));
        var parent = bench.Resolve("--p: red");

        for (var count = 0; count < 3; count++)
        {
            bench.Resolver.Resolve([.. declarations], parent).ValueOf("width").Should().Be("auto");
        }

        bench.Findings.All.ConvertAll(one => (one.Code, one.Severity, one.Line, one.Column))
            .Should().Equal((PdfDiagnosticCode.CssInvalidAtComputedValueTime, PdfDiagnosticSeverity.Information, 2, 1));
    }

    [Fact]
    public void A_chain_of_variables_as_long_as_a_stylesheet_costs_no_stack()
    {
        const int Length = 50_000;
        var bench = new StyleBench();
        var chain = string.Concat(Enumerable.Range(0, Length).Select(index => $"--v{index}: var(--v{index + 1});"));

        bench.Resolve($"{chain} --v{Length}: 3px; width: var(--v0)").ValueOf("width").Should().Be("3px");
        bench.Resolve($"{chain} --v{Length}: var(--v0); width: var(--v0, 4px)").ValueOf("width").Should().Be("4px");
        bench.Resolve($"width: {string.Concat(Enumerable.Repeat("var(--none, ", Length))}5px").ValueOf("width").Should().Be("5px");
    }

    [Fact]
    public void Elements_that_declare_the_same_variables_share_them()
    {
        var bench = new StyleBench(Registrations);
        var declarations = bench.Read("--a: 1px; --l: 2px; width: var(--a)").ConvertAll(one => new CascadedDeclaration(one, new CascadeLevel(CascadeOrigin.Author, 1)));
        var parent = bench.Resolve("--p: red");

        var first = bench.Resolver.Resolve([.. declarations], parent);
        var second = bench.Resolver.Resolve([.. declarations], parent);

        second.CustomProperties.Should().BeSameAs(first.CustomProperties);
        bench.Resolve("color: red", parent).CustomProperties.Should().NotBeSameAs(first.CustomProperties);
    }

    [Theory]
    [InlineData("padding-top: env(safe-area-inset-top)", "0px")]
    [InlineData("padding-top: calc(16px + env(safe-area-inset-bottom, 4px))", "16px")]
    [InlineData("padding-top: max(env( safe-area-inset-left ), 3px)", "3px")]
    [InlineData("--inset: env(safe-area-inset-right, 1px); padding-top: calc(var(--inset) + 2px)", "2px")]
    [InlineData("padding-top: env(titlebar-area-height, 5px)", "5px")]
    [InlineData("padding-top: env(titlebar-area-height, env(safe-area-inset-top, 5px))", "0px")]
    [InlineData("padding-top: 1px; padding-top: env(titlebar-area-height)", "0px")]
    [InlineData("padding-top: 1px; padding-top: env(--inset, 5px)", "1px")]
    [InlineData("padding-top: 1px; padding-top: env()", "1px")]
    [InlineData("padding-top: env(safe-area-inset-top", "0px")]
    public void Nothing_is_cut_from_the_edges_of_a_page(string declarations, string expected) =>
        StyleBench.Compute(declarations, "padding-top").Should().Be(expected);

    [Fact]
    public void A_syntax_names_each_alternative_once_and_not_by_the_hundred()
    {
        static ComputedStyle Resolve(string syntax) =>
            new StyleBench($"@property --a {{ syntax: \"{syntax}\"; inherits: false; initial-value: 1px }}").Resolve("--a: nothing of it; --b: var(--a)");

        Resolve(string.Join(" | ", Enumerable.Repeat("<length>+", 1_000))).CustomProperties.Find("--b")!.Text.Should().Be("1px");
        Resolve($"<length> | {string.Join(" | ", Enumerable.Range(1, 63).Select(index => $"word-{index}"))}").CustomProperties.Find("--b")!.Text.Should().Be("1px");
        Resolve($"<length> | {string.Join(" | ", Enumerable.Range(1, 64).Select(index => $"word-{index}"))}").CustomProperties.Find("--b")!.Text
            .Should().Be("nothing of it", "the rule is not one");
    }

    [Theory]
    [InlineData("--l: red", "4px")]
    [InlineData("--x: red; --l: var(--x)", "4px")]
    [InlineData("--l: var(--none)", "4px")]
    public void A_registered_property_that_refuses_its_value_says_so(string declarations, string expected)
    {
        var bench = new StyleBench("@property --l { syntax: '<length>'; inherits: false; initial-value: 4px }");

        bench.Resolve(declarations).CustomProperties.Find("--l")!.Text.Should().Be(expected);
        bench.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssInvalidAtComputedValueTime);
    }

    [Fact]
    public void A_later_rule_of_a_property_replaces_the_first()
    {
        var bench = new StyleBench("@property --l { syntax: '*'; inherits: false } @property --l { syntax: '*'; inherits: true }");

        bench.Resolve("color: red", bench.Resolve("--l: 1px")).CustomProperties.Find("--l")!.Text.Should().Be("1px");
    }

    /// <summary>What an element declares in one that has <c>--n: 32px</c>, and <c>--m</c> then: <c>--n</c> is registered, is not inherited and is 4px at first.</summary>
    [Theory]
    [InlineData("--m: var(--n)", "4px")]
    [InlineData("--m: var(--o); --o: var(--n)", "4px")]
    [InlineData("--m: var(--n, 8px)", "4px")]
    [InlineData("--m: var(--n); --n: 5px", "5px")]
    [InlineData("--m: var(--n); --n: inherit", "32px")]
    [InlineData("--m: var(--n); --n: unset", "4px")]
    [InlineData("--m: var(--n); --n: initial", "4px")]
    [InlineData("--l: var(--n); --m: var(--l)", "4px")]
    public void A_custom_property_made_of_one_that_is_not_inherited_has_what_the_element_has_of_it(string declarations, string expected)
    {
        var bench = new StyleBench("@property --n { syntax: '<length>'; inherits: false; initial-value: 4px } @property --l { syntax: '<length>'; inherits: true; initial-value: 1px }");
        var parent = bench.Resolve("--n: 32px");

        foreach (var around in new[] { parent, bench.Resolve("color: red", parent), bench.Resolve("--other: 1", parent) })
        {
            bench.Resolve(declarations.Replace("inherit", around == parent ? "inherit" : "32px", StringComparison.Ordinal), around).CustomProperties.Find("--m")!.Text.Should().Be(expected);
        }
    }

    [Fact]
    public void A_property_that_is_not_inherited_is_the_element_s_alone()
    {
        var bench = new StyleBench("@property --n { syntax: '*'; inherits: false }");
        var parent = bench.Resolve("--n: 1; --m: 2");

        parent.CustomProperties.Find("--n")!.Text.Should().Be("1");

        foreach (var child in new[] { bench.Resolve("color: red", parent), bench.Resolve("--o: 3", parent), bench.Resolve("--n: var(--none)", parent) })
        {
            child.CustomProperties.Find("--n").Should().BeNull();
            child.CustomProperties.Find("--m")!.Text.Should().Be("2");
        }

        bench.Resolve("--n: 4", parent).CustomProperties.Find("--n")!.Text.Should().Be("4");
        bench.Resolve("color: red", parent).CustomProperties.Should().BeSameAs(bench.Resolve("color: blue", parent).CustomProperties, "nothing is made for what declares none");
    }

    [Fact]
    public void What_depends_on_the_root_is_not_shared_with_the_elements_of_another()
    {
        var bench = new StyleBench("@property --l { syntax: '<length>'; inherits: false; initial-value: 4px }");
        var declarations = bench.Read("--l: 2rem").ConvertAll(one => new CascadedDeclaration(one, new CascadeLevel(CascadeOrigin.Author, 1)));

        foreach (var (size, expected) in new[] { (10, "20px"), (20, "40px") })
        {
            var root = bench.Resolver.Resolve([.. bench.Read($"font-size: {size}px").Select(one => new CascadedDeclaration(one, new CascadeLevel(CascadeOrigin.Author, 1)))], parent: null);
            bench.Resolver.Resolve([.. declarations], root).CustomProperties.Find("--l")!.Text.Should().Be(expected);
        }
    }

    [Fact]
    public void The_address_of_a_registered_property_is_relative_to_where_it_is_declared()
    {
        var bench = new StyleBench("@property --image { syntax: '<url>'; inherits: true; initial-value: url(a.png) }");

        bench.Resolve("background-image: var(--image)").Background.BackgroundImage.Should().Be(new UrlValue("a.png", "registrations"));
        bench.Resolve("--image: url(b.png); background-image: var(--image)").Background.BackgroundImage.Should().Be(new UrlValue("b.png", "style"));
    }

    [Theory]
    [InlineData("1ex", "1ex")]
    [InlineData("1ch", "1ch")]
    [InlineData("1cap", "1cap")]
    [InlineData("1ic", "1ic")]
    [InlineData("1rex", "1ex")]
    [InlineData("1rem", "1em")]
    [InlineData("1rlh", "1lh")]
    public void What_is_registered_waits_for_what_it_needs_of_the_font(string registered, string plain)
    {
        var bench = new StyleBench("@property --l { syntax: '<transform-list>'; inherits: false; initial-value: none-here }"
            + "@property --m { syntax: '<transform-list>'; inherits: false; initial-value: scale(1) }");
        var style = bench.Resolve($"font: 30px/2 serif; --m: translateX({registered}) scale(2); transform: var(--m)");

        style.ValueOf("transform").Should().Be(new StyleBench().Resolve($"font: 30px/2 serif; transform: translateX({plain}) scale(2)").ValueOf("transform"));
    }

    [Theory]
    [InlineData("<time>", "min(1s, 20ms)", "0.02s")]
    [InlineData("<resolution>", "calc(1dppx + 1dppx)", "2dppx")]
    [InlineData("<percentage>", "calc(1% + 2%)", "3%")]
    public void A_registered_property_is_of_any_kind_a_calculation_is(string syntax, string value, string expected) =>
        new StyleBench($"@property --l {{ syntax: \"{syntax}\"; inherits: false; initial-value: {value} }}").Resolve("").CustomProperties.Find("--l")!.Text.Should().Be(expected);

    [Fact]
    public void Each_property_of_a_circle_has_no_value_whatever_its_fallback()
    {
        var bench = new StyleBench();
        var style = bench.Resolve("--a: var(--b, 1px); --b: var(--c); --c: var(--a); --d: var(--a, 2px)");

        style.CustomProperties.Find("--a").Should().BeNull();
        style.CustomProperties.Find("--b").Should().BeNull();
        style.CustomProperties.Find("--c").Should().BeNull();
        style.CustomProperties.Find("--d")!.Text.Trim().Should().Be("2px");
        bench.Findings.All.Count(one => one.Code == Diagnostics.PdfDiagnosticCode.CssCustomPropertyCycle).Should().Be(3);
    }

    [Fact]
    public void Each_property_between_a_font_and_a_length_in_its_units_has_no_value()
    {
        var bench = new StyleBench("@property --b { syntax: '<length>'; inherits: false; initial-value: 7px }");
        var style = bench.Resolve("--b: 2em; --a: calc(var(--b) * 2); font-size: var(--a)");

        style.CustomProperties.Find("--a").Should().BeNull();
        style.CustomProperties.Find("--b")!.Text.Should().Be("7px");
        style.ValueOf("font-size").Should().Be("16px");
    }

    /// <summary>What a text leaves open is closed, and a backslash at its end is dropped in a string and U+FFFD elsewhere (CSS Syntax 3, sections 4.3.5 to 4.3.7).</summary>
    [Theory]
    [InlineData(@"{ b [c", "{ b [c]}")]
    [InlineData(@"[var(--b)", "[/**/x/**/]")]
    [InlineData(@"{a:b} [c] (d)", "{a:b} [c] (d)")]
    [InlineData(@"""x", @"""x""")]
    [InlineData(@"""x\", @"""x""")]
    [InlineData(@"""x\\", @"""x\\""")]
    [InlineData(@"""\", @"""""")]
    [InlineData(@"'x\", "'x'")]
    [InlineData(@"url(x", "url(x)")]
    [InlineData(@"url(x\", "url(x\\\uFFFD)")]
    [InlineData(@"x\", "x\\\uFFFD")]
    [InlineData(@"x\\", @"x\\")]
    [InlineData(@"#\", "#\\\uFFFD")]
    [InlineData(@"\", "\\\uFFFD")]
    [InlineData(@"var(--b) \", "x/**/ \\\uFFFD")]
    public void What_the_end_of_the_text_leaves_open_is_closed(string value, string expected) =>
        (new StyleBench().Resolve($"--b: x; --a: {value}").CustomProperties.Find("--a")?.Text).Should().Be(expected);

    [Theory]
    [InlineData("<time>", "250ms", "0.25s")]
    [InlineData("<time>", "max(1s, 2s)", "2s")]
    [InlineData("<time>", "calc(1s * sign(1em))", "1s")]
    [InlineData("<resolution>", "192dpi", "2dppx")]
    [InlineData("<resolution>", "max(1dppx, 2dppx)", "2dppx")]
    [InlineData("<resolution>", "calc(1dppx * sign(1em))", "1dppx")]
    public void A_time_or_a_resolution_is_in_its_own_unit(string syntax, string value, string expected) =>
        (new StyleBench($"@property --t {{ syntax: '{syntax}'; inherits: false; initial-value: {(syntax == "<time>" ? "0s" : "3dppx")} }}")
            .Resolve($"--t: {value}").CustomProperties.Find("--t")?.Text).Should().Be(expected);

    /// <summary>What <c>all</c> says is found once for an element, not for those after it.</summary>
    [Fact]
    public void Each_element_has_what_its_own_all_says()
    {
        var bench = new StyleBench();
        var parent = bench.Resolve("color: red");

        bench.Resolve("all: initial", parent).ValueOf("color").Should().Be("rgb(0, 0, 0)");
        bench.Resolve("all: inherit", parent).ValueOf("color").Should().Be("rgb(255, 0, 0)");
    }

    /// <summary>The direction of the text stands for <c>all</c>, which says nothing of it.</summary>
    [Fact]
    public void What_all_goes_back_to_is_no_direction()
    {
        var bench = new StyleBench();

        bench.Resolve(bench.Resolve("color: red"), (Layer(1), "all: initial"), (Layer(2), "direction: rtl"), (Layer(3), "all: revert-layer"))
            .ValueOf("color").Should().Be("rgb(0, 0, 0)");

        static CascadeLevel Layer(int layer) => new(CascadeOrigin.Author, layer);
    }

    /// <summary>It is found again once the size of the font gives a value to the variable it is made of.</summary>
    [Fact]
    public void All_is_found_again_once_its_variable_has_a_value()
    {
        var bench = new StyleBench("@property --t { syntax: '<length>'; inherits: false; initial-value: 1px }");
        var layer = new CascadeLevel(CascadeOrigin.Author, 1);

        bench.Resolve(bench.Resolve("color: red"), (layer, "--t: 2em; all: var(--t, initial)"), (new CascadeLevel(CascadeOrigin.Author, 2), "all: revert-layer"))
            .ValueOf("color").Should().Be("rgb(255, 0, 0)");
    }

    /// <summary>The size of the font is given by what is in units of it.</summary>
    [Fact]
    public void A_cycle_is_found_through_all()
    {
        var bench = new StyleBench("@property --t { syntax: '<length>'; inherits: false; initial-value: 1px }");

        bench.Resolve("--t: 2em; all: var(--t)").ValueOf("font-size").Should().Be("16px");
        bench.Findings.All.Should().Contain(one => one.Code == PdfDiagnosticCode.CssCustomPropertyCycle);
    }

    [Theory]
    [InlineData("syntax: '<length>'; inherits: false; initial-value: 1px; initial-value: var()", "1px")]
    [InlineData("syntax: 'default'; inherits: false; initial-value: default", null)]
    [InlineData("syntax: 'inherit'; inherits: false; initial-value: inherit", null)]
    public void A_descriptor_that_does_not_read_is_not_there(string descriptors, string? expected) =>
        (new StyleBench($"@property --t {{ {descriptors} }}").Resolve(string.Empty).CustomProperties.Find("--t")?.Text).Should().Be(expected);
}
