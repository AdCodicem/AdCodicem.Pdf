using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>How many pages there are, in the text of a document: it is laid out again with the number found until that is what it says (ADR 39).</summary>
public class RenderedPassTests
{
    private const string Start = "<!DOCTYPE html><style>@page { size: 400px 400px; margin: 40px } body { margin: 0; font: 20px/40px serif } p { margin: 0 } p + p { break-before: page } .t::before { content: counter(pages) }</style>";

    /// <summary>A rule that what comes before an element answers is reported in sections, where it may be in another.</summary>
    private static readonly string s_head = Start.Replace("p + p { break-before: page } ", string.Empty, StringComparison.Ordinal);

    /// <summary>Two pages where it says an odd number, one where it says an even one.</summary>
    private const string Circle = "<style>@counter-style odd { system: cyclic; symbols: 'aaaaaaaaaaaaaaaaaaaa' '' } .c { width: 20px; overflow-wrap: anywhere; line-height: 40px } .c::before { content: counter(pages, odd) }</style>";

    public static TheoryData<bool> Outputs => [false, true];

    [Theory]
    [MemberData(nameof(Outputs))]
    public async Task The_text_says_how_many_pages_there_are(bool canSeek)
    {
        var (shown, output) = await RenderAsync($"{Start}<p class=t> pages{Pages(11)}", canSeek);

        shown.Lines()[0].Should().Be("12 pages");
        shown.Result.PageCount.Should().Be(12);
        shown.Result.LayoutPasses.Should().Be(canSeek ? 2 : 3);
        shown.Result.Report.IsEmpty.Should().BeTrue();
        output.Should().Be(shown.Bytes.Length);
    }

    [Fact]
    public async Task A_document_of_one_page_is_laid_out_once_where_it_can_be_written_again()
    {
        var html = $"{Start}<p class=t> page";

        (await RenderAsync(html, canSeek: true)).Shown.Result.LayoutPasses.Should().Be(1);
        (await RenderAsync(html, canSeek: false)).Shown.Result.LayoutPasses.Should().Be(2);
    }

    [Fact]
    public async Task The_bytes_are_those_of_another_output()
    {
        foreach (var html in new[] { $"{Start}<p class=t> pages{Pages(11)}", $"{Start}{Circle}<div class=c></div>" })
        {
            var (one, _) = await RenderAsync(html, canSeek: true);
            var (two, _) = await RenderAsync(html, canSeek: false);

            two.Bytes.Should().Equal(one.Bytes);
            two.Result.Report.Findings.Should().Equal(one.Result.Report.Findings);
        }
    }

    [Theory]
    [MemberData(nameof(Outputs))]
    public async Task A_number_that_makes_itself_wrong_is_told_where_it_is(bool canSeek)
    {
        var (shown, _) = await RenderAsync($"{Start}{Circle}\n<div class=c></div>", canSeek);

        var finding = shown.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(PdfDiagnosticCode.LayoutForwardReferenceUnsettled);
        finding.Location!.Line.Should().Be(2);
        finding.Message.Should().Contain("comes back to one it had");

        // Once more where what it came to was not written.
        shown.Result.LayoutPasses.Should().Be(canSeek ? 2 : 3);
    }

    [Theory]
    [InlineData(1, true, 1)]
    [InlineData(1, false, 1)]
    [InlineData(2, false, 2)]
    public async Task The_document_is_laid_out_no_more_than_the_limit_allows(int limit, bool canSeek, int passes)
    {
        var (shown, _) = await RenderAsync($"{Start}<p class=t> pages{Pages(11)}", canSeek, options => options.Limit(limits => limits.CapLayoutPasses(limit)));

        shown.Result.LayoutPasses.Should().Be(passes);

        if (limit == 1)
        {
            shown.Lines()[0].Should().Be("1 pages");
            shown.Result.Report.Findings.Should().ContainSingle().Which.Message.Should().Contain("PdfRenderLimits.MaxLayoutPasses");
        }
        else
        {
            shown.Lines()[0].Should().Be("12 pages");
            shown.Result.Report.IsEmpty.Should().BeTrue();
        }
    }

