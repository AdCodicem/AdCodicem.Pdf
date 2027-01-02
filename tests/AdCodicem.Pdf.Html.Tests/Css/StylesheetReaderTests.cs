using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>The stylesheets a stylesheet imports, where its rules go among its own, and what stops them.</summary>
public class StylesheetReaderTests
{
    [Fact]
    public async Task What_is_imported_stands_where_it_is_imported()
    {
        var read = await ReadAsync(
            "@import 'css/b.css'; @import url(c.css); a { top: 0 }",
            [("css/b.css", "@import '../d.css'; b { top: 1px }"), ("c.css", "c { top: 2px }"), ("d.css", "d { top: 3px }")]);

        read.Rules.Should().Equal("d { top: 3px; }", "b { top: 1px; }", "c { top: 2px; }", "a { top: 0; }");
        read.Report.IsEmpty.Should().BeTrue();
        read.Asked.Should().Equal("css/b.css", "d.css", "c.css");
    }

    [Fact]
    public async Task What_is_imported_in_a_layer_is_in_it_with_its_own_layers()
    {
        var read = await ReadAsync(
            "@layer x; @import 'b.css' layer(x.y); @import 'b.css' layer; a { top: 0 }",
            [("b.css", "@layer z { b { top: 1px } } b { top: 2px }")]);

        // x.y.z, x.y, x, then z in the layer with no name, that layer, and what is in none.
        read.Rules.Should().Equal("b { top: 1px; } 0", "b { top: 2px; } 1", "b { top: 1px; } 3", "b { top: 2px; } 4", "a { top: 0; } 5");
    }

    [Fact]
    public async Task A_layer_is_named_even_where_its_stylesheet_does_not_come()
    {
        var read = await ReadAsync("@import 'gone.css' layer(x); @import 'b.css' layer(y); @layer x { a { top: 0 } }", [("b.css", "b { top: 1px }")]);

        read.Rules.Should().Equal("b { top: 1px; } 1", "a { top: 0; } 0");
        Single(read, PdfDiagnosticCode.ResourceNotFound, "*gone.css*", 1, 1);
    }

    [Fact]
    public async Task What_no_condition_allows_is_not_asked_for()
    {
        var read = await ReadAsync("@import 'b.css' screen; @import 'b.css' supports(top: 0); @import '';", [("b.css", "b { top: 1px }")]);

        read.Asked.Should().BeEmpty();
        read.Report.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData("@import 'a.css'; a { top: 0 }", "", "a { top: 0; }", 1)]
    [InlineData("@import 'b.css'; a { top: 0 }", "@import './a.css#b'; b { top: 1px }", "b { top: 1px; }|a { top: 0; }", 1)]
    [InlineData("@import 'b.css'; a { top: 0 }", "@import 'b.css#c'; @import 'a.css'; b { top: 1px }", "b { top: 1px; }|a { top: 0; }", 2)]
    public async Task A_stylesheet_that_imports_itself_is_cut_and_reported(string a, string b, string rules, int findings)
    {
        var read = await ReadAsync("@import 'a.css';", [("a.css", a), ("b.css", b)], options => options.Limit(limits => limits.CapImportDepth(int.MaxValue)));

        read.Rules.Should().Equal(rules.Split('|'));
        read.Report.Findings.Should().HaveCount(findings).And.AllSatisfy(finding =>
        {
            finding.Code.Should().Be(PdfDiagnosticCode.ResourceRefused);
            finding.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
            finding.Message.Should().Match("The resource ?.css is refused: It imports itself, directly or through another.");
        });
    }

