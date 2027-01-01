using System.Text;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What a hostile document may make the parser do: each limit keeps what fits, says so once, and lets through what just fits.</summary>
public class DocumentLimitTests
{
    /// <summary>A document whose tags are written: 4 elements and no attribute.</summary>
    private const string Written = "<html><head><body><p>a";

    public static TheoryData<string, HtmlSource> Sources() => new()
    {
        { "a text", HtmlSource.FromText("0123456789") },
        { "a stream", HtmlSource.FromStream(() => new MemoryStream("0123456789"u8.ToArray())) },
        { "a stream in an encoding given", HtmlSource.FromStream(() => new MemoryStream("0123456789"u8.ToArray()), Encoding.Latin1) },
        { "a head", HtmlSource.FromSections("0123456789", []) },
        { "a section", HtmlSource.FromSections(string.Empty, ["0123456789"]) },
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task A_document_longer_than_allowed_is_read_as_far_as_that(string name, HtmlSource source)
    {
        var whole = await Rendered.Of(source, options => options.Limit(limits => limits.CapDocumentLength(10)).ThrowOnLimit());
        var cut = await Rendered.Of(source, options => options.Limit(limits => limits.CapDocumentLength(9)));

        whole.Lines().Should().Equal("0123456789");
        cut.Lines().Should().Equal(["012345678"], name);
        Reported(cut, PdfDiagnosticCode.LimitDocumentLength, "*PdfRenderLimits.MaxDocumentLength *").Location.Should().BeNull();
    }

    [Fact]
    public async Task A_document_is_not_cut_in_the_middle_of_a_character()
    {
        var cut = await Rendered.Of("a\U0001F600b", options => options.Limit(limits => limits.CapDocumentLength(2)));

        cut.Lines().Should().Equal("a");
        Reported(cut, PdfDiagnosticCode.LimitDocumentLength, "*");
    }

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task A_document_longer_than_allowed_throws_where_the_caller_asks(string name, HtmlSource source)
    {
        var rendering = async () => await Rendered.Of(source, options => options.Limit(limits => limits.CapDocumentLength(9)).ThrowOnLimit());

        (await rendering.Should().ThrowExactlyAsync<PdfLimitExceededException>(name))
            .Which.Should().Match<PdfLimitExceededException>(thrown => thrown.Code == PdfDiagnosticCode.LimitDocumentLength && thrown.LimitName == "MaxDocumentLength" && thrown.Limit == 9);
    }

    [Theory]
    [InlineData("<p>b<p>c", 6, 5, "a", "b")]
    [InlineData("<p x y>b<p>c", 8, 6, "a")]
    [InlineData("<p x y>b<p>c", 8, 7, "a", "b")]
    [InlineData("<svg><g/></svg><p>b<p>c", 8, 7, "a", "b")]
    [InlineData("<math><mi/></math><p>b<p>c", 8, 7, "a", "b")]
    [InlineData("<table><td>b</table><p>c", 9, 8, "a", "b")]
    [InlineData("<form><p>b</form><p>c", 7, 6, "a", "b")]
    public async Task Elements_and_attributes_past_the_most_allowed_are_not_read(string html, int count, int limit, params string[] lines)
    {
        // A section is in a document of its own, whose first three elements count too.
        foreach (var source in new HtmlSource[] { HtmlSource.FromText(Written + html), HtmlSource.FromSections(string.Empty, ["<p>a" + html]) })
        {
            var all = await Rendered.Of(source, options => options.Limit(limits => limits.CapNodes(count)).ThrowOnLimit());
            var cut = await Rendered.Of(source, options => options.Limit(limits => limits.CapNodes(limit)));

            all.Lines().Should().Equal("a", "b", "c");
            cut.Lines().Should().Equal(lines);
            Reported(cut, PdfDiagnosticCode.LimitNodes, "*PdfRenderLimits.MaxNodes *").Location.Should().BeNull();
        }
    }

    [Fact]
    public async Task A_section_is_read_by_the_rules_of_the_doctype_of_its_head()
    {
        // With a doctype a table ends the paragraph it is in, and the end tag left over makes one more.
        const string Section = "<p>a<table></table></p><p>b";
        static void Configure(PdfRenderOptionsBuilder options) => options.Limit(limits => limits.CapNodes(6)).ThrowOnLimit();

        var without = await Rendered.Of(HtmlSource.FromSections(string.Empty, [Section]), Configure);
        var with = async () => await Rendered.Of(HtmlSource.FromSections("<!DOCTYPE html>", [Section]), Configure);

        without.Lines().Should().Equal("a", "b");
        await with.Should().ThrowExactlyAsync<PdfLimitExceededException>();
    }

    [Fact]
    public async Task The_copies_html_makes_of_elements_left_open_count_with_their_attributes()
    {
        // Each paragraph has a copy of the three, whose attributes are five: a document of 30 KB asks for a hundred thousand.
        const string Open = Written + "<b x y z><i x><u x>";
        var html = Open + string.Concat(Enumerable.Repeat("</p><p>a", 1000));

        var cut = await Rendered.Of(html, options => options.Limit(limits => limits.CapNodes(4 + 8 + (9 * 10))));

        cut.Lines().Should().HaveCount(11);
        Reported(cut, PdfDiagnosticCode.LimitNodes, "*PdfRenderLimits.MaxNodes *");
    }

    [Fact]
    public async Task A_short_document_that_asks_for_millions_of_elements_stops_at_the_limit_by_default()
    {
        var html = new StringBuilder("<p>");

        for (var number = 0; number < 600; number++)
        {
            html.Append("<b a").Append(number).Append('>');
        }

        for (var number = 0; number < 5000; number++)
        {
            html.Append("</p><p>a");
        }

        var rendered = await Rendered.Of($"{html}");

        rendered.Result.Report.Contains(PdfDiagnosticCode.LimitNodes).Should().BeTrue();
    }

    [Fact]
    public async Task Each_section_has_as_many_elements_as_allowed()
    {
        var rendered = await Rendered.Of(
            HtmlSource.FromSections(Written, ["<p>b<p>c", "<p>d<p>e<p>f", "<p>g"]),
            options => options.Limit(limits => limits.CapNodes(6)).ThrowOnLimit());

        rendered.Lines().Should().Equal("a", "b", "c", "d", "e", "f", "g");

        var cut = await Rendered.Of(
            HtmlSource.FromSections(Written, ["<p>b<p>c", "<p>d<p>e<p>f<p>g", "<p>h"]),
            options => options.Limit(limits => limits.CapNodes(6)));

        cut.Lines().Should().Equal("a", "b", "c", "d", "e", "f", "h");
        Reported(cut, PdfDiagnosticCode.LimitNodes, "*").Count.Should().Be(1);
    }

    [Theory]
    [InlineData("<html a b c d>")]
    [InlineData("<html><frameset>")]
    public async Task A_head_with_no_body_leaves_the_sections_as_they_are(string head)
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections(head, ["<p>a"]), options => options.Limit(limits => limits.CapNodes(4)));

