using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>The declarations real documents are written with: those of the sources of the corpus, and of the frameworks templates start from.</summary>
public class CorpusCssTests
{
    private static readonly string Sources = Path.Combine(Corpus.Root, "sources");

    /// <summary>What each framework writes outside the level: the properties it does not have, and the values it does not take.</summary>
    private static readonly Dictionary<string, string[]> Expected = new()
    {
        ["bootstrap/bootstrap.css"] =
        [
            "-moz-appearance", "-moz-column-gap", "-moz-transition", "-moz-user-select", "-o-object-fit", "-webkit-margin-end", "-webkit-mask-image",
            "-webkit-mask-position", "-webkit-mask-size", "-webkit-text-decoration", "-webkit-text-decoration-color",
            "-webkit-text-decoration-skip-ink", "background-position-x", "filter", "mask-image", "mask-position", "mask-size",
            "position: -webkit-sticky", "width: -moz-max-content", "width: -webkit-max-content",
        ],
        ["normalize.css/normalize.css"] =
        [
        ],
        ["tailwindcss/invoice.css"] =
        [
            "-moz-osx-font-smoothing", "-webkit-box-orient", "-webkit-font-smoothing", "-webkit-text-decoration",
            "color: color-mix(in oklab, currentcolor 50%, transparent)", "display: -webkit-box", "rotate", "scale", "translate",
        ],
    };

    public static TheoryData<string> ReferenceSources => [.. Directory.GetFiles(Sources, "*.html").Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    [Theory]
    [MemberData(nameof(ReferenceSources))]
    public void The_reference_sources_cascade_with_nothing_to_report(string source) =>
        new DocumentBench(File.ReadAllText(Path.Combine(Sources, source))).Findings.All.Should().BeEmpty();

    [Theory]
    [MemberData(nameof(ReferenceSources))]
    public void The_declared_level_has_every_declaration_of_the_reference_sources(string source)
    {
        using var document = new HtmlParser().ParseDocument(File.ReadAllText(Path.Combine(Sources, source)));
        var findings = new CssFindings();
        var count = document.QuerySelectorAll("style").Sum(style => Read(style.TextContent, CssParser.ParseStylesheet, findings))
            + document.QuerySelectorAll("[style]").Sum(element => Read(element.GetAttribute("style")!, CssParser.ParseDeclarations, findings));

        count.Should().BePositive();
        findings.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData("bootstrap/bootstrap.css", 3_900)]
    [InlineData("normalize.css/normalize.css", 60)]
    [InlineData("tailwindcss/invoice.css", 250)]
    public void What_a_framework_has_outside_the_declared_level_is_known(string stylesheet, int least)
    {
        var findings = new CssFindings();
        var text = File.ReadAllText(Path.Combine(Sources, "third-party", stylesheet));
        var count = Read(text, CssParser.ParseStylesheet, findings);
        var lines = text.Split('\n');

        count.Should().BeGreaterThan(least);
        string.Join(" | ", findings.All.Select(one => Describe(one.Code, lines[one.Line - 1][(one.Column - 1)..])).Distinct().Order(StringComparer.Ordinal)).Should().Be(string.Join(" | ", Expected[stylesheet]));
    }

    [Fact]
    public async Task Unsupported_css_degrades_and_says_so()
    {
        // Its one paragraph has a size of its own, which would hide what a rule gives it.
        var html = (await File.ReadAllTextAsync(Path.Combine(Sources, "invoice-fr.html"), TestContext.Current.CancellationToken)).Replace("font-size:8.5pt;", string.Empty, StringComparison.Ordinal);
        var stylesheet = Path.Combine(Sources, "unsupported.css");
        var lines = await File.ReadAllLinesAsync(stylesheet, TestContext.Current.CancellationToken);

        var plain = await Rendered.Of(HtmlSource.FromText(html), _ => { });
        var degraded = await Rendered.Of(HtmlSource.FromText(html), options => options.AddStylesheetFile(stylesheet).KeepFindings(10_000));

        var changed = await Rendered.Of(HtmlSource.FromText(html), options => options.AddStylesheet("p { font-size: 40px }"));

        changed.Bytes.Should().NotEqual(plain.Bytes, "what the lines give a paragraph would be seen");
        plain.Result.Report.Findings.Should().OnlyContain(finding => finding.Code == PdfDiagnosticCode.LayoutModeUnsupported);
        degraded.Bytes.Should().Equal(plain.Bytes, "nothing of it has an effect");
        var added = degraded.Result.Report.Findings.Except(plain.Result.Report.Findings).ToList();
        added.Should().OnlyContain(finding => finding.Count == 1 && finding.Severity == PdfDiagnosticSeverity.Warning && finding.Location!.Source.EndsWith("unsupported.css"));
        added.Select(finding => (finding.Location!.Line, finding.Code)).Order().Should().Equal(
            lines.Index().Skip(1).Select(line => (line.Index + 1, CodeOf(line.Item))), "each line has one thing that is not supported, in the order the table writes them");
    }

    [Fact]
    public async Task Unsupported_css_in_the_document_says_where_it_is()
    {
        var rendered = await Rendered.Of("<!DOCTYPE html>\n<style>\np { color: red;\n  flow: a }\n</style>\n<p>Text\n<p class=\"a b\" nowrap style='flow: a; hyphens: none;\n float: left top' title=b>Text");

        rendered.Result.Report.Findings.Select(finding => (finding.Code, finding.Location)).Should().Equal(
            (PdfDiagnosticCode.CssPropertyUnsupported, new HtmlLocation("document", 4, 3)), (PdfDiagnosticCode.CssPropertyUnsupported, new HtmlLocation("document", 7, 30)),
            (PdfDiagnosticCode.CssValueUnsupported, new HtmlLocation("document", 8, 2)));
        rendered.Lines().Should().HaveCount(2);
    }

    [Fact]
    public async Task Unsupported_css_at_the_start_of_a_section_says_where_it_is()
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections("<!DOCTYPE html>", ["<p style='flow: a'>Text", "<p style='flow: b'>Text"]));

