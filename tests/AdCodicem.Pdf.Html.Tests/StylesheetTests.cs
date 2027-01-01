using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Tests.Resources;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Where a render takes its stylesheets from, seen by what they ask for and what is said of them: nothing draws with them yet.</summary>
public sealed class StylesheetTests : IDisposable
{
    private readonly TemplateFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData("<style>@import 'site.css';</style>", true)]
    [InlineData("<style type='' media=' Print, screen'>@import 'site.css';</style>", true)]
    [InlineData("<style type='TEXT/css' media=''>@import 'site.css';</style>", true)]
    [InlineData("<svg><style>@import 'site.css';</style></svg>", true)]
    [InlineData("<link rel=stylesheet media='(width: 210mm)' href=site.css>", true)]
    [InlineData("<link rel=stylesheet media=screen href=site.css>", false)]
    [InlineData("<style media=screen>@import 'site.css';</style>", false)]
    [InlineData("<style type=text/less>@import 'site.css';</style>", false)]
    [InlineData("<template><style>@import 'site.css';</style></template>", false)]
    [InlineData("<style></style>", false)]
    [InlineData("<style>@import 'site.css' supports(--a: b);</style>", true)]
    [InlineData("<style>@import 'site.css' supports(a: b);</style>", false)]
    [InlineData("<style>@import 'site.css' supports(selector(a));</style>", true)]
    [InlineData("<style>@import 'site.css' supports(selector(a || b));</style>", false)]
    public async Task The_stylesheets_of_a_document_are_read_where_they_apply(string html, bool isRead)
    {
        var rendered = await Rendered.Of(html, AllowFolder);

        rendered.Result.Resources.Should().HaveCount(isRead ? 1 : 0);
        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData("<p>\n<style>a { top }</style>", 2, 12)]
    [InlineData("<style media=\"print\" title=\"a\">a { top }</style>", 1, 36)]
    [InlineData("<style>\n\n  a { top }</style>", 3, 7)]
    public async Task What_a_style_element_has_that_does_not_read_is_reported_where_it_is(string html, int line, int column)
    {
        var rendered = await Rendered.Of(html);

        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(PdfDiagnosticCode.CssSyntaxError);
        finding.Location.Should().Be(new HtmlLocation("document", line, column));
    }

    [Fact]
    public async Task A_section_has_stylesheets_of_its_own()
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections("<style>a { top }</style>", ["<p>a", "<p>b<style>b { top }</style>"]));

        rendered.Result.Report.Findings.Select(finding => finding.Location!.ToString()).Should().Equal("head:1:12", "section 2:1:16");
    }

    [Fact]
    public async Task A_stylesheet_named_again_counts_again_but_in_another_section()
    {
        // 16 characters.
        const string Link = "<link rel=stylesheet href=site.css>";
        void Configure(PdfRenderOptionsBuilder options)
        {
            AllowFolder(options);
            options.Limit(limits => limits.CapTotalStylesheetLength(32));
        }

        var sections = await Rendered.Of(HtmlSource.FromSections(Link + Link, [Link, Link, Link]), Configure);
        var document = await Rendered.Of($"{Link}{Link}\n{Link}{Link}", Configure);

        sections.Result.Report.IsEmpty.Should().BeTrue();
        document.Result.Report.Findings.Should().AllSatisfy(finding => (finding.Code, finding.Location!.Line).Should().Be((PdfDiagnosticCode.LimitStylesheetTotalLength, 2)));
        document.Result.Report.Findings.Sum(finding => finding.Count).Should().Be(2);
    }

    /// <summary>Held for the whole render, they would weigh what every section has.</summary>
    [Fact]
    public async Task The_stylesheets_of_sections_that_are_longer_together_than_allowed_are_all_read()
    {
        _folder.Write("templates/a.css", "a { top }");
        _folder.Write("templates/b.css", "b { top }");
        string[] sections = ["<link rel=stylesheet href=a.css>", "<link rel=stylesheet href=b.css>", "<link rel=stylesheet href=a.css>"];

        var rendered = await Rendered.Of(HtmlSource.FromSections(string.Empty, sections), options =>
        {
            AllowFolder(options);
            options.Limit(limits => limits.CapTotalStylesheetLength(10));
        });

        rendered.Result.Report.Findings.Should().AllSatisfy(finding => finding.Code.Should().Be(PdfDiagnosticCode.CssSyntaxError));
        rendered.Result.Report.Findings.Select(finding => (finding.Location!.Source, finding.Count)).Should()
            .Equal(("a.css", 2), ("b.css", 1));
    }

    /// <summary>Those of two sections are longer together than what is kept, and are given back.</summary>
    [Fact]
    public async Task The_stylesheets_of_the_head_stay_whatever_the_sections_name()
    {
        _folder.Write("templates/head.css", $"p {{ font-size: 40px }}{new string(' ', 60)}");
        _folder.Write("templates/a.css", $"i {{ top: 0 }}{new string(' ', 60)}");
        _folder.Write("templates/b.css", $"b {{ top: 0 }}{new string(' ', 60)}");
        const string A = "<link rel=stylesheet href=a.css><p>a";
        const string B = "<link rel=stylesheet href=b.css><p>b";

        var rendered = await Rendered.Of(HtmlSource.FromSections("<link rel=stylesheet href=head.css>", [A, B, A, B]), options =>
        {
            AllowFolder(options);
            options.Limit(limits => limits.CapTotalStylesheetLength(100));
        });

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        rendered.Content().Split(" 30 Tf").Should().HaveCount(5);
    }

    [Fact]
    public async Task What_a_stylesheet_of_the_head_has_that_is_not_supported_is_told_again_where_a_section_names_it()
    {
        _folder.Write("templates/site.css", "p:nonsense { top: 0 }");
        const string Link = "<link rel=stylesheet href=site.css>";

        var rendered = await Rendered.Of(HtmlSource.FromSections(Link, [$"{Link}<p>a", "<p>b"]), AllowFolder);

        rendered.Result.Report.Findings.Should().ContainSingle().Which.Count.Should().Be(2);
    }

    /// <summary>In ISO-2022-JP the second has no character but its rule: it counts its bytes, whatever they are read as.</summary>
    [Fact]
    public async Task A_stylesheet_counts_its_bytes_in_whatever_encoding_it_is_read()
    {
        _folder.Write("templates/fill.css", new string(' ', 50));
        _folder.Write("templates/k.css", string.Concat(Enumerable.Repeat("\u001B(B", 40)) + "a { top }");

        var rendered = await Rendered.Of(
            HtmlSource.FromSections(string.Empty, ["<link rel=stylesheet href=fill.css><link rel=stylesheet charset=iso-2022-jp href=k.css>", "<link rel=stylesheet href=k.css>"]),
            options =>
            {
                AllowFolder(options);
                options.Limit(limits => limits.CapTotalStylesheetLength(100));
            });

        rendered.Result.Report.Findings.Should().AllSatisfy(finding => finding.Code.Should().Be(PdfDiagnosticCode.LimitStylesheetTotalLength));
        rendered.Result.Report.Findings.Sum(finding => finding.Count).Should().Be(2);
    }

    /// <summary>The layer is reported where what is around it is read.</summary>
    [Theory]
    [InlineData("b", 1)]
    [InlineData("c", 0)]
    public async Task A_selector_is_supported_with_the_prefixes_its_stylesheet_declares(string declared, int findings)
    {
        var rendered = await Rendered.Of($"<style>@namespace {declared} 'd'; @supports selector(b|a) {{ @layer 1; }}</style>");

        rendered.Result.Report.Findings.Should().HaveCount(findings);
    }

    [Theory]
    [InlineData("nonsense", "\u00E9.css")]
    [InlineData("utf-8", "\uFFFD.css")]
    public async Task A_link_says_the_encoding_of_its_stylesheet_where_there_is_one_of_that_name(string charset, string imported)
    {
        await File.WriteAllBytesAsync(Path.Join(_folder.Allowed, "site.css"), Encoding.Latin1.GetBytes("@import '\u00E9.css';"), TestContext.Current.CancellationToken);
        var html = Encoding.Latin1.GetBytes($"<meta charset=windows-1252><link rel=stylesheet charset={charset} href=site.css>");

        var rendered = await Rendered.Of(HtmlSource.FromStream(() => new MemoryStream(html)), AllowFolder);

        rendered.Result.Resources.Select(use => use.Request.Address.Value).Should().Equal("site.css", imported);
    }

    [Theory]
    [InlineData("iso-8859-1", "\u00E9.css")]
    [InlineData("utf-8", "\uFFFD.css")]
    public async Task A_stylesheet_that_says_no_encoding_has_the_one_its_document_was_said_to_have(string named, string imported)
    {
        await File.WriteAllBytesAsync(Path.Join(_folder.Allowed, "site.css"), Encoding.Latin1.GetBytes("@import '\u00E9.css';"), TestContext.Current.CancellationToken);
        var html = "<meta charset=koi8-r><link rel=stylesheet href=site.css>"u8.ToArray();

        var rendered = await Rendered.Of(HtmlSource.FromStream(() => new MemoryStream(html), Encoding.GetEncoding(named)), AllowFolder);

        rendered.Result.Resources.Select(use => use.Request.Address.Value).Should().Equal("site.css", imported);
    }

    [Fact]
    public async Task A_byte_order_mark_says_the_encoding_of_a_document_over_the_one_named()
    {
        await File.WriteAllBytesAsync(Path.Join(_folder.Allowed, "site.css"), "@import '\u00E9.css';"u8.ToArray(), TestContext.Current.CancellationToken);
        var html = "\uFEFF<link rel=stylesheet href=site.css>"u8.ToArray();

        var rendered = await Rendered.Of(HtmlSource.FromStream(() => new MemoryStream(html), Encoding.Latin1), AllowFolder);

        rendered.Result.Resources.Select(use => use.Request.Address.Value).Should().Equal("site.css", "\u00E9.css");
    }

    /// <summary>The second has no room: what the caller asked for comes before what it would throw.</summary>
    [Fact]
    public async Task A_render_canceled_between_two_stylesheets_is_canceled_and_reaches_no_limit()
    {
        using var cancellation = new CancellationTokenSource();
        var resolver = Substitute.For<IHtmlResourceResolver>();
        resolver.ResolveAsync(Arg.Any<HtmlResourceRequest>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cancellation.Cancel();
            return new HtmlResourceMissing();
        });
        var renderer = new PdfRenderer(options => options
            .ThrowOnLimit()
            .Limit(limits => limits.CapTotalStylesheetLength(30))
            .LoadResources(resources => resources.AskResolver(resolver)));
        const string Html = "<base href='https://example.com/'><link rel=stylesheet href=a.css><link rel=stylesheet href=b.css>";

        var rendering = async () => await renderer.RenderAsync(HtmlSource.FromText(Html), Stream.Null, cancellationToken: cancellation.Token);

        await rendering.Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>It is resolved each time, and nothing is resolved against one that is refused.</summary>
    [Theory]
    [InlineData("https://example.com/", "limit.stylesheet-total-length")]
    [InlineData("file:///", "limit.stylesheet-total-length")]
    [InlineData("//example.com/", "resource.refused")]
    public async Task A_base_counts_where_an_import_is_resolved_against_it(string start, string code)
    {
        var rendered = await Rendered.Of(
            $"<base href='{start}{new string('a', 200)}/'><style>@import 'a.css';</style>",
            options =>
            {
                AllowFolder(options);
                options.Limit(limits => limits.CapTotalStylesheetLength(100));
            });

        rendered.Result.Report.Findings.Should().ContainSingle().Which.Code.Value.Should().Be(code);
    }

    /// <summary>An SVG image may have elements in its <c>style</c>, which has the text it holds itself.</summary>
    [Fact]
    public async Task A_style_element_in_another_is_read_once()
    {
        var rendered = await Rendered.Of("<svg><style>a { top }<style>b { top }</style></style></svg>");

        rendered.Result.Report.Findings.Select(finding => finding.Count).Should().Equal(1, 1);
    }

    [Fact]
    public async Task A_style_element_longer_than_allowed_is_left_out_where_it_is()
    {
        var rendered = await Rendered.Of("<style>a { top: 0 }</style>\n<style>b{}</style>", options => options.Limit(limits => limits.CapTotalStylesheetLength(11)));

        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(PdfDiagnosticCode.LimitStylesheetTotalLength);
        finding.Location.Should().Be(new HtmlLocation("document", 1, 8));
    }

    [Theory]
    [InlineData("gone.css", typeof(FileNotFoundException))]
    [InlineData("", typeof(UnauthorizedAccessException))]
    public async Task A_stylesheet_of_the_options_that_cannot_be_read_ends_the_render(string name, Type exception)
    {
        var rendering = async () => await Rendered.Of("<p>a", options => options.AddStylesheetFile(Path.Join(_folder.Allowed, name)));

        (await rendering.Should().ThrowAsync<Exception>()).Which.Should().BeOfType(exception);
    }

    [Fact]
    public async Task A_stylesheet_of_the_options_that_imports_itself_is_read_once()
    {
        var file = Path.Join(_folder.Allowed, "own.css");
        await File.WriteAllTextAsync(file, "@import 'own.css'; a { top }", TestContext.Current.CancellationToken);

        var rendered = await Rendered.Of("<p>a", options =>
        {
            AllowFolder(options);
            options.AddStylesheetFile(file);
        });

        rendered.Result.Report.Findings.Select(finding => (finding.Code, finding.Count)).Should().Equal((PdfDiagnosticCode.CssSyntaxError, 1), (PdfDiagnosticCode.ResourceRefused, 1));
    }

    [Fact]
    public async Task Stylesheets_are_read_no_further_once_the_render_is_canceled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        using var rules = new Html.Css.CssRuleSet(new Html.Css.CssLayers());
        var tree = Html.Css.CssParser.ParseStylesheet("a { top: 0 }", new Html.Css.CssSource("a.css"), Html.Css.SilentCssReport.Instance);
        rules.Keep(tree);

        var reading = () => new Html.Css.CssRuleReader(tree, Css.CssRules.Conditions, rules.Layers.None, rules, Html.Css.SilentCssReport.Instance).ReadOn(cancellation.Token);

        reading.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public async Task The_stylesheets_of_the_options_are_read_before_those_of_the_document()
    {
        var file = Path.Join(_folder.Allowed, "own.css");
        await File.WriteAllTextAsync(file, "b { top }\n@import 'a';", TestContext.Current.CancellationToken);

        var rendered = await Rendered.Of("<style>c { top }</style>", options => options.AddStylesheet("a { top: 0 }").AddStylesheet("a { top }").AddStylesheetFile(file));

        rendered.Result.Report.Findings.Select(finding => finding.Location!.ToString()).Should().Equal("stylesheet 2:1:5", $"{file}:1:5", $"{file}:2:1", "document:1:12");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_a_file_of_the_options_imports_is_beside_it_and_must_be_allowed(bool isAllowed)
    {
        var file = Path.Join(_folder.Allowed, "own file.css");
        await File.WriteAllTextAsync(file, "@import 'site.css';", TestContext.Current.CancellationToken);

        var rendered = await Rendered.Of("<p>a", options =>
        {
            options.AddStylesheetFile(file);

            if (isAllowed)
            {
                AllowFolder(options);
            }
        });

        rendered.Result.Resources.Should().ContainSingle().Which.Outcome.Value.Should().BeOfType(isAllowed ? typeof(HtmlResourceLoaded) : typeof(HtmlResourceRefused));
    }

    private void AllowFolder(PdfRenderOptionsBuilder options) => options.LoadResources(resources => resources.AllowFolder(_folder.Allowed));
}
