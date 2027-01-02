using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What is drawn around the content of each page: the background and the border of the page, and the boxes of its margins, marked as no part of the document.</summary>
public partial class RenderedMarginTests
{
    private const string Start = "<!DOCTYPE html><style>@page { size: 400px 400px; margin: 40px } body { margin: 0; font: 20px/40px serif } p { margin: 0 }</style>";

    private const string TwoPages = "<p>One<p style='break-before: page'>Two";

    [Theory]
    [InlineData("@top-left-corner", "/Subtype/Header/Attached[/Top/Left]")]
    [InlineData("@top-left", "/Subtype/Header/Attached[/Top]")]
    [InlineData("@top-center", "/Subtype/Header/Attached[/Top]")]
    [InlineData("@top-right", "/Subtype/Header/Attached[/Top]")]
    [InlineData("@top-right-corner", "/Subtype/Header/Attached[/Top/Right]")]
    [InlineData("@right-top", "/Attached[/Right]")]
    [InlineData("@right-middle", "/Attached[/Right]")]
    [InlineData("@right-bottom", "/Attached[/Right]")]
    [InlineData("@bottom-right-corner", "/Subtype/Footer/Attached[/Bottom/Right]")]
    [InlineData("@bottom-right", "/Subtype/Footer/Attached[/Bottom]")]
    [InlineData("@bottom-center", "/Subtype/Footer/Attached[/Bottom]")]
    [InlineData("@bottom-left", "/Subtype/Footer/Attached[/Bottom]")]
    [InlineData("@bottom-left-corner", "/Subtype/Footer/Attached[/Bottom/Left]")]
    [InlineData("@left-bottom", "/Attached[/Left]")]
    [InlineData("@left-middle", "/Attached[/Left]")]
    [InlineData("@left-top", "/Attached[/Left]")]
    public async Task What_is_in_the_margins_is_marked_by_where_it_stands(string box, string expected)
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ {box} {{ content: 'M' }} }}</style><p>One");

        var marks = Mark().Matches(rendered.Content());
        marks.Should().ContainSingle();
        marks[0].Groups[1].Value.Replace(" ", string.Empty, StringComparison.Ordinal).Should().Be($"/Type/Pagination{expected}");
        marks[0].Groups[2].Value.Should().Contain("TJ");
        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    /// <summary>The body is no block of the document then, and what comes after it is shown where its sections end.</summary>
    [Theory]
    [InlineData("", "A")]
    [InlineData(" html::after { content: 'END'; display: block }", "A|END")]
    public async Task A_body_that_runs_in_the_margins_has_all_its_sections(string rule, string content)
    {
        var head = $"<!DOCTYPE html><style>@page {{ size: 400px 400px; margin: 100px 40px; @top-left {{ content: element(x) }} }} html {{ font: 20px/40px serif }} p {{ margin: 0 }} html::before {{ content: 'A'; display: block }}{rule} body {{ position: running(x); margin: 0 }}</style>";

        var whole = await Rendered.Of($"{head}<p>one</p><p>two</p>");
        var rendered = await Rendered.Of(HtmlSource.FromSections(head, ["<p>one</p>", "<p>two</p>"]));

        whole.Lines().Should().Equal(["one", "two", .. content.Split('|')]);
        rendered.AllLines().Should().Equal(whole.AllLines());
    }

    /// <summary>A space that cannot end a line, and another after it that can: where that is in the text moves with the length of the number before it.</summary>
    [Fact]
    public async Task A_line_of_an_element_that_runs_ends_where_it_may_before_and_after_the_number_of_the_page()
    {
        var html = $"{Start}<style>@counter-style long {{ system: cyclic; symbols: 'xxxxxxxx' }} @page {{ margin: 130px 40px; @top-left {{ width: 120px; content: element(h) }} }} header {{ position: running(h) }} b {{ white-space: nowrap }} i::before {{ content: counter(page, long) }}</style><header><b>one </b> <i></i><b>two </b> three</header><p>x";

        (await Rendered.Of(html)).Lines()[..3].Should().Equal("one", "xxxxxxxxtwo", "three");
    }

    [Fact]
    public async Task Each_page_shows_its_number_and_the_title_it_has_come_to()
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ @top-left {{ content: string(title) }} @bottom-right {{ content: 'page ' counter(page) }} }} p {{ string-set: title content() }}</style>{TwoPages}");

        rendered.Lines(0).Should().Equal("One", "One", "page 1");
        rendered.Lines(1).Should().Equal("Two", "Two", "page 2");
    }

    /// <summary>Section 3.1: the page is under all, its background on the whole sheet whatever it is cut to, then the boxes under the document, its canvas, the border of the page, the document and the other boxes.</summary>
    [Fact]
    public async Task All_is_drawn_over_what_it_is_over()
    {
        var rendered = await Rendered.Of($$"""
            {{Start}}<style>
              @page {
                background: rgb(1 1 1); background-clip: content-box; border: 4px solid rgb(4 4 4);
                @top-left { content: ''; background: rgb(6 6 6) }
                @top-right { content: ''; background: rgb(2 2 2); z-index: -1 }
                @bottom-left { content: ''; background: rgb(7 7 7); z-index: 1 }
              }
              html { background: rgb(3 3 3) }
              p { background: rgb(5 5 5) }
            </style><p>One
            """);

        var content = rendered.Content();
        Fill().Matches(content).Select(fill => Math.Round(double.Parse(fill.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * 255)).Should().Equal(1, 2, 3, 4, 5, 6, 7);
        content.Should().MatchRegex(@"^\S*\s*0\.0039 0\.0039 0\.0039 rg\s+0 0 300 300 re\s+f", "the page is under all of it").And.MatchRegex(@"0\.0118 0\.0118 0\.0118 rg\s+30 30 240 240 re\s+f", "the canvas is within the margins");
    }

    [Fact]
    public async Task A_page_that_is_hidden_has_no_background_nor_border()
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ visibility: hidden; background: red; border: 4px solid red }}</style><p>One");

        rendered.Content().Should().NotContain(" re");
    }

    /// <summary>What runs is drawn once for the pages that show it alike, and again where it stands elsewhere.</summary>
    [Fact]
    public async Task An_element_that_runs_is_drawn_once_for_all_its_pages()
    {
        var head = $"{Start}<style>@page {{ @top-center {{ content: element(h) }} }} @page wide {{ size: 800px 400px }} div {{ page: wide }} header {{ position: running(h); background: lime }}</style><header>Head</header>";

        var rendered = await Rendered.Of($"{head}{TwoPages}<div><p>Three<p style='break-before: page'>Four</div><p>Five");

        using var document = new PdfReader().Open(rendered.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        var forms = document.Pages.Select(FormsOf).ToList();
        forms.Should().OnlyContain(page => page.Count == 1);
        forms.Select(page => page[0].Number).Distinct().Should().HaveCount(2);
        forms.Select(page => page[0]).Should().Equal(forms[0][0], forms[0][0], forms[2][0], forms[2][0], forms[0][0]);
        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    /// <summary>The width of its box is what the title beside it leaves, and its style is that of another rule: what is drawn is the same, and is one form.</summary>
    [Fact]
    public async Task An_element_that_runs_beside_what_changes_is_drawn_once()
    {
        var head = $"{Start}<style>@page {{ @top-left {{ content: string(title) }} @top-right {{ content: element(h) }} }} @page :first {{ @top-left {{ content: none }} }} header {{ position: running(h); text-align: right }} p {{ string-set: title content() }}</style><header>Head</header>";

        var rendered = await Rendered.Of($"{head}{TwoPages}<p style='break-before: page'>Three, which is longer");

        using var document = new PdfReader().Open(rendered.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        document.Pages.SelectMany(FormsOf).Should().HaveCount(3).And.Subject.Distinct().Should().ContainSingle();
    }

    /// <summary>So it is at the end of a side that goes down.</summary>
    [Fact]
    public async Task An_element_that_runs_under_what_changes_is_drawn_once()
    {
        // Of many heights, some are rounded another way than their sum with what is above them.
        var head = $"{Start}<style>@page {{ @right-top {{ content: string(title) }} @right-bottom {{ content: element(h) }} }} header {{ position: running(h) }} p {{ string-set: title content(); break-before: page; font-size: 1px; line-height: 1px }}</style><header>Head</header>";

        var rendered = await Rendered.Of(head + string.Concat(Enumerable.Range(1, 12).Select(words => $"<p>{string.Join(' ', Enumerable.Repeat("words", words))}")));

        using var document = new PdfReader().Open(rendered.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        document.Pages.SelectMany(FormsOf).Should().HaveCount(12).And.Subject.Distinct().Should().ContainSingle();
    }

    /// <summary>With the number of the page in it, it is another on each.</summary>
    [Fact]
    public async Task An_element_that_runs_with_the_number_of_the_page_is_drawn_on_each()
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ @top-center {{ content: element(h) }} }} header {{ position: running(h) }} header::after {{ content: counter(page) }}</style><header>Head </header>{TwoPages}");

        rendered.Lines(0).Should().Equal("Head 1", "One");
        rendered.Lines(1).Should().Equal("Head 2", "Two");

        using var document = new PdfReader().Open(rendered.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        document.Pages.SelectMany(FormsOf).Should().BeEmpty();
    }

    [Theory]
    [InlineData("<div style='float: right'>Page <i></i></div><div>Head</div>")]
    [InlineData("Head<div style='float: right'>Page <i></i></div>")]
    public async Task A_float_of_an_element_that_runs_has_the_number_of_the_page(string header)
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ @top-center {{ content: element(h); width: 100% }} }} header {{ position: running(h) }} i::after {{ content: counter(page) }}</style><header>{header}</header>{TwoPages}");

        rendered.Lines(0).Should().Contain(static line => line.Contains("Page 1", StringComparison.Ordinal));
        rendered.Lines(1).Should().Contain(static line => line.Contains("Page 2", StringComparison.Ordinal));
    }

    /// <summary>What is drawn is the same to the letter, and its box is not.</summary>
    [Fact]
    public async Task An_element_that_runs_on_a_wider_page_has_a_form_of_its_own()
    {
        var head = $"{Start}<style>@page {{ @top-left {{ content: element(h) }} }} @page wide {{ size: 800px 400px }} div {{ page: wide }} header {{ position: running(h) }}</style><header>Head</header>";

        var rendered = await Rendered.Of($"{head}<p>One<div>Two</div>");

        using var document = new PdfReader().Open(rendered.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        document.Pages.SelectMany(FormsOf).Distinct().Should().HaveCount(2);
    }

    [Fact]
    public async Task A_document_that_shows_nothing_has_its_margins()
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ @top-center {{ content: 'Head' }} }} html {{ display: none }}</style>");

        rendered.Lines().Should().Equal("Head");
    }

    /// <summary>What a section gives to the margins is there from its page on, with a rule of its own for these or not, and where it has no block of its own.</summary>
    [Fact]
    public async Task Sections_give_to_the_margins_and_the_pages_count_on()
    {
        var head = $"{Start}<style>@page {{ @top-left {{ content: string(title) ' ' counter(page) }} @top-right {{ content: string(other, last) }} }} p {{ break-before: page; string-set: title content() }} i {{ display: none; string-set: other content() }}</style>";

        var rendered = await Rendered.Of(HtmlSource.FromSections(head, ["<i>zero</i>", "<p>a", "<p>b<i>two</i>", "<i>three</i>", "<style>@page { @top-left { content: 'own ' counter(page) } }</style><p>c", "<i>end</i>"]));

        rendered.Result.PageCount.Should().Be(3);
        rendered.Lines(0).Should().Equal("a 1zero", "a");
        rendered.Lines(1).Should().Equal("b 2two", "b");
        rendered.Lines(2).Should().Equal("own 3end", "c");
    }

    /// <summary>What runs between two blocks is of the page of the second, whatever the length of the first, in sections or not.</summary>
    [Theory]
    [InlineData("", true)]
    [InlineData("", false)]
    [InlineData("<p style='break-before: page'>more", true)]
    [InlineData("<p style='break-before: page'>more", false)]
    public async Task Each_document_has_the_head_before_it(string more, bool isInSections)
    {
        var head = $"{Start}<style>@page {{ @top-left {{ content: element(h) }} }} header {{ position: running(h) }} .i {{ break-before: page }}</style>";
        string[] invoices = [.. Enumerable.Range(1, 3).Select(number => $"<header>Head {number}</header><div class='i'>Invoice {number}{more}</div>")];

        var rendered = isInSections ? await Rendered.Of(HtmlSource.FromSections(head, invoices)) : await Rendered.Of(head + string.Concat(invoices));

        var pages = more.Length > 0 ? 2 : 1;
        Enumerable.Range(0, rendered.Result.PageCount).Select(page => rendered.Lines(page)[0]).Should().Equal(Enumerable.Range(1, 3).SelectMany(number => Enumerable.Repeat($"Head {number}", pages)));
    }

    /// <summary>What ends a section, or the document they are in, is before what the next one starts with.</summary>
    [Fact]
    public async Task What_ends_a_section_is_of_the_page_of_the_next()
    {
        var head = $"{Start}<style>@page {{ @top-left {{ content: element(h) }} }} header {{ position: running(h) }} .i {{ break-before: page }}</style>";
        string[] parts = ["<div>cover</div><header>Head 1</header>", "<div class='i'>one</div><div class='i'>more</div><header>Head 2</header>", "<div class='i'>two</div>"];

        var rendered = await Rendered.Of(HtmlSource.FromSections(head + parts[0], parts[1..]));

        rendered.AllLines().Should().Equal((await Rendered.Of(head + string.Concat(parts))).AllLines()).And.Equal("cover", "Head 1", "one", "Head 1", "more", "Head 2", "two");
    }

    /// <summary>What no block comes after is of the last page, be the last block on several or there be none at all.</summary>
    [Theory]
    [InlineData("<p>a<br style='break-after: page'>b<p style='break-before: page'>c", "x", "c")]
    [InlineData("<div style='height: 700px'></div>", "x")]
    [InlineData("<i>w</i>", "x")]
    public async Task Sections_without_a_block_give_to_the_last_page(string first, params string[] lines)
    {
        var head = $"{Start}<style>@page {{ size: 400px 400px; @top-left {{ content: string(t, last) }} }} i {{ display: none; string-set: t content() }}</style>";

        var rendered = await Rendered.Of(HtmlSource.FromSections(head, [first, "<i>x</i>"]));

        rendered.Lines(rendered.Result.PageCount - 1).Should().Equal(lines);
    }

    [Fact]
    public async Task What_sections_without_a_block_give_is_in_their_order()
    {
        var head = $"{Start}<style>@page {{ @top-left {{ content: string(t, first) string(t, last) }} }} i {{ display: none; string-set: t content() }}</style>";

        (await Rendered.Of(HtmlSource.FromSections($"{head}<i>w</i>", ["<i>x</i>"]))).Lines().Should().Equal("wx");
    }

    /// <summary>It is at the place of what it is in, which is looked for after the section was let go.</summary>
    [Fact]
    public async Task What_runs_with_no_place_of_its_own_is_found_by_what_it_is_in()
    {
        var head = $"{Start}<style>@page {{ @top-left {{ content: element(h) }} }} tbody {{ position: running(h) }}</style>";
        var section = $"<p>a\n\n<table><tr><td>{new string('m', 3_000)}</table>{string.Concat(Enumerable.Repeat("<p style='break-before: page'>b", 20))}";

        var rendered = await Rendered.Of(HtmlSource.FromSections(head, [section]), options => options.Limit(limits => limits.CapDocumentLength(5_000)));

        rendered.Result.Report.Findings.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.LimitDocumentLength).Which.Location.Should().Be(new HtmlLocation("section 1", 3, 1));
    }

    /// <summary>It is cut by the boxes of the page, not by those of the root (CSS Paged Media 3, section 3.1).</summary>
    [Theory]
    [InlineData("border-box", "30 30 240 240")]
    [InlineData("padding-box", "36 36 228 228")]
    [InlineData("content-box", "48 48 204 204")]
    public async Task The_background_of_the_root_is_cut_by_the_boxes_of_the_page(string clip, string area)
    {
        var rendered = await Rendered.Of($"<style>@page {{ size: 400px 400px; margin: 40px; border: 8px solid red; padding: 16px }} html {{ background: lime; background-clip: {clip} }}</style>a");

        rendered.Content(0).Should().Contain($"0 1 0 rg\n{area} re");
    }

    private static List<PdfObjectId> FormsOf(PdfPage page) =>
        page.Resources!.Get(PdfName.XObject).AsDictionary() is { } forms ? [.. forms.Select(form => ((PdfReference)form.Value).Id)] : [];

    [GeneratedRegex(@"/Artifact\s*<<(.*?)>>\s*BDC(.*?)EMC", RegexOptions.Singleline)]
    private static partial Regex Mark();

    [GeneratedRegex(@"([\d.]+) [\d.]+ [\d.]+ rg")]
    private static partial Regex Fill();
}
