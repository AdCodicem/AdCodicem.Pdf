using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Tests.Text.Lines;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What the pages of a render show beside where its lines are: the lines along a text, what is over what, and what goes on from a section to the next.</summary>
public partial class RenderedPageTests
{
    private const string NoMargins = "<!DOCTYPE html><style>@page { size: 400px 400px; margin: 0 } body { margin: 0; font: 20px/40px serif } p { margin: 0 }</style>";

    [Theory]
    [InlineData("solid", "re f")]
    [InlineData("double", "re re f")]
    [InlineData("dotted", "J d w m l S")]
    [InlineData("dashed", "d w m l S")]
    public async Task A_line_along_a_text_has_the_style_asked_for(string style, string expected)
    {
        var rendered = await Rendered.Of($"{NoMargins}<p style='text-decoration: underline {style} 4px red'>Text");

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        OperatorsOfTheLine(rendered.Content()).Should().Be(expected);
    }

    /// <summary>The hyphen a line adds reads as a soft one, which is no part of the word.</summary>
    [Fact]
    public async Task A_word_is_cut_by_the_hyphenator_of_the_options()
    {
        var rendered = await Rendered.Of($"{NoMargins}<p lang=en style='hyphens: auto; width: 60px'>hyphenation", options => options.HyphenateWith(new ListedHyphenator("en", "hy-phen-ation")));

        rendered.Lines().Should().Equal("hy\u00AD", "phen\u00AD", "ation");
        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    /// <summary>A font may draw the hyphen of one language narrower than that of another, as this one does its Cyrillic letters in Serbian: two elements that are styled alike do not have the same.</summary>
    [Fact]
    public async Task The_hyphen_of_a_word_is_as_wide_as_its_language_has_it()
    {
        var rendered = await Rendered.Of($"{NoMargins}<div style=\"font: italic 20px 'Liberation Serif'; hyphenate-character: '\u0433\u0433\u0433\u0433\u0433'; width: 60px\">" +
            "<span lang=ru>a&shy;aaaaa</span> <span lang=sr>a&shy;a&shy;a&shy;aaaaa</span></div>");

        rendered.Lines().Should().Equal("a\u00ADaaaaa", "a\u00ADa\u00ADa\u00AD", "aaaaa");
    }

    /// <summary>A language is said to have no hyphenator once, and a renderer told to hyphenate nothing has none to miss.</summary>
    [Fact]
    public async Task A_word_that_no_hyphenator_cuts_stays_whole_and_is_reported_but_where_none_is_wanted()
    {
        const string Document = $"{NoMargins}<p lang=en style='hyphens: auto; width: 60px'>hyphenation hyphenation";

        var (missed, unwanted) = (await Rendered.Of(Document), await Rendered.Of(Document, options => options.HyphenateNothing()));

        missed.Lines().Should().Equal("hyphenation", "hyphenation");
        missed.Result.Report.Findings.Select(finding => finding.Code).Should().Equal(PdfDiagnosticCode.TextHyphenationUnavailable);
        unwanted.Lines().Should().Equal("hyphenation", "hyphenation");
        unwanted.Result.Report.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task A_line_of_a_justified_text_ends_where_its_block_does()
    {
        const string Words = "one two three four five six";

        // The last line but one, which is as wide as the block once it is filled: its last word moves, and its first does not.
        var (plain, filled) = (await Rendered.Of($"{NoMargins}<p style='width: 200px'>{Words}"), await Rendered.Of($"{NoMargins}<p style='width: 200px; text-align: justify'>{Words}"));

        filled.Lines().Should().Equal(plain.Lines());
        filled.Content().Should().NotBe(plain.Content());
    }

    [Theory]
    [InlineData("i", false)]
    [InlineData("a longer one", true)]
    public async Task A_wave_goes_up_and_down_as_far_as_its_text_does(string text, bool isLong)
    {
        var rendered = await Rendered.Of($"{NoMargins}<p style='text-decoration: underline wavy 4px red'>{text}");

        var operators = OperatorsOfTheLine(rendered.Content());
        operators.Should().MatchRegex("^w m( c)+ S$");
        (operators.Split(" c").Length > 4).Should().Be(isLong);
    }

    /// <summary>A line a thousandth of a pixel thick would be drawn in millions of waves, each written.</summary>
    [Fact]
    public async Task A_wave_that_hardly_shows_has_so_many_arcs_for_each_character_at_most()
    {
        var rendered = await Rendered.Of($"{NoMargins}<p style='text-decoration: underline wavy 0.001px red; white-space: nowrap'>{string.Concat(Enumerable.Repeat("words ", 100))}");

        rendered.Content().Split(" c\n").Length.Should().BeInRange(600, 600 * 9);
    }

    /// <summary>Elements each in the one before have each their lines along the text of the last.</summary>
    [Fact]
    public async Task The_waves_along_one_text_share_the_arcs_it_may_have()
    {
        var nested = string.Concat(Enumerable.Repeat("<u>", 400));

        var rendered = await Rendered.Of($"{NoMargins}<style>u {{ text-decoration: underline overline line-through wavy 1px }}</style><p>{nested}{string.Concat(Enumerable.Repeat("a ", 100))}");

        rendered.Content().Split(" c\n").Length.Should().BeInRange(1_200, 12_000);
    }

    [Fact]
    public async Task A_line_through_a_text_is_over_it_and_the_others_are_under()
    {
        var content = (await Rendered.Of($"{NoMargins}<p style='text-decoration: underline overline line-through red'>Text")).Content();

        content.Split("BT")[0].Split(" re").Should().HaveCount(3);
        content.Split("ET")[1].Split(" re").Should().HaveCount(2);
    }

    [Fact]
    public async Task The_text_of_a_block_is_over_the_background_of_the_one_after_it()
    {
        var rendered = await Rendered.Of($"{NoMargins}<p>Over<div style='background: lime; height: 40px; margin-top: -40px'></div>");

        var content = rendered.Content();
        content.IndexOf(" re", StringComparison.Ordinal).Should().BeInRange(0, content.IndexOf("BT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_box_in_a_line_is_over_what_comes_before_it_there()
    {
        var content = (await Rendered.Of($"{NoMargins}<p>Under<span style='display: inline-block; background: lime; width: 40px; height: 20px; margin-left: -40px'></span>")).Content();

        content.IndexOf("BT", StringComparison.Ordinal).Should().BeInRange(0, content.IndexOf(" re", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("html { background: lime } body { background: red }", "0 1 0")]
    [InlineData("body { background: lime }", "0 1 0")]
    public async Task The_background_of_the_root_or_else_of_the_body_is_behind_the_whole_page(string css, string color)
    {
        var content = (await Rendered.Of($"{NoMargins}<style>{css}</style><p>Text")).Content();

        content.Should().MatchRegex($@"{Regex.Escape(color)} rg\s+0 0 300 300 re");
    }

    [Theory]
    [InlineData("html")]
    [InlineData("body")]
    public async Task What_gives_the_page_its_background_keeps_its_borders(string element)
    {
        var content = (await Rendered.Of($"{NoMargins}<style>{element} {{ background: lime; border: 4px solid blue }}</style><p>Text")).Content();

        content.Should().MatchRegex(@"0 1 0 rg\s+0 0 300 300 re").And.MatchRegex(@"0 0 1 rg\s+0 \S+ 300 \S+ re");
        content.Split("0 1 0 rg").Should().HaveCount(2);
    }

    [Fact]
    public async Task A_text_that_is_not_to_be_seen_is_there_to_be_read()
    {
        var rendered = await Rendered.Of($"{NoMargins}<p><span style='color: transparent'>Read</span> <span style='visibility: hidden'>not</span> <span style='color: rgb(0 0 0 / 0.5)'>seen");

        rendered.Lines().Should().ContainSingle().Which.Should().Contain("Read").And.Contain("seen").And.NotContain("not");
        rendered.Content().Split(" gs").Should().HaveCount(3);
    }

    [Fact]
    public async Task A_page_has_the_sheet_and_the_way_up_its_rule_gives_it()
    {
        var rendered = await Rendered.Of("<!DOCTYPE html><style>@page { size: A5; margin: 0 } @page wide { size: A5 landscape; page-orientation: rotate-left } div { page: wide }</style><p>One<div>Two</div>");

        using var document = new PdfReader().Open(rendered.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        var (first, second) = (document.Pages[(PdfPageIndex)0], document.Pages[(PdfPageIndex)1]);

        document.Pages.Count.Should().Be(2);
        first.MediaBox.Width.Should().BeApproximately(PdfPageSize.A5.Width, 0.001);
        first.MediaBox.Height.Should().BeApproximately(PdfPageSize.A5.Height, 0.001);
        first.Rotate.Should().Be(PdfPageRotation.None);
        second.MediaBox.Width.Should().BeApproximately(PdfPageSize.A5.Height, 0.001);
        second.Rotate.Should().Be(PdfPageRotation.Clockwise270);
    }

    [Fact]
    public async Task Sections_follow_one_another_on_a_page_and_count_on()
    {
        var head = $"{NoMargins}<style>body {{ counter-reset: c }} p::before {{ counter-increment: c; content: counter(c) '. ' }} body::after {{ content: 'The end' }}</style>";

        var rendered = await Rendered.Of(HtmlSource.FromSections(head, Enumerable.Range(0, 12).Select(index => $"<p>Section {(char)('a' + index)}</p>")));

        rendered.Result.PageCount.Should().Be(2);
        rendered.Lines(0).Should().HaveCount(10).And.StartWith("1. Section a");
        rendered.Lines(1).Should().Equal("11. Section k", "12. Section l", "The end");
    }

    [Theory]
    [InlineData("body::after { content: 'End'; display: block }")]
    [InlineData("html::after { content: 'End'; display: block }")]
    [InlineData("body { display: contents } body::after { content: 'End'; display: block }")]
    public async Task A_block_after_what_the_body_has_is_after_the_last_section(string css)
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections($"{NoMargins}<style>{css}</style><p>Head</p>", ["<p>One</p>", "<p>Two</p>"]));

        rendered.Lines().Should().Equal("Head", "One", "Two", "End");
    }

    /// <summary>What comes after the sections is as in a document given whole: it counts on from them, and its marker too.</summary>
    [Theory]
    [InlineData("body::after { content: 'End'; display: list-item }")]
    [InlineData("html { counter-reset: c } p { counter-increment: c } html::after { content: 'Parts: ' counter(c); display: block }")]
    [InlineData("html { counter-reset: c } p::before { content: counter(c) '. '; counter-increment: c } html::after { content: 'End'; counter-increment: c 10; display: block }")]
    [InlineData("html { counter-reset: c } p { counter-increment: c } body { counter-reset: d } body::after { content: counter(c) ' parts' } html::after { content: 'End ' counter(c) }")]
    [InlineData("html { counter-reset: c 7 } body { counter-reset: c 1 } html::after { content: counters(c, '.'); display: block }")]
    [InlineData("body::after { content: 'End'; counter-reset: c 5 } html::after { content: counter(c) }")]
    [InlineData("body { display: contents; counter-reset: c } p { counter-increment: c } body::after { content: counter(c) ' parts'; display: block } html::after { content: 'End' }")]
    public async Task What_comes_after_the_sections_is_as_in_the_document_given_whole(string css)
    {
        var (head, sections) = ($"{NoMargins}<style>{css}</style><p>Head</p>", Enumerable.Range(0, 30).Select(index => $"<p>{index}</p>").ToList());

        var rendered = await Rendered.Of(HtmlSource.FromSections(head, sections));

        rendered.AllLines().Should().HaveCountGreaterThan(31).And.Equal((await Rendered.Of(head + string.Concat(sections))).AllLines());
    }

    /// <summary>The block that is cut is held by the page after it alone, and there were blocks all the same.</summary>
    [Theory]
    [InlineData("Three", "")]
    [InlineData("", "body::after { content: 'End' }")]
    public async Task What_comes_after_a_section_longer_than_a_page_is_not_the_first_line_of_the_body(string last, string css)
    {
        var (head, section) = ($"{NoMargins}<style>body {{ text-indent: 100px }} {css}</style>", $"<p style='text-indent: 0'>{string.Concat(Enumerable.Repeat("line<br>", 15))}end</p>");

        var rendered = await Rendered.Of(HtmlSource.FromSections(head, [section, last]));

        rendered.Result.PageCount.Should().Be(2);
        rendered.Content(1).Should().Be((await Rendered.Of(head + section + last)).Content(1));
    }

    /// <summary>The caller cancels as it is told of a page, whose sections show nothing that would be gone through.</summary>
    [Fact]
    public async Task A_render_that_is_cancelled_asks_for_no_section()
    {
        using var cancellation = new CancellationTokenSource();
        var asked = 0;

        IEnumerable<string> Sections()
        {
            for (var index = 0; index < 1_500; index++)
            {
                asked += cancellation.IsCancellationRequested ? 1 : 0;

                yield return "<div style='height: 10px; break-before: page'></div>";
            }
        }

        var render = () => new PdfRenderer().RenderAsync(HtmlSource.FromSections("<title>a</title>", Sections()), Stream.Null, new CancelAtPage(1_000, cancellation), cancellation.Token).AsTask();

        await render.Should().ThrowAsync<OperationCanceledException>();
        cancellation.IsCancellationRequested.Should().BeTrue();
        asked.Should().Be(0);
    }

    [Fact]
    public async Task A_render_that_is_cancelled_reads_no_section_after()
    {
        using var cancellation = new CancellationTokenSource();
        var read = 0;

        IEnumerable<string> Sections()
        {
            for (; read < 1_000; read++)
            {
                if (read == 10)
                {
                    cancellation.Cancel();
                }

                yield return string.Empty;
            }
        }

        var render = () => new PdfRenderer().RenderAsync(HtmlSource.FromSections("<p>a", Sections()), Stream.Null, cancellationToken: cancellation.Token).AsTask();

        await render.Should().ThrowAsync<OperationCanceledException>();
        read.Should().Be(10);
    }

    [Theory]
    [InlineData("text-decoration: underline 0px red")]
    [InlineData("text-decoration: underline 4px red; font-size: 0")]
    public async Task A_line_that_has_no_thickness_or_no_length_is_not_drawn(string style) =>
        (await Rendered.Of($"{NoMargins}<p style='{style}'>Text")).Content().Should().NotContain("1 0 0 RG");

    /// <summary>The width is found before the second section is read, and is not that of the first alone.</summary>
    [Theory]
    [InlineData("body { width: fit-content; border: 4px solid blue }")]
    [InlineData("html { width: fit-content; border: 4px solid blue } body { display: inline-block }")]
    public async Task What_fits_its_content_fits_that_of_every_section(string css)
    {
        var (head, sections) = ($"{NoMargins}<style>{css}</style>", new[] { "<p>a</p>", "<p>longer</p>", "<p>longer than all before</p>" });

        (await Rendered.Of(HtmlSource.FromSections(head, sections))).Content().Should().Be((await Rendered.Of(head + string.Concat(sections))).Content());
    }

    /// <summary>The head shows nothing, and the page its rules give where nothing is known of the sections is none of the document.</summary>
    [Fact]
    public async Task What_is_wrong_with_a_page_that_is_not_made_is_not_reported()
    {
        var head = "<!DOCTYPE html><style>@page { size: 100px; margin: 90px } @page wide { size: 400px; margin: 0 } p { page: wide }</style>";

        (await Rendered.Of(HtmlSource.FromSections(head, ["<p>a</p>"]))).Result.Report.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task What_comes_after_sections_is_not_the_first_line_of_a_body_whose_head_is_empty()
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections($"{NoMargins}<style>body {{ text-indent: 100px }} body::after {{ content: 'End' }}</style>", ["<p style='text-indent: 0'>Two</p>"]));

        rendered.Shown().GroupBy(text => text.Y).Select(line => line.Min(text => text.X)).Should().Equal(0, 0);
    }

    [Fact]
    public async Task Only_the_first_line_of_the_body_is_indented()
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections($"{NoMargins}<style>body {{ text-indent: 100px }} body::after {{ content: 'End' }}</style>One", ["<p style='text-indent: 0'>Two</p>", "Three"]));

        rendered.Shown().GroupBy(text => text.Y).OrderByDescending(line => line.Key).Select(line => line.Min(text => text.X)).Should().Equal(75, 0, 0, 0);
    }

    [Fact]
    public async Task The_background_of_the_body_is_behind_each_page_of_the_sections()
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections($"{NoMargins}<style>body {{ background: lime }}</style>", Enumerable.Repeat("<p>Text</p>", 25)));

        rendered.Result.PageCount.Should().Be(3);

        for (var page = 0; page < 3; page++)
        {
            rendered.Content(page).Should().MatchRegex(@"0 1 0 rg\s+0 0 300 300 re");
        }
    }

    /// <summary>As the corpus invoice has it: the last of the body, and on the pages before all the same.</summary>
    [Fact]
    public async Task A_fixed_footer_is_on_every_page_and_drawn_once()
    {
        var rendered = await Rendered.Of($"{NoMargins}<p style='height: 1000px'>Text</p><footer style='position: fixed; bottom: 10px; left: 20px'>Footer</footer>");

        rendered.Result.PageCount.Should().Be(3);
        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Enumerable.Range(0, 3).Select(page => rendered.Content(page)).Should().AllSatisfy(static content => content.Should().Contain(" Do"));
        Regex.Count(Encoding.Latin1.GetString(rendered.Bytes), "/Subtype ?/Form").Should().Be(1);
        rendered.WholeContent(2).Should().Contain("15 ").And.Contain("BT");
    }

    /// <summary>The invoice of the corpus, made longer.</summary>
    [Fact]
    public async Task The_footer_of_an_invoice_of_three_pages_is_on_each()
    {
        var invoice = await File.ReadAllTextAsync(Path.Combine(Corpus.Root, "sources", "invoice-fr.html"), TestContext.Current.CancellationToken);

        var rendered = await Rendered.Of(invoice.Replace("<footer>", "<div style='break-before: page'>More</div><footer>", StringComparison.Ordinal));

        rendered.Result.PageCount.Should().Be(3);
        Enumerable.Range(0, 3).Select(page => rendered.Lines(page)).Should().AllSatisfy(static lines => lines.Should().ContainSingle(static line => line.StartsWith("AdCodicem SAS au capital de 50 000 €", StringComparison.Ordinal)));
    }

    /// <summary>Its head and its two parties are flexible boxes, whose items are beside each other; the name is in letters apart from each other, which no ligature joins.</summary>
    [Fact]
    public async Task The_head_and_the_parties_of_an_invoice_are_beside_each_other()
    {
        var rendered = await Rendered.Of(HtmlSource.FromFile(Path.Combine(Corpus.Root, "sources", "invoice-fr.html")));
        var texts = rendered.Shown();

        texts.Should().ContainSingle(static text => text.Text == "AD CODICEM");
        rendered.Lines().Should().Contain("ÉMETTEURCLIENT").And.Contain("AdCodicem SASÉtude Noailles & Associés");
        rendered.Result.Report.Findings.Should().OnlyContain(static finding => finding.Message.Contains("table", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Lengths_of_the_view_are_shares_of_what_the_first_page_has_room_for()
    {
        var rendered = await Rendered.Of("<!DOCTYPE html><style>@page { size: 400px 300px; margin: 50px } p { margin: 0; width: 50vw; height: 50vh; background: lime }</style><p>");

        // 150 and 100 pixels, in points.
        rendered.Content().Should().MatchRegex(@"\S+ \S+ 112\.5 75 re");
    }

    [Fact]
    public async Task A_page_whose_rule_leaves_it_no_room_has_the_usual_margins_and_says_so()
    {
        var rendered = await Rendered.Of("<!DOCTYPE html><style>@page { size: 400px 400px; margin: 200px }</style><p>Text</p>");

        rendered.Lines().Should().Equal("Text");
        rendered.Result.Report.Findings.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LayoutPageAdjusted);
    }

    [Fact]
    public async Task Each_of_two_chapters_has_a_first_page_of_its_own()
    {
        var rendered = await Rendered.Of("<!DOCTYPE html><style>@page { size: 400px 300px; margin: 50px } @page :nth(1 of chapter) { @top-left { content: 'First' } } section { page: chapter; break-before: page } p { height: 150px }</style><section><p>a<p>b</section><section><p>c<p>d</section>");

        Enumerable.Range(0, rendered.Result.PageCount).Select(page => string.Join(' ', rendered.Lines(page))).Should().Equal("First a", "b", "First c", "d");
    }

    /// <summary>A page too small for anything still has what waits above a line.</summary>
    [Fact]
    public async Task A_float_above_a_line_that_no_page_has_room_for_is_on_one()
    {
        var rendered = await Rendered.Of("<style>@page { size: 10px; margin: 0 } body { margin: 0 }</style><div style='height: 20px'></div><div style='float: left; height: 5px; width: 5px; background: red'></div><div>N</div>");

        Enumerable.Range(0, rendered.Result.PageCount).Count(page => rendered.Content(page).Contains("1 0 0 rg", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public async Task A_fixed_element_of_a_section_is_on_the_pages_from_its_own_which_is_reported_past_the_first()
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections(
            "<style>@page { size: 400px 400px; margin: 0 } body { margin: 0 } section { height: 400px } i { position: fixed; top: 0; background: red; height: 9px; width: 9px }</style>",
            ["<section><i></i></section>", "<section></section>", "<section id=late><i style='background: blue'></i></section>", "<section></section>"]));

        Enumerable.Range(0, 4).Select(page => (rendered.WholeContent(page).Contains("1 0 0 rg", StringComparison.Ordinal), rendered.WholeContent(page).Contains("0 0 1 rg", StringComparison.Ordinal)))
            .Should().Equal((true, false), (true, false), (true, true), (true, true));
        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(PdfDiagnosticCode.LayoutFixedElementLate);
        finding.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        finding.Message.Should().Contain("page 3");
        finding.Location.Should().Be(new HtmlLocation("section 3", 1, 18));
    }

    [Theory]
    [InlineData("<table><tr><td>a</table>", "table")]
    [InlineData("<div style='display: table-cell'>a</div>", "table")]
    [InlineData("<div style='display: inline-grid'>a</div>", "grid")]
    [InlineData("<div style='columns: 2'>a</div>", "columns")]
    [InlineData("<div style='column-width: 90px'>a</div>", "columns")]
    public async Task A_layout_there_is_not_yet_is_reported_once_at_the_first_that_asks_for_it(string html, string expected)
    {
        var rendered = await Rendered.Of($"<!DOCTYPE html>\n{html}{html}");

        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(PdfDiagnosticCode.LayoutModeUnsupported);
        finding.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        finding.Message.Should().Contain(expected);
        (finding.Location!.Line, finding.Location.Column).Should().Be((2, 1));
        rendered.Lines().Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("position: relative; top: 1px")]
    [InlineData("position: sticky; top: 0")]
    [InlineData("position: absolute")]
    [InlineData("position: fixed; bottom: 0")]
    [InlineData("float: left")]
    [InlineData("column-count: 1")]
    [InlineData("column-count: 2; display: inline")]
    public async Task What_there_is_a_layout_for_is_reported_by_nothing(string style) =>
        (await Rendered.Of($"<!DOCTYPE html><p style='{style}'>a</p>")).Result.Report.IsEmpty.Should().BeTrue();

    /// <summary>A clearfix.</summary>
    [Fact]
    public async Task A_text_that_is_generated_is_no_table() =>
        (await Rendered.Of("<!DOCTYPE html><style>.c::after { content: ''; display: table; clear: both }</style><p class=c>a</p>")).Result.Report.IsEmpty.Should().BeTrue();

    [Fact]
    public async Task Where_a_page_could_not_end_as_asked_is_reported_in_a_render()
    {
        var kept = await Rendered.Of($"{NoMargins}<div style='break-inside: avoid'>{string.Concat(Enumerable.Repeat("<p>a", 15))}</div>");
        var high = await Rendered.Of($"{NoMargins}<div style='height: 900px; overflow: hidden'>a</div>");

        kept.Result.Report.Findings.Select(finding => finding.Code).Should().Equal(PdfDiagnosticCode.LayoutBreakRuleRelaxed);
        high.Result.Report.Findings.Select(finding => finding.Code).Should().Equal(PdfDiagnosticCode.LayoutMonolithicOverflow);
    }

    [Fact]
    public async Task A_page_left_out_that_starts_with_a_box_in_a_line_is_placed_at_it()
    {
        var rendered = await Rendered.Of($"{NoMargins}\n<p style='break-after: page'>One</p>\n<p><span style='display: inline-block; width: 9px; height: 9px'></span></p>", options => options.Limit(limits => limits.CapPages(1)));

        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(PdfDiagnosticCode.LimitPages);
        (finding.Location!.Line, finding.Location.Column).Should().Be((3, 4));
    }

    /// <summary>The operators between the color of the line, which is red, and the end of the state it is drawn in, without their operands.</summary>
    private static string OperatorsOfTheLine(string content)
    {
        var start = content.IndexOf("1 0 0 RG", StringComparison.Ordinal) + 8;

        return string.Join(' ', Operator().Matches(content[start..content.IndexOf('Q', start)]).Select(match => match.Value));
    }

    [GeneratedRegex("[A-Za-z]+")]
    private static partial Regex Operator();

    /// <summary>Where Chromium starts the pages of its renderings of them, as far as what is laid out as blocks leaves it.</summary>
    [Theory]
    [InlineData("contract-fr.html", 2, "Article 7 — Confidentialité", 2)]
    [InlineData("report-fr.html", 2, "Les documents produits ne sont pas balisés.", 6)]
    [InlineData("report-fr.html", 3, "7. Tableau des mesures", 6)]
    public async Task The_documents_of_the_corpus_start_their_pages_where_chromium_does(string file, int page, string start, int pages)
    {
        var rendered = await Rendered.Of(HtmlSource.FromFile(Path.Combine(Corpus.Root, "sources", file)));

        rendered.Lines(page - 1)[0].Should().StartWith(start);
        rendered.Result.PageCount.Should().Be(pages);
    }

    private sealed class CancelAtPage(int page, CancellationTokenSource cancellation) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value)
        {
            if (value.Completed >= page)
            {
                cancellation.Cancel();
            }
        }
    }
}