    [Fact]
    public async Task Stylesheets_import_one_another_as_deep_as_allowed()
    {
        (string, string)[] chain = [("1.css", "@import '2.css'; b { top: 1px }"), ("2.css", "@import '3.css'; b { top: 2px }"), ("3.css", "b { top: 3px }")];

        var all = await ReadAsync("@import '1.css';", chain, options => options.Limit(limits => limits.CapImportDepth(3)).ThrowOnLimit());
        var cut = await ReadAsync("@import '1.css';", chain, options => options.Limit(limits => limits.CapImportDepth(2)));
        var thrown = () => ReadAsync("@import '1.css';", chain, options => options.Limit(limits => limits.CapImportDepth(2)).ThrowOnLimit());

        all.Rules.Should().Equal("b { top: 3px; }", "b { top: 2px; }", "b { top: 1px; }");
        cut.Rules.Should().Equal("b { top: 2px; }", "b { top: 1px; }");
        cut.Asked.Should().Equal("1.css", "2.css");
        Single(cut, PdfDiagnosticCode.LimitImportDepth, "*more than 2 deep*PdfRenderLimits.MaxImportDepth *", 1, 1).Source.Should().Be("2.css");
        (await thrown.Should().ThrowExactlyAsync<PdfLimitExceededException>()).Which.LimitName.Should().Be("MaxImportDepth");
    }

    /// <summary>Eight stylesheets that each import the next one thirty times ask for thirty to the eighth.</summary>
    [Fact]
    public async Task What_is_imported_again_counts_again()
    {
        var chain = Enumerable.Range(1, 8).Select(index => ($"{index}.css", string.Concat(Enumerable.Repeat($"@import '{index + 1}.css';", 30)) + "b { top: 0 }")).Append(("9.css", "b { top: 0 }")).ToArray();

        var read = await ReadAsync("@import '1.css';", chain, options => options.Limit(limits => limits.CapTotalStylesheetLength(100_000)));

        read.Rules.Length.Should().BeInRange(100, 100_000 / "b { top: 0 }".Length);
        read.Asked.Should().HaveCount(8);
        read.Report.Contains(PdfDiagnosticCode.LimitStylesheetTotalLength).Should().BeTrue();
    }

    [Theory]
    [InlineData("b.css")]
    [InlineData("data:text/css,b{top:0}")]
    public async Task Stylesheets_are_read_up_to_their_length_together(string address)
    {
        (string, string)[] sheets = [("b.css", "b{top:0}"), ("c.css", "c{}")];
        var css = $"@import '{address}';\n @import '{address}'; @import 'c.css';";
        var length = css.Length + 8;

        var all = await ReadAsync(css, sheets, options => options.Limit(limits => limits.CapTotalStylesheetLength(length + 11)).ThrowOnLimit());
        var cut = await ReadAsync(css, sheets, options => options.Limit(limits => limits.CapTotalStylesheetLength(length + 7)));
        var thrown = () => ReadAsync(css, sheets, options => options.Limit(limits => limits.CapTotalStylesheetLength(length + 10)).ThrowOnLimit());

        all.Rules.Should().HaveCount(2);
        cut.Rules.Should().ContainSingle();
        cut.Asked.Should().Contain("c.css");
        Single(cut, PdfDiagnosticCode.LimitStylesheetTotalLength, $"The stylesheet {address} takes the length of those that apply with it, and of the addresses they are relative to, past {length + 7}: it is left out. PdfRenderLimits.MaxTotalStylesheetLength *", 2, 2);
        (await thrown.Should().ThrowExactlyAsync<PdfLimitExceededException>()).Which.LimitName.Should().Be("MaxTotalStylesheetLength");
    }

    [Fact]
    public async Task A_stylesheet_left_out_is_left_out_wherever_it_is_named()
    {
        const string Css = "@import 'b.css';\n@import 'b.css';";

        var read = await ReadAsync(Css, [("b.css", "b{top:0}")], options => options.Limit(limits => limits.CapTotalStylesheetLength(Css.Length + 7)));

        read.Rules.Should().BeEmpty();
        read.Report.Findings.Select(finding => (finding.Code, finding.Location!.Line)).Should()
            .Equal((PdfDiagnosticCode.LimitStylesheetTotalLength, 1), (PdfDiagnosticCode.LimitStylesheetTotalLength, 2));
    }

