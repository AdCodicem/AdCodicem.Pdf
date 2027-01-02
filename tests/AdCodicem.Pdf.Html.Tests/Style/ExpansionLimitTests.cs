using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary><see cref="PdfRenderLimits.MaxCustomPropertyExpansion"/>: reached, raised and thrown, for one value and for a document.</summary>
public class ExpansionLimitTests
{
    /// <summary>Thirty properties, each twice the one before: a billion values from a page of CSS.</summary>
    private static readonly string Chain = "--v0: 1px 1px;" + string.Concat(Enumerable.Range(1, 30).Select(index => $"--v{index}: var(--v{index - 1}) var(--v{index - 1});"));

    [Theory]
    [InlineData("--v30")]
    [InlineData("--v20")]
    public void A_chain_that_doubles_stops_at_the_limit(string last)
    {
        var bench = new StyleBench();
        var style = bench.Resolve($"{Chain} margin-left: 3px; margin-left: var({last}); padding-left: var({last}, 5px)");

        style.ValueOf("margin-left").Should().Be("0px");
        style.ValueOf("padding-left").Should().Be("5px", "a property past the limit has no value, as when it is not valid");
        bench.Limits.Should().Contain(one => one.Code == PdfDiagnosticCode.LimitCustomPropertyExpansion);
        bench.Limits.Should().OnlyContain(one => one.Location is HtmlLocation);
    }

