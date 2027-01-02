using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Parsing;
using AdCodicem.Pdf.Html.Rendering;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What a hostile document may make the parser do: each limit keeps what fits, says so once, and lets through what just fits.</summary>
public class DocumentLimitTests
{
    /// <summary>A document whose tags are written: 4 elements and no attribute.</summary>
    private const string Written = "<html><head><body><p>a";

    public static TheoryData<string, HtmlSource> Sources() => new()
    {
        { "document", HtmlSource.FromText("0123456789") },
        { "document", HtmlSource.FromStream(() => new MemoryStream("0123456789"u8.ToArray())) },
        { "document", HtmlSource.FromStream(() => new MemoryStream("0123456789"u8.ToArray()), Encoding.Latin1) },
        { "document", HtmlSource.FromStream(() => new TrickleStream("0123456789"u8.ToArray())) },
        { "head", HtmlSource.FromSections("0123456789", []) },
        { "section 2", HtmlSource.FromSections(string.Empty, [string.Empty, "0123456789"]) },
    };

    [Theory]
    [MemberData(nameof(Sources))]
    public async Task A_document_longer_than_allowed_is_read_as_far_as_that(string part, HtmlSource source)
    {
        var whole = await Rendered.Of(source, options => options.Limit(limits => limits.CapDocumentLength(10)).ThrowOnLimit());
        var cut = await Rendered.Of(source, options => options.Limit(limits => limits.CapDocumentLength(9)));

        whole.Lines().Should().Equal("0123456789");
        cut.Lines().Should().Equal("012345678");
        Reported(cut, PdfDiagnosticCode.LimitDocumentLength, "*PdfRenderLimits.MaxDocumentLength *").Location.Should().Be(new HtmlLocation(part, 1, 1));
    }

    [Fact]
    public async Task A_read_of_no_byte_at_the_limit_gives_none_and_cuts_nothing()
    {
        await using var stream = new CappedStream(new MemoryStream("0"u8.ToArray()), 0);

        (await stream.ReadAsync(Memory<byte>.Empty, TestContext.Current.CancellationToken)).Should().Be(0);
        stream.IsCut.Should().BeFalse();
    }

    [Fact]
    public async Task A_stream_held_to_a_limit_is_read_forward_by_asynchronous_reads_alone()
    {
        await using var stream = new CappedStream(new MemoryStream(new byte[2]), 2);
        var buffer = new byte[1];

        foreach (var use in new Action[]
        {
            () => _ = stream.Length,
            () => _ = stream.Position,
            () => stream.Position = 0,
            () => _ = stream.Read(buffer, 0, 1),
            () => stream.Seek(0, SeekOrigin.Begin),
            () => stream.SetLength(1),
            () => stream.Write(buffer, 0, 1),
            stream.Flush,
        })
        {
            use.Should().Throw<NotSupportedException>();
        }

        (stream.CanRead, stream.CanSeek, stream.CanWrite).Should().Be((true, false, false));
    }

    [Fact]
    public async Task A_section_there_is_no_room_for_a_body_in_shows_nothing()
    {
        var limits = new PdfRenderOptions { Limits = PdfRenderLimits.Default with { MaxNodes = 1 } };
        List<DocumentPart> parts = [];

        await foreach (var part in new DocumentReader(new LimitGuard(limits, new RenderFindings(10))).ReadAsync(HtmlSource.FromSections(string.Empty, ["<p>a"]), TestContext.Current.CancellationToken))
        {
            parts.Add(part);
        }

        parts.Should().HaveCount(2);
        parts[1].Nodes.SelectMany(node => node.ChildNodes).Should().BeEmpty();
    }