    /// <summary>It is resolved at each of them, and may have thousands of characters.</summary>
    [Fact]
    public async Task What_an_import_is_relative_to_counts()
    {
        const string Css = "@import 'x/y/b.css';";
        const string Import = "@import 'c.css';";
        (string, string)[] sheets = [("x/y/b.css", Import), ("x/y/c.css", "c{d:e}")];
        var length = Css.Length + Import.Length + "x/y/b.css".Length + "c{d:e}".Length;

        var all = await ReadAsync(Css, sheets, options => options.Limit(limits => limits.CapTotalStylesheetLength(length)).ThrowOnLimit());
        var cut = await ReadAsync(Css, sheets, options => options.Limit(limits => limits.CapTotalStylesheetLength(length - 1)));
        var notAsked = await ReadAsync(Css, sheets, options => options.Limit(limits => limits.CapTotalStylesheetLength(length - 7)));

        all.Rules.Should().ContainSingle();
        cut.Rules.Should().BeEmpty();
        cut.Asked.Should().Equal("x/y/b.css", "x/y/c.css");
        notAsked.Asked.Should().Equal("x/y/b.css");
        Single(notAsked, PdfDiagnosticCode.LimitStylesheetTotalLength, "The stylesheet c.css takes *", 1, 1);
    }

    /// <summary>Nothing is relative to one that holds data, whose text its own stylesheet counts.</summary>
    [Fact]
    public async Task A_data_address_counts_nothing_for_what_it_imports()
    {
        const string Data = "@import \"c.css\"; b{}";
        const string Css = $"@import 'data:text/css,{Data}';";

        var read = await ReadAsync(Css, [], options => options.Limit(limits => limits.CapTotalStylesheetLength(Css.Length + Data.Length)));

        Single(read, PdfDiagnosticCode.ResourceRefused, "*c.css is refused*", 1, 1);
    }

    [Fact]
    public async Task An_import_of_nothing_is_not_left_out_for_its_length()
    {
        const string Css = "@import 'x/a.css';";
        const string Import = "@import '';";

        var read = await ReadAsync(Css, [("x/a.css", Import)], options => options.Limit(limits => limits.CapTotalStylesheetLength(Css.Length + Import.Length)));

        read.Report.Contains(PdfDiagnosticCode.LimitStylesheetTotalLength).Should().BeFalse();
    }

    /// <summary>What names a stylesheet that says no encoding decides its own.</summary>
    [Fact]
    public async Task A_stylesheet_named_in_two_encodings_is_read_in_each()
    {
        var read = await ReadAsync(
            "@import 'u.css'; @import 'w.css';",
            [("u.css", "@charset \"utf-8\";@import 'k.css';"), ("w.css", "@charset \"windows-1252\";@import 'k.css';"), ("k.css", "\u00E9 { top: 0 }")],
            encoding: Encoding.Latin1);

        read.Rules.Should().Equal("\uFFFD { top: 0; }", "\u00E9 { top: 0; }");
        read.Held.Should().Be(4);
    }

    [Fact]
    public async Task A_stylesheet_that_imports_itself_in_another_encoding_is_cut_all_the_same()
    {
        var read = await ReadAsync(
            "@import 'a.css';", [("a.css", "@import 'b.css';"), ("b.css", "@charset \"windows-1252\";@import 'a.css';")]);

        Single(read, PdfDiagnosticCode.ResourceRefused, "*a.css is refused: It imports itself*", 1, 25);
    }

    /// <summary>Each section may have others, and they would be held to the end.</summary>
    [Fact]
    public async Task What_a_data_address_holds_is_not_held() => (await ReadAsync("@import 'data:text/css,a{}';", [])).Held.Should().Be(0);