    [Theory]
    [InlineData("width: var(--a) var(--a)", 2, 1)]
    [InlineData("width: var(--a) var(--a)", 3, 0)]
    [InlineData("width: var(--a) 1px", 2, 1)]
    [InlineData("width: var(--a) 1px", 3, 0)]
    [InlineData("width: var(--none, 1px 1px)", 2, 1)]
    [InlineData("width: var(--none, 1px 1px)", 4, 0)]
    public void A_value_may_weigh_as_much_as_the_limit(string declaration, int limit, int expected)
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = limit } });
        bench.Resolve($"--a: 1px; {declaration}");

        bench.Limits.Should().HaveCount(expected);
    }

    [Fact]
    public void A_text_as_long_as_the_limit_weighs_more_than_a_token()
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = 20 } });

        bench.Resolve($"--a: \"{new string('x', 100)}\"; --b: var(--a) var(--a); content: var(--b)");
        bench.Limits.Should().BeEmpty();
        bench.Resolve($"--a: \"{new string('x', 400)}\"; content: var(--a)");
        bench.Limits.Should().BeEmpty("a variable alone is not copied");
        bench.Resolve($"--a: \"{new string('x', 400)}\"; content: var(--a) var(--a)");
        bench.Limits.Should().ContainSingle();
    }

    [Fact]
    public void The_limit_is_thrown_where_it_is_asked_for()
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { ThrowOnLimit = true });
        var resolving = () => bench.Resolve(Chain);

        var thrown = resolving.Should().ThrowExactly<PdfLimitExceededException>().Which;
        thrown.Code.Should().Be(PdfDiagnosticCode.LimitCustomPropertyExpansion);
        thrown.Limit.Should().Be(65_536);
    }

    [Fact]
    public void Without_limits_a_chain_is_followed()
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = PdfRenderLimits.Unbounded });
        var style = bench.Resolve(Chain[..Chain.IndexOf("--v18:", StringComparison.Ordinal)]);

        style.CustomProperties.Find("--v17")!.Weight.Should().BeGreaterThan(65_536);
        bench.Limits.Should().BeEmpty();
    }

    [Fact]
    public void What_a_document_expands_to_is_bounded_too()
    {
        const int Limit = 100;
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = Limit } });
        var parent = bench.Resolve($"--a: {string.Join(' ', Enumerable.Repeat("1px", 30))}");
        var count = 0;

        // Each element has its own text, which nothing shares with the others.
        while (bench.Limits.Count == 0 && count < 10_000)
        {
            count++;
            bench.Resolve($"--b: var(--a) {count}px", parent);
        }

        count.Should().BeInRange(StyleEnvironment.ExpansionsAtLimit, 4 * StyleEnvironment.ExpansionsAtLimit);
        bench.Limits.Should().ContainSingle().Which.Message.Should().StartWith(StyleEnvironment.TooManyValues);
        bench.Resolve("--c: 1px; width: var(--c)", parent).ValueOf("width").Should().Be("1px", "a short value is not counted");
    }

    /// <summary>What an element takes each time another differs from it, and nothing of which is short: what it is declared with, on its parent and on itself.</summary>
    public static TheoryData<string, string> Repeated => new()
    {
        // Expansions that come to nothing: a variable without a value, one too many, and many that are empty.
        { $"--a: \"{Repeat("x", 600)}\"", "--b: var(--a) var(--nope); --i: {0}" },
        { $"--a: \"{Repeat("x", 600)}\"", "--b: var(--a) var(--a); --i: {0}" },
        { "--e: ", $"--b: {Repeat("var(--e)", 40)}; --i: {{0}}" },
        { "--e: ", $"--b: {Repeat("var(--e)", 40)} var(--nope); --i: {{0}}" },

        // A variable alone is not copied, but its text is read.
        { "", $"--a: {Repeat("1px ", 40)}{{0}}px; grid-template-rows: var(--a)" },

        // A registered property is read and written again for every element.
        { "", $"--list: {Repeat("1em ", 40)}; font-size: {{0}}px" },
        { "", $"--list: {Repeat("1px ", 40)}; --i: {{0}}" },

        // So is a list in units of the font, which each size makes another of.
        { "", $"grid-template-rows: {Repeat("1em ", 40)}; font-size: {{0}}px" },
        { "", $"transform: translate(min({Repeat("1em, 1rem, ", 20)} 1px)); font-size: {{0}}px" },
    };

    [Theory]
    [MemberData(nameof(Repeated))]
    public void What_every_element_takes_is_bounded_for_the_document(string around, string declarations)
    {
        const int Limit = 75;
        var bench = new StyleBench(
            "@property --list { syntax: \"<length>+\"; inherits: false; initial-value: 7px }",
            PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = Limit } });
        var parent = bench.Resolve(around);
        var count = 0;

        while (!bench.Limits.Any(one => one.Message.StartsWith(StyleEnvironment.TooManyValues, StringComparison.Ordinal)) && count < 10_000)
        {
            count++;
            bench.Resolve(declarations.Replace("{0}", $"{count}", StringComparison.Ordinal), parent);
        }

        count.Should().BeLessThanOrEqualTo(StyleEnvironment.ExpansionsAtLimit * Limit / StyleEnvironment.ShortWeight);
        var style = bench.Resolve($"{declarations.Replace("{0}", "9", StringComparison.Ordinal)}; --c: 1px; margin-left: var(--c)", parent);
        style.ValueOf("margin-left").Should().Be("1px", "what is short is not counted");
        style.ValueOf("grid-template-rows").Should().Be("none");
        style.CustomProperties.Find("--list")!.Text.Should().Be("7px");
        style.CustomProperties.Find("--b").Should().BeNull();
    }

    [Theory]
    [InlineData("--v0: var(--e)/*12345678901*/var(--e)", 262_144)]
    [InlineData("--v0: var(--e)/**/var(--e)", 262_144)]
    [InlineData("--v0: var(--e)var(--e)", 0)]
    public void What_has_no_token_doubles_up_to_the_limit(string first, int least)
    {
        var bench = new StyleBench();
        var style = bench.Resolve($"--e: ; {first};{string.Concat(Enumerable.Range(1, 40).Select(index => $"--v{index}: var(--v{index - 1})var(--v{index - 1});"))}");

        (bench.Limits.Count > 0).Should().Be(least > 0);
        Enumerable.Range(0, 40).Max(index => style.CustomProperties.Find($"--v{index}")?.Text.Length ?? 0).Should().BeInRange(least, 16 * 65_536);
    }

    [Fact]
    public void A_variable_alone_is_counted_once_for_all_the_elements_that_have_it()
    {
        var bench = new StyleBench();
        var icon = $"url(\"data:image/png;base64,{new string('A', 1_500_000)}\")";
        var parent = bench.Resolve($"--one: {icon}; --other: {icon.Replace("AAA", "BBB", StringComparison.Ordinal)}");
        var declarations = bench.Read("background-image: var(--icon)").ConvertAll(Cascaded);
        List<CascadedDeclaration>[] icons = [bench.Read("--icon: var(--one)").ConvertAll(Cascaded), bench.Read("--icon: var(--other)").ConvertAll(Cascaded)];

        for (var index = 0; index < 1_000; index++)
        {
            var style = bench.Resolver.Resolve([.. declarations, .. icons[index % 2], .. bench.Read($"--i: {index}").Select(Cascaded)], parent);
            style.Background.BackgroundImage.Should().BeOfType<UrlValue>().Which.Address.Should().EndWith(index % 2 == 0 ? "A" : "B");
        }

        bench.Limits.Should().BeEmpty();

        static CascadedDeclaration Cascaded(StyleDeclaration declaration) => new(declaration, new CascadeLevel(CascadeOrigin.Author, 1));
    }

    /// <summary>What is registered by the thousand costs nothing to an element that declares none of it, and what each declares of it is counted.</summary>
    [Theory]
    [InlineData("--i: {0}", 1_000)]
    [InlineData("--p0: {0}", 1_000)]
    [InlineData("{1}", 32)]
    public void Properties_that_are_not_inherited_are_counted_where_they_are_declared(string declarations, int expected)
    {
        var registrations = string.Concat(Enumerable.Range(0, 20_000).Select(index => $"@property --p{index} {{ syntax: '*'; inherits: false }}"));
        var bench = new StyleBench(registrations, PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = 1_000 } });
        var parent = bench.Resolve("");
        var many = string.Concat(Enumerable.Range(0, 2_000).Select(index => $"--p{index}: 1;"));
        var count = 0;

        while (bench.Limits.Count == 0 && count < 1_000)
        {
            count++;
            bench.Resolve(string.Format(CultureInfo.InvariantCulture, declarations, count, $"{many}--i: {count}"), parent);
        }

        count.Should().Be(expected);
        bench.Limits.Should().HaveCount(expected < 1_000 ? 1 : 0);
    }

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    [Fact]
    public void An_element_keeps_only_the_properties_it_changes()
    {
        var bench = new StyleBench();
        var everywhere = string.Concat(Enumerable.Range(0, 100).Select(index => $"--a{index}: {index}px;"));
        var parent = bench.Resolve(everywhere);
        var child = bench.Resolve($"{everywhere} --b: 1px", parent);

        parent.CustomProperties.Count.Should().Be(100);
        child.CustomProperties.Count.Should().Be(1);
        child.CustomProperties.Find("--a99")!.Text.Should().Be("99px");
        bench.Resolve(everywhere, parent).CustomProperties.Should().BeSameAs(parent.CustomProperties);
    }

    [Fact]
    public void The_properties_the_elements_of_a_document_keep_are_bounded_together()
    {
        const int Limit = 10;
        const int Count = 40;
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = Limit } });
        var many = string.Concat(Enumerable.Range(0, Count).Select(index => $"--a{index}: {index}px;"));
        var resolved = 0;

        while (bench.Limits.Count == 0 && resolved < 1_000)
        {
            resolved++;
            bench.Resolve($"{many} --b: {resolved}");
        }

        resolved.Should().Be((StyleEnvironment.ExpansionsAtLimit * Limit / (Count + 1)) + 1);
        bench.Resolve($"{many} --b: 0; width: var(--a1, 7px)").ValueOf("width").Should().Be("7px");
        bench.Resolve("--b: 9px; width: var(--b)").ValueOf("width").Should().Be("9px", "an element that has few keeps them");
    }

    [Fact]
    public void What_is_shared_is_forgotten_once_there_is_too_much()
    {
        var bench = new StyleBench();
        var first = bench.Resolve("margin-left: 0.5px");
        bench.Resolve("margin-left: 0.5px")[StyleGroupId.Box].Should().BeSameAs(first[StyleGroupId.Box]);

        for (var index = 1; index <= StyleInterner.MostKept + 1; index++)
        {
            bench.Resolve($"--l: {index}px; margin-left: var(--l)").Box.MarginLeft.Should().BeOfType<LengthValue>().Which.Pixels.Should().Be(index);
        }

        var again = bench.Resolve("margin-left: 0.5px");
        again[StyleGroupId.Box].Should().NotBeSameAs(first[StyleGroupId.Box]);
        again.ValueOf("margin-left").Should().Be("0.5px");
    }

    /// <summary>Each level has just under half the properties of the one above, so that an element with one more would copy them all.</summary>
    [Fact]
    public void What_the_document_has_no_more_to_spend_on_is_not_copied()
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = 4_000 } });
        ComputedStyle? parent = null;

        for (var (level, count) = (0, 16_000); count > 0; (level, count) = (level + 1, (count - 1) / 2))
        {
            parent = bench.Resolve(string.Concat(Enumerable.Range(0, count).Select(index => $"--l{level}-{index}: 1px;")), parent);
        }

        var resolved = 0;

        while (bench.Limits.Count == 0 && resolved < 1_000)
        {
            bench.Resolve($"--a: 1px; --b: 1px; --i: {resolved++}", parent);
        }

        resolved.Should().BeLessThan(20);
        var before = GC.GetAllocatedBytesForCurrentThread();
        bench.Resolve("--a: 1px; --b: 1px; --i: x", parent).CustomProperties.Should().BeSameAs(parent!.CustomProperties);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(200_000);
    }

    /// <summary>Each level says again, with other values, the first properties of the one above: an element with one more has few, however many the levels have.</summary>
    [Fact]
    public void An_element_has_no_room_for_more_properties_than_it_has()
    {
        var bench = new StyleBench();
        ComputedStyle? parent = null;

        for (var count = 2 * 6561; count > 1; count /= 3)
        {
            parent = bench.Resolve(string.Concat(Enumerable.Range(0, count).Select(index => $"--a{index}: {count}px;")), parent);
        }

        bench.Resolve("--a0: x", parent);
        var kept = new List<ComputedStyle>();
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var index = 0; index < 100; index++)
        {
            kept.Add(bench.Resolve($"--a0: {index}", parent));
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100 * 50_000);
        kept[^1].CustomProperties.Find("--a0")!.Text.Should().Be("99");
    }

    [Fact]
    public void An_element_that_has_few_properties_keeps_them_however_many_levels_have_them()
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = 1 } });
        var parent = bench.Resolve(Properties(30, "1px"));
        bench.Resolve(Properties(100, "3px"));
        bench.Limits.Should().ContainSingle();

        bench.Resolve($"{Properties(15, "2px")} width: var(--a0)", parent).ValueOf("width").Should().Be("2px");

        // As many as the parent has over all of its own: twice what the element keeps, which is counted only where it is too many.
        var wide = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = 6 } });
        var over = wide.Resolve(Properties(128, "1px"));
        wide.Environment.TrySpend((StyleEnvironment.ExpansionsAtLimit * 6) - 256, StyleEnvironment.TooManyValues, place: null).Should().BeTrue();
        wide.Resolve($"{Properties(128, "2px")} width: var(--a0)", over).ValueOf("width").Should().Be("2px");
        wide.Limits.Should().BeEmpty();

        static string Properties(int count, string value) => string.Concat(Enumerable.Range(0, count).Select(index => $"--a{index}: {value};"));
    }

    /// <summary>A name is one token, and what parts it from the next is none: they are counted by their length, for sixteen characters each.</summary>
    [Theory]
    [InlineData(20, false)]
    [InlineData(21, true)]
    public void What_is_longer_than_its_tokens_is_counted_by_its_length(int limit, bool hasValue)
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = limit } });
        var style = bench.Resolve($"--c: abcdefghijklmno; --many: {Repeat("var(--c)", 18)}");

        style.CustomProperties.Find("--many")?.Weight.Should().Be(21);
        (style.CustomProperties.Find("--many") is not null).Should().Be(hasValue);
        bench.Limits.Should().HaveCount(hasValue ? 0 : 1);
        bench.Limits.Should().OnlyContain(one => !one.Message.StartsWith(StyleEnvironment.TooManyValues), "it is over the limit alone");
    }

    [Fact]
    public void What_is_short_is_not_counted_and_what_is_longer_is_to_the_last_token()
    {
        const int Limit = 66;
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = Limit } });
        var parent = bench.Resolve($"--a: {Repeat("1/", 15)}");

        for (var index = 0; index < 200; index++)
        {
            // Thirty-two tokens, and as many properties.
            bench.Resolve($"--b: var(--a)x{index}", parent).CustomProperties.Find("--b")!.Weight.Should().Be(StyleEnvironment.ShortWeight);
            bench.Resolve($"{string.Concat(Enumerable.Range(0, StyleEnvironment.ShortWeight).Select(name => $"--p{name}: {index};"))}");
        }

        bench.Limits.Should().BeEmpty();
        var count = 0;

        while (bench.Limits.Count == 0 && count < 1_000)
        {
            count++;
            bench.Resolve($"--b: var(--a)x{count}/", parent);
        }

        count.Should().Be((StyleEnvironment.ExpansionsAtLimit * Limit / (StyleEnvironment.ShortWeight + 1)) + 1);
    }

    [Fact]
    public void What_a_declaration_expands_to_is_counted_once()
    {
        const int Limit = 80;
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = Limit } });
        var parent = bench.Resolve($"--a: {Repeat("1px ", 32)}");
        var weight = bench.Resolve("--b: var(--a) 1px", parent).CustomProperties.Find("--b")!.Weight;
        bench.Environment.TrySpend((StyleEnvironment.ExpansionsAtLimit * Limit) - weight - (10 * weight), StyleEnvironment.TooManyValues, place: null).Should().BeTrue();
        var count = 0;

        while (bench.Limits.Count == 0 && count < 1_000)
        {
            count++;
            bench.Resolve($"grid-template-rows: var(--a) {count}px", parent);
        }

        count.Should().Be(11);
    }

    [Fact]
    public void What_waits_past_the_limit_for_a_property_does_not_take_its_value()
    {
        const int Limit = 6;
        var bench = new StyleBench(
            "@property --x { syntax: '<length>'; inherits: false; initial-value: 0px }",
            PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = Limit } });
        bench.Environment.TrySpend(StyleEnvironment.ExpansionsAtLimit * Limit, StyleEnvironment.TooManyValues, place: null).Should().BeTrue();

        bench.Resolve($"--x: 2em; font-size: var(--x) {Repeat("var(--u,) ", 20)}; width: var(--x)").ValueOf("width").Should().Be("32px");
        bench.Limits.Should().ContainSingle();
        bench.Findings.All.Should().NotContain(one => one.Code == PdfDiagnosticCode.CssCustomPropertyCycle);
    }

    /// <summary>A level has more than twice as many properties as the one over it, or takes those of that one: to find one is to look through few.</summary>
    [Theory]
    [InlineData(200, 100, 300)]
    [InlineData(201, 100, 100)]
    public void Levels_of_properties_are_made_one_where_they_are_near_in_size(int parent, int own, int expected)
    {
        var map = CustomPropertyMap.Empty.With(Properties("a", parent));

        map.CountWith(own).Should().Be(expected);
        map.With(Properties("b", own)).Count.Should().Be(expected);

        static Dictionary<CustomPropertyName, CustomPropertyValue?> Properties(string name, int count) =>
            Enumerable.Range(0, count).ToDictionary(index => (CustomPropertyName)$"--{name}{index}", _ => (CustomPropertyValue?)null);
    }

    [Fact]
    public void Groups_are_forgotten_once_as_many_are_kept()
    {
        var bench = new StyleBench();
        var interner = new StyleInterner();
        var (first, same) = (GapOf(new StyleBench(), 0), GapOf(new StyleBench(), 0));
        Intern(first).Should().BeSameAs(first);

        for (var index = 1; index < StyleInterner.MostKept; index++)
        {
            Intern(GapOf(bench, index));
        }

        Intern(same).Should().BeSameAs(first);
        Intern(GapOf(bench, StyleInterner.MostKept));
        Intern(same).Should().BeSameAs(same);

        StyleGroup Intern(StyleGroup group) => interner.Intern(StyleGroupId.Flex, group);

        static StyleGroup GapOf(StyleBench bench, int pixels) => bench.Resolve($"column-gap: {pixels}px")[StyleGroupId.Flex];
    }

    [Fact]
    public void All_that_is_left_may_be_spent_and_what_is_short_past_it()
    {
        const int Limit = 10;
        var environment = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = Limit } }).Environment;

        environment.CanSpend((StyleEnvironment.ExpansionsAtLimit * Limit) + 1).Should().BeFalse();
        environment.TrySpend(StyleEnvironment.ExpansionsAtLimit * Limit, StyleEnvironment.TooManyValues, place: null).Should().BeTrue();
        environment.CanSpend(StyleEnvironment.ShortWeight).Should().BeTrue();
        environment.CanSpend(StyleEnvironment.ShortWeight + 1).Should().BeFalse();
    }

    /// <summary>A list in pixels is the same whatever the element: it is not another one for each.</summary>
    [Theory]
    [InlineData("px", 0)]
    [InlineData("em", 1)]
    public void A_list_is_counted_where_it_is_computed(string unit, int limits)
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = 10 } });

        for (var index = 1; index <= 100; index++)
        {
            bench.Resolve($"font-size: {index}px; grid-template-rows: {Repeat($"1{unit} ", 50)}");
        }

        bench.Limits.Should().HaveCount(limits);
    }

    [Fact]
    public void A_syntax_may_have_as_many_alternatives_as_the_limit_and_say_one_twice()
    {
        var names = string.Join(" | ", Enumerable.Range(0, 64).Select(index => $"n{index}"));

        CustomPropertySyntax.TryRead(names, out _).Should().BeTrue();
        CustomPropertySyntax.TryRead($"{names} | n3", out _).Should().BeTrue();
        CustomPropertySyntax.TryRead($"{names} | n64", out _).Should().BeFalse();
    }

    [Fact]
    public void The_declarations_of_an_element_are_forgotten_once_those_kept_are_many()
    {
        var bench = new StyleBench();
        const int Each = 20_000;
        var first = Resolve(0);

        for (var index = 1; index <= StyleResolver.MostMapped / Each; index++)
        {
            Resolve(index);
        }

        GC.Collect();
        first.TryGetTarget(out _).Should().BeFalse();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        WeakReference<StyleDeclaration> Resolve(int index)
        {
            var declarations = bench.Read(string.Concat(Enumerable.Range(0, Each).Select(name => $"--a{name}: {index}px;")));
            bench.Resolver.Resolve([.. declarations.Select(one => new CascadedDeclaration(one, new CascadeLevel(CascadeOrigin.Author, 1)))], parent: null);

            return new WeakReference<StyleDeclaration>(declarations[^1]);
        }
    }

    /// <summary>What an element's declarations of custom properties come to is kept for the next that has them, until they are too many.</summary>
    [Fact]
    public void The_properties_of_elements_are_kept_until_they_are_too_many()
    {
        var bench = new StyleBench();
        var declarations = Enumerable.Range(0, StyleInterner.MostKept + 1).Select(index => bench.Read($"--a: {index}")).ToArray();
        var first = MapOf(declarations[0]);

        for (var index = 1; index < StyleInterner.MostKept; index++)
        {
            MapOf(declarations[index]);
        }

        MapOf(declarations[0]).Should().BeSameAs(first);
        MapOf(declarations[^1]);
        MapOf(declarations[0]).Should().NotBeSameAs(first);

        // Those of many properties sooner, and as many fit again after.
        List<StyleDeclaration> half = bench.Read(string.Concat(Enumerable.Range(0, StyleResolver.MostMapped / 2).Select(name => $"--b{name}: 1;")));
        List<StyleDeclaration> rest = bench.Read(string.Concat(Enumerable.Range(0, StyleResolver.MostMapped / 2).Select(name => $"--c{name}: 1;")));
        MapOf([.. half, .. declarations[0]]);
        MapOf(rest);
        var map = MapOf(half);
        MapOf(rest);
        MapOf(half).Should().BeSameAs(map);
        MapOf(declarations[1]);
        MapOf(half).Should().NotBeSameAs(map);

        CustomPropertyMap MapOf(List<StyleDeclaration> declared) => bench.Resolver
            .Resolve([.. declared.Select(one => new CascadedDeclaration(one, new CascadeLevel(CascadeOrigin.Author, 1)))], parent: null).CustomProperties;
    }

    /// <summary>As many elements later as are kept, each with a declaration of its own, those of the first are kept no more.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void The_declarations_of_an_element_are_forgotten_after_as_many_elements_as_are_kept(int declaration)
    {
        var bench = new StyleBench();
        var first = Resolve(0);

        for (var index = 1; index <= StyleInterner.MostKept; index++)
        {
            Resolve(index);
        }

        GC.Collect();
        first.TryGetTarget(out _).Should().BeFalse();

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        WeakReference<object> Resolve(int index)
        {
            var declarations = bench.Read($"--l: {index}px; width: var(--l)");
            bench.Resolver.Resolve([.. declarations.Select(one => new CascadedDeclaration(one, new CascadeLevel(CascadeOrigin.Author, 1)))], parent: null);

            return new WeakReference<object>(declarations[declaration] is PropertyDeclaration { Value: VariableValue value } ? value : declarations[declaration]);
        }
    }

    [Theory]
    [InlineData("<color>+ | </**/color>+ | </**//**/color>+", false)]
    [InlineData("<color> | <color>+", true)]
    [InlineData("<color># | <color>+", true)]
    [InlineData("<length> | length", true)]
    [InlineData("a | \\61", false)]
    [InlineData("\\<length\\> | <length>", true)]
    [InlineData("a\\ \\+ | a+", true)]
    public void An_alternative_is_read_once_however_it_is_written(string syntax, bool isChoice)
    {
        CustomPropertySyntax.TryRead(syntax, out var grammar).Should().BeTrue();

        (grammar is ChoiceNode).Should().Be(isChoice);
    }

    [Fact]
    public void A_text_the_document_has_no_more_to_spend_on_has_no_value_nor_what_needs_it()
    {
        var bench = new StyleBench(options: PdfRenderOptions.Default with { Limits = new PdfRenderLimits { MaxCustomPropertyExpansion = 100 } });
        var parts = Repeat("var(--z,)", 200);

        for (var index = 0; index < 100; index++)
        {
            bench.Resolve($"--b: {parts}; --i: {index}");
        }

        var style = bench.Resolve($"--b: {parts} var(--c); --c: var(--b, 1px); --d: 3px; width: var(--c); height: var(--d)");
        style.CustomProperties.Find("--b").Should().BeNull();
        style.ValueOf("width").Should().Be("1px");
        style.ValueOf("height").Should().Be("3px");
    }
}
