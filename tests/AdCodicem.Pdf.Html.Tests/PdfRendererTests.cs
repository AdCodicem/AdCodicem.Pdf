using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>The text of a document on its pages, and what a render owes whoever asks for it.</summary>
public class PdfRendererTests
{
    /// <summary>The width between the margins of a page by default.</summary>
    private const double ContentWidth = 595.276 - (2 * 56.693);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_text_is_drawn_at_the_top_of_a_page_between_its_margins()
    {
        var rendered = await Rendered.Of("<p>Été à Paris</p>");

        var text = rendered.Shown().Should().ContainSingle().Subject;
        text.Should().Match<ShownText>(shown => shown.Text == "Été à Paris" && shown.Font == "LiberationSerif");
        text.X.Should().BeApproximately(56.693, 0.001);
        text.Y.Should().BeInRange(841.89 - 56.693 - 14.4, 841.89 - 56.693);
        rendered.MediaBox().Should().Be(new PdfRectangle(0, 0, 595.276, 841.89));
        rendered.Result.Should().Match<PdfRenderResult>(result => result.PageCount == 1 && result.LayoutPasses == 1 && result.Resources.Count == 0 && result.Report.IsEmpty);
    }

    [Fact]
    public async Task A_document_with_nothing_to_show_is_a_blank_page()
    {
        var rendered = await Rendered.Of(string.Empty);

        rendered.Result.PageCount.Should().Be(1);
        rendered.Content().Should().BeEmpty();
    }

    [Fact]
    public async Task White_space_is_one_space_or_none_and_a_no_break_space_stays()
    {
        var rendered = await Rendered.Of("<p>  a\n\t b <b> c</b> d </p>  <p>\f50\u00A0000\u00A0€ </p>");

        rendered.Lines().Should().Equal("a b c d", "50\u00A0000\u00A0€");
    }

    [Fact]
    public async Task A_line_is_broken_at_a_space_where_it_is_full()
    {
        var rendered = await Rendered.Of("<p>" + string.Concat(Enumerable.Repeat("lorem ipsum ", 40)) + "</p>");

        rendered.Lines().Should().HaveCountGreaterThan(3);
        string.Join(' ', rendered.Lines()).Should().Be(string.Join(' ', Enumerable.Repeat("lorem ipsum", 40)));
        rendered.Shown().Should().OnlyContain(text => text.End <= 56.693 + ContentWidth + 0.01);
        rendered.Shown()[0].End.Should().BeGreaterThan(56.693 + ContentWidth - 40, "a line takes every word that fits");
    }

    [Fact]
    public async Task A_word_is_broken_nowhere_even_where_its_look_changes()
    {
        // As many words as fill a line but for what "be<b>fore</b>" needs.
        var fonts = new PdfFontRegistry(builder => builder.AddLiberationFonts());
        var style = Content.PdfTextStyle.CreateBuilder().InFamily(PdfFontFamily.Serif).OfSize(12).Build();
        var words = Enumerable.Range(1, 200).TakeWhile(count => fonts.Measure(string.Concat(Enumerable.Repeat("i ", count)) + "be", style) < ContentWidth).Last();

        var rendered = await Rendered.Of("<p>" + string.Concat(Enumerable.Repeat("i ", words)) + "be<b>fore</b> that</p>");

        rendered.Lines().Should().Equal(string.Join(' ', Enumerable.Repeat('i', words)), "before that");
    }

    [Fact]
    public async Task A_word_wider_than_the_page_goes_out_of_it_and_what_follows_it_is_on_the_next_line()
    {
        var word = new string('m', 200);

        var rendered = await Rendered.Of($"<p>a {word}<b>b</b> c</p>");

        rendered.Lines().Should().Equal("a", word, "b c");
        rendered.Shown().Should().OnlyContain(text => text.X < 595.276);
    }

    [Fact]
    public async Task A_piece_as_wide_as_the_page_does_not_run_out_of_it_and_the_word_goes_on_after_it()
    {
        var fonts = new PdfFontRegistry(builder => builder.AddLiberationFonts());
        var width = fonts.Measure("mmmmmmmm", Content.PdfTextStyle.CreateBuilder().InFamily(PdfFontFamily.Serif).OfSize(12).Build());

        var rendered = await Rendered.Of("<p>mmmmmmmm<b>b</b></p>", options => options.OnPagesOf(new PdfPageSize(width, 40)).KeepMargins(0));

        rendered.Lines().Should().Equal("mmmmmmmmb");
    }