    [Fact]
    public async Task A_stylesheet_left_out_is_not_decoded()
    {
        const int Length = 1_000_000;
        var (before, css) = (0L, string.Concat(Enumerable.Repeat("@import 'b.css';", 100)));

        before = GC.GetAllocatedBytesForCurrentThread();
        var read = await ReadAsync(css, [("b.css", new string(' ', Length))], options => options.Limit(limits => limits.CapTotalStylesheetLength(10_000)));

        read.Report.Findings.Should().AllSatisfy(finding => finding.Code.Should().Be(PdfDiagnosticCode.LimitStylesheetTotalLength));
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20L * Length);
    }

    /// <summary>A document may have a million of them.</summary>
    [Fact]
    public void A_stylesheet_of_a_few_characters_is_held_in_as_little()
    {
        const int Count = 2_000;
        var trees = new CssSyntaxTree[Count];
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var index = 0; index < Count; index++)
        {
            trees[index] = CssParser.ParseStylesheet("a{}", new CssSource("a.css"), SilentCssReport.Instance);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Array.ForEach(trees, tree => tree.Dispose());

        (allocated / Count).Should().BeLessThan(2_048);
    }

    [Fact]
    public async Task Nothing_is_read_once_the_render_is_canceled()
    {
        var options = PdfRenderOptions.Default;
        var findings = new RenderFindings(options.FindingCapacity);
        var guard = new LimitGuard(options, findings);
        using var rules = new CssRuleSet(new CssLayers());
        using var reader = new StylesheetReader(new ResourceLoader(options.Resources, guard, findings), guard, findings, CssRules.Conditions);
        using var tree = CssParser.ParseStylesheet("@import 'b.css';", new CssSource("a.css"), SilentCssReport.Instance);

        var reading = async () => await reader.ReadAsync("a { top }", new CssSource("a.css"), ResourceAddress.Root, string.Empty, rules, new CancellationToken(canceled: true));
        var importing = () => new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, SilentCssReport.Instance).ReadOn(new CancellationToken(canceled: true));

        await reading.Should().ThrowAsync<OperationCanceledException>();
        importing.Should().Throw<OperationCanceledException>();
        rules.Length.Should().Be(0);
        findings.ToReport().IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void A_rule_is_read_no_further_once_the_render_is_canceled()
    {
        using var cancellation = new CancellationTokenSource();
        var report = new CancelingReport(cancellation);
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet("a { @media; b { top: 0 } }", new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);

        var reading = () => new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, report).ReadOn(cancellation.Token);

        reading.Should().Throw<OperationCanceledException>();
        rules.Styles.Should().BeEmpty();
    }

    /// <summary>The rules every section has were read from it: given back, its arrays would be another's while these are read again.</summary>
    [Fact]
    public async Task What_every_section_has_is_held_to_the_end_however_long_the_sections_own_are()
    {
        var options = PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapTotalStylesheetLength(10)).Build();
        var findings = new RenderFindings(options.FindingCapacity);
        var guard = new LimitGuard(options, findings);
        using var reader = new StylesheetReader(new ResourceLoader(options.Resources, guard, findings), guard, findings, CssRules.Conditions);
        using var common = new CssRuleSet(new CssLayers());
        await ReadFileAsync("a.css", common);
        reader.KeepLoaded();

        foreach (var path in new[] { "b.css", "c.css", "a.css" })
        {
            using var section = common.Copy();
            await ReadFileAsync(path, section);
            section.Styles.Should().HaveCount(2);
            (section.Styles[0].Selectors.Tree == section.Styles[1].Selectors.Tree).Should().Be(path == "a.css");
            reader.EndPart();
        }

        reader.Held.Should().Be(1);
        common.Styles.Should().ContainSingle().Which.Selectors.Tree.Count.Should().BePositive();
        var tree = common.Styles[0].Selectors.Tree;
        reader.Dispose();
        tree.Count.Should().Be(0);

        async Task ReadFileAsync(string path, CssRuleSet rules) =>
            await reader.ReadFileAsync("a{top:0}"u8.ToArray(), path, AddressResolver.Resolve(path, ResourceAddress.Root), rules, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task What_is_held_is_given_back_after_a_part_where_it_is_longer_than_allowed()
    {
        var options = PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapTotalStylesheetLength(10)).Build();
        var findings = new RenderFindings(options.FindingCapacity);
        var guard = new LimitGuard(options, findings);
        using var reader = new StylesheetReader(new ResourceLoader(options.Resources, guard, findings), guard, findings, CssRules.Conditions);

        reader.Held.Should().Be(0);
        await ReadFileAsync("a.css");
        reader.EndPart();
        reader.Held.Should().Be(1);
        await ReadFileAsync("b.css");
        reader.EndPart();
        reader.Held.Should().Be(0);
        await ReadFileAsync("b.css");
        reader.EndPart();
        reader.Held.Should().Be(1);

        async Task ReadFileAsync(string path)
        {
            using var rules = new CssRuleSet(new CssLayers());
            await reader.ReadFileAsync("a { }  "u8.ToArray(), path, AddressResolver.Resolve(path, ResourceAddress.Root), rules, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task What_is_imported_twice_is_reported_once()
    {
        var read = await ReadAsync("@import 'b.css'; @import 'b.css';", [("b.css", "b { top }")]);

        Single(read, PdfDiagnosticCode.CssSyntaxError, "*", 1, 5).Source.Should().Be("b.css");
        read.Report.Findings[0].Count.Should().Be(1);
    }

    [Theory]
    [InlineData("text/plain", false)]
    [InlineData("Text/CSS", true)]
    [InlineData(null, true)]
    public async Task What_is_said_to_be_no_stylesheet_is_none(string? type, bool isApplied)
    {
        var read = await ReadAsync("@import 'b.css';", [("b.css", "b { top: 0 }")], type: type is null ? null : (PdfMediaType)type);

        read.Rules.Should().HaveCount(isApplied ? 1 : 0);

        if (!isApplied)
        {
            Single(read, PdfDiagnosticCode.ResourceTypeMismatch, "The resource b.css is not applied: it is text/plain, and a stylesheet is text/css.", 1, 1);
        }
    }

    [Fact]
    public async Task What_a_data_address_holds_is_imported_and_names_no_other_by_a_part_of_its_address()
    {
        var read = await ReadAsync("@import 'data:text/css,@import \"c.css\"; b { top: 0 }';", [("c.css", "c { top: 0 }")]);

        read.Rules.Should().Equal("b { top: 0; }");
        Single(read, PdfDiagnosticCode.ResourceRefused, "*c.css is refused: It is relative, and what names it is a data: address*", 1, 1);
    }

    /// <summary>Cascade 5, section 2.2: the first says its own, which is not that of the document, and the second says none.</summary>
    [Fact]
    public async Task A_stylesheet_that_says_no_encoding_has_that_of_the_one_that_imports_it()
    {
        var read = await ReadAsync("@import 'b.css';", [("b.css", "@charset \"windows-1252\";@import 'c.css';"), ("c.css", "é { top: 0 }")], encoding: Encoding.Latin1, document: Encoding.UTF8);

        read.Rules.Should().Equal("é { top: 0; }");
    }

    /// <summary>What its type names comes before what it says of itself, and that before the document's (CSS Syntax 3, 3.2).</summary>
    [Theory]
    [InlineData("data:text/css;charset=utf-8,%C3%A9{top:0}", "é { top: 0; }")]
    [InlineData("data:text/css;charset=utf-8,@charset%20%22windows-1252%22;%C3%A9{top:0}", "é { top: 0; }")]
    [InlineData("data:text/css;charset=nonsense,%E9{top:0}", "é { top: 0; }")]
    [InlineData("data:text/css,%E9{top:0}", "é { top: 0; }")]
    [InlineData("data:text/css;charset=utf-8,@import%20%22data:text/css,%25C3%25A9{top:0}%22;", "é { top: 0; }")]
    public async Task What_a_data_address_holds_has_the_encoding_its_type_names(string address, string rule) =>
        (await ReadAsync($"@import '{address}';", [], document: Encoding.Latin1)).Rules.Should().Equal(rule);

    [Fact]
    public async Task Two_stylesheets_whose_addresses_start_the_same_are_two_places()
    {
        var start = "data:text/css," + new string('a', 200);

        var read = await ReadAsync($"@import '{start}b{{}}x'; @import '{start}c{{}}x'; @import '{start}c{{}}x';", []);

        read.Report.Findings.Select(finding => finding.Count).Should().Equal(1, 2);
        read.Report.Findings.Select(finding => finding.Location!.Source).Should().OnlyHaveUniqueItems().And.OnlyContain(source => source.Length < 150);
    }

    [Fact]
    public async Task A_stylesheet_that_says_no_encoding_has_that_of_the_document()
    {
        var read = await ReadAsync("@import 'b.css';", [("b.css", "é { top: 0 }")], encoding: Encoding.Latin1);

        read.Rules.Should().Equal("é { top: 0; }");
    }

    /// <summary>The documents a browser is to be asked about once the cascade gives their colors: until then, the rules written beside each are what its author expects.</summary>
    [Theory]
    [InlineData("nested-invoice")]
    [InlineData("conditional-report")]
    public async Task A_document_has_the_rules_its_author_expects(string name)
    {
        var html = Fixture($"{name}.html");
        var start = html.IndexOf("<style>", StringComparison.Ordinal) + "<style>".Length;

        var read = await ReadAsync(html[start..html.IndexOf("</style>", StringComparison.Ordinal)], []);

        read.Rules.Should().Equal(Fixture($"{name}.txt").ReplaceLineEndings("\n").TrimEnd().Split('\n'));
        read.Report.IsEmpty.Should().BeTrue();
    }

    private static string Fixture(string name)
    {
        using var reader = new StreamReader(typeof(StylesheetReaderTests).Assembly.GetManifestResourceStream($"AdCodicem.Pdf.Html.Tests.Fixtures.{name}")!);
        return reader.ReadToEnd();
    }

    private static HtmlLocation Single(Read read, PdfDiagnosticCode code, string message, int line, int column)
    {
        var finding = read.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(code);
        finding.Message.Should().Match(message);
        (finding.Location!.Line, finding.Location.Column).Should().Be((line, column));
        return finding.Location;
    }

    private static async Task<Read> ReadAsync(
        string css, (string Address, string Css)[] sheets, Action<PdfRenderOptionsBuilder>? configure = null, PdfMediaType? type = null, Encoding? encoding = null, Encoding? document = null)
    {
        var resolver = new Sheets(sheets.ToDictionary(sheet => sheet.Address, sheet => (encoding ?? Encoding.UTF8).GetBytes(sheet.Css)), type);
        var builder = PdfRenderOptions.CreateBuilder().LoadResources(resources => resources.AskResolver(resolver));
        configure?.Invoke(builder);
        var options = builder.Build();
        var findings = new RenderFindings(options.FindingCapacity);
        var guard = new LimitGuard(options, findings);
        var loader = new ResourceLoader(options.Resources, guard, findings);
        using var rules = new CssRuleSet(new CssLayers());
        using var reader = new StylesheetReader(loader, guard, findings, CssRules.Conditions);

        await reader.ReadAsync(css, new CssSource("document"), ResourceAddress.Root, (document ?? encoding ?? Encoding.UTF8).WebName, rules, TestContext.Current.CancellationToken);

        return new Read(CssRules.Write(rules), findings.ToReport(), [.. loader.Uses.Where(use => use.Outcome.Value is HtmlResourceLoaded).Select(use => use.Request.Address.Value)], reader.Held);
    }

    private sealed record Read(string[] Rules, PdfRenderReport Report, string[] Asked, int Held);

    private sealed class CancelingReport(CancellationTokenSource cancellation) : ICssReport
    {
        public void Report(PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message, CssSource source, int line, int column) => cancellation.Cancel();
    }

    private sealed class Sheets(Dictionary<string, byte[]> sheets, PdfMediaType? type) : IHtmlResourceResolver
    {
        public ValueTask<HtmlResourceAnswer> ResolveAsync(HtmlResourceRequest request, CancellationToken cancellationToken) =>
            new(sheets.TryGetValue(request.Address, out var css) ? HtmlResourceContent.FromBytes(css, type) : new HtmlResourceMissing());
    }
}
