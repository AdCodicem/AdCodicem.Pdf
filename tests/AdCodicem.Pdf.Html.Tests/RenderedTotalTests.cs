using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>How many pages there are, in their margins: room is kept for it on each, and it is drawn once, after the last (ADR 39).</summary>
public class RenderedTotalTests
{
    private const string Start = "<!DOCTYPE html><style>@page { size: 400px 400px; margin: 40px } body { margin: 0; font: 20px/40px serif } p { margin: 0 } p + p { break-before: page }</style>";

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(1000)]
    public async Task Each_page_says_how_many_there_are(int count)
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ @bottom-right {{ content: 'Page ' counter(page) ' of ' counter(pages) }} }}</style>{Pages(count)}");

        rendered.Result.LayoutPasses.Should().Be(1);
        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Enumerable.Range(1, count).Where(page => page is 1 or 2 || page == count).Should().AllSatisfy(page => rendered.Lines(page - 1)[^1].Should().Be($"Page {page} of {count}"));
        FormsOf(rendered).Should().HaveCount(count).And.Subject.Distinct().Should().ContainSingle();
    }

    /// <summary>Two invoices in one document, each with its own number of pages, and a notice after them that is in no group.</summary>
    [Fact]
    public async Task Each_page_says_how_many_there_are_in_its_group()
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>.invoice {{ page: invoice; break-before: page }} @page {{ @bottom-right {{ content: counter(-adcp-group-pages) ' of ' counter(pages) }} }}</style><div class=invoice>{Pages(2)}</div><div class=invoice>{Pages(3)}</div><div style='break-before: page'>x</div>");

        rendered.Result.LayoutPasses.Should().Be(1);
        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Enumerable.Range(0, 6).Select(page => rendered.Lines(page)[^1]).Should().Equal("2 of 6", "2 of 6", "3 of 6", "3 of 6", "3 of 6", "6 of 6");

        // One for the document, which is also what the last page is in, and one for each invoice.
        FormsOf(rendered).Distinct().Should().HaveCount(3);
    }

    /// <summary>As the guide says to number them.</summary>
    [Fact]
    public async Task Each_invoice_is_numbered_from_one_as_the_guide_says()
    {
        var guide = await File.ReadAllTextAsync(Path.GetFullPath(Path.Combine(Corpus.Root, "..", "..", "docs", "website", "docs", "guides", "page-headers-and-footers.md")), TestContext.Current.CancellationToken);
        var section = guide[guide.IndexOf("## Number each invoice", StringComparison.Ordinal)..];
        var css = section.Split("```")[1]["css".Length..];

        var rendered = await Rendered.Of($"{Start}<style>{css}</style><div class=invoice>{Pages(2)}</div><div class=invoice>{Pages(3)}</div>");

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Enumerable.Range(0, 5).Select(page => rendered.Lines(page)[^1]).Should().Equal("Page 1 of 2", "Page 2 of 2", "Page 1 of 3", "Page 2 of 3", "Page 3 of 3");
    }

    /// <summary>A run of thousands of invoices keeps nothing of those before: the number of one is written before the page after it is.</summary>
    [Fact]
    public async Task The_number_of_a_group_is_written_as_the_group_ends()
    {
        using var output = new MemoryStream();
        List<int> written = [];
        var head = Start.Replace("p + p { break-before: page }", ".invoice { page: invoice; break-before: page } @page { @bottom-right { content: counter(-adcp-group-pages) } }", StringComparison.Ordinal);

        IEnumerable<string> Invoices()
        {
            for (var invoice = 0; invoice < 400; invoice++)
            {
                written.Add(Encoding.Latin1.GetString(output.ToArray()).Split("/Form").Length - 1);
                yield return "<div class=invoice>x</div>";
            }
        }

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromSections(head, Invoices()), output, cancellationToken: TestContext.Current.CancellationToken);

        result.PageCount.Should().Be(400);
        written[^1].Should().BeInRange(200, 399);
    }

    /// <summary>The group that counts is the nearest: a part of a report, and a chapter in it. What is left of the part after the chapter is of the part.</summary>
    [Fact]
    public async Task A_group_in_another_has_its_own_number()
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>.part {{ page: part; break-before: page }} .chapter {{ page: chapter; break-before: page; break-after: page }} @page {{ @bottom-right {{ content: counter(-adcp-group-pages) }} }}</style>"
            + $"<div class=part>{Pages(1)}<div class=chapter>{Pages(2)}</div><div class=chapter>{Pages(1)}</div>{Pages(1)}</div><div class=part><div class=chapter>{Pages(2)}</div>{Pages(1)}</div>");

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Enumerable.Range(0, rendered.Result.PageCount).Select(page => rendered.Lines(page)[^1]).Should().Equal("5", "2", "2", "1", "5", "2", "2", "3");
    }

    /// <summary>The page left blank before a part that starts on the right is in no group.</summary>
    [Fact]
    public async Task A_blank_page_between_two_groups_is_of_neither()
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>.part {{ page: part; break-before: right }} @page {{ @bottom-right {{ content: counter(-adcp-group-pages) }} }}</style><div class=part>{Pages(1)}</div><div class=part>{Pages(2)}</div>");

        Enumerable.Range(0, rendered.Result.PageCount).Select(page => rendered.Lines(page)[^1]).Should().Equal("1", "4", "2", "2");
    }

    /// <summary>An element that runs, and a string, have the number of the group of the page they are shown on.</summary>
    [Fact]
    public async Task What_runs_says_the_number_of_the_group_of_each_page()
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>.invoice {{ page: invoice; break-before: page }} .run {{ position: running(run) }} .run::after {{ content: ' ' counter(-adcp-group-pages) }} h1 {{ string-set: s counter(-adcp-group-pages); margin: 0; font-size: 20px }} @page {{ @top-left {{ content: element(run) }} @bottom-right {{ content: string(s) }} }}</style>"
            + $"<div class=run>of</div><h1>t</h1><div class=invoice>{Pages(2)}</div><div class=invoice>{Pages(3)}</div>");

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Enumerable.Range(0, 6).Select(page => (rendered.Lines(page)[0], rendered.Lines(page)[^1])).Should().Equal(("of 6", "6"), ("of 2", "2"), ("of 2", "2"), ("of 3", "3"), ("of 3", "3"), ("of 3", "3"));
    }

    /// <summary>The text is laid out before the group ends, and no other pass is made for it.</summary>
    [Fact]
    public async Task The_text_does_not_say_the_number_of_a_group_and_that_is_told_once()
    {
        var rendered = await Rendered.Of($"{Start}<style>p::before {{ content: '[' counter(-adcp-group-pages) ']' }}</style>{Pages(2)}");

        rendered.Lines()[0].Should().StartWith("[]");
        rendered.Result.LayoutPasses.Should().Be(1);
        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Which;
        (finding.Code, finding.Severity).Should().Be((PdfDiagnosticCode.CssValueUnsupported, PdfDiagnosticSeverity.Warning));
        finding.Message.Should().Contain("-adcp-group-pages");
    }

    /// <summary>A number no group had room for is told once, however many have it.</summary>
    [Fact]
    public async Task A_group_with_more_pages_than_there_is_room_for_is_told_once_for_all_groups()
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>.invoice {{ page: invoice; break-before: page }} @page {{ @bottom-right {{ content: counter(-adcp-group-pages) }} }}</style><div class=invoice>{Pages(10)}</div><div class=invoice>{Pages(11)}</div>",
            options => options.ReserveCounterDigits(1));

        rendered.Result.Report.Findings.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LayoutReservedWidthExceeded);
        rendered.Lines(20)[^1].Should().Be("11");
    }

    /// <summary>The number is put in its room as the text of the box is in the box.</summary>
    [Theory]
    [InlineData("left", 0)]
    [InlineData("start", 0)]
    [InlineData("justify", 0)]
    [InlineData("center", 0.5)]
    [InlineData("right", 1)]
    [InlineData("end", 1)]
    [InlineData("start; direction: rtl", 1)]
    [InlineData("justify; direction: rtl", 1)]
    [InlineData("end; direction: rtl", 0)]
    public async Task The_number_is_aligned_in_its_room(string align, double share)
    {
        // Each digit of the font is as wide as the others.
        var rendered = await Rendered.Of($"{Start}<style>@page {{ @top-left {{ width: 200px; text-align: {align}; content: counter(pages) }} }}</style><p>One");

        var number = rendered.Shown().Single(text => text.Text == "1");
        var digit = number.End - number.X;
        var left = align.Contains("rtl", StringComparison.Ordinal) != align.StartsWith("end", StringComparison.Ordinal) || align is "right" ? 180 - (4 * digit) : align is "center" ? 105 - (2 * digit) : 30;
        number.X.Should().BeApproximately(left + (share * 3 * digit), 0.05);
    }

    [Fact]
    public async Task A_number_wider_than_its_room_is_narrowed_and_told_once_for_each_look()
    {
        var html = $"{Start}<style>@page {{ @top-left {{ content: counter(pages) }} @top-right {{ content: counter(pages); font-size: 10px }} @bottom-left {{ content: counter(pages) }} }}</style>{Pages(12)}";

        var narrow = await Rendered.Of(html, options => options.ReserveCounterDigits(1));
        var wide = await Rendered.Of(html, options => options.ReserveCounterDigits(2));

        wide.Result.Report.IsEmpty.Should().BeTrue();
        narrow.Result.Report.Findings.Should().HaveCount(1).And.OnlyContain(finding => finding.Code == PdfDiagnosticCode.LayoutReservedWidthExceeded && finding.Severity == PdfDiagnosticSeverity.Warning);
        var (one, two) = (narrow.Shown().First(text => text.Text == "12"), wide.Shown().First(text => text.Text == "12"));
        (one.End - one.X).Should().BeApproximately((two.End - two.X) / 2, 0.02);
        one.Y.Should().BeApproximately(two.Y, 0.001);
    }

    /// <summary>A footer is hidden on the first page so.</summary>
    [Fact]
    public async Task Letters_of_no_size_show_no_number()
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>@page {{ size: 400px 400px; margin: 100px 40px; @top-left {{ content: counter(page) ' of ' counter(pages) }} }} @page :first {{ @top-left {{ font-size: 0 }} }}</style><p>x<p style='break-before: page'>y");

        rendered.Lines(1).Should().Equal("2 of 2", "y");
        rendered.Result.Report.Findings.Should().BeEmpty();
    }

    /// <summary>The number is read after the slash, as a number is that is written there, whatever is made of the letters around it.</summary>
    [Theory]
    [InlineData("", "", "1/2")]
    [InlineData("text-transform: uppercase;", "", "1/2")]
    [InlineData("", ", arabic-indic", "\u0661/\u0662")]
    [InlineData("", ", upper-roman", "I/II")]
    public async Task Numbers_with_a_slash_keep_their_order_from_right_to_left(string style, string counter, string shown)
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>@page {{ size: 400px 400px; margin: 100px 40px; @top-left {{ direction: rtl; {style} content: counter(page{counter}) '/' counter(pages{counter}) }} }}</style><p>x<p style='break-before: page'>y");

        rendered.Lines()[0].Should().Be(shown);
    }

    /// <summary>Whatever it is written with, and however wide that is: as the same number that is written there.</summary>
    [Theory]
    [InlineData("cjk-decimal", "\u4e8c")]
    [InlineData("upper-alpha", "B")]
    [InlineData("hebrew", "\u05d1")]
    [InlineData("marked", "(\u05d1)")]
    [InlineData("stars", "**")]
    public async Task The_number_is_ordered_as_what_it_is_written_with(string counter, string two)
    {
        async Task<string> ShownBy(string number)
        {
            var rendered = await Rendered.Of(
                $"{Start}<style>@counter-style marked {{ system: fixed; symbols: '(\u05d0)' '(\u05d1)' }} @counter-style stars {{ system: symbolic; symbols: '*' }} @page {{ size: 400px 400px; margin: 100px 40px; @top-left {{ direction: rtl; font-family: monospace; content: {number} '/' counter(page, {counter}) ' a' }} }}</style><p>x<p style='break-before: page'>y");

            return rendered.Lines()[0];
        }

        (await ShownBy($"counter(pages, {counter})")).Should().Be(await ShownBy($"'{two}'"));
    }

    /// <summary>A parenthesis that the number starts with is not what places it between two letters.</summary>
    [Fact]
    public async Task The_number_is_ordered_by_its_first_letter()
    {
        async Task<string> ShownBy(string number) =>
            (await Rendered.Of($"{Start}<style>@counter-style marked {{ system: fixed; symbols: '(\u05d0)' }} @page {{ @top-left {{ direction: rtl; font-family: monospace; content: 'a' {number} 'b' }} }}</style><p>x")).Lines()[0];

        var shown = await ShownBy("counter(pages, marked)");

        shown.Should().Be((await ShownBy("'\u05d0'")).Replace("\u05d0", ")\u05d0(", StringComparison.Ordinal));
    }

    /// <summary>The room is that of the widest digit, whichever it is.</summary>
    [Theory]
    [InlineData("'WWW' 'i' 'i' 'i' 'i' 'i' 'i' 'i' 'i' 'i'", 10)]
    [InlineData("'i' 'i' 'i' 'i' 'i' 'WWW' 'i' 'i' 'i' 'i'", 5)]
    [InlineData("'i' 'i' 'i' 'i' 'i' 'i' 'i' 'i' 'i' 'WWW'", 9)]
    public async Task There_is_room_for_the_widest_digit(string symbols, int count)
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>@counter-style wide {{ system: numeric; symbols: {symbols} }} @page {{ @top-left {{ content: counter(pages, wide) }} }}</style>{Pages(count)}",
            options => options.ReserveCounterDigits(count < 10 ? 1 : 2));

        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    /// <summary>A digit may be a text, and there is room for ten of each: that is of what the margins may have.</summary>
    [Fact]
    public async Task The_room_of_long_digits_is_counted()
    {
        var digits = string.Join(' ', "0123456789".Select(digit => $"'{new string(digit, 100)}'"));

        var rendered = await Rendered.Of(
            $"{Start}<style>@counter-style long {{ system: numeric; symbols: {digits} }} @page {{ @top-left {{ content: counter(pages, long) }} }}</style><p>x",
            options => options.Limit(limits => limits.CapDocumentLength(2_000)));

        rendered.Result.Report.Findings.Should().Contain(finding => finding.Code == PdfDiagnosticCode.LimitDocumentLength);
    }

    /// <summary>It is a word with what is around it, where words are kept whole.</summary>
    [Fact]
    public async Task The_number_is_of_the_word_it_is_in()
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ size: 400px 400px; margin: 100px 40px; @top-left {{ width: 60px; word-break: keep-all; content: '\ucd1d' counter(pages) '\ud398\uc774\uc9c0' }} }}</style><p>x");

        rendered.Lines().Should().HaveCount(2);
    }

    /// <summary>A parenthesis goes with the number before it, as it does with that of the page.</summary>
    [Theory]
    [InlineData("content: 'aaaa (' counter(pages) ')'", "")]
    [InlineData("content: element(h)", "<div>aaaa (<i></i>)</div>")]
    public async Task A_line_does_not_end_between_the_number_and_what_closes_it(string content, string running)
    {
        var rendered = await Rendered.Of(
            $"{Start}<style>@page {{ size: 400px 400px; margin: 100px 40px; @top-left {{ width: 75px; {content} }} }} div {{ position: running(h) }} i::before {{ content: counter(pages) }}</style>{running}<p>x");

        rendered.Lines().Should().ContainInConsecutiveOrder("aaaa", "(1)");
    }

    [Fact]
    public async Task The_number_is_written_as_the_counter_asks()
    {
        var rendered = await Rendered.Of($$"""{{Start}}<style>@counter-style stars { system: cyclic; symbols: '*' } @page { @top-left { content: counter(pages, lower-roman) } @top-center { content: 'a' counter(pages, none) 'b' } @top-right { content: counters(pages, '.', stars) } @bottom-left { content: counters(pages, '.') } }</style>{{Pages(4)}}""");

        rendered.Shown().Select(text => text.Text).Should().BeEquivalentTo("iv", "ab", "*", "4", "One 1");
    }

    /// <summary>What runs with it in it is what it is on each page, and the number in it is one with that of the other boxes that look alike.</summary>
    [Fact]
    public async Task What_runs_and_what_a_string_has_say_it_too()
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ font: 20px/40px serif; @top-left {{ content: element(h) }} @bottom-left {{ content: string(s) }} }} header {{ position: running(h); text-align: left }} header::after {{ content: ' of ' counter(pages) }} p {{ string-set: s 'in ' counter(pages) }}</style><header>One</header>{Pages(3)}");

        rendered.Lines(0).Should().Equal("One of 3", "One 1", "in 3");
        rendered.Lines(2).Should().Equal("One of 3", "One 3", "in 3");
        FormsOf(rendered).Distinct().Should().ContainSingle();
    }

    /// <summary>What is out of the flow says it as what is in it does: in the text by more passes, in the margins by none. What is positioned is drawn after the text, a float before.</summary>
    [Theory]
    [InlineData("<p>One<b style='float: right'></b><p>Two", 3, "3One", "Two", "Three")]
    [InlineData("<p>One<b style='position: absolute; left: 0; top: 0'></b><p>Two", 3, "One3", "Two", "Three")]
    [InlineData("<b style='position: fixed; left: 0; top: 0'></b><p>One<p>Two", 3, "One3", "Two3", "Three3")]
    [InlineData("<div style='position: running(head)'>Page <b style='float: left'></b></div><style>@page { @top-left { content: element(head) } }</style><p>One<p>Two", 1, "3PageOne", "3PageTwo", "3PageThree")]
    public async Task What_is_out_of_the_flow_says_it_too(string body, int passes, params string[] expected)
    {
        var rendered = await Rendered.Of($"{Start}<style>b::before {{ content: counter(pages) }}</style>{body}<p>Three");

        rendered.Result.LayoutPasses.Should().Be(passes);
        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Enumerable.Range(0, rendered.Result.PageCount).Select(page => string.Concat(rendered.Lines(page))).Should().Equal(expected);
    }

    [Fact]
    public async Task A_document_that_shows_nothing_has_one_page()
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ @top-center {{ content: counter(page) '/' counter(pages) }} }} html {{ display: none }}</style>");

        rendered.Lines().Should().Equal("1/1");
    }

    [Fact]
    public async Task A_style_that_writes_no_digit_leaves_the_number_its_own_width_to_be_narrowed()
    {
        var rendered = await Rendered.Of($$"""{{Start}}<style>@counter-style none-of-ten { system: fixed 11; symbols: 'eleven'; fallback: nine } @counter-style nine { system: fixed 0; symbols: '' '' '' '' '' '' '' '' '' '' } @page { @top-left { content: 'a' counter(pages, none-of-ten) } }</style>{{Pages(11)}}""");

        rendered.Result.PageCount.Should().Be(11);
    }

    private static string Pages(int count) => string.Concat(Enumerable.Range(1, count).Select(page => $"<p>One {page}</p>"));

    private static List<PdfObjectId> FormsOf(Rendered rendered)
    {
        using var document = new PdfReader().Open(rendered.Bytes, cancellationToken: TestContext.Current.CancellationToken);

        return [.. document.Pages.SelectMany(page => page.Resources!.Get(PdfName.XObject).AsDictionary()!.Select(form => ((PdfReference)form.Value).Id))];
    }
}
