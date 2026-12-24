using System.Text;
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

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_member_whose_content_only_a_rebuilt_index_finds_stops_nothing(bool inStream, bool unread)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, PortfolioFile.FoundOnceRebuilt(inStream, unread), "damaged.pdf");
        var output = Path.Combine(directory.Path, "volume.pdf");

        var run = ToolRun.Of("unpack", input, "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Contain(": attached, neither a PDF nor an image\n").And.Contain(": 1 page\n");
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
    public void Without_limits_portfolios_nest_as_deep_as_they_do_on_a_small_stack()
    {
        const int Depth = 3000;
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Nested(Depth), "nested.pdf");

        var text = Stacks.Run(Stacks.Small, () => ToolRun.Of("unpack", input, "--dry-run", "--no-limits"));
        var json = Stacks.Run(Stacks.Small, () => ToolRun.Of("unpack", input, "--dry-run", "--no-limits", "--json"));

        text.ExitCode.Should().Be(ToolExitCode.Success, text.Error);
        text.Output.Split('\n').Should().HaveCount(Depth + 2).And.HaveElementAt(Depth, $"{new string(' ', 2 * Depth)}m.pdf: 1 page");
        json.ExitCode.Should().Be(ToolExitCode.Success, json.Error);
        json.Output.Count(character => character == '\n').Should().Be(1, "past a depth the JSON is not indented");
        using var document = JsonDocument.Parse(json.Output, new JsonDocumentOptions { MaxDepth = (2 * Depth) + 1 });
        document.RootElement.GetProperty("pages").GetInt32().Should().Be(1);
    }

    [Theory]
    [InlineData(32, true)]
    [InlineData(33, false)]
    public void Json_is_indented_as_long_as_members_are_32_deep_at_most(int depth, bool indented)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Nested(depth), "nested.pdf");

        var run = ToolRun.Of("unpack", input, "--dry-run", "--no-limits", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        (run.Output.Count(character => character == '\n') > 1).Should().Be(indented);
    }

    [Fact]
    public void A_member_after_a_nested_portfolio_is_shown_beside_it()
    {
        using var directory = new TempDirectory();
        var page = PortfolioFile.Pages(100);
        var input = ToolRun.WriteFile(directory, new PortfolioFile().Stored("a.pdf", new PortfolioFile().Stored("in.pdf", page).Build()).Stored("b.pdf", page).Build(), "nested.pdf");

        var text = ToolRun.Of("unpack", input, "--dry-run");
        using var json = JsonDocument.Parse(ToolRun.Of("unpack", input, "--dry-run", "--json").Output);

        text.Output.Should().EndWith(".\n  a.pdf: a portfolio of 1\n    in.pdf: 1 page\n  b.pdf: 1 page\n");
        var members = json.RootElement.GetProperty("members");
        members.EnumerateArray().Select(member => member.GetProperty("file").GetString()).Should().Equal("a.pdf", "b.pdf");
        members[0].GetProperty("members")[0].GetProperty("outcome").GetString().Should().Be("pages");
    }

    [Fact]
    public void A_refusal_that_names_no_policy_is_told_whole()
    {
        var application = new ToolApplication([new UnpackCommand(new DocumentOpener(), options => new Failing(options, new Diagnostics.PdfSignatureInvalidationException("It failed.")))]);

        var run = ToolRun.Of(application, "unpack", Portfolio, "--dry-run");

        run.ExitCode.Should().Be(ToolExitCode.Refused);
        run.Error.Should().Contain($"{Portfolio}: It failed.; --refuse-signed-members refuses it.");
    }

    [Fact]
    public void An_encrypted_document_is_unreadable()
    {
        var encrypted = Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf");

        var run = ToolRun.Of("unpack", encrypted, "--dry-run");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {encrypted}: the document is encrypted, which this version cannot decrypt.\n");
    }

    [Fact]
    public void An_output_there_is_replaced_by_a_whole_volume_alone()
    {
        using var directory = new TempDirectory();
        var output = ToolRun.WriteFile(directory, [.. "%PDF-1.7"u8], "volume.pdf");
        var application = new ToolApplication([new UnpackCommand(new DocumentOpener(), options => new Reporting(options, null))]);

        var run = ToolRun.Of(application, "unpack", Portfolio, "-o", output, "--overwrite");

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        File.ReadAllBytes(output).Should().Equal([.. "%PDF-1.7"u8]);

        ToolRun.Of("unpack", Portfolio, "-o", output, "--overwrite").ExitCode.Should().Be(ToolExitCode.Success, "a volume whole takes the place of the file there");
    }

    [Fact]
    public void Names_show_no_control_character()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows takes no such name.");
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new PortfolioFile().Stored("a.pdf", PortfolioFile.Pages(100), "/Desc <FEFF0061001B005B0033>").Build(), "p.pdf");

        var run = ToolRun.Of("unpack", input, "-o", Path.Combine(directory.Path, "vo\u001b[31mlume.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Contain("vo\\u001b[31mlume.pdf").And.Contain("a\\u001b[3: 1 page").And.NotContain("\u001b");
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
        given!.MaxNestingDepth.Should().Be(unbounded ? int.MaxValue : defaults.MaxNestingDepth);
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
    [InlineData("Raise PdfReaderLimits.MaxObjects to read past it.", "Run with --no-limits to read past it.")]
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

    /// <summary>
    /// A page in as many portfolios, one in the other: each is laid around what it holds, once, where building each whole would
    /// copy all it holds again.
    /// </summary>
    private static byte[] Nested(int depth)
    {
        var core = PortfolioFile.Pages(100);
        var before = new List<byte[]>();
        var after = new List<byte[]>();
        var length = core.Length;

        for (var level = 0; level < depth; level++)
        {
            string[] objects =
            [
                "1 0 obj\n<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Names [(m.pdf) 4 0 R] >> >> >>\nendobj\n",
                "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
                "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>\nendobj\n",
                "4 0 obj\n<< /Type /Filespec /F (m.pdf) /EF << /F 5 0 R >> >>\nendobj\n",
                $"5 0 obj\n<< /Type /EmbeddedFile /Length {length} >>\nstream\n",
            ];
            var head = "%PDF-1.7\n";
            var table = "xref\n0 6\n0000000000 65535 f \n";

            foreach (var text in objects)
            {
                table += $"{head.Length:D10} 00000 n \n";
                head += text;
            }

            const string End = "\nendstream\nendobj\n";
            var tail = $"{End}{table}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{head.Length + length + End.Length}\n%%EOF\n";
            before.Add(Encoding.ASCII.GetBytes(head));
            after.Add(Encoding.ASCII.GetBytes(tail));
            length += head.Length + tail.Length;
        }

        before.Reverse();
        return [.. before.SelectMany(bytes => bytes), .. core, .. after.SelectMany(bytes => bytes)];
    }

    /// <summary>Writes a few bytes, then reports one entry of the message given, or fails without one.</summary>
    private sealed class Reporting(PdfUnpackOptions options, string? message) : IPdfUnpacker
    {
        private readonly PdfUnpacker _unpacker = new(options);

        public PdfUnpackOptions Options => options;

        public IPdfUnpackPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => _unpacker.Analyze(document, progress, cancellationToken);

        public PdfOperationReport Write(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            output.Write([9]);
            return message is null ? throw new IOException("It failed.") : new([new PdfOperationEntry(PdfOperationCode.PortfolioMemberUnreadable, message)]);
        }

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
