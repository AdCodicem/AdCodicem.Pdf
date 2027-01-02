using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>What a render loads, from where, what it says of it, and what it refuses.</summary>
public sealed class ResourceLoadingTests : IDisposable
{
    private readonly TemplateFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task Nothing_is_loaded_where_nothing_is_allowed()
    {
        var rendered = await Rendered.Of("<p>a\n<link rel=stylesheet href=site.css>\n<link rel=stylesheet href='https://example.com/a.css'>");

        rendered.Lines().Should().Equal("a");
        rendered.Result.Resources.Select(use => (use.Request.Address.Value, use.Outcome.Value is HtmlResourceRefused)).Should().Equal(("site.css", true), ("https://example.com/a.css", true));
        rendered.Result.Report.Findings.Select(finding => finding.ToString()).Should().Equal(
            "Warning resource.refused at document:2:1: The resource site.css is refused: No place is allowed to load resources from.",
            "Warning resource.refused at document:3:1: The resource https://example.com/a.css is refused: No place allowed answers for the scheme https.");
    }

    [Fact]
    public async Task A_resource_of_a_folder_allowed_comes()
    {
        var rendered = await Rendered.Of("<link rel=stylesheet href=site.css>", AllowFolder);

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        var use = rendered.Result.Resources.Should().ContainSingle().Subject;
        use.Request.Should().Be(new HtmlResourceRequest((HtmlResourceAddress)"site.css", HtmlResourceKind.Stylesheet, new HtmlLocation("document", 1, 1)));
        use.Outcome.Value.Should().Be(new HtmlResourceLoaded(16));
    }

    [Theory]
    [InlineData("templates/../secret.css")]
    [InlineData("secret.css")]
    public async Task A_file_outside_every_folder_is_refused(string name)
    {
        var rendered = await Rendered.Of($"<link rel=stylesheet href='{_folder.AddressOf("templates")[..^"templates".Length]}{name}'>", AllowFolder);

        Single(rendered, PdfDiagnosticCode.ResourceRefused, "*secret.css is refused: It is a file outside every folder allowed.");
    }

    [Fact]
    public async Task A_resource_in_none_of_the_places_is_reported_at_each_place_that_names_it_and_listed_once()
    {
        var rendered = await Rendered.Of("<link rel=stylesheet href=gone.css>\n<link rel=stylesheet href='./gone.css'>", AllowFolder);

        rendered.Result.Resources.Should().ContainSingle().Which.Outcome.Value.Should().BeOfType<HtmlResourceMissing>();
        rendered.Result.Report.Findings.Select(finding => (finding.Code, finding.Location!.Line)).Should()
            .Equal((PdfDiagnosticCode.ResourceNotFound, 1), (PdfDiagnosticCode.ResourceNotFound, 2));
    }

