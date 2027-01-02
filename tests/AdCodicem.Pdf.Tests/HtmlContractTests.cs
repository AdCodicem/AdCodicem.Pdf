using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html;

namespace AdCodicem.Pdf.Tests;

/// <summary>The values the renderer of HTML takes and gives (ADR 77): what each holds, and what it refuses.</summary>
public class HtmlContractTests
{
    private static readonly HtmlLocation Place = new("invoice.html", 12, 5);

    [Fact]
    public async Task A_source_holds_what_it_was_given()
    {
        var opened = new MemoryStream();
        var open = Task<Stream> (CancellationToken _) => Task.FromResult<Stream>(opened);

        HtmlSource.FromText("<p>").Html.Should().Be("<p>");
        HtmlSource.FromFile("invoice.html").Path.Should().Be("invoice.html");
        HtmlSource.FromStream(open).Should().Match<HtmlStream>(stream => stream.Open == open && stream.Encoding == null);
        (await HtmlSource.FromStream(() => opened).Open(CancellationToken.None)).Should().BeSameAs(opened);
        var atOnce = Stream () => opened;
        HtmlSource.FromStream(atOnce).Should().Be(HtmlSource.FromStream(atOnce));
        HtmlSource.FromStream(() => opened, Encoding.Latin1).Encoding.Should().BeSameAs(Encoding.Latin1);
        HtmlSource.FromStream(open, Encoding.Latin1).Encoding.Should().BeSameAs(Encoding.Latin1);
        HtmlSource.FromText("<p>").Should().Be(HtmlSource.FromText("<p>"));

        var sections = HtmlSource.FromSections("<title>Ledger</title>", ["<p>1", "<p>2"]);

        sections.Head.Should().Be("<title>Ledger</title>");
        (await sections.Sections.ToListAsync(TestContext.Current.CancellationToken)).Should().Equal("<p>1", "<p>2");
        HtmlSource.FromSections(string.Empty, sections.Sections).Sections.Should().BeSameAs(sections.Sections);
    }

    [Fact]
    public void A_source_refuses_what_is_none()
    {
        Refuses<ArgumentNullException>(() => HtmlSource.FromText(null!), "html");
        Refuses<ArgumentNullException>(() => HtmlSource.FromFile(null!), "path");
        Refuses<ArgumentException>(() => HtmlSource.FromFile(string.Empty), "path");
        Refuses<ArgumentException>(() => HtmlSource.FromFile("a\0b"), "path");
        Refuses<ArgumentNullException>(() => HtmlSource.FromStream((Func<Stream>)null!), "openStream");
        Refuses<ArgumentNullException>(() => HtmlSource.FromStream((Func<CancellationToken, Task<Stream>>)null!), "openStream");
        Refuses<ArgumentNullException>(() => HtmlSource.FromSections(null!, [string.Empty]), "head");
        Refuses<ArgumentNullException>(() => HtmlSource.FromSections(string.Empty, (IEnumerable<string>)null!), "sections");
        Refuses<ArgumentNullException>(() => HtmlSource.FromSections(string.Empty, (IAsyncEnumerable<string>)null!), "sections");
    }

    [Fact]
    public void A_place_is_a_line_and_a_column_of_something()
    {
        Place.Should().Match<HtmlLocation>(place => place.Source == "invoice.html" && place.Line == 12 && place.Column == 5);
        Place.ToString().Should().Be("invoice.html:12:5");
        Place.Should().Be(new HtmlLocation("invoice.html", 12, 5));
        Refuses<ArgumentException>(() => _ = new HtmlLocation(string.Empty, 1, 1), "source");
        Refuses<ArgumentOutOfRangeException>(() => _ = new HtmlLocation("a", 0, 1), "line");
        Refuses<ArgumentOutOfRangeException>(() => _ = new HtmlLocation("a", 1, 0), "column");
    }

    [Fact]
    public void A_stylesheet_is_a_text_or_a_file()
    {
        HtmlStylesheet.FromText("p {}").Css.Should().Be("p {}");
        HtmlStylesheet.FromFile("a.css").Path.Should().Be("a.css");
        Refuses<ArgumentException>(() => HtmlStylesheet.FromFile("a\0.css"), "path");
        Refuses<ArgumentException>(() => HtmlResourceOptions.CreateBuilder().AllowFolder("a\0"), "path");
        Refuses<ArgumentNullException>(() => HtmlStylesheet.FromText(null!), "css");
        Refuses<ArgumentException>(() => HtmlStylesheet.FromFile(string.Empty), "path");
    }

