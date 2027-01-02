using System.Diagnostics;
using AdCodicem.Pdf.CssProperties;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;
using AdCodicem.Pdf.Html.Tests.Text.Lines;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>What the published page says of CSS, held to what the engine reads and to what a render applies.</summary>
public class DeclaredLevelTests
{
    /// <summary>
    /// A document each selector of the table finds something in, where it finds anything; then what a property needs to be seen: a border for its width, a flex
    /// container for its items, an element out of its place, an image, a table, a picture, columns, pages of several kinds, a text of each kind a property of text is for.
    /// </summary>
    private static readonly string Document = $$"""
        <!DOCTYPE html><html lang=fr><head><style>
        @layer under { @page { @top-left { content: string(zeta) } } }
        .box { border-style: solid; background-color: lime; outline-style: solid; text-decoration-line: underline; background-image: linear-gradient(red, blue); background-size: 20px 20px;
          transform: rotate(9deg); overflow: hidden; width: 90px; height: 90px }
        .flex { display: flex; flex-wrap: wrap; height: 200px } .grid { display: grid; grid-template-columns: 50px 50px; height: 200px }
        table { border: 2px solid red } td { border: 3px solid } .fixed { width: 200px }
        .near { position: relative } .far { position: absolute } .float { float: left } .columns { columns: 2; column-rule-style: solid }
        .box::before { content: counter(zeta) } .chapter { page: chapter; break-before: right; padding: 10px; background-color: lime } .verso { break-before: left } .aside { page: aside } .line { font-size: 1lh }
          .narrow { width: 50px } .cut { hyphens: auto } .solo { font-family: Solo } .small { font-variant-caps: small-caps } .above { font-variant-position: super } .even { text-align: justify } .turned { direction: rtl; unicode-bidi: bidi-override } .listed { list-style-type: c }
        </style></head><body><h1>Title</h1><p id=i class=c title=t>Text of <a href="#i">a link</a> and <i>more</i></p><ul><li>An item</li></ul><ol class=listed><li>Another</li></ol>
        <details open><summary>More</summary>Text</details>
        <form><input type=checkbox checked><input disabled><input required placeholder=x><input type=radio name=r><b>After</b></form>
        <pre>a&#9;b</pre><div class=narrow>represen&shy;tation</div><div class="narrow cut">{{Words(6)}}</div><p><q>Said</q> <span class=turned>ab!</span></p><p class=even>{{Words(40)}}</p>
        <p class=solo>office 1/2 1,234 <b>Bold</b> <i>Slant</i></p><p><span class=small>Small</span> <span class=above>2</span></p><div class=line>Line</div><div class=box>{{Words(5)}}</div><div class=flex><span>One</span><span>Two</span></div><div class=flex><span>One</span><span>{{Words(12)}}</span></div><div class=grid><span>One</span><span>Two</span><span>Three</span></div>
        <div class=float>Aside</div><div class=near>Near<span class=far>Far</span><span class=far>Over</span></div><div class=aside>Note</div><div class=columns>{{Words(60)}}<h2>Across</h2>{{Words(20)}}</div>
        <table><caption>Caption</caption><tr><td>A</td><td></td></tr><tr><td>{{Words(5)}}</td><td>B</td></tr></table>
        <table class=fixed><tr><td></td><td>{{Words(5)}}</td></tr><tr><td>A</td></tr></table>
        <img width=20 height=10 src="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='4' height='4'%3E%3Crect width='4' height='4'/%3E%3C/svg%3E">
        <svg width=50 height=50><defs><marker id=m><circle r=2 /></marker></defs><path d="M0 0L9 9L20 0" stroke="red" /><text x=5 y=20>Text</text></svg>
        <div>{{Words(200)}}</div><div class=chapter>{{Words(400)}}</div><div class=verso>One</div><div class=verso>After a blank page</div></body></html>
        """;

    private const string Advice =
        "the page CSS support says what a render applies, and a render {1} {0} now: in the section {2} of tools/AdCodicem.Pdf.CssProperties/properties.json, {3} the field applied, then run the tool with generate";

    private static readonly string Repository = Generator.FindRepository(AppContext.BaseDirectory);
    private static readonly PropertyFile Table = PropertyFile.Read(Generator.SourcePath(Repository));