    [Theory]
    [InlineData("<link rel='Alternate StyleSheet' href=site.css>", true)]
    [InlineData("<link rel=stylesheet type=' Text/CSS' href=site.css>", true)]
    [InlineData("<link rel=stylesheet type='text/css; charset=utf-8' href=site.css>", true)]
    [InlineData("<link rel=stylesheet type='' href=site.css>", true)]
    [InlineData("<div><div></div><p><link rel=stylesheet href=site.css></div>", true)]
    [InlineData("<link rel='alternate stylesheet' title=b href=site.css>", false)]
    [InlineData("<link rel=stylesheet disabled href=site.css>", false)]
    [InlineData("<link rel=stylesheet type=text/less href=site.css>", false)]
    [InlineData("<link rel=stylesheet href=''>", false)]
    [InlineData("<link rel=stylesheet>", false)]
    [InlineData("<link rel=icon href=site.css>", false)]
    [InlineData("<link href=site.css>", false)]
    [InlineData("<svg><link rel=stylesheet href=site.css /></svg>", false)]
    public async Task A_link_is_followed_where_it_is_to_a_stylesheet_that_applies(string html, bool isAsked)
    {
        var rendered = await Rendered.Of(html, AllowFolder);

        rendered.Result.Resources.Should().HaveCount(isAsked ? 1 : 0);
        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData("<base href='v2/'>", "v2/a.css")]
    [InlineData("<base href='v2/page.html'>", "v2/a.css")]
    [InlineData("<base href='v2'>", "a.css")]
    [InlineData("<base target=_top><base href='v2/'><base href='v3/'>", "v2/a.css")]
    [InlineData("<base href='https://example.com/v2/'>", "https://example.com/v2/a.css")]
    [InlineData("<base href='data:text/css,a'>", "a.css")]
    [InlineData("<svg><desc><p></p></desc><foreignObject><base href='v2/'></foreignObject></svg>", "v2/a.css")]
    [InlineData("<svg><base href='v2/'/><link rel=stylesheet href=b.css /></svg>", "a.css")]
    [InlineData("<base href='javascript:a'>", "a.css")]
    [InlineData("<base href='https://'>", "a.css")]
    [InlineData("", "a.css")]
    public async Task Addresses_are_relative_to_the_base_of_the_document(string html, string expected)
    {
        foreach (var source in new HtmlSource[]
        {
            HtmlSource.FromText($"<link rel=stylesheet href=a.css>{html}"),
            HtmlSource.FromSections(html, ["<base href='ignored/'><link rel=stylesheet href=a.css>"]),
        })
        {
            var rendered = await Rendered.Of(source);

            rendered.Result.Resources.Should().ContainSingle().Which.Request.Address.Value.Should().Be(expected);
        }
    }

    [Fact]
    public async Task The_places_are_asked_in_their_order_until_one_has_it()
    {
        var first = Substitute.For<IHtmlResourceResolver>();
        var second = Substitute.For<IHtmlResourceResolver>();
        Answers(first, new HtmlResourceMissing());
        Answers(second, HtmlResourceContent.FromBytes("p{}"u8.ToArray(), (PdfMediaType)"text/css"));

        var rendered = await Rendered.Of(
            "<link rel=stylesheet href=gone.css><link rel=stylesheet href=site.css>",
            options => options.LoadResources(resources => resources.AskResolver(first).AllowFolder(_folder.Allowed).AskResolver(second)));

        rendered.Result.Resources.Select(use => use.Outcome.Value).Should().Equal(new HtmlResourceLoaded(3, (PdfMediaType)"text/css"), new HtmlResourceLoaded(16));
        first.ReceivedCalls().Should().HaveCount(2);
        second.ReceivedCalls().Should().ContainSingle();
    }

    public static TheoryData<HtmlResourceAnswer, PdfDiagnosticCode, string> Answered() => new()
    {
        { new HtmlResourceRefused("Not yours."), PdfDiagnosticCode.ResourceRefused, "*site.css is refused: Not yours." },
        { new HtmlResourceFailed("The store is down."), PdfDiagnosticCode.ResourceFailed, "*site.css could not be loaded: The store is down." },
        { default, PdfDiagnosticCode.ResourceFailed, "*site.css could not be loaded: The application's resolver gave no answer." },
        { new HtmlResourceContent(new BrokenStream(new InvalidDataException("/srv/store"))), PdfDiagnosticCode.ResourceFailed, "*site.css could not be loaded: It could not be read to its end." },
        { new HtmlResourceContent(new BrokenStream(new IOException("/srv/store"))), PdfDiagnosticCode.ResourceFailed, "*site.css could not be loaded: It could not be read to its end." },
    };

    [Theory]
    [MemberData(nameof(Answered))]
    public async Task A_place_that_refuses_or_fails_ends_the_search(HtmlResourceAnswer answer, PdfDiagnosticCode code, string message)
    {
        var resolver = Substitute.For<IHtmlResourceResolver>();
        Answers(resolver, answer);

        var rendered = await Rendered.Of(
            "<link rel=stylesheet href=site.css>",
            options => options.LoadResources(resources => resources.AskResolver(resolver).AllowFolder(_folder.Allowed)));

        Single(rendered, code, message);
    }