    [Fact]
    public void A_place_of_resources_holds_what_it_allows()
    {
        var (assembly, resolver) = (typeof(HtmlContractTests).Assembly, Substitute.For<IHtmlResourceResolver>());

        new HtmlFolderPlace("templates").Path.Should().Be("templates");
        new HtmlEmbeddedPlace(assembly, "Templates.").Should().Match<HtmlEmbeddedPlace>(place => place.Assembly == assembly && place.Prefix == "Templates.");
        new HtmlResolverPlace(resolver).Resolver.Should().BeSameAs(resolver);
        Refuses<ArgumentNullException>(() => _ = new HtmlEmbeddedPlace(null!, "a"), "assembly");
        Refuses<ArgumentNullException>(() => _ = new HtmlResolverPlace(null!), "resolver");
    }

    [Fact]
    public void A_request_says_what_is_asked_for_and_where()
    {
        new HtmlResourceRequest((HtmlResourceAddress)"logo.svg", HtmlResourceKind.Image, Place).Should()
            .Match<HtmlResourceRequest>(request => request.Address == "logo.svg" && request.Kind == HtmlResourceKind.Image && request.Location == Place);
        Refuses<ArgumentException>(() => _ = new HtmlResourceRequest(default(HtmlResourceAddress), HtmlResourceKind.Image, Place), "address");
        Refuses<ArgumentNullException>(() => _ = new HtmlResourceRequest((HtmlResourceAddress)"a", HtmlResourceKind.Image, null!), "location");
        Refuses<ArgumentOutOfRangeException>(() => _ = new HtmlResourceRequest((HtmlResourceAddress)"a", (HtmlResourceKind)9, Place), "kind");
    }

    [Fact]
    public void A_resolver_answers_with_the_resource_or_with_why_there_is_none()
    {
        NameOf(HtmlResourceContent.FromBytes("a"u8.ToArray())).Should().Be("content");
        NameOf(new HtmlResourceRefused("not ours")).Should().Be("refused: not ours");
        NameOf(new HtmlResourceMissing()).Should().Be("missing");
        NameOf(new HtmlResourceFailed("timed out")).Should().Be("failed: timed out");
        NameOf(default).Should().Be("nothing");
        Refuses<ArgumentException>(() => _ = new HtmlResourceRefused(string.Empty), "reason");
        Refuses<ArgumentException>(() => _ = new HtmlResourceFailed(string.Empty), "reason");

        static string NameOf(HtmlResourceAnswer answer) => answer switch
        {
            HtmlResourceContent => "content",
            HtmlResourceRefused refused => $"refused: {refused.Reason}",
            HtmlResourceMissing => "missing",
            HtmlResourceFailed failed => $"failed: {failed.Reason}",
            null => "nothing",
        };
    }

    [Fact]
    public void A_resource_is_a_stream_or_bytes_and_says_what_it_is_where_it_knows()
    {
        using var stream = new MemoryStream([1]);
        var content = new HtmlResourceContent(stream, (PdfMediaType)"image/png");
        using var written = new AsyncOnlyWriteStream();

        content.Stream.Should().BeSameAs(stream);
        content.MediaType.Should().Be((PdfMediaType)"image/png");
        HtmlResourceContent.FromBytes("abc"u8.ToArray()).Should().Match<HtmlResourceContent>(given => given.Stream.Length == 3 && given.MediaType == null);
        Refuses<ArgumentNullException>(() => _ = new HtmlResourceContent(null!), "stream");
        Refuses<ArgumentException>(() => _ = new HtmlResourceContent(written), "stream");
        Refuses<ArgumentException>(() => _ = new HtmlResourceContent(stream, default(PdfMediaType)), "mediaType");
    }

    [Fact]
    public void What_became_of_a_resource_is_said_of_its_request()
    {
        var request = new HtmlResourceRequest((HtmlResourceAddress)"logo.svg", HtmlResourceKind.Image, Place);
        var use = new HtmlResourceUse(request, new HtmlResourceLoaded(12, (PdfMediaType)"image/svg+xml"));

        use.Request.Should().BeSameAs(request);
        (use.Outcome is HtmlResourceLoaded { Length: 12, MediaType.Value: "image/svg+xml" }).Should().BeTrue();
        (new HtmlResourceUse(request, new HtmlResourceMissing()).Outcome is HtmlResourceMissing).Should().BeTrue();
        Refuses<ArgumentNullException>(() => _ = new HtmlResourceUse(null!, new HtmlResourceMissing()), "request");
        Refuses<ArgumentException>(() => _ = new HtmlResourceUse(request, default), "outcome");
        Refuses<ArgumentOutOfRangeException>(() => _ = new HtmlResourceLoaded(-1), "length");
        Refuses<ArgumentException>(() => _ = new HtmlResourceLoaded(1, default(PdfMediaType)), "mediaType");
    }