    [Fact]
    public async Task A_line_break_ends_a_line_and_leaves_one_blank_after_another()
    {
        var rendered = await Rendered.Of("<p>a<br>b<br><br>c</p>d");
        var heights = rendered.Shown().ConvertAll(text => text.Y);

        rendered.Lines().Should().Equal("a", "b", "c", "d");
        (heights[0] - heights[1]).Should().BeApproximately(14.4, 0.001);
        (heights[1] - heights[2]).Should().BeApproximately(28.8, 0.001);
        (heights[2] - heights[3]).Should().BeApproximately(14.4, 0.001);
    }

    [Theory]
    [InlineData("<h1>a</h1>", "LiberationSerif-Bold", 24)]
    [InlineData("<h2>a</h2>", "LiberationSerif-Bold", 18)]
    [InlineData("<h3>a</h3>", "LiberationSerif-Bold", 14.04)]
    [InlineData("<h4>a</h4>", "LiberationSerif-Bold", 12)]
    [InlineData("<h5>a</h5>", "LiberationSerif-Bold", 9.96)]
    [InlineData("<h6>a</h6>", "LiberationSerif-Bold", 8.04)]
    [InlineData("<em>a</em>", "LiberationSerif-Italic", 12)]
    [InlineData("<strong><cite>a</cite></strong>", "LiberationSerif-BoldItalic", 12)]
    [InlineData("<pre><code>a</code></pre>", "LiberationMono", 9.75)]
    [InlineData("<small>a</small>", "LiberationSerif", 10)]
    [InlineData("<big>a</big>", "LiberationSerif", 14.4)]
    public async Task An_element_looks_as_html_has_it(string html, string font, double size)
    {
        var rendered = await Rendered.Of(html);

        rendered.Shown().Should().ContainSingle().Which.Font.Should().Be(font);
        rendered.Content().Should().Contain(string.Create(System.Globalization.CultureInfo.InvariantCulture, $" {size} Tf"));
    }

    [Fact]
    public async Task What_makes_a_text_smaller_or_larger_stops_at_what_a_page_holds()
    {
        var smaller = await Rendered.Of(string.Concat(Enumerable.Repeat("<small>", 400)) + "a");
        var larger = await Rendered.Of(string.Concat(Enumerable.Repeat("<big>", 400)) + "a");

        smaller.Content().Should().Contain(" 1 Tf");
        larger.Content().Should().Contain(" 10000 Tf");
        larger.Result.PageCount.Should().Be(1);
    }

    [Theory]
    [InlineData("<title>b</title>")]
    [InlineData("<style>p { color: red }</style>")]
    [InlineData("<p hidden>b</p>")]
    [InlineData("<template><p>b</p></template>")]
    [InlineData("<svg><text>b</text></svg>")]
    [InlineData("<div hidden><p>b</p></div>")]
    public async Task What_a_browser_does_not_show_is_not_shown(string html)
    {
        var rendered = await Rendered.Of($"<p>a</p>{html}<p>c</p>");

        rendered.Lines().Should().Equal("a", "c");
    }

    [Fact]
    public async Task What_stands_in_for_a_script_is_shown()
    {
        var rendered = await Rendered.Of("<noscript><p>a</p></noscript>");

        rendered.Lines().Should().Equal("a");
    }

    [Fact]
    public async Task A_long_text_goes_on_as_many_pages_as_it_takes_in_order()
    {
        var rendered = await Rendered.Of(string.Concat(Enumerable.Range(1, 120).Select(number => $"<p>{number}</p>")));

        rendered.Result.PageCount.Should().Be(3);
        rendered.AllLines().Should().Equal(Enumerable.Range(1, 120).Select(number => $"{number}"));
        rendered.Shown(1)[0].Y.Should().Be(rendered.Shown()[0].Y);
        rendered.Shown()[^1].Y.Should().BeInRange(56.693, 56.693 + 14.4 + 4);
    }