    [Fact]
    public async Task An_exception_of_a_resolver_ends_the_render()
    {
        var rendering = async () => await Rendered.Of("<link rel=stylesheet href=site.css>", options => options.LoadResources(resources => resources.AskResolver(new ThrowingResolver())));

        await rendering.Should().ThrowExactlyAsync<InvalidOperationException>().WithMessage("mine");
    }

    /// <summary>Relative to <c>css/</c>, the first is too long, and is kept as it is written: as the second resolves.</summary>
    [Fact]
    public async Task An_address_refused_says_nothing_of_one_that_is_written_as_it_is()
    {
        var name = new string('a', 8189);

        var rendered = await Rendered.Of($"<base href='css/'><link rel=stylesheet href={name}><link rel=stylesheet href=/{name}>", AllowFolder);

        rendered.Result.Report.Findings.Select(finding => finding.Code).Should().Equal(PdfDiagnosticCode.ResourceRefused, PdfDiagnosticCode.ResourceNotFound);
    }

    [Fact]
    public async Task A_document_is_cancelled_between_two_resources()
    {
        using var cancellation = new CancellationTokenSource();
        var resolver = Substitute.For<IHtmlResourceResolver>();
        resolver.ResolveAsync(Arg.Any<HtmlResourceRequest>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            cancellation.Cancel();
            return new HtmlResourceMissing();
        });
        var renderer = new PdfRenderer(options => options.LoadResources(resources => resources.AskResolver(resolver)));

        var rendering = async () => await renderer.RenderAsync(HtmlSource.FromText("<link rel=stylesheet href=a><link rel=stylesheet href=b>"), Stream.Null, cancellationToken: cancellation.Token);

        await rendering.Should().ThrowAsync<OperationCanceledException>();
        resolver.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task A_resolver_and_its_stream_are_given_the_token_of_the_render()
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new WatchedStream(20_000);
        var resolver = Substitute.For<IHtmlResourceResolver>();
        Answers(resolver, new HtmlResourceContent(stream));
        var renderer = new PdfRenderer(options => options.LoadResources(resources => resources.AskResolver(resolver)));

        await renderer.RenderAsync(HtmlSource.FromText("<link rel=stylesheet href=a>"), Stream.Null, cancellationToken: cancellation.Token);