    [Fact]
    public void What_became_of_a_resource_reads_as_a_sentence()
    {
        var request = new HtmlResourceRequest((HtmlResourceAddress)"logo.svg", HtmlResourceKind.Image, Place);

        TextOf(new HtmlResourceLoaded(1200)).Should().Be("logo.svg, asked for at invoice.html:12:5: 1200 bytes read");
        TextOf(new HtmlResourceRefused("not ours")).Should().EndWith(": refused: not ours");
        TextOf(new HtmlResourceMissing()).Should().EndWith(": found nowhere");
        TextOf(new HtmlResourceFailed("timed out")).Should().EndWith(": failed: timed out");

        string TextOf(HtmlResourceOutcome outcome) => new HtmlResourceUse(request, outcome).ToString();
    }

    [Fact]
    public void A_source_or_a_stylesheet_written_in_a_log_says_nothing_of_what_it_holds()
    {
        HtmlSource.FromText("<p>Ms. Doe").ToString().Should().Be("HTML text of 10 characters");
        HtmlSource.FromSections("<title>Ms. Doe</title>", ["Ms. Doe"]).ToString().Should().Be("HTML sections");
        HtmlStylesheet.FromText("p {}").ToString().Should().Be("CSS text of 4 characters");
    }

    [Fact]
    public void The_options_are_by_default_what_their_documentation_says()
    {
        PdfRenderOptions.Default.Should().Match<PdfRenderOptions>(options => options.PageSize == PdfPageSize.A4 && options.Margins == new PdfPageMargins(56.693)
            && options.Resolution == (PdfResolution)300 && options.FindingCapacity == 1000 && !options.ThrowOnLimit && options.Stylesheets.Count == 0
            && options.Resources.Places.Count == 0 && options.Generation == PdfGenerationOptions.Default && options.Limits == PdfRenderLimits.Default);
        PdfRenderLimits.Default.Should().Match<PdfRenderLimits>(limits => limits.MaxDocumentLength == 33_554_432 && limits.MaxNodes == 1_000_000
            && limits.MaxBoxDepth == 512 && limits.MaxPages == 100_000 && limits.MaxLayoutPasses == 4 && limits.MaxTableColumns == 10_000 && limits.MaxSelectorDepth == 32 && limits.MaxTotalStylesheetLength == 8_388_608 && limits.MaxImportDepth == 8);
    }

    [Fact]
    public void Unbounded_takes_every_guard_to_the_most_there_is()
    {
        var limits = typeof(PdfRenderLimits).GetProperties().Where(property => property.PropertyType == typeof(int)).ToArray();

        limits.Should().HaveCountGreaterThan(3).And.OnlyContain(property => (int)property.GetValue(PdfRenderLimits.Unbounded)! == int.MaxValue);
    }

    [Fact]
    public void A_list_given_is_copied()
    {
        var use = new HtmlResourceUse(new HtmlResourceRequest((HtmlResourceAddress)"a", HtmlResourceKind.Font, Place), new HtmlResourceMissing());
        HtmlResourcePlace[] places = [new HtmlFolderPlace("a")];
        HtmlStylesheet[] stylesheets = [HtmlStylesheet.FromText("a")];
        PdfRenderFinding[] findings = [new(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitPages, "a")];
        HtmlResourceUse[] uses = [use];
        var options = new PdfRenderOptions { Resources = new HtmlResourceOptions { Places = places }, Stylesheets = stylesheets };
        var result = new PdfRenderResult(1, 1, uses, new PdfRenderReport(findings));

        Array.Clear(places);
        Array.Clear(stylesheets);
        Array.Clear(findings);
        Array.Clear(uses);

        options.Resources.Places.Should().Equal(new HtmlFolderPlace("a"));
        options.Stylesheets.Should().Equal(HtmlStylesheet.FromText("a"));
        result.Report.Findings.Should().ContainSingle().Which.Should().NotBeNull();
        result.Resources.Should().Equal(use);
    }