    [Fact]
    public async Task A_stream_found_to_go_on_past_the_limit_is_cut_however_often_it_is_read_again()
    {
        await using var stream = new CappedStream(new MemoryStream("01"u8.ToArray()), 1);
        var buffer = new byte[2];
        List<int> read = [];

        for (var time = 0; time < 3; time++)
        {
            read.Add(await stream.ReadAsync(buffer, TestContext.Current.CancellationToken));
        }

        read.Should().Equal(1, 0, 0);
        stream.IsCut.Should().BeTrue();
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
    public async Task A_document_longer_than_allowed_throws_where_the_caller_asks(string part, HtmlSource source)
    {
        var rendering = async () => await Rendered.Of(source, options => options.Limit(limits => limits.CapDocumentLength(9)).ThrowOnLimit());

        (await rendering.Should().ThrowExactlyAsync<PdfLimitExceededException>().WithMessage($"{part}:1:1: The document*"))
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
    [InlineData("<iframe srcdoc='<p>x<p>y<p>z'></iframe><p>b<p>c", 8, 7, "a", "b")]
    public async Task Elements_and_attributes_past_the_most_allowed_are_not_read(string html, int count, int limit, params string[] lines)
    {
        // A section is in a document of its own, whose first three elements count too.
        foreach (var (part, source) in new (string, HtmlSource)[]
        {
            ("document", HtmlSource.FromText(Written + html)),
            ("document", HtmlSource.FromStream(() => new MemoryStream(Encoding.UTF8.GetBytes(Written + html)))),
            ("section 1", HtmlSource.FromSections(string.Empty, ["<p>a" + html])),
        })
        {
            var all = await Rendered.Of(source, options => options.Limit(limits => limits.CapNodes(count)).ThrowOnLimit());
            var cut = await Rendered.Of(source, options => options.Limit(limits => limits.CapNodes(limit)));

            all.Lines().Should().Equal("a", "b", "c");
            cut.Lines().Should().Equal(lines);
            Reported(cut, PdfDiagnosticCode.LimitNodes, "*PdfRenderLimits.MaxNodes *").Location.Should().Be(new HtmlLocation(part, 1, 1));
        }
    }

    /// <param name="comment">A comment, or what HTML reads as one.</param>
    [Theory]
    [InlineData("<!>")]
    [InlineData("<?>")]
    [InlineData("<!-->")]
    [InlineData("<!--a-->")]
    [InlineData("</ >")]
    [InlineData("<![CDATA[a]]>")]
    public async Task Comments_past_the_limit_and_what_follows_are_not_read(string comment)
    {
        foreach (var inHead in new[] { false, true })
        {
            var text = (inHead ? comment : string.Empty) + "<p>a" + string.Concat(Enumerable.Repeat(comment, inHead ? 7 : 8)) + "b";

            foreach (var (source, part) in Sources(text))
            {
                var all = await Rendered.Of(source(string.Empty), options => options.Limit(limits => limits.CapNodes(8)).ThrowOnLimit());
                var cut = await Rendered.Of(source(comment), options => options.Limit(limits => limits.CapNodes(8)));

                all.Lines().Should().Equal("ab");
                cut.Lines().Should().Equal("a");
                Reported(cut, PdfDiagnosticCode.LimitNodes, "*comments*PdfRenderLimits.MaxNodes *").Location.Should().Be(new HtmlLocation(part, 1, 1));
            }
        }

        (Func<string, HtmlSource> Of, string Part)[] Sources(string text) =>
        [
            (more => HtmlSource.FromText(Insert(text, more)), "document"),
            (more => HtmlSource.FromStream(() => new MemoryStream(Encoding.UTF8.GetBytes(Insert(text, more)))), "document"),
            (more => HtmlSource.FromStream(() => new TrickleStream(Encoding.UTF8.GetBytes(Insert(text, more)))), "document"),
            (more => HtmlSource.FromStream(() => new MemoryStream(Encoding.Unicode.GetBytes(Insert(text, more))), Encoding.Unicode), "document"),
            (more => HtmlSource.FromSections(string.Empty, [Insert(text, more)]), "section 1"),
        ];

        static string Insert(string text, string more) => text[..^1] + more + text[^1];
    }

    [Fact]
    public async Task Comments_are_counted_apart_from_elements_and_for_each_section()
    {
        // Four elements and an attribute, and five comments.
        const string Section = "<p>a<i b>c</i><!><!><!><!><!>";

        var rendered = await Rendered.Of(HtmlSource.FromSections(string.Empty, [Section, Section]), options => options.Limit(limits => limits.CapNodes(6)).ThrowOnLimit());

        rendered.Lines().Should().Equal("ac", "ac");
    }

    [Theory]
    [InlineData(8, 24, false)]
    [InlineData(8, 25, true)]
    [InlineData(int.MaxValue, int.MaxValue, false)]
    public void Comments_are_counted_where_there_is_room_for_too_many(int limit, int length, bool mayHave) => new NodeBudget(limit).MayHaveTooManyComments(length).Should().Be(mayHave);

    [Fact]
    public async Task A_short_stream_that_says_its_length_has_no_comment_counted()
    {
        var html = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("<p>a</p>", 20_000)));
        await AllocatedFor(new MemoryStream(html));

        var said = await AllocatedFor(new MemoryStream(html));
        var unsaid = await AllocatedFor(new UnsizedStream(html));

        (said + (20_000 * 3 * 24)).Should().BeLessThan(unsaid, "each tag and text read makes an object more where comments are counted");

        static async Task<long> AllocatedFor(Stream stream)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();

            await foreach (var part in new DocumentReader(new LimitGuard(new PdfRenderOptions(), new RenderFindings(1))).ReadAsync(HtmlSource.FromStream(() => stream), TestContext.Current.CancellationToken))
            {
                part.Nodes.Should().NotBeEmpty();
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Fact]
    public async Task A_long_document_of_comments_stops_at_the_limit_by_default()
    {
        var rendered = await Rendered.Of(string.Concat(Enumerable.Repeat("a<!-->", 1_100_000)));

        rendered.Result.Report.Contains(PdfDiagnosticCode.LimitNodes).Should().BeTrue();
    }

    [Fact]
    public async Task A_document_whose_first_tag_has_more_attributes_than_allowed_is_an_empty_page()
    {
        foreach (var source in new HtmlSource[] { HtmlSource.FromText("<html a b c><p>a"), HtmlSource.FromStream(() => new MemoryStream("<html a b c><p>a"u8.ToArray())) })
        {
            var rendered = await Rendered.Of(source, options => options.Limit(limits => limits.CapNodes(2)));

            rendered.Result.PageCount.Should().Be(1);
            rendered.Lines().Should().BeEmpty();
            Reported(rendered, PdfDiagnosticCode.LimitNodes, "*PdfRenderLimits.MaxNodes *");
        }
    }

    /// <summary>The first tag is counted with its attribute: the document is known, and has no root.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("<!DOCTYPE html>")]
    public async Task A_document_with_no_room_for_its_root_is_an_empty_page(string doctype)
    {
        var rendered = await Rendered.Of($"{doctype}<html a><p>a", options => options.Limit(limits => limits.CapNodes(1)));

        rendered.Result.PageCount.Should().Be(1);
        rendered.Lines().Should().BeEmpty();
        Reported(rendered, PdfDiagnosticCode.LimitNodes, "*PdfRenderLimits.MaxNodes *");
    }

    /// <summary>It has five nodes, and is on a thousand pages.</summary>
    [Fact]
    public async Task What_goes_on_from_page_to_page_is_counted_again_on_each()
    {
        var rendered = await Rendered.Of("<div style='float: left; width: 9px'><p style='height: 9in'></p><p style='height: 9000in'></p></div>", options => options.Limit(static limits => limits.CapNodes(100)));

        rendered.Result.PageCount.Should().BeLessThan(200);
        Reported(rendered, PdfDiagnosticCode.LimitNodes, "*floats*PdfRenderLimits.MaxNodes *");
    }

    [Fact]
    public async Task Sections_with_no_room_for_their_body_show_nothing()
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections(string.Empty, ["<p>a", "<p>b"]), options => options.Limit(limits => limits.CapNodes(2)));