    [Fact]
    public async Task The_limit_throws_where_the_caller_asked_for_it()
    {
        var rendering = () => RenderAsync($"{Start}<p class=t>{Pages(2)}", canSeek: true, options => options.Limit(limits => limits.CapLayoutPasses(1)).ThrowOnLimit());

        (await rendering.Should().ThrowAsync<PdfLimitExceededException>()).Which.Code.Should().Be(PdfDiagnosticCode.LayoutForwardReferenceUnsettled);
    }

    /// <summary>What is in the margins is drawn after, and what runs is laid out for each page: neither has the document laid out again.</summary>
    [Fact]
    public async Task The_margins_alone_do_not_have_it_laid_out_again()
    {
        var rendered = await Rendered.Of($"{Start}<style>@page {{ @top-left {{ content: element(h) }} }} .h {{ position: running(h) }}</style><p class=h><b class=t></b></p>{Pages(2)}");

        rendered.Result.LayoutPasses.Should().Be(1);
        rendered.Lines()[0].Should().Be("2");
    }

    [Fact]
    public async Task What_comes_after_an_element_that_runs_is_in_the_text()
    {
        var rendered = await Rendered.Of($"{Start}<style>.h {{ position: running(h) }}</style><div class=h><i class=h></i><b class=t></b></div><p class=t> pages{Pages(1)}");

        rendered.Lines()[0].Should().Be("2 pages");
        rendered.Result.LayoutPasses.Should().Be(3);
    }

    [Theory]
    [MemberData(nameof(Outputs))]
    public async Task A_document_in_sections_says_it_too(bool canSeek)
    {
        var (shown, _) = await RenderAsync(HtmlSource.FromSections(s_head, ["<p class=t>", "<p style='break-before: page'>b", "<p style='break-before: page'>c"]), canSeek);

        shown.AllLines().Should().Equal("3", "b", "c");
        shown.Result.Report.IsEmpty.Should().BeTrue();
    }

    /// <summary>The sections are not read when the first page is ready: a rule that may ask has nothing written the first time.</summary>
    [Theory]
    [InlineData("content: 'a' 'b'", 1)]
    [InlineData("content: inherit", 1)]
    [InlineData("content: 'a' counter(page)", 1)]
    [InlineData("color: red", 1)]
    [InlineData("string-set: s counter(pages)", 1)]
    [InlineData("content: counter(-adcp-group-pages)", 1)]
    [InlineData("content: counter(pages) 'a' / 'b'", 2)]
    [InlineData("content: counter(pages)", 2)]
    [InlineData("content: 'a' counters(pages, '.') !important", 2)]
    [InlineData("content: var(--a)", 2)]
    public async Task A_rule_of_the_head_says_whether_the_sections_may_ask(string declaration, int passes)
    {
        var head = $"{s_head.Replace(".t::before { content: counter(pages) }", string.Empty, StringComparison.Ordinal)}<style>.none::before {{ {declaration} }} @page {{ @top-left {{ content: counter(pages) }} }}</style>";

        var (shown, _) = await RenderAsync(HtmlSource.FromSections(head, ["<p>a", "<p style='break-before: page'>b"]), canSeek: false);

        shown.Result.LayoutPasses.Should().Be(passes);
        shown.Result.Report.IsEmpty.Should().BeTrue();
        shown.Lines()[0].Should().Be("2");
    }

    /// <summary>What is before the section is written already.</summary>
    [Theory]
    [MemberData(nameof(Outputs))]
    public async Task A_section_that_asks_first_by_a_rule_of_its_own_is_right_where_the_output_is_written_again(bool canSeek)
    {
        var (shown, _) = await RenderAsync(HtmlSource.FromSections("<!DOCTYPE html>", ["<p>a", "<style>.u::before { content: counter(pages) }</style><p class=u style='break-before: page'>"]), canSeek);

        shown.AllLines().Should().Equal("a", canSeek ? "2" : "1");
        shown.Result.LayoutPasses.Should().Be(canSeek ? 2 : 1);

        if (canSeek)
        {
            shown.Result.Report.IsEmpty.Should().BeTrue();
        }
        else
        {
            shown.Result.Report.Findings.Should().ContainSingle().Which.Message.Should().Contain("rule of the head");
        }
    }

