using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What a selector is answered by, and what is said of it, where what it asks for is in another section.</summary>
public sealed class StreamedSelectorTests
{
    private static readonly string[] Two = ["<h1>A</h1><p>b</p>", "<p>c</p><p>d</p>"];

    [Theory]
    [InlineData("p:last-child")]
    [InlineData("p:nth-last-child(2)")]
    [InlineData("p:last-of-type")]
    [InlineData("p:only-child")]
    [InlineData("p:first-child")]
    [InlineData("p:nth-child(2)")]
    [InlineData("p:nth-child(2 of p)")]
    [InlineData("p:first-of-type")]
    [InlineData("h1 + p")]
    [InlineData("h1 ~ p")]
    [InlineData("h1 ~ p:not(.x) ~ p")]
    [InlineData("body:has(table)")]
    [InlineData("html:has(table) p")]
    [InlineData("body:has(> table)")]
    [InlineData("h1:has(~ table)")]
    [InlineData("p:has(+ table)")]
    public async Task A_selector_that_asks_for_what_other_sections_have_is_said_to_be_approximated(string selector)
    {
        var (_, result) = await Of(selector, Two);

        var finding = result.Report.Findings.Should().ContainSingle().Which;
        finding.Code.Should().Be(PdfDiagnosticCode.CssStreamedSelectorApproximated);
        finding.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        finding.Location!.Source.Should().Be("head");
    }

    [Theory]
    [InlineData("p")]
    [InlineData("body p")]
    [InlineData("i:last-child")]
    [InlineData("i:first-child")]
    [InlineData("b + i")]
    [InlineData("i + i")]
    [InlineData("i ~ i")]
    [InlineData("i:empty")]
    [InlineData("p:has(i)")]
    [InlineData("body:has(p) > table")]
    [InlineData("div:has(p)")]
    [InlineData("table:last-child")]
    [InlineData("i:has(+ i)")]
    public async Task A_selector_its_section_answers_is_not(string selector)
    {
        var (_, result) = await Of(selector, ["<p><b>A</b><i>b</i></p>", "<p><b>c</b><i>d</i></p>"]);

        result.Report.Findings.Should().BeEmpty();
    }

    /// <summary>What is in the section says what the answer is, whatever the others have.</summary>
    [Theory]
    [InlineData("p:last-child")]
    [InlineData("h2:first-child")]
    [InlineData("table:empty")]
    [InlineData("head:has(~ h1)")]
    [InlineData("style:has(~ i b)")]
    [InlineData("body:has(~ i b)")]
    [InlineData("h1 + h2")]
    [InlineData("h1:has(~ p)")]
    [InlineData("h1:has(+ p)")]
    [InlineData("h1:has(+ h2)")]
    [InlineData("p:nth-child(n)")]
    [InlineData("p:nth-last-child(n + 2)")]
    [InlineData("p:nth-last-child(1 of h1, p, table)")]
    [InlineData("p:nth-child(2 of h1)")]
    public async Task What_a_section_settles_is_not_approximated(string selector)
    {
        const string Section = "<h1>a</h1><h2>b</h2><p>c</p><table></table>";

        var (_, result) = await Of(selector, [Section, Section]);

        result.Report.Findings.Should().NotContain(static finding => finding.Code == PdfDiagnosticCode.CssStreamedSelectorApproximated);
    }

    [Theory]
    [InlineData("h1:first-child")]
    [InlineData("h1:nth-child(odd)")]
    [InlineData("body:empty")]
    [InlineData("head:has(+ body h6)")]
    [InlineData("h2:nth-child(odd)")]
    [InlineData("h2:nth-child(3)")]
    [InlineData("h2:nth-child(-n + 2)")]
    [InlineData("p:nth-of-type(2)")]
    [InlineData("p:nth-last-child(n + 3)")]
    [InlineData("p:nth-child(2 of p)")]
    [InlineData("h1:has(+ h2 + h1)")]
    [InlineData("h1:has(~ h3)")]
    public async Task What_the_sections_around_may_change_is(string selector)
    {
        const string Section = "<h1>a</h1><h2>b</h2><p>c</p><table></table>";

        var (_, result) = await Of(selector, [Section, Section]);

        result.Report.Findings.Should().ContainSingle(static finding => finding.Code == PdfDiagnosticCode.CssStreamedSelectorApproximated);
    }

    [Theory]
    [InlineData("p:first-child")]
    [InlineData("h1 + p")]
    [InlineData("p:nth-of-type(1)")]
    public async Task Nothing_is_before_the_first_section(string selector)
    {
        var (_, result) = await Of(selector, ["<p>A</p><p>b</p>"]);

        result.Report.Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("p:last-child")]
    [InlineData("body:has(table)")]
    [InlineData("h1 + p")]
    [InlineData("html:last-child")]
    [InlineData("html:has(table)")]
    [InlineData("head:has(+ body table)")]
    public async Task A_document_given_whole_is_answered_by_all_of_it(string selector)
    {
        var (_, result) = await Rendered.Of($"<style>{selector} {{ color: red }}</style><p>a</p><p>b</p>");

        result.Report.Findings.Should().BeEmpty();
    }

    [Fact]
    public async Task Each_section_is_answered_as_if_it_were_the_whole_of_the_body()
    {
        var rendered = await Of("p:last-child", ["<p>a</p><p>b</p>", "<p>c</p>"], "display: none");

        rendered.Lines().Should().Equal("a");
        rendered.Result.Report.Findings.Should().ContainSingle().Which.Count.Should().Be(2);
    }

    /// <summary>The body the head is read with has nothing, and is the only one: those of the sections have a paragraph.</summary>
    [Fact]
    public async Task A_body_with_something_in_it_is_not_empty_whatever_the_others_have()
    {
        var (_, result) = await Of("body:empty", Two);

        result.Report.Findings.Should().ContainSingle().Which.Count.Should().Be(1);
    }

    private static Task<Rendered> Of(string selector, string[] sections, string style = "color: red") =>
        Rendered.Of(HtmlSource.FromSections($"<style>{selector} {{ {style} }}</style>", sections));
}