        rendered.Result.PageCount.Should().Be(1);
        rendered.Lines().Should().BeEmpty();
        rendered.Result.Report.Findings.Select(static finding => (finding.Code, finding.Location!.Source)).Should().Equal(
            (PdfDiagnosticCode.LimitNodes, "head"),
            (PdfDiagnosticCode.LimitNodes, "section 1"),
            (PdfDiagnosticCode.LimitNodes, "section 2"));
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

    /// <param name="open">What is left open.</param>
    /// <param name="after">What follows a copy: the factory the parser makes some elements without is told of none.</param>
    /// <param name="first">How many elements and attributes what is left open is.</param>
    /// <param name="count">How many each paragraph makes: a form ends it, and its end tag makes another.</param>
    [Theory]
    [InlineData("<b x y z><i x><u x>", "", 8, 9)]
    [InlineData("<b x y z><i x><u x>", "<meta>", 8, 10)]
    [InlineData("<b x y z><i x><u x>", "<noscript></noscript>", 8, 10)]
    [InlineData("<b x y z><i x><u x>", "<form></form>", 8, 11)]
    [InlineData("<b x y z><i x><u x>", "<svg></svg>", 8, 10)]
    [InlineData("<span x y z></span><b><i>", "", 6, 3)]
    [InlineData("<b x y z><b x>", "", 6, 9)]
    public async Task The_copies_html_makes_of_elements_left_open_count_with_their_attributes(string open, string after, int first, int count)
    {
        // Each paragraph has a copy of each: a document of 30 KB asks for a hundred thousand. A copy counts for as many attributes as any of its name was written with.
        var html = Written + open + string.Concat(Enumerable.Repeat($"</p><p>a{after}", 1000));

        var cut = await Rendered.Of(html, options => options.Limit(limits => limits.CapNodes(4 + first + (count * 10))));

        cut.Lines().Should().HaveCount(11);
        Reported(cut, PdfDiagnosticCode.LimitNodes, "*PdfRenderLimits.MaxNodes *");
    }