    [Fact]
    public void Margins_are_the_same_on_each_side_or_each_its_own()
    {
        new PdfPageMargins(12).Should().Be(new PdfPageMargins(12, 12, 12, 12));
        new PdfPageMargins(1, 2, 3, 4).Should().Match<PdfPageMargins>(margins => margins.Top == 1 && margins.Right == 2 && margins.Bottom == 3 && margins.Left == 4);
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfPageMargins(-1), "margin");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfPageMargins(-1, 0, 0, 0), "top");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfPageMargins(0, double.NaN, 0, 0), "right");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfPageMargins(0, 0, double.PositiveInfinity, 0), "bottom");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfPageMargins(0, 0, 0, -1), "left");
    }

    [Fact]
    public void A_finding_says_what_was_found_where_and_how_many_times()
    {
        var finding = new PdfRenderFinding(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitPages, "Too many.", Place, 3);

        finding.Should().Match<PdfRenderFinding>(found => found.Severity == PdfDiagnosticSeverity.Warning && found.Code == PdfDiagnosticCode.LimitPages
            && found.Message == "Too many." && found.Location == Place && found.Count == 3);
        finding.ToString().Should().Be("Warning limit.pages at invoice.html:12:5: Too many. (3 times)");
        new PdfRenderFinding(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitPages, "Too many.").ToString().Should().Be("Warning limit.pages: Too many.");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfRenderFinding((PdfDiagnosticSeverity)9, PdfDiagnosticCode.LimitPages, "a"), "severity");
        Refuses<ArgumentException>(() => _ = new PdfRenderFinding(PdfDiagnosticSeverity.Warning, default, "a"), "code");
        Refuses<ArgumentException>(() => _ = new PdfRenderFinding(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitPages, string.Empty), "message");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfRenderFinding(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitPages, "a", count: 0), "count");
    }

    [Fact]
    public void A_report_counts_what_it_holds_and_says_it_as_json()
    {
        var report = new PdfRenderReport(
            [
                new PdfRenderFinding(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.HtmlScriptIgnored, "Not run.", Place, 3),
                new PdfRenderFinding(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.HtmlScriptIgnored, "Not run.", new HtmlLocation("a", 1, 1)),
                new PdfRenderFinding(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitPages, "Too many."),
            ],
            suppressedCount: 2);

        report.Count(PdfDiagnosticCode.HtmlScriptIgnored).Should().Be(4);
        report.Contains(PdfDiagnosticCode.LimitPages).Should().BeTrue();
        report.Contains(PdfDiagnosticCode.LimitObject).Should().BeFalse();
        report.IsEmpty.Should().BeFalse();
        report.ToJson().Should().Be(
            """{"findings":[{"severity":"information","code":"html.script-ignored","source":"invoice.html","line":12,"column":5,"count":3,"message":"Not run."},"""
            + """{"severity":"information","code":"html.script-ignored","source":"a","line":1,"column":1,"count":1,"message":"Not run."},"""
            + """{"severity":"warning","code":"limit.pages","count":1,"message":"Too many."}],"suppressed":2}""");
        new PdfRenderReport([new PdfRenderFinding(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitPages, "a\uD800b")]).ToJson().Should().Contain("""a\uFFFDb""");
        PdfRenderReport.Empty.IsEmpty.Should().BeTrue();
        new PdfRenderReport([], 1).IsEmpty.Should().BeFalse();
        Refuses<ArgumentNullException>(() => _ = new PdfRenderReport(null!), "findings");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderReport([null!]), "findings");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfRenderReport([], -1), "suppressedCount");
        Refuses<ArgumentNullException>(() => report.WriteTo(null!), "writer");
    }

    [Theory]
    [InlineData(PdfDiagnosticSeverity.Information, "information")]
    [InlineData(PdfDiagnosticSeverity.Repair, "repair")]
    [InlineData(PdfDiagnosticSeverity.Warning, "warning")]
    [InlineData(PdfDiagnosticSeverity.ConformanceLoss, "conformanceLoss")]
    public void The_severity_of_a_finding_is_named_in_json(PdfDiagnosticSeverity severity, string name)
    {
        using var json = JsonDocument.Parse(new PdfRenderReport([new PdfRenderFinding(severity, PdfDiagnosticCode.LimitPages, "a")]).ToJson());

        json.RootElement.GetProperty("findings")[0].GetProperty("severity").GetString().Should().Be(name);
    }

    [Fact]
    public void A_result_holds_what_a_render_made()
    {
        var use = new HtmlResourceUse(new HtmlResourceRequest((HtmlResourceAddress)"a", HtmlResourceKind.Font, Place), new HtmlResourceMissing());
        var result = new PdfRenderResult(3, 2, [use], PdfRenderReport.Empty);

        result.Should().Match<PdfRenderResult>(made => made.PageCount == 3 && made.LayoutPasses == 2 && made.Report == PdfRenderReport.Empty);
        result.Resources.Should().Equal(use);
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfRenderResult(0, 1, [], PdfRenderReport.Empty), "pageCount");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfRenderResult(1, 0, [], PdfRenderReport.Empty), "layoutPasses");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderResult(1, 1, null!, PdfRenderReport.Empty), "resources");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderResult(1, 1, [null!], PdfRenderReport.Empty), "resources");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderResult(1, 1, [], null!), "report");
    }

    private static void Refuses<TException>(Action call, string parameter)
        where TException : ArgumentException =>
        call.Should().ThrowExactly<TException>().WithParameterName(parameter);
}