        rendered.Result.Report.Findings.Select(finding => finding.Location).Should().Equal(new HtmlLocation("section 1", 1, 11), new HtmlLocation("section 2", 1, 11));
    }

    /// <summary>An <c>svg</c> has no place of its own, nor has an element the parser made again: what they have is told where they are.</summary>
    [Theory]
    [InlineData("<!DOCTYPE html>\n<div>\n<svg viewBox='0 0 10 10' style='flow: a'></svg></div>", 2, 1)]
    [InlineData("<!DOCTYPE html>\n<p hidden><b style='flow: a'>x</p><p>y", 2, 35)]
    public async Task Unsupported_css_of_an_element_without_a_place_is_told_where_it_is_in(string html, int line, int column) =>
        (await Rendered.Of(html)).Result.Report.Findings.Should().ContainSingle().Which.Location.Should().Be(new HtmlLocation("document", line, column));

    private static PdfDiagnosticCode CodeOf(string line) => line switch
    {
        ['@', ..] or "p { @apply --m; }" or "p { @contents; }" => PdfDiagnosticCode.CssAtRuleUnsupported,
        _ when line.EndsWith("{ font-size: 40px }", StringComparison.Ordinal) => PdfDiagnosticCode.CssSelectorUnsupported,
        _ => PropertyTable.Find(line.AsSpan(4, line.IndexOf(':') - 4)) is null ? PdfDiagnosticCode.CssPropertyUnsupported : PdfDiagnosticCode.CssValueUnsupported,
    };

    private static string Describe(PdfDiagnosticCode code, string line) =>
        line[..line.IndexOfAny(code == PdfDiagnosticCode.CssPropertyUnsupported ? [':'] : [';', '!'])].Trim();

    /// <summary>Reads the declarations of every rule, and of the text itself.</summary>
    /// <returns>How many were read, one for each property they set.</returns>
    private static int Read(string text, Func<string, CssSource, ICssReport, CssSyntaxTree> parse, CssFindings findings)
    {
        using var tree = parse(text, new CssSource("source"), findings);
        var reader = new DeclarationReader(findings);
        List<StyleDeclaration> declarations = [];

        for (var index = 0; index < tree.Count; index++)
        {
            if (tree[index].Kind == CssNodeKind.Declaration)
            {
                reader.Read(tree, new CssNodeRange(tree, index, index + 1), declarations);
            }
            else if (tree[index].Kind == CssNodeKind.AtRule && tree.Tokens.ValueOf(tree.NameOf(tree[index])) is "page" or "property" or "font-face")
            {
                // What is in these describes a page or a font, and is no property.
                index = tree[index].End - 1;
            }
        }

        return declarations.Count;
    }
}
