using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>unpack</c> in-process (M07, slice 13): its text, its JSON, its options and its exit codes.</summary>
public class ToolUnpackTests
{
    private static readonly string Portfolio = Corpus.PathOf("documents/contract/qpdf-portfolio-fr-folders.pdf");

    [Fact]
    public void Unpack_says_what_each_member_became()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "volume.pdf");

        var run = ToolRun.Of("unpack", Portfolio, "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var volume = new PdfReader().Open(output);
        run.Output.Should().StartWith($"Unpacked 6 members into {output}: {volume.Pages.Count} pages, {new FileInfo(output).Length} bytes.\n")
            .And.Contain(": attached, neither a PDF nor an image\n").And.Contain(": attached, an image\n")
            .And.Contain("  portfolio.member-attached: 2\n");
    }

    [Fact]
    public void A_dry_run_shows_the_same_members_and_writes_nothing()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "volume.pdf");

        var dry = ToolRun.Of("unpack", Portfolio, "--dry-run", "-o", output);
        File.Exists(output).Should().BeFalse();
        var run = ToolRun.Of("unpack", Portfolio, "-o", output);

        dry.ExitCode.Should().Be(ToolExitCode.Success, dry.Error);
        dry.Output.Should().StartWith("Would unpack 6 members: ").And.NotContain("portfolio.");
        dry.Output.Split('\n')[1..7].Should().Equal(run.Output.Split('\n')[1..7]);
    }

    [Fact]
    public void A_nested_portfolio_shows_its_members_under_it_as_deep_as_it_nests()
    {
        using var directory = new TempDirectory();
        var nested = PortfolioFile.Pages(100);

        for (var depth = 0; depth < 10; depth++)
        {
            nested = new PortfolioFile().Stored($"level{depth}.pdf", nested).Build();
        }

        var input = ToolRun.WriteFile(directory, nested, "nested.pdf");

        var bounded = ToolRun.Of("unpack", input, "--dry-run");
        var whole = ToolRun.Of("unpack", input, "--dry-run", "--no-limits");
        var json = ToolRun.Of("unpack", input, "--dry-run", "--no-limits", "--json");

        bounded.Output.Should().Contain("  level9.pdf: a portfolio of 1\n    level8.pdf: a portfolio of 1\n").And.Contain("level1.pdf: attached, nested too deep, without --no-limits\n");
        whole.Output.Should().Contain("level0.pdf: 1 page\n");
        using var document = JsonDocument.Parse(json.Output);
        document.RootElement.GetProperty("dryRun").GetBoolean().Should().BeTrue();
        document.RootElement.GetProperty("members")[0].GetProperty("outcome").GetString().Should().Be("portfolio");
        document.RootElement.TryGetProperty("bytesWritten", out _).Should().BeFalse();
    }

    [Fact]
    public void Without_limits_a_portfolio_nested_past_what_the_tool_can_show_stays_attached()
    {
        using var directory = new TempDirectory();
        var nested = PortfolioFile.Pages(100);

        for (var depth = 0; depth < 402; depth++)
        {
            nested = new PortfolioFile().Stored("m.pdf", nested).Build();
        }

        var input = ToolRun.WriteFile(directory, nested, "nested.pdf");

        var run = ToolRun.Of("unpack", input, "-o", Path.Combine(directory.Path, "volume.pdf"), "--no-limits", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Contain("\"reason\": \"tooDeep\"").And.NotContain("Raise PdfUnpackOptions").And.NotContain("Run with --no-limits");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_limits_lifts_the_bounds_of_the_unpacking(bool unbounded)
    {
        PdfUnpackOptions? given = null;
        var application = new ToolApplication([new UnpackCommand(new DocumentOpener(), options =>
        {
            given = options;
            return new PdfUnpacker(options);
        })]);

        (unbounded ? ToolRun.Of(application, "unpack", Portfolio, "--dry-run", "--no-limits") : ToolRun.Of(application, "unpack", Portfolio, "--dry-run")).ExitCode.Should().Be(ToolExitCode.Success);

        var defaults = PdfUnpackOptions.Default;
        given!.MaxNestingDepth.Should().Be(unbounded ? 400 : defaults.MaxNestingDepth);
        given.MaxMembers.Should().Be(unbounded ? int.MaxValue : defaults.MaxMembers);
        given.MaxScratchLength.Should().Be(unbounded ? long.MaxValue : defaults.MaxScratchLength);
        given.AssemblyOptions.ReaderOptions.Limits.Should().Be(unbounded ? PdfReaderLimits.Unbounded : new PdfReaderLimits());
    }

    [Fact]
    public void The_report_names_the_tools_options()
    {
        using var directory = new TempDirectory();
        var nested = PortfolioFile.Pages(100);

        for (var depth = 0; depth < 10; depth++)
        {
            nested = new PortfolioFile().Stored("m.pdf", nested).Build();
        }

        var run = ToolRun.Of("unpack", ToolRun.WriteFile(directory, nested, "nested.pdf"), "-o", Path.Combine(directory.Path, "volume.pdf"), "--json");

        run.Output.Should().Contain("--keep-cover-pages keeps them.").And.Contain("Run with --no-limits to unpack past it, for a file you trust.")
            .And.NotContain("PdfUnpackOptions").And.NotContain("PdfCoverPagePolicy");
    }

    [Theory]
    [InlineData("The member gives no page: Too much. Raise PdfReaderLimits.MaxDecodedStreamLength to read past it: it stays attached.", "The member gives no page: Too much. Run with --no-limits to read past it: it stays attached.")]
    [InlineData("The member decodes to more than PdfReaderLimits.MaxDecodedStreamLength admits: it stays attached.", "The member decodes to more than the reader's limits admit, which --no-limits lifts: it stays attached.")]
    [InlineData("Certified: voided, as PdfCertifiedPartPolicy.Insist allowed.", "Certified: voided.")]
    [InlineData("The member \"Raise PdfReaderLimits.\" stays attached.", "The member \"Raise PdfReaderLimits.\" stays attached.")]
    [InlineData("Raise PdfReaderLimits.", "Raise PdfReaderLimits.")]
    public void An_entry_that_names_the_librarys_options_is_worded_for_the_tool(string message, string worded)
    {
        using var directory = new TempDirectory();
        var application = new ToolApplication([new UnpackCommand(new DocumentOpener(), options => new Reporting(options, message))]);

        var run = ToolRun.Of(application, "unpack", Portfolio, "-o", Path.Combine(directory.Path, "volume.pdf"), "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        json.RootElement.GetProperty("report")[0].GetProperty("message").GetString().Should().Be(worded);
    }

    [Theory]
    [InlineData("alias/portfolio.pdf")]
    [InlineData("real/link.pdf")]
    public void The_portfolio_is_never_replaced_through_a_link(string output)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a link.");
        using var directory = new TempDirectory();
        var real = Directory.CreateDirectory(Path.Combine(directory.Path, "real")).FullName;
        var input = Path.Combine(real, "portfolio.pdf");
        File.Copy(Portfolio, input);
        var before = File.ReadAllBytes(input);
        Directory.CreateSymbolicLink(Path.Combine(directory.Path, "alias"), "real");
        File.CreateSymbolicLink(Path.Combine(real, "link.pdf"), "portfolio.pdf");

        var run = ToolRun.Of("unpack", input, "-o", Path.Combine(directory.Path, output));

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        File.ReadAllBytes(input).Should().Equal(before);
    }

    [Fact]
    public void A_title_field_the_portfolio_lacks_is_refused_with_those_it_has()
    {
        var run = ToolRun.Of("unpack", Portfolio, "--dry-run", "--title-field", "Nope");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith("adpdf: Invalid value 'Nope' of --title-field: the portfolio has the fields ").And.Contain("Numero");
    }

    [Fact]
    public void A_signed_member_is_refused_when_asked()
    {
        using var directory = new TempDirectory();
        var signed = File.ReadAllBytes(Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf"));
        var input = ToolRun.WriteFile(directory, new PortfolioFile().Stored("a: PdfSignedMemberPolicy.pdf", signed).Build(), "portfolio.pdf");
        var output = Path.Combine(directory.Path, "volume.pdf");

        var refused = ToolRun.Of("unpack", input, "-o", output, "--refuse-signed-members");
        File.Exists(output).Should().BeFalse();
        var carried = ToolRun.Of("unpack", input, "-o", output);

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().StartWith($"adpdf: refused: {input}: ").And.EndWith("; --refuse-signed-members refuses it.\n").And.Contain("a: PdfSignedMemberPolicy.pdf").And.NotContain("PdfSignedMemberPolicy.Refuse").And.NotContain("AttachOriginal");
        carried.ExitCode.Should().Be(ToolExitCode.Success, carried.Error);
    }

    [Fact]
    public void A_document_that_is_no_portfolio_and_an_output_that_is_the_portfolio_are_refused()
    {
        using var directory = new TempDirectory();
        var plain = ToolPagesTests.Write(directory, "plain.pdf", ToolPagesTests.FivePages);
        var portfolio = ToolRun.WriteFile(directory, File.ReadAllBytes(Portfolio), "portfolio.pdf");
        var before = File.ReadAllBytes(portfolio);
        var output = Path.Combine(directory.Path, "volume.pdf");

        var none = ToolRun.Of("unpack", plain, "-o", output);
        var self = ToolRun.Of("unpack", portfolio, "-o", portfolio);

        none.ExitCode.Should().Be(ToolExitCode.Unreadable);
        none.Error.Should().Be($"adpdf: {plain}: the document is no portfolio. Run adpdf attachments to list the files it carries.\n");
        self.ExitCode.Should().Be(ToolExitCode.Usage);
        self.Error.Should().StartWith($"adpdf: {portfolio}: is the portfolio itself");
        File.ReadAllBytes(portfolio).Should().Equal(before);
    }

    [Theory]
    [InlineData(typeof(IOException), ToolExitCode.OutputFailed)]
    [InlineData(typeof(UnauthorizedAccessException), ToolExitCode.OutputFailed)]
    [InlineData(typeof(ArgumentOutOfRangeException), ToolExitCode.OutputFailed)]
    [InlineData(typeof(ArgumentException), ToolExitCode.Unreadable)]
    [InlineData(typeof(Diagnostics.PdfFormatException), ToolExitCode.Unreadable)]
    internal void What_stops_the_analysis_ends_with_its_code_and_names_the_file(Type failure, ToolExitCode code)
    {
        using var directory = new TempDirectory();
        var application = new ToolApplication([new UnpackCommand(new DocumentOpener(), options => new Failing(options, (Exception)Activator.CreateInstance(failure, "It failed.")!))]);

        var run = ToolRun.Of(application, "unpack", Portfolio, "--dry-run");

        run.ExitCode.Should().Be(code);
        run.Error.Should().StartWith($"adpdf: {Portfolio}: ").And.Contain(failure == typeof(ArgumentOutOfRangeException) ? "decoded to a temporary file: Specified argument" : "It failed.").And.NotContain("(Parameter");
    }

    [Theory]
    [InlineData("Missing argument: FILE.", "-o", "out.pdf")]
    [InlineData("Missing option: -o OUT.", "a.pdf")]
    [InlineData("Unexpected argument 'b.pdf': one FILE is expected.", "a.pdf", "b.pdf", "-o", "out.pdf")]
    public void A_command_line_unpack_cannot_act_on_ends_with_the_usage_code(string message, params string[] arguments)
    {
        var run = ToolRun.Of(["unpack", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}\n");
    }

    /// <summary>Unpacks, and reports one entry of the message given.</summary>
    private sealed class Reporting(PdfUnpackOptions options, string message) : IPdfUnpacker
    {
        private readonly PdfUnpacker _unpacker = new(options);

        public PdfUnpackOptions Options => options;

        public IPdfUnpackPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => _unpacker.Analyze(document, progress, cancellationToken);

        public PdfOperationReport Write(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
            new([new PdfOperationEntry(PdfOperationCode.PortfolioMemberUnreadable, message)]);

        public ValueTask<PdfOperationReport> WriteAsync(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Failing(PdfUnpackOptions options, Exception failure) : IPdfUnpacker
    {
        public PdfUnpackOptions Options => options;

        public IPdfUnpackPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => throw failure;

        public PdfOperationReport Write(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => throw failure;

        public ValueTask<PdfOperationReport> WriteAsync(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => throw failure;
    }
}