    [Fact]
    public async Task The_pages_have_the_size_and_the_margins_asked_for()
    {
        var rendered = await Rendered.Of("<p>a</p>", options => options.OnPagesOf(new PdfPageSize(200, 100)).KeepMargins(10, 20, 30, 40));

        rendered.MediaBox().Should().Be(new PdfRectangle(0, 0, 200, 100));
        rendered.Shown()[0].X.Should().Be(40);
        rendered.Shown()[0].Y.Should().BeInRange(100 - 10 - 14.4, 100 - 10);
    }

    [Fact]
    public async Task Pages_past_the_most_allowed_are_left_out_and_reported()
    {
        var rendered = await Rendered.Of("<p>a</p>\n<p>b</p>\n<p>c</p>", options => options.OnPagesOf(new PdfPageSize(200, 40)).KeepMargins(10).Limit(limits => limits.CapPages(2)));

        rendered.AllLines().Should().Equal("a", "b");
        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Should().Match<PdfRenderFinding>(found => found.Code == PdfDiagnosticCode.LimitPages && found.Severity == PdfDiagnosticSeverity.Warning);
        finding.Location.Should().Be(new HtmlLocation("document", 3, 1));
        finding.Message.Should().Contain("PdfRenderLimits.MaxPages");
    }

    [Theory]
    [InlineData("<p>a</p>\n<div>b\n<p>c</p></div>", 2, 1)]
    [InlineData("<p>a</p>\n<div>\n<i>b</i>\n<b>c</b></div>", 3, 1)]
    [InlineData("<p>a</p>\n<div>\n<i>b</i><b>c</b></div>", 3, 1)]
    [InlineData("<p>a</p>\n<div>\n<br></div>", 3, 1)]
    [InlineData("<p>a</p>\n<div>b", 2, 1)]
    [InlineData("<p>a</p>\nb", 1, 1)]
    [InlineData("a<br>b", 1, 1)]
    [InlineData("<p>a</p>\n<table><tr>\n<td>b", 3, 1)]
    public async Task The_first_page_left_out_is_placed_at_what_it_would_have_started_in(string html, int line, int column)
    {
        foreach (var (part, source) in new (string, HtmlSource)[] { ("document", HtmlSource.FromText(html)), ("section 1", HtmlSource.FromSections(string.Empty, [html])) })
        {
            var rendered = await Rendered.Of(source, options => options.OnPagesOf(new PdfPageSize(200, 40)).KeepMargins(10).Limit(limits => limits.CapPages(1)));

            rendered.Result.Report.Findings.Should().ContainSingle().Which.Location.Should().Be(new HtmlLocation(part, line, column));
        }
    }

    [Theory]
    [InlineData("<p>a</p><p>b</p>")]
    [InlineData("<p>a</p>b")]
    public async Task No_section_is_read_past_the_last_page_allowed(string section)
    {
        var isNextRead = false;

        IEnumerable<string> Sections()
        {
            yield return section;
            isNextRead = true;
            yield return "<p>c";
        }

        var rendered = await Rendered.Of(
            HtmlSource.FromSections(string.Empty, Sections()),
            options => options.OnPagesOf(new PdfPageSize(200, 40)).KeepMargins(10).Limit(limits => limits.CapPages(1)));

        rendered.Result.Report.Findings.Should().ContainSingle().Which.Count.Should().Be(1);
        isNextRead.Should().BeFalse();
    }

