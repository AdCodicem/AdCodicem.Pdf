using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>What reads as the selectors of <c>@page</c> (CSS Paged Media 3, sections 4.2 to 4.4; CSS GCPM 4, section 3.1).</summary>
public class CssPageSelectorParserTests
{
    [Theory]
    [InlineData("", "", CssPageSides.None, 0, 0, 0)]
    [InlineData("  ", "", CssPageSides.None, 0, 0, 0)]
    [InlineData(":first", "", CssPageSides.First, 0, 1, 0)]
    [InlineData(":LEFT", "", CssPageSides.Left, 0, 0, 1)]
    [InlineData(" :right ", "", CssPageSides.Right, 0, 0, 1)]
    [InlineData(":blank:first", "", CssPageSides.Blank | CssPageSides.First, 0, 2, 0)]
    [InlineData("Annex", "Annex", CssPageSides.None, 1, 0, 0)]
    [InlineData("annex:first:left:left", "annex", CssPageSides.First | CssPageSides.Left, 1, 1, 2)]
    public void A_selector_of_a_page_says_its_name_and_its_sides(string text, string name, object sides, int ids, int classes, int types)
    {
        var selector = Parse(text, new CssFindings())!.Should().ContainSingle().Which;

        (selector.Name, selector.Sides, selector.Places.Count).Should().Be((name, (CssPageSides)sides, 0));
        (selector.Specificity.Ids, selector.Specificity.Classes, selector.Specificity.Types).Should().Be((ids, classes, types));
    }

    [Theory]
    [InlineData(":nth(2)", 2, "")]
    [InlineData(":NTH( 2 )", 2, "")]
    [InlineData(":nth(2n+2 of annex)", 2, "annex")]
    [InlineData(":nth(2n + 2 OF Annex )", 4, "Annex")]
    public void A_place_is_among_the_pages_or_those_of_a_group(string text, int place, string group)
    {
        var selector = Parse(text, new CssFindings())!.Single();

        selector.Places.Should().ContainSingle().Which.Group.Should().Be(group);
        selector.Places[0].Nth.Includes(place).Should().BeTrue();
        selector.Places[0].Nth.Includes(3).Should().BeFalse();
        selector.Specificity.Should().Be(CssSpecificity.Class);
    }

    [Fact]
    public void A_list_has_a_selector_between_its_commas() =>
        Parse("annex:first , :left,toc", new CssFindings())!.Select(selector => (selector.Name, selector.Sides)).Should()
            .Equal(("annex", CssPageSides.First), (string.Empty, CssPageSides.Left), ("toc", CssPageSides.None));

    [Theory]
    [InlineData(",")]
    [InlineData("a,")]
    [InlineData(",a")]
    [InlineData("a :first")]
    [InlineData("a: first")]
    [InlineData("a b")]
    [InlineData(":")]
    [InlineData("::first")]
    [InlineData("#a")]
    [InlineData(":first a")]
    [InlineData(":nth()")]
    [InlineData(":nth(a)")]
    [InlineData(":nth(2 a)")]
    [InlineData(":nth(2 'of' a)")]
    [InlineData(":nth(2 of)")]
    [InlineData(":nth(2 of 1)")]
    [InlineData(":nth(2 of a b)")]
    public void A_list_with_one_that_does_not_read_is_none_and_said(string text)
    {
        var findings = new CssFindings();

        Parse(text, findings).Should().BeNull();
        findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssSyntaxError);
    }

    [Theory]
    [InlineData(":last")]
    [InlineData("a, :first(2)")]
    [InlineData("a, b:nth")]
    public void A_list_with_a_pseudo_class_that_is_not_supported_is_none_and_warned_of(string text)
    {
        var findings = new CssFindings();

        Parse(text, findings).Should().BeNull();
        findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssSelectorUnsupported);
        findings.All[0].Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        findings.All[0].Column.Should().Be(text.LastIndexOf(", ", StringComparison.Ordinal) is var comma && comma < 0 ? 7 : 7 + comma + 2);
    }

    [Fact]
    public void A_list_cut_by_the_end_of_the_stylesheet_is_said_where_it_ends()
    {
        var findings = new CssFindings();
        using var tree = CssParser.ParseStylesheet("@page a,", new CssSource("a.css"), findings);

        CssPageSelectorParser.TryParse(tree, tree.ValueOf(tree[0]), findings, []).Should().BeFalse();

        findings.All.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.CssSyntaxError && finding.Message.Contains("@page"));
    }

    private static List<CssPageSelector>? Parse(string text, CssFindings findings)
    {
        using var tree = CssParser.ParseStylesheet($"@page {text}{{}}", new CssSource("a.css"), findings);
        List<CssPageSelector> selectors = [new("before", CssPageSides.None, [], default)];

        return CssPageSelectorParser.TryParse(tree, tree.ValueOf(tree[0]), findings, selectors) ? selectors : null;
    }
}