    /// <summary>The text of the document has a face of another width.</summary>
    private static readonly PdfFontRegistry Fonts = new(builder => builder.AddLiberationFonts()
        .AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin), font => font.KnownAs((PdfFontFamily)"Liberation Serif").OfWidth(PdfFontWidth.Condensed))
        .AddFont(TestFonts.PathOf(TestFonts.NotoSans), font => font.KnownAs((PdfFontFamily)"Solo")));

    /// <summary>A value that is seen, of the properties most of whose values are not, and a rule in place of a sample that is not.</summary>
    private static readonly Dictionary<string, string> Seen = new()
    {
        ["min-height"] = "300px",
        ["max-height"] = "5px",
        ["content"] = "'x'",
        ["background-clip"] = "content-box",
        ["font-feature-settings"] = "'liga' 0, 'kern' 0",
        ["font-variant-numeric"] = "oldstyle-nums diagonal-fractions",
        ["font-variant-ligatures"] = "none",
        ["hyphenate-character"] = "'='",
        ["hyphenate-limit-chars"] = "20",
        ["hyphenate-limit-lines"] = "1",
        [":blank"] = "@page :blank { size: A4 }",
        ["a name"] = "@page chapter { margin: 80px }",
        ["counter-reset"] = "zeta 5",
        ["counter-increment"] = "zeta",
        ["counter-set"] = "zeta 5",
        ["string-set"] = "zeta 'a'",
    };

    private static readonly Lazy<Task<Rendered>> Plain = new(() => Render(_ => { }));

    public static TheoryData<string> Longhands => [.. Table.Longhands.Select(property => property.Name)];

    public static TheoryData<string, string> Features =>
    [
        .. Table.AtRules.Select(feature => ("at-rule", feature.Name)),
        .. Table.Selectors.Select(feature => ("selector", feature.Name)),
        .. Table.PageSelectors.Select(feature => ("selector of pages", feature.Name)),
        .. Table.Functions.Select(feature => ("function", feature.Name)),
        .. Table.Units.Select(feature => ("unit", feature.Name)),
    ];

    public static TheoryData<string, string> Rules =>
        [.. Table.AtRules.Select(feature => ("at-rule", feature.Name)), .. Table.Selectors.Select(feature => ("selector", feature.Name)), .. Table.PageSelectors.Select(feature => ("selector of pages", feature.Name))];

    [Theory]
    [MemberData(nameof(Features))]
    public void A_feature_is_read_as_the_table_says(string kind, string name)
    {
        var feature = Find(kind, name);
        var findings = new CssFindings();

        var isSupported = kind switch
        {
            "function" or "unit" when !feature.Sample.StartsWith('@') => ReadDeclaration(feature, findings),
            "function" or "unit" => CssRules.Of(feature.Sample).Length == 1,
            _ => ReadRules(StylesheetOf(kind, feature), hasEffect: feature.Status is "supported" or "partial", findings),
        };

        isSupported.Should().Be(feature.Status != "unsupported");
        findings.All.Should().OnlyContain(finding => finding.Severity == PdfDiagnosticSeverity.Warning);
    }

    /// <summary>What a note says is left out is, each of it; and what leaves something out says so.</summary>
    [Fact]
    public void What_is_read_in_part_refuses_what_the_table_says()
    {
        foreach (var property in Table.Longhands)
        {
            // An axis of a font is read, and changes nothing of it.
            (property.Refused is not null).Should().Be(property.Status == "partial" && property.Name != "font-variation-settings", property.Name);
            Refuses(property.Name, property.Refused);
        }

        foreach (var property in Table.Shorthands)
        {
            (property.Refused is not null).Should().Be(property.Note is not null, property.Name);
            Refuses(property.Name, property.Refused);
        }

        foreach (var function in Table.Functions)
        {
            (function.Refused is not null).Should().Be(function.Status == "partial", function.Name);

            foreach (var declaration in function.Refused ?? [])
            {
                var colon = declaration.IndexOf(':', StringComparison.Ordinal);
                Refuses(declaration[..colon], [declaration[(colon + 1)..]]);
            }
        }
    }

    [Theory]
    [InlineData("properties")]
    [InlineData("at-rules")]
    [InlineData("selectors")]
    [InlineData("functions")]
    [InlineData("units")]
    public void What_the_indexes_of_css_name_is_in_the_table_or_left_out_for_a_reason(string kind)
    {
        var index = FeatureIndex.Read(Repository);
        var (names, known, leftOut) = kind switch
        {
            "properties" => (index.Properties, (IEnumerable<string>)
                [.. Table.Longhands.Select(p => p.Name), .. Table.Logical.Select(p => p.Name), .. Table.Shorthands.Select(p => p.Name), .. Table.Parsed.Select(p => p.Name), .. Table.Aliases.Select(p => p.Name), .. Table.Unsupported],
                Table.LeftOut.Properties),
            "at-rules" => (index.AtRules, Table.AtRules.Select(feature => feature.Name), Table.LeftOut.AtRules),
            "selectors" => (index.Selectors, Table.Selectors.Select(feature => feature.Name), Table.LeftOut.Selectors),
            "functions" => (index.Functions, Table.Functions.Select(feature => feature.Name), Table.LeftOut.Functions),
            "units" => (index.Units, Table.Units.Select(feature => feature.Name), []),
            _ => throw new UnreachableException(),
        };

        names.Except(known).Should().BeEquivalentTo(leftOut.Keys);
        leftOut.Values.Should().NotContain(string.Empty);
    }

    [Fact]
    public void A_property_of_our_own_that_is_not_known_is_ignored_and_reported()
    {
        var findings = new CssFindings();
        using var tree = CssParser.ParseDeclarations($"{Table.Prefix}unknown: 1; color: red", new CssSource("style"), findings);
        List<StyleDeclaration> read = [];

        new DeclarationReader(findings).Read(tree, tree.Roots, read);

        Table.Prefix.Should().Be("-adcp-");
        read.Should().ContainSingle();
        findings.All.Should().ContainSingle().Which.Should().Match<(PdfDiagnosticSeverity Severity, PdfDiagnosticCode Code, string, string, int, int)>(
            finding => finding.Severity == PdfDiagnosticSeverity.Warning && finding.Code == PdfDiagnosticCode.CssPropertyUnsupported);
    }

    [Fact]
    public async Task The_document_has_pages_enough_for_each_selector_of_pages() => (await Plain.Value).Result.PageCount.Should().BeGreaterThan(4);

    /// <summary>A render that starts to apply a property, or ceases to, has the page to change with it.</summary>
    [Theory]
    [MemberData(nameof(Longhands))]
    public async Task A_render_applies_the_properties_the_page_says(string name)
    {
        var property = Table.Longhands.Single(property => property.Name == name);
        var sampler = new GrammarSampler(new Random(1));
        var isApplied = Seen.TryGetValue(name, out var seen) && await Changes($"*, ::before, ::after {{ {name}: {seen} !important }}");

        for (var count = 0; count < 12 && !isApplied; count++)
        {
            isApplied = await Changes($"{(IsOfPage(name) ? "@page" : "*")} {{ {name}: {sampler.Sample(property.Grammar)} !important }}");
        }

        isApplied.Should().Be(property.Applied is not null, Advice, name, isApplied ? "applies" : "does not apply", "longhands", isApplied ? "give it" : "take from it");
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public async Task A_render_applies_the_rules_the_page_says(string kind, string name)
    {
        var feature = Find(kind, name);

        var isApplied = await Changes(kind == "selector of pages" && Seen.TryGetValue(name, out var seen) ? seen : StylesheetOf(kind, feature));

        isApplied.Should().Be(
            feature.Applied is not null,
            Advice,
            name,
            isApplied ? "applies" : "does not apply",
            kind switch { "at-rule" => "atRules", "selector" => "selectors", _ => "pageSelectors" },
            isApplied ? "give it" : "take from it");
    }

    private static void Refuses(string property, List<string>? values)
    {
        foreach (var value in values ?? [])
        {
            var findings = new CssFindings();
            using var tree = CssParser.ParseDeclarations($"{property}: {value}", new CssSource("style"), findings);
            List<StyleDeclaration> read = [];
            new DeclarationReader(findings, isOfPage: IsOfPage(property)).Read(tree, tree.Roots, read);

            read.Should().BeEmpty("{0} does not take {1}", property, value);
            findings.All.Should().ContainSingle("{0} does not take {1}", property, value).Which.Code.Should().Be(PdfDiagnosticCode.CssValueUnsupported);
        }
    }

    private static bool IsOfPage(string property) => Table.Longhands.Exists(longhand => longhand.Name == property && longhand.Group == "sheet");

    private static Feature Find(string kind, string name)
    {
        var features = kind switch
        {
            "at-rule" => Table.AtRules,
            "selector" => Table.Selectors,
            "selector of pages" => Table.PageSelectors,
            "function" => Table.Functions,
            "unit" => Table.Units,
            _ => throw new UnreachableException(),
        };

        return features.Single(feature => feature.Name == name);
    }

    private static string StylesheetOf(string kind, Feature feature) => kind switch
    {
        "selector" when !feature.Sample.Contains('{', StringComparison.Ordinal) => $"{feature.Sample} {{ font-size: 40px }}",
        "selector of pages" => $"@page {feature.Sample} {{ margin: 40px }}",
        _ => feature.Sample,
    };

    private static async Task<bool> Changes(string stylesheet)
    {
        var plain = await Plain.Value;
        var styled = await Render(options => options.AddStylesheet(stylesheet));

        return !styled.Bytes.AsSpan().SequenceEqual(plain.Bytes);
    }

    private static Task<Rendered> Render(Action<PdfRenderOptionsBuilder> configure) =>
        Rendered.Of(HtmlSource.FromText(Document), new PdfRenderer(Fonts, options => configure(options.OnPagesOf(PdfPageSize.A5).HyphenateWith(new ListedHyphenator("fr", "re-pre-sen-ta-tion")))));

    private static string Words(int count) => string.Join(' ', Enumerable.Range(0, count).Select(index => index % 3 == 0 ? "the" : "representation"));

    private static bool ReadDeclaration(Feature feature, CssFindings findings)
    {
        using var tree = CssParser.ParseDeclarations(feature.Sample, new CssSource("style"), findings);
        List<StyleDeclaration> read = [];
        new DeclarationReader(findings).Read(tree, tree.Roots, read);

        tree.Count.Should().Be(1);
        (read.Count == 0).Should().Be(feature.Status is "unsupported" or "parsed");

        return findings.All.Count == 0;
    }

    /// <summary>Reads rules with their selectors, those of pages too.</summary>
    /// <returns>Whether all is supported, in which case it is held to have an effect or none.</returns>
    private static bool ReadRules(string stylesheet, bool hasEffect, CssFindings findings)
    {
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet(stylesheet, new CssSource("stylesheet"), findings);
        rules.Keep(tree);
        var reader = new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, findings);

        // The rules that do something: stylesheets imported, selectors that match, and rules of descriptors.
        var count = 0;

        while (reader.ReadOn(TestContext.Current.CancellationToken) is not null)
        {
            count++;
        }

        // The prefix that the sample of @namespace declares: what reads the selectors of a render is told of it by the rule.
        var namespaces = new CssNamespaces();
        var table = new CssSelectors(new CssNames());
        namespaces.Declare("h", 1);
        var selectors = new CssNestedSelectors(new CssSelectorParser(table, namespaces, PdfRenderLimits.Default.MaxSelectorDepth, findings));

        foreach (var rule in rules.Styles)
        {
            if (selectors.TryRead(rule.Selectors, out var list))
            {
                count += table.ListAt(list.Selectors).ToArray().Concat(table.ListAt(list.Elements).ToArray()).Count(index => MayMatch(table, index));
            }
        }

        PageRuleTable.Read(rules, isQuirky: false, findings, known: 0, TestContext.Current.CancellationToken);

        if (findings.All.Count > 0)
        {
            return false;
        }

        (count + rules.Descriptors.Count > 0).Should().Be(hasEffect);

        return true;
    }

    private static bool MayMatch(CssSelectors selectors, int index)
    {
        foreach (var compound in selectors.CompoundsOf(selectors[index]))
        {
            foreach (var simple in selectors.SimplesOf(compound))
            {
                if (simple.Kind == CssSimpleKind.Never)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