    /// <param name="html">A document with an element of SVG in another, of the name of those that come after it.</param>
    /// <param name="count">How many elements and attributes it has.</param>
    [Theory]
    [InlineData("<svg><svg a b c></svg></svg>1<svg></svg>2<svg></svg>3", 3 + 5 + 2)]
    [InlineData("<math><math a b c></math></math>1<math></math>2<math></math>3", 3 + 5 + 2)]
    [InlineData("<svg><a x y z></a></svg><p><a>1</p><p>2</p>3", 3 + 5 + 5)]
    [InlineData("<p><a x y z></p>1<svg><a></a></svg><i>2", 3 + 5 + 4 + 2 + 1)]
    public async Task What_an_element_of_svg_was_written_with_counts_for_no_other(string html, int count)
    {
        var (enough, tooFew) = (await Rendered.Of(html, Capped(count)), await Rendered.Of(html, Capped(count - 1)));

        enough.Result.Report.Findings.Should().BeEmpty();
        Reported(tooFew, PdfDiagnosticCode.LimitNodes, "*PdfRenderLimits.MaxNodes *");

        static Action<PdfRenderOptionsBuilder> Capped(int nodes) => options => options.Limit(limits => limits.CapNodes(nodes));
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
    public async Task Frames_in_frames_are_not_opened()
    {
        // Each is the attribute of the one around it: twenty of them, opened twice each, are a million documents.
        var html = "x";

        for (var level = 0; level < 20; level++)
        {
            html = $"<IFRAME/SRCDOC={html.Replace("&", "&amp;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal)}>";
        }

        var rendered = await Rendered.Of($"<p>a</p>{html}</iframe><p>b", options => options.Limit(limits => limits.CapNodes(10)).ThrowOnLimit());