    /// <param name="rest">A line too high for what is left of the page, ended by a word or a piece that does not fit, and something low enough after it: a word, or the blank line of a break.</param>
    [Theory]
    [InlineData("<big><big><big>b</big></big></big> iiiiiiiiiiiiii iiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiii c")]
    [InlineData("<big><big><big>b</big></big></big> iiiiiiiiiiiiii iiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiiii<br>")]
    [InlineData("<big><big><big>WWWWWWWWWWWWWWWWWWWWWWWW</big></big></big>c")]
    public async Task What_comes_after_a_line_left_out_is_left_out_even_where_there_is_room_for_it(string rest)
    {
        // Two lines of the usual size, and 2 points.
        var rendered = await Rendered.Of("<p>a</p>" + rest, options => options.OnPagesOf(new PdfPageSize(200, 20 + 30.8)).KeepMargins(10).Limit(limits => limits.CapPages(1)));

        rendered.AllLines().Should().Equal("a");
        rendered.Result.Report.Findings.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitPages);
    }

    [Fact]
    public async Task A_page_left_out_in_the_middle_of_a_word_is_placed_at_the_piece_it_would_have_started_in()
    {
        var rendered = await Rendered.Of(
            $"<p><b>{new string('W', 100)}</b>\n<p><b>{new string('W', 100)}</b><i>x</i>",
            options => options.OnPagesOf(new PdfPageSize(200, 40)).KeepMargins(10).Limit(limits => limits.CapPages(2)));

        rendered.Result.Report.Findings.Should().ContainSingle().Which.Location.Should().Be(new HtmlLocation("document", 2, 4 + 3 + 100 + 4));
    }

    [Fact]
    public async Task A_limit_reached_is_known_however_much_was_found_before()
    {
        var rendered = await Rendered.Of(
            string.Concat(Enumerable.Repeat("<p onclick='a()'>a</p>", 5)),
            options => options.KeepFindings(2).OnPagesOf(new PdfPageSize(200, 40)).KeepMargins(10).Limit(limits => limits.CapPages(4)));

        var report = rendered.Result.Report;
        report.Findings.Should().HaveCount(2).And.OnlyContain(finding => finding.Code == PdfDiagnosticCode.HtmlScriptIgnored);
        report.SuppressedCount.Should().Be(4);
        report.Count(PdfDiagnosticCode.HtmlScriptIgnored).Should().Be(5);
        report.Contains(PdfDiagnosticCode.LimitPages).Should().BeTrue();
        report.Contains(PdfDiagnosticCode.LimitNodes).Should().BeFalse();
    }

    [Fact]
    public void What_is_found_again_at_the_same_place_is_counted_and_not_repeated()
    {
        var findings = new Rendering.RenderFindings(3);
        var (here, there) = (new HtmlLocation("a", 1, 1), new HtmlLocation("a", 1, 2));

        foreach (var place in new[] { here, here, there, here, null, null })
        {
            findings.Record(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitBoxDepth, "Deep.", place);
        }

        var report = findings.ToReport();
        report.Findings.Select(finding => (finding.Location, finding.Count)).Should().Equal((here, 3), (there, 1), (null, 2));
        report.SuppressedCount.Should().Be(0);
        report.Count(PdfDiagnosticCode.LimitBoxDepth).Should().Be(6);
    }

    [Fact]
    public void What_the_writer_of_the_document_did_not_keep_is_counted_with_the_rest()
    {
        var findings = new Rendering.RenderFindings(0);

        findings.Record(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitBoxDepth, "Deep.");
        findings.Record(new PdfOperationReport([], [], 3));

        findings.ToReport().SuppressedCount.Should().Be(4);

        findings.Record(new PdfOperationReport([], [], int.MaxValue));

        findings.ToReport().SuppressedCount.Should().Be(int.MaxValue);
    }

    [Fact]
    public async Task What_the_caller_gives_that_is_nothing_fails_the_task()
    {
        var noStream = async () => await Rendered.Of(HtmlSource.FromStream(() => null!));
        var noSection = async () => await Rendered.Of(HtmlSource.FromSections(string.Empty, ["<p>a", null!]));
        var noGlyph = async () => await Rendered.Of("<p>\uE000</p>", options => options.GenerateWith(generation => generation.RefuseMissingCharacters()));

        await noStream.Should().ThrowExactlyAsync<InvalidOperationException>();
        await noSection.Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("Section 2 *");
        await noGlyph.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task A_page_more_than_the_most_allowed_throws_where_the_caller_asks()
    {
        var rendering = async () => await Rendered.Of("<p>a</p><p>b</p>", options => options.OnPagesOf(new PdfPageSize(200, 40)).KeepMargins(10).Limit(limits => limits.CapPages(1)).ThrowOnLimit());

        (await rendering.Should().ThrowExactlyAsync<PdfLimitExceededException>())
            .Which.Should().Match<PdfLimitExceededException>(thrown => thrown.Code == PdfDiagnosticCode.LimitPages && thrown.LimitName == "MaxPages" && thrown.Limit == 1);
    }

    [Fact]
    public async Task As_many_pages_as_allowed_are_reported_by_nothing()
    {
        var rendered = await Rendered.Of("<p>a</p><p>b</p>", options => options.OnPagesOf(new PdfPageSize(200, 40)).KeepMargins(10).Limit(limits => limits.CapPages(2)).ThrowOnLimit());

        rendered.AllLines().Should().Equal("a", "b");
        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task The_same_document_gives_the_same_bytes()
    {
        const string Html = "<h1>Contrat</h1><p>Entre les <em>soussignés</em></p>";

        (await Rendered.Of(Html)).Bytes.Should().Equal((await Rendered.Of(Html)).Bytes);
    }

    [Fact]
    public async Task A_render_reports_its_pages_and_leaves_the_stream_open()
    {
        var progress = new ProgressRecorder();
        using var output = new MemoryStream();

        await new PdfRenderer().RenderAsync(HtmlSource.FromText(string.Concat(Enumerable.Repeat("<p>a</p>", 120))), output, progress, Token);

        output.CanWrite.Should().BeTrue();
        var laidOut = progress.Reports.Where(report => report.Stage == PdfProgressStage.LayingOut).ToArray();
        laidOut[0].Should().Be(new PdfProgress(PdfProgressStage.LayingOut, 0, -1));
        laidOut[^1].Should().Be(new PdfProgress(PdfProgressStage.LayingOut, 3, 3));
        progress.Reports[^1].Stage.Should().Be(PdfProgressStage.Writing);
    }

    [Fact]
    public async Task A_render_canceled_in_a_part_that_draws_nothing_more_does_not_read_the_next()
    {
        // The pages are reported a thousand at a time, and each of these has one line.
        const int Pages = 1000;
        using var canceled = new CancellationTokenSource();
        var progress = new ProgressRecorder(cancellation: canceled, cancelWhen: (_, report) => report is { Stage: PdfProgressStage.LayingOut, Completed: Pages });
        var isNextRead = false;

        IEnumerable<string> Sections()
        {
            yield return string.Concat(Enumerable.Repeat("<p>a</p>", Pages)) + string.Concat(Enumerable.Repeat("<i></i>", 5000));
            isNextRead = true;
            yield return "<p>b";
        }

        var renderer = new PdfRenderer(options => options.OnPagesOf(new PdfPageSize(200, 40)).KeepMargins(10));
        var rendering = async () => await renderer.RenderAsync(HtmlSource.FromSections(string.Empty, Sections()), Stream.Null, progress, canceled.Token);

        await rendering.Should().ThrowAsync<OperationCanceledException>();
        canceled.IsCancellationRequested.Should().BeTrue();
        isNextRead.Should().BeFalse();
    }

    [Fact]
    public async Task A_render_canceled_before_it_starts_does_not_open_its_source()
    {
        var isOpened = false;
        var source = HtmlSource.FromStream(() =>
        {
            isOpened = true;
            return Stream.Null;
        });

        var rendering = async () => await new PdfRenderer().RenderAsync(source, Stream.Null, cancellationToken: new CancellationToken(canceled: true));

        await rendering.Should().ThrowAsync<OperationCanceledException>();
        isOpened.Should().BeFalse();
    }

    [Fact]
    public async Task A_render_looks_at_its_token_every_few_thousand_nodes_and_not_at_each()
    {
        // Canceled once the document is read, it finds what it refuses before it looks.
        using var canceled = new CancellationTokenSource();
        var source = HtmlSource.FromStream(() => new ClosingStream("<i><i><i><i><i>a"u8.ToArray(), canceled.Cancel));
        var renderer = new PdfRenderer(options => options.Limit(limits => limits.CapBoxDepth(4)).ThrowOnLimit());

        var rendering = async () => await renderer.RenderAsync(source, Stream.Null, cancellationToken: canceled.Token);

        await rendering.Should().ThrowExactlyAsync<PdfLimitExceededException>();
        canceled.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task A_render_canceled_stops()
    {
        using var canceled = new CancellationTokenSource();
        using var output = new MemoryStream();
        var atOnce = async () => await new PdfRenderer().RenderAsync(HtmlSource.FromText("a"), output, cancellationToken: new CancellationToken(canceled: true));
        var progress = new ProgressRecorder(cancellation: canceled, cancelWhen: (_, report) => report.Stage == PdfProgressStage.LayingOut);

        // Nothing of it is shown, so that the walk alone is what there is to stop.
        var walking = async () => await new PdfRenderer().RenderAsync(HtmlSource.FromText(string.Concat(Enumerable.Repeat("<i></i>", 5000))), output, progress, canceled.Token);

        await atOnce.Should().ThrowAsync<OperationCanceledException>();
        output.Length.Should().Be(0);
        await walking.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task What_the_document_s_writer_reports_is_a_finding_of_no_place()
    {
        var rendered = await Rendered.Of("<p>\uE000</p>");

        rendered.Result.Report.Findings.Should().ContainSingle()
            .Which.Should().Match<PdfRenderFinding>(finding => finding.Code == PdfDiagnosticCode.TextCodePointNotCovered && finding.Location == null);
    }

    [Fact]
    public async Task What_no_document_can_be_rendered_from_or_to_fails_the_task()
    {
        using var output = new MemoryStream();
        using var closed = new MemoryStream([], writable: false);
        var renderer = new PdfRenderer();

        (await Rendering(null!, output).Should().ThrowExactlyAsync<ArgumentNullException>()).WithParameterName("source");
        (await Rendering(HtmlSource.FromText("a"), null!).Should().ThrowExactlyAsync<ArgumentNullException>()).WithParameterName("output");
        (await Rendering(HtmlSource.FromText("a"), closed).Should().ThrowExactlyAsync<ArgumentException>()).WithParameterName("output");

        Func<Task> Rendering(HtmlSource source, Stream to) => () => renderer.RenderAsync(source, to, cancellationToken: Token).AsTask();
    }

    [Fact]
    public void A_renderer_is_built_with_its_options_and_its_fonts()
    {
        var fonts = new PdfFontRegistry();
        var options = new PdfRenderOptions { ThrowOnLimit = true };

        new PdfRenderer().Options.Should().BeSameAs(PdfRenderOptions.Default);
        new PdfRenderer(fonts, options).Options.Should().BeSameAs(options);
        new PdfRenderer(options => options.KeepFindings(3)).Options.FindingCapacity.Should().Be(3);
        new PdfRenderer(fonts, options => options.KeepFindings(3)).Options.FindingCapacity.Should().Be(3);
        Refuses<ArgumentException>(() => _ = new PdfRenderer(Substitute.For<IPdfFontRegistry>()), "fonts");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderer((IPdfFontRegistry)null!, options => options.KeepFindings(3)), "fonts");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderer((Action<PdfRenderOptionsBuilder>)null!), "configure");
        Refuses<ArgumentException>(() => _ = new PdfRenderer(options => options.OnPagesOf(new PdfPageSize(100, 200)).KeepMargins(50)), "configure");
        Refuses<ArgumentException>(() => _ = new PdfRenderer(options => options.OnPagesOf(new PdfPageSize(200, 100)).KeepMargins(50)), "configure");

        Refuses<ArgumentException>(() => _ = new PdfRenderer(fonts, options => options.OnPagesOf(new PdfPageSize(100, 200)).KeepMargins(50)), "configure");
        Refuses<ArgumentException>(() => _ = new PdfRenderer(fonts, new PdfRenderOptions { PageSize = new PdfPageSize(100, 200), Margins = new PdfPageMargins(50) }), "options");

        static void Refuses<TException>(Action call, string parameter)
            where TException : ArgumentException =>
            call.Should().ThrowExactly<TException>().WithParameterName(parameter);
    }

    [Fact]
    public async Task A_document_is_drawn_with_the_fonts_given()
    {
        using var output = new MemoryStream();
        var fonts = new PdfFontRegistry(builder => builder.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)).UseForSerif((PdfFontFamily)"Noto Sans"));

        await new PdfRenderer(fonts).RenderAsync(HtmlSource.FromText("<p>Été</p>"), output, cancellationToken: Token);

        ShownText.Of(output.ToArray()).Should().ContainSingle().Which.Font.Should().Be("NotoSans-Regular");
    }

    /// <summary>Says when it is closed.</summary>
    private sealed class ClosingStream(byte[] bytes, Action closed) : MemoryStream(bytes)
    {
        protected override void Dispose(bool disposing)
        {
            closed();
            base.Dispose(disposing);
        }
    }
}