    /// <summary>Those of a channel or of a reader, which are read once: nothing is left the next time.</summary>
    [Theory]
    [MemberData(nameof(Outputs))]
    public async Task Sections_that_are_given_once_are_told(bool canSeek)
    {
        var left = new Queue<string>(["<p class=t>", "<p style='break-before: page'>b"]);

        IEnumerable<string> Sections()
        {
            while (left.TryDequeue(out var section))
            {
                yield return section;
            }
        }

        var (shown, _) = await RenderAsync(HtmlSource.FromSections(Start, Sections()), canSeek);

        shown.Result.Report.Findings.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.LayoutSourceChanged).Which.Message.Should().Contain("2 sections, and 0 when");
    }

    /// <summary>The title is given to the margins as it is written in the text.</summary>
    [Fact]
    public async Task A_title_that_says_it_gives_it_to_the_margins()
    {
        var (shown, _) = await RenderAsync($"{Start}<style>.t {{ string-set: title content(before) }} @page {{ @top-left {{ content: string(title) ' pages' }} }}</style><p class=t>{Pages(2)}", canSeek: true);

        shown.Lines().Should().Equal("3 pages", "3");
    }

    /// <summary>The limit has nothing to do with it, and no exception is asked for that.</summary>
    [Fact]
    public async Task A_document_that_is_another_as_it_is_written_is_told()
    {
        var times = 0;
        var source = HtmlSource.FromStream(() => new MemoryStream(Encoding.UTF8.GetBytes($"{Start}<p class=t>{Pages(++times < 3 ? 1 : 2)}")));

        var (shown, _) = await RenderAsync(source, canSeek: false, options => options.ThrowOnLimit());

        (shown.Result.LayoutPasses, shown.Result.PageCount).Should().Be((3, 3));
        var finding = shown.Result.Report.Findings.Should().ContainSingle().Which;
        finding.Code.Should().Be(PdfDiagnosticCode.LayoutForwardReferenceUnsettled);
        finding.Message.Should().Contain("is not what it was");
    }

    [Fact]
    public async Task Sections_that_are_not_as_many_the_next_time_are_told()
    {
        var times = 0;

        IEnumerable<string> Sections()
        {
            times++;
            yield return "<p class=t>";

            for (var section = 0; section < times; section++)
            {
                yield return "<p style='break-before: page'>b";
            }
        }

        var (shown, _) = await RenderAsync(HtmlSource.FromSections(Start, Sections()), canSeek: true);

        shown.Result.Report.Findings.Select(finding => finding.Code).Should().Contain(PdfDiagnosticCode.LayoutSourceChanged);
        shown.Result.PageCount.Should().Be(times + 1);
    }

    /// <summary>A file that is appended to keeps what it has.</summary>
    [Fact]
    public async Task What_is_in_the_output_before_the_document_stays()
    {
        using var output = new MemoryStream();
        output.Write("before"u8);

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromText($"{Start}<p class=t>{Pages(3)}"), output, cancellationToken: TestContext.Current.CancellationToken);

        result.LayoutPasses.Should().Be(2);
        output.ToArray()[..11].Should().Equal([.. "before%PDF-"u8]);
        new Rendered(output.ToArray()[6..], result).Lines()[0].Should().Be("4");
    }

    /// <summary>As what wraps another stream says of it.</summary>
    [Fact]
    public async Task An_output_that_is_written_once_is_not_cut()
    {
        using var output = new UncuttableStream(new InvalidOperationException());

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromText($"{Start}<p>a"), output, cancellationToken: TestContext.Current.CancellationToken);

        result.LayoutPasses.Should().Be(1);
    }

    /// <summary>What is after the place the document is written at is not cut.</summary>
    [Fact]
    public async Task An_output_with_something_after_is_written_once()
    {
        using var output = new MemoryStream(new byte[200_000]);

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromText($"{Start}<p class=t>{Pages(3)}"), output, cancellationToken: TestContext.Current.CancellationToken);

        result.LayoutPasses.Should().Be(3);
        output.Length.Should().Be(200_000);
    }

    /// <summary>An array of its own size cannot be cut, though it can be sought in.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_output_that_cannot_be_cut_is_written_once(bool isDevice)
    {
        using var output = new UncuttableStream(isDevice ? new IOException() : new NotSupportedException());

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromText($"{Start}<p class=t>{Pages(3)}"), output, cancellationToken: TestContext.Current.CancellationToken);

        result.LayoutPasses.Should().Be(3);
        new Rendered(output.ToArray(), result).Lines()[0].Should().Be("4");
    }

    /// <summary>An output may know where it is though it says that it cannot seek, as one that counts what goes through it.</summary>
    [Fact]
    public async Task An_output_that_says_it_cannot_seek_is_written_once()
    {
        using var output = new CountingStream();

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromText($"{Start}<p class=t>{Pages(3)}"), output, cancellationToken: TestContext.Current.CancellationToken);

        result.LayoutPasses.Should().Be(3);
    }

    /// <summary>A stream that is cut may stay where it was, past its end.</summary>
    [Fact]
    public async Task An_output_is_written_again_from_where_the_document_starts()
    {
        using var output = new StayingStream();

        var result = await new PdfRenderer().RenderAsync(HtmlSource.FromText($"{Start}<p class=t>{Pages(3)}"), output, cancellationToken: TestContext.Current.CancellationToken);

        result.LayoutPasses.Should().Be(2);
        output.ToArray()[..5].Should().Equal([.. "%PDF-"u8]);
    }

    /// <summary>A text may ask a million times: what is kept is what a report may have.</summary>
    [Fact]
    public void The_places_that_are_kept_are_as_many_as_a_report_may_have()
    {
        var total = new TotalInText(count: 1, capacity: 2);

        for (var line = 1; line <= 3; line++)
        {
            total.Ask(() => new HtmlLocation("test", line, 1));
        }

        total.Places.Select(place => place.Line).Should().Equal(1, 2);
    }

    [Fact]
    public async Task What_the_document_names_is_loaded_once_and_told_as_if_it_were_laid_out_once()
    {
        List<string> asked = [];
        var html = $"{Start}<link rel=stylesheet href=a.css><link rel=stylesheet href=b.css><p class=t>";

        Task<(Rendered Shown, long Length)> Of(string pages) => RenderAsync(html + pages, canSeek: true, options => options.Limit(limits => limits.CapResourceLength(40)).LoadResources(resources => resources.AskResolver(new Resolver(asked))));

        var (one, _) = await Of(string.Empty);
        var (two, _) = await Of(Pages(1));

        two.Result.LayoutPasses.Should().Be(2);
        asked.Should().Equal("a.css", "b.css", "a.css", "b.css");
        two.Result.Resources.Should().HaveCount(2);
        two.Result.Report.Findings.Should().Equal(one.Result.Report.Findings).And.HaveCount(2).And.OnlyContain(finding => finding.Count == 1);
    }

    private static string Pages(int count) => string.Concat(Enumerable.Repeat("<p>a", count));

    private static Task<(Rendered Shown, long Length)> RenderAsync(string html, bool canSeek, Action<PdfRenderOptionsBuilder>? configure = null) => RenderAsync(HtmlSource.FromText(html), canSeek, configure);

    private static async Task<(Rendered Shown, long Length)> RenderAsync(HtmlSource source, bool canSeek, Action<PdfRenderOptionsBuilder>? configure = null)
    {
        if (!canSeek)
        {
            var rendered = await Rendered.Of(source, configure);
            return (rendered, rendered.Bytes.Length);
        }

        using var output = new MemoryStream();
        var result = await new PdfRenderer(configure ?? (static _ => { })).RenderAsync(source, output, cancellationToken: TestContext.Current.CancellationToken);
        return (new Rendered(output.ToArray(), result), output.Position);
    }

    private sealed class CountingStream : MemoryStream
    {
        public override bool CanSeek => false;
    }

    private sealed class StayingStream : MemoryStream
    {
        public override void SetLength(long value)
        {
            var position = Position;
            base.SetLength(value);
            Position = position;
        }
    }

    /// <summary>A file of a device says so as an error of its own.</summary>
    private sealed class UncuttableStream(Exception refusal) : MemoryStream
    {
        public override void SetLength(long value) => throw refusal;
    }

    /// <summary>Gives a stylesheet too long, and none.</summary>
    private sealed class Resolver(List<string> asked) : IHtmlResourceResolver
    {
        public ValueTask<HtmlResourceAnswer> ResolveAsync(HtmlResourceRequest request, CancellationToken cancellationToken)
        {
            asked.Add(request.Address.ToString());
            return new(request.Address.ToString() == "a.css" ? new HtmlResourceContent(new MemoryStream(new byte[41])) : new HtmlResourceMissing());
        }
    }
}