        rendered.Lines().Should().Equal("a");
    }

    [Theory]
    [InlineData("<div>")]
    [InlineData("<b>")]
    public async Task Elements_nested_too_deep_are_laid_out_all_the_same(string element)
    {
        var rendered = await Rendered.Of("\n" + string.Concat(Enumerable.Repeat(element, 20_000)) + "a");

        rendered.Lines().Should().Equal("a");
        Reported(rendered, PdfDiagnosticCode.LimitBoxDepth, "*PdfRenderLimits.MaxBoxDepth *").Location.Should().Be(new HtmlLocation("document", 2, 1 + (510 * element.Length)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Elements_nested_as_deep_as_allowed_are_reported_by_nothing(bool inSections)
    {
        // The html element is the first level, and the body the second; a section is in the body of its document.
        var html = string.Concat(Enumerable.Repeat("<div>", 8));
        HtmlSource Source(string text) => inSections ? HtmlSource.FromSections(string.Empty, [text]) : HtmlSource.FromText(text);
        void Configure(PdfRenderOptionsBuilder options) => options.Limit(limits => limits.CapBoxDepth(10)).ThrowOnLimit();

        var rendered = await Rendered.Of(Source(html + "a"), Configure);
        var deeper = async () => await Rendered.Of(Source(html + "<i>a"), Configure);

        rendered.Lines().Should().Equal("a");
        (await deeper.Should().ThrowExactlyAsync<PdfLimitExceededException>()).Which.Code.Should().Be(PdfDiagnosticCode.LimitBoxDepth);
    }

    private static PdfRenderFinding Reported(Rendered rendered, PdfDiagnosticCode code, string message)
    {
        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(code);
        finding.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        finding.Message.Should().Match(message);
        return finding;
    }
}