        await resolver.Received(1).ResolveAsync(Arg.Any<HtmlResourceRequest>(), cancellation.Token);
        stream.Tokens.Should().HaveCountGreaterThan(1).And.OnlyContain(token => token == cancellation.Token);
    }

    [Theory]
    [InlineData("javascript:a", true)]
    [InlineData("data:text/css,a", true)]
    [InlineData("https://", true)]
    [InlineData("//server/", false)]
    public async Task A_base_that_no_browser_takes_is_as_none_and_one_refused_is_not(string address, bool isAsNone)
    {
        var rendered = await Rendered.Of($"<base href='{address}'><link rel=stylesheet href=site.css>", AllowFolder);

        rendered.Result.Resources.Count(use => use.Outcome.Value is HtmlResourceLoaded).Should().Be(isAsNone ? 1 : 0);
        rendered.Result.Report.Contains(PdfDiagnosticCode.ResourceRefused).Should().Be(!isAsNone);
    }

    [Fact]
    public async Task A_resource_is_asked_for_once_for_each_thing_it_is_for()
    {
        var (loader, resolver) = LoaderThatAsks();

        foreach (var kind in Enum.GetValues<HtmlResourceKind>())
        {
            await LoadAsync(loader, "a", ResourceAddress.Root, kind);
            await LoadAsync(loader, "a", ResourceAddress.Root, kind);
        }

        resolver.ReceivedCalls().Should().HaveCount(Enum.GetValues<HtmlResourceKind>().Length);
    }

    [Fact]
    public async Task A_text_that_is_no_address_under_one_is_asked_for_where_it_is_one()
    {
        var (loader, resolver) = LoaderThatAsks();

        await LoadAsync(loader, "a|/b", AddressResolver.ResolveBase("https://example.com/", ResourceAddress.Root), HtmlResourceKind.Stylesheet);
        await LoadAsync(loader, "a|/b", ResourceAddress.Root, HtmlResourceKind.Stylesheet);

        resolver.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task A_resource_too_long_for_both_limits_is_past_its_own()
    {
        var rendered = await Rendered.Of(
            "<link rel=stylesheet href=a>",
            options => options.LoadResources(resources => resources.AskResolver(new FixedResolver(4, true))).Limit(limits => limits.CapResourceLength(3).CapTotalResourceLength(3)));

        rendered.Result.Report.Findings.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitResourceLength);
    }

    [Fact]
    public async Task A_text_that_is_no_address_is_refused()
    {
        Single(await Rendered.Of("<link rel=stylesheet href='https://'>"), PdfDiagnosticCode.ResourceRefused, "The resource https:// is refused: It is no address.");
    }

    [Fact]
    public async Task A_resolver_is_never_asked_for_what_hides_where_it_leads()
    {
        var resolver = Substitute.For<IHtmlResourceResolver>();

        var rendered = await Rendered.Of("<link rel=stylesheet href='%2e%2e/a.css'>", options => options.LoadResources(resources => resources.AskResolver(resolver)));

        Single(rendered, PdfDiagnosticCode.ResourceRefused, "*%2e%2e/a.css is refused: A step of its path is empty, encoded*");
        resolver.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task The_stream_of_a_resource_is_closed_whatever_becomes_of_it()
    {
        var (read, tooLong) = (new MemoryStream(new byte[3]), new MemoryStream(new byte[4]));
        var resolver = Substitute.For<IHtmlResourceResolver>();
        resolver.ResolveAsync(Arg.Any<HtmlResourceRequest>(), Arg.Any<CancellationToken>()).Returns(new HtmlResourceContent(read), new HtmlResourceContent(tooLong));

        await Rendered.Of(
            "<link rel=stylesheet href=a><link rel=stylesheet href=b>",
            options => options.LoadResources(resources => resources.AskResolver(resolver)).Limit(limits => limits.CapResourceLength(3)));

        read.CanRead.Should().BeFalse();
        tooLong.CanRead.Should().BeFalse();
    }

    [Theory]
    [InlineData("site.css", "AdCodicem.Pdf.Html.Tests.Templates.")]
    [InlineData("Templates/2-my theme.v1/_/images/my-site%201.css", "AdCodicem.Pdf.Html.Tests.")]
    [InlineData("Templates/-/a._/site.css", "AdCodicem.Pdf.Html.Tests.")]
    public async Task A_resource_embedded_is_found_by_the_name_the_build_gives_it(string address, string prefix)
    {
        var rendered = await Rendered.Of($"<link rel=stylesheet href='{address}'>", options => options.LoadResources(resources => resources.AllowEmbedded(GetType().Assembly, prefix)));

        rendered.Result.Resources.Should().ContainSingle().Which.Outcome.Value.Should().BeOfType<HtmlResourceLoaded>();
    }

    [Fact]
    public async Task An_assembly_has_no_say_on_an_absolute_address_nor_past_its_prefix()
    {
        static void Configure(PdfRenderOptionsBuilder options) => options.LoadResources(resources => resources.AllowEmbedded(typeof(ResourceLoadingTests).Assembly, "AdCodicem.Pdf.Html.Tests.Templates.2"));

        Single(await Rendered.Of("<link rel=stylesheet href='site.css'>", Configure), PdfDiagnosticCode.ResourceNotFound, "*");
        Single(await Rendered.Of("<link rel=stylesheet href='file:///site.css'>", Configure), PdfDiagnosticCode.ResourceRefused, "*outside every folder*");
    }

    [Fact]
    public async Task What_a_data_address_holds_is_always_there_and_counts_in_nothing()
    {
        var rendered = await Rendered.Of(
            string.Concat(Enumerable.Repeat("<link rel=stylesheet href='data:text/css,p{}'>", 3)),
            options => options.Limit(limits => limits.CapResourceCount(1).CapResourceLength(1).CapTotalResourceLength(1)).ThrowOnLimit());

        rendered.Result.Resources.Should().BeEmpty();
        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task A_data_address_that_holds_nothing_is_reported_and_quoted_cut()
    {
        var rendered = await Rendered.Of($"<link rel=stylesheet href='data:text/css;base64,é{new string('*', 1000)}'>");

        rendered.Result.Resources.Should().BeEmpty();
        rendered.Result.Report.Findings.Should().ContainSingle().Which.Message.Should()
            .Be($"The resource data:text/css;base64,%C3%A9{new string('*', 105)}... could not be loaded: It is no data: address that can be decoded.");
    }

    [Fact]
    public async Task An_address_is_not_cut_in_the_middle_of_a_character()
    {
        var rendered = await Rendered.Of($"<link rel=stylesheet href='{new string('a', 126)}\U0001F600'>");

        rendered.Result.Report.Findings.Should().ContainSingle().Which.Message.Should().StartWith($"The resource {new string('a', 126)}... is refused");
    }

    [Fact]
    public async Task Resources_past_the_most_allowed_are_not_asked_for()
    {
        var resolver = Substitute.For<IHtmlResourceResolver>();
        Answers(resolver, new HtmlResourceMissing());
        const string Html = "<link rel=stylesheet href=a>\n<link rel=stylesheet href=b>\n<link rel=stylesheet href=a>\n<link rel=stylesheet href=c>\n<link rel=stylesheet href=d>";
        void Configure(PdfRenderOptionsBuilder options, int count) => options.LoadResources(resources => resources.AskResolver(resolver)).Limit(limits => limits.CapResourceCount(count));

        var all = await Rendered.Of(Html, options => Configure(options, 4));
        var cut = await Rendered.Of(Html, options => Configure(options, 2));
        var thrown = async () => await Rendered.Of(Html, options => { Configure(options, 3); options.ThrowOnLimit(); });

        all.Result.Report.Contains(PdfDiagnosticCode.LimitResourceCount).Should().BeFalse();
        cut.Result.Resources.Should().HaveCount(2);
        var finding = cut.Result.Report.Findings.Single(finding => finding.Code == PdfDiagnosticCode.LimitResourceCount);
        finding.Message.Should().Match("*more than 2 resources*PdfRenderLimits.MaxResourceCount *");
        finding.Location!.Line.Should().Be(4);
        finding.Count.Should().Be(1);
        (await thrown.Should().ThrowExactlyAsync<PdfLimitExceededException>()).Which.LimitName.Should().Be("MaxResourceCount");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_resource_longer_than_allowed_is_left_out(bool saysItsLength)
    {
        void Configure(PdfRenderOptionsBuilder options, int length) => options
            .LoadResources(resources => resources.AskResolver(new FixedResolver(40_000, saysItsLength))).Limit(limits => limits.CapResourceLength(length));

        var whole = await Rendered.Of("<link rel=stylesheet href=a>", options => { Configure(options, 40_000); options.ThrowOnLimit(); });
        var left = await Rendered.Of("<link rel=stylesheet href=a>\n<link rel=stylesheet href=a>", options => Configure(options, 39_999));
        var thrown = async () => await Rendered.Of("<link rel=stylesheet href=a>", options => { Configure(options, 39_999); options.ThrowOnLimit(); });

        whole.Result.Resources.Should().ContainSingle().Which.Outcome.Value.Should().Be(new HtmlResourceLoaded(40_000));
        Single(left, PdfDiagnosticCode.LimitResourceLength, "The resource a is longer than 39999 bytes: it is left out. PdfRenderLimits.MaxResourceLength sets the limit.");
        left.Result.Resources.Single().Outcome.Value.Should().BeOfType<HtmlResourceRefused>().Which.Reason.Should().Be("It is longer than PdfRenderLimits.MaxResourceLength.");
        (await thrown.Should().ThrowExactlyAsync<PdfLimitExceededException>()).Which.Should().Match<PdfLimitExceededException>(limit => limit.LimitName == "MaxResourceLength" && limit.Limit == 39_999);
    }

    [Fact]
    public async Task Resources_longer_together_than_allowed_are_left_out_and_a_shorter_one_may_follow()
    {
        var resolver = Substitute.For<IHtmlResourceResolver>();
        resolver.ResolveAsync(Arg.Any<HtmlResourceRequest>(), Arg.Any<CancellationToken>()).Returns(
            _ => HtmlResourceContent.FromBytes("      "u8.ToArray()),
            _ => HtmlResourceContent.FromBytes("     "u8.ToArray()),
            _ => HtmlResourceContent.FromBytes("    "u8.ToArray()),
            _ => HtmlResourceContent.FromBytes(" "u8.ToArray()));

        var rendered = await Rendered.Of(
            "<link rel=stylesheet href=a>\n<link rel=stylesheet href=b>\n<link rel=stylesheet href=c>\n<link rel=stylesheet href=d>",
            options => options.LoadResources(resources => resources.AskResolver(resolver)).Limit(limits => limits.CapTotalResourceLength(10)));

        rendered.Result.Resources.Select(use => use.Outcome.Value is HtmlResourceLoaded).Should().Equal(true, false, true, false);
        rendered.Result.Report.Findings.Select(finding => (finding.Code, finding.Location!.Line)).Should()
            .Equal((PdfDiagnosticCode.LimitResourceTotalLength, 2), (PdfDiagnosticCode.LimitResourceTotalLength, 4));
        rendered.Result.Report.Findings[0].Message.Should().Match("The resource b takes the resources of the document past 10 bytes*PdfRenderLimits.MaxTotalResourceLength *");
    }

    /// <summary>A resolver whose streams do not say their length would have as much read as it has streams.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_was_read_of_a_resource_that_is_left_out_or_fails_counts_in_the_total(bool fails)
    {
        var streams = Enumerable.Range(0, 4).Select(_ => fails ? (Stream)new CutStream(6) : new WatchedStream(100)).ToArray();
        var next = 0;
        var resolver = Substitute.For<IHtmlResourceResolver>();
        resolver.ResolveAsync(Arg.Any<HtmlResourceRequest>(), Arg.Any<CancellationToken>()).Returns(_ => new HtmlResourceContent(streams[next++]));

        var rendered = await Rendered.Of(
            "<link rel=stylesheet href=a>\n<link rel=stylesheet href=b>\n<link rel=stylesheet href=c>\n<link rel=stylesheet href=d>",
            options => options.LoadResources(resources => resources.AskResolver(resolver)).Limit(limits => limits.CapResourceLength(6).CapTotalResourceLength(10)));

        var own = fails ? PdfDiagnosticCode.ResourceFailed : PdfDiagnosticCode.LimitResourceLength;
        rendered.Result.Report.Findings.Select(finding => finding.Code).Should()
            .Equal(own, PdfDiagnosticCode.LimitResourceTotalLength, PdfDiagnosticCode.LimitResourceTotalLength, PdfDiagnosticCode.LimitResourceTotalLength);
        next.Should().Be(4);
    }

    [Fact]
    public async Task A_stream_that_lies_about_its_length_is_read_to_its_end()
    {
        foreach (var said in new[] { 0L, 3, 100_000 })
        {
            var resolver = Substitute.For<IHtmlResourceResolver>();
            Answers(resolver, new HtmlResourceContent(new LyingStream(new byte[50_000], said)));

            var rendered = await Rendered.Of("<link rel=stylesheet href=a>", options => options.LoadResources(resources => resources.AskResolver(resolver)));

            rendered.Result.Resources.Should().ContainSingle().Which.Outcome.Value.Should().Be(new HtmlResourceLoaded(50_000));
        }
    }

    [Fact]
    public async Task An_empty_address_asks_for_nothing()
    {
        var (loader, resolver) = LoaderThatAsks();

        await LoadAsync(loader, string.Empty, ResourceAddress.Root, HtmlResourceKind.Stylesheet);

        loader.Uses.Should().BeEmpty();
        resolver.ReceivedCalls().Should().BeEmpty();
    }

    private static void Answers(IHtmlResourceResolver resolver, HtmlResourceAnswer answer) =>
        resolver.ResolveAsync(Arg.Any<HtmlResourceRequest>(), Arg.Any<CancellationToken>()).Returns(answer);

    private static (ResourceLoader Loader, IHtmlResourceResolver Resolver) LoaderThatAsks()
    {
        var resolver = Substitute.For<IHtmlResourceResolver>();
        Answers(resolver, new HtmlResourceMissing());
        var options = PdfRenderOptions.CreateBuilder().LoadResources(resources => resources.AskResolver(resolver)).Build();
        var findings = new RenderFindings(100);
        return (new ResourceLoader(options.Resources, new LimitGuard(options, findings), findings), resolver);
    }

    private static async Task LoadAsync(ResourceLoader loader, string text, ResourceAddress from, HtmlResourceKind kind) =>
        await loader.LoadAsync(text, from, kind, new HtmlLocation("document", 1, 1), TestContext.Current.CancellationToken);

    private static void Single(Rendered rendered, PdfDiagnosticCode code, string message)
    {
        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(code);
        finding.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        finding.Message.Should().Match(message);
    }

    private void AllowFolder(PdfRenderOptionsBuilder options) => options.LoadResources(resources => resources.AllowFolder(_folder.Allowed));

    private sealed class ThrowingResolver : IHtmlResourceResolver
    {
        public ValueTask<HtmlResourceAnswer> ResolveAsync(HtmlResourceRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("mine");
    }

    private sealed class FixedResolver(int length, bool saysItsLength) : IHtmlResourceResolver
    {
        public ValueTask<HtmlResourceAnswer> ResolveAsync(HtmlResourceRequest request, CancellationToken cancellationToken) =>
            new(new HtmlResourceContent(saysItsLength ? new MemoryStream(new byte[length]) : new LyingStream(new byte[length], -1)));
    }

    /// <summary>A stream that says a length of its own, or, below zero, that it has none to say.</summary>
    private sealed class LyingStream(byte[] bytes, long said) : MemoryStream(bytes)
    {
        public override bool CanSeek => said >= 0;

        public override long Length => said;
    }

    /// <summary>A stream that does not say its length, and keeps the tokens it is read with.</summary>
    private sealed class WatchedStream(int length) : MemoryStream(new byte[length])
    {
        public override bool CanSeek => false;

        public List<CancellationToken> Tokens { get; } = [];

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Tokens.Add(cancellationToken);
            return new(base.Read(buffer.Span));
        }
    }

    /// <summary>A stream that does not say its length, and fails once it has given some bytes.</summary>
    private sealed class CutStream(int length) : MemoryStream(new byte[length])
    {
        public override bool CanSeek => false;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.Read(buffer.Span) is > 0 and var read ? new(read) : throw new IOException();
    }

    private sealed class BrokenStream(Exception exception) : MemoryStream(Encoding.UTF8.GetBytes("p{"))
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw exception;
    }
}