        rendered.Lines().Should().Equal("a", "b");
    }

    /// <summary>What AngleSharp's own elements do as they are made would take minutes, where it takes a tenth of a second.</summary>
    [Theory]
    [InlineData("<base>")]
    [InlineData("<link rel=stylesheet href=a.css>")]
    [InlineData("<object data=a.svg></object>")]
    [InlineData("<iframe src=a.html></iframe>")]
    [InlineData("<meta>")]
    [InlineData("<select><option disabled>")]
    [InlineData("<option disabled>", "<select>")]
    [InlineData("<option>", "<select><optgroup disabled>")]
    public async Task What_an_element_costs_to_read_does_not_grow_with_the_document(string element, string before = "")
    {
        var html = $"<base href='https://example.com/{new string('a', 1_000_000)}/'>{before}{string.Concat(Enumerable.Repeat(element, 50_000))}<p>a{new string(' ', 1_000_000)}";

        (await RenderInAMinuteAsync(html)).PageCount.Should().BePositive();
    }

    [Theory]
    [InlineData("<base href='{0}'>")]
    [InlineData("<link rel=stylesheet href='{0}'>")]
    [InlineData("<object data='{0}'></object>")]
    [InlineData("<embed src='{0}'>")]
    [InlineData("<iframe src='{0}'></iframe>")]
    [InlineData("<frameset><frame src='{0}'></frameset>")]
    [InlineData("<video src='{0}'></video>")]
    [InlineData("<video><source src='{0}'></video>")]
    [InlineData("<audio src='{0}'></audio>")]
    [InlineData("<input type=image src='{0}'>")]
    [InlineData("<img src='{0}' srcset='{0} 2x'>")]
    [InlineData("<form action='{0}'><button formaction='{0}'></form>")]
    [InlineData("<a href='{0}'></a>")]
    [InlineData("<script src='{0}'></script>")]
    [InlineData("<meta http-equiv=refresh content='0;url={0}'>")]
    [InlineData("<svg><image href='{0}'/><a href='{0}'/><script href='{0}'/></svg>")]
    public async Task No_address_is_read_with_the_document(string element)
    {
        // A name and a password without end: the parser's address starts again at each @.
        var html = element.Replace("{0}", $"http://{new string('@', 1_000_000)}", StringComparison.Ordinal);

        (await RenderInAMinuteAsync(html)).PageCount.Should().Be(1);
    }

    /// <summary>Renders on another thread, so that what sees no cancellation fails too.</summary>
    private static Task<PdfRenderResult> RenderInAMinuteAsync(string html) => Task
        .Run(async () => await new PdfRenderer().RenderAsync(HtmlSource.FromText(html), Stream.Null, cancellationToken: TestContext.Current.CancellationToken))
        .WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

    /// <summary>What a template holds is of another document, and the copies made in it are the first elements the factory is told are of it.</summary>
    [Theory]
    [InlineData("<p>a</p><template><p>b<p>c<p>d<p>e<p>f</template>", 7)]
    [InlineData("<p>a</p><template><b><object></template><p>b<p>c<p>d<p>e", 8)]
    public async Task What_was_read_before_a_template_is_kept_when_its_elements_are_too_many(string html, int limit)
    {
        var rendered = await Rendered.Of(html, options => options.Limit(limits => limits.CapNodes(limit)));

        rendered.Lines().Should().Equal("a");
        Reported(rendered, PdfDiagnosticCode.LimitNodes, "*PdfRenderLimits.MaxNodes *");
    }

    /// <param name="before">The section before, which ends with a copy, or has elements of the same name, or a tag at the same place, with attributes.</param>
    /// <param name="section">A section of nine elements, two of them copies of one that has no attribute.</param>
    [Theory]
    [InlineData("<b x y z></b>", "<p><b>c</p><p>d</p><p>e")]
    [InlineData("<p><b x y z></p>a", "<p><b>c</p><p>d</p><p>e")]
    [InlineData("<p><b x y z>", "<p><b>c</p><p>d</p><p>e")]
    public async Task A_section_counts_for_nothing_in_the_next(string before, string section)
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections(string.Empty, [before, section]), options => options.Limit(limits => limits.CapNodes(9)).ThrowOnLimit());

        rendered.Lines()[^3..].Should().Equal("c", "d", "e");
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
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_section_deeper_than_allowed_from_its_start_is_laid_out_all_the_same(int depth)
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections(string.Empty, ["<p>a<i>b"]), options => options.Limit(limits => limits.CapBoxDepth(depth)));

        rendered.Lines().Should().Equal("a", "b");
        rendered.Result.Report.Findings[^1].Should().Match<PdfRenderFinding>(finding => finding.Code == PdfDiagnosticCode.LimitBoxDepth && finding.Location == new HtmlLocation("section 1", 1, 1));
    }

    /// <param name="depth">As deep as the table, or as the row group the parser adds to it, with a row: what is deeper was written nowhere.</param>
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task What_the_parser_adds_is_placed_at_what_it_is_in(int depth)
    {
        var rendered = await Rendered.Of("\n<table><td>a", options => options.Limit(limits => limits.CapBoxDepth(depth)));

        Reported(rendered, PdfDiagnosticCode.LimitBoxDepth, "*PdfRenderLimits.MaxBoxDepth *").Location.Should().Be(new HtmlLocation("document", 2, 1));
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
        // A table says that it is laid out as plain blocks, which is no limit.
        var finding = rendered.Result.Report.Findings.Should().ContainSingle(finding => finding.Code != PdfDiagnosticCode.LayoutModeUnsupported).Subject;
        finding.Code.Should().Be(code);
        finding.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        finding.Message.Should().Match(message);
        return finding;
    }

    /// <summary>Does not say its length, as that of a network does not.</summary>
    private class UnsizedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }

    /// <summary>Gives a byte a read, as a network may.</summary>
    private sealed class TrickleStream(byte[] bytes) : UnsizedStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => base.ReadAsync(buffer[..Math.Min(buffer.Length, 1)], cancellationToken);
    }
}
