using System.IO.Compression;
using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>split</c> in-process (M07, slice 13): its strategies, its two outputs, its text, its JSON and its exit codes.</summary>
public class ToolSplitTests
{
    [Fact]
    public void Split_writes_the_parts_in_a_folder_it_makes()
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var folder = Path.Combine(directory.Path, "new", "parts");

        var run = ToolRun.Of("split", five, "--by", "ranges=1-2,4;5-3", "-o", folder, "--name", "part {index}");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        var first = Path.Combine(folder, "part 1.pdf");
        var second = Path.Combine(folder, "part 2.pdf");
        run.Output.Should().StartWith($"Split {five} into 2 parts in {folder}:\n  part 1.pdf: pages 1-2,4, {new FileInfo(first).Length} bytes\n  part 2.pdf: pages 5,4,3, {new FileInfo(second).Length} bytes\n");
        using var part = new PdfReader().Open(first);
        part.Pages.Count.Should().Be(3);
    }

    [Theory]
    [InlineData("parts.zip")]
    [InlineData("PARTS.ZIP")]
    public void An_output_that_ends_in_zip_is_an_archive(string name)
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var output = Path.Combine(directory.Path, name);

        var run = ToolRun.Of("split", five, "--by", "count=2", "-o", output, "--name", "{index}");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var archive = ZipFile.OpenRead(output);
        archive.Entries.Select(entry => entry.FullName).Should().Equal("1.pdf", "2.pdf", "3.pdf");
    }

    [Fact]
    public void A_dry_run_shows_the_parts_and_the_plans_report_and_writes_nothing()
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var folder = Path.Combine(directory.Path, "parts");

        var text = ToolRun.Of("split", five, "--by", "ranges=1;2-3", "--name", "{index}", "--dry-run", "-o", folder);
        var json = ToolRun.Of("split", five, "--by", "ranges=1;2-3", "--dry-run", "--json");

        text.ExitCode.Should().Be(ToolExitCode.Success, text.Error);
        text.Output.Should().Be($"Would split {five} into 2 parts:\n  1.pdf: page 1\n  2.pdf: pages 2-3\n  split.pages-left-out: 1\n");
        Directory.Exists(folder).Should().BeFalse();
        using var document = JsonDocument.Parse(json.Output);
        ToolRun.Compact(document.RootElement.GetProperty("by")).Should().Be("""{"kind":"ranges","ranges":["1","2-3"]}""");
        ToolRun.Compact(document.RootElement.GetProperty("parts")[1].GetProperty("pages")).Should().Be("[2,3]");
        document.RootElement.GetProperty("parts")[0].TryGetProperty("bytesWritten", out _).Should().BeFalse();
        document.RootElement.GetProperty("report")[0].GetProperty("code").GetString().Should().Be("split.pages-left-out");
    }

    [Theory]
    [InlineData("parts")]
    [InlineData("parts.zip")]
    public void A_file_already_there_is_never_replaced(string name)
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var output = Path.Combine(directory.Path, name);
        string[] command = ["split", five, "--by", "count=2", "-o", output, "--name", "{index}"];
        ToolRun.Of(command).ExitCode.Should().Be(ToolExitCode.Success);

        if (Directory.Exists(output))
        {
            File.Delete(Path.Combine(output, "1.pdf"));
        }

        var again = ToolRun.Of(command);

        again.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        again.Error.Should().StartWith($"adpdf: {output}: ").And.Contain("exists already: nothing was written.").And.NotContain("parts were written");
        File.Exists(Path.Combine(output, "1.pdf")).Should().BeFalse("every name is checked before a part is written");
    }

    [Fact]
    public void A_part_that_would_take_the_place_of_the_document_is_refused()
    {
        using var directory = new TempDirectory();
        var one = ToolPagesTests.Write(directory, "1.pdf", ToolPagesTests.FivePages);
        var before = File.ReadAllBytes(one);

        var run = ToolRun.Of("split", one, "--by", "count=2", "-o", directory.Path, "--name", "{index}");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {directory.Path}: ").And.NotContain("(Parameter");
        File.ReadAllBytes(one).Should().Equal(before);
    }

    [Fact]
    public void A_certified_document_is_refused_unless_allowed()
    {
        using var directory = new TempDirectory();
        var certified = Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf");
        var folder = Path.Combine(directory.Path, "parts");

        var refused = ToolRun.Of("split", certified, "--by", "count=1", "-o", folder);
        Directory.Exists(folder).Should().BeFalse();
        var allowed = ToolRun.Of("split", certified, "--by", "count=1", "-o", folder, "--allow-invalidating-signatures", "--json");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().NotContain(nameof(PdfCertifiedPartPolicy)).And.EndWith("\nPass --allow-invalidating-signatures to write it anyway.\n");
        allowed.ExitCode.Should().Be(ToolExitCode.Success, allowed.Error);
        allowed.Output.Should().Contain("the certification does not survive the copy of its pages").And.NotContain(nameof(PdfCertifiedPartPolicy));
    }

    [Theory]
    [InlineData("first", 1)]
    [InlineData("every", 2)]
    [InlineData("none", 0)]
    public void The_attached_files_go_to_the_parts_named(string value, int carrying)
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var note = ToolRun.WriteFile(directory, "note"u8.ToArray(), "note.txt");
        var with = Path.Combine(directory.Path, "with.pdf");
        ToolRun.Of("attachments", five, "add", note, "-o", with).ExitCode.Should().Be(ToolExitCode.Success);
        var folder = Path.Combine(directory.Path, "parts");

        var run = ToolRun.Of("split", with, "--by", "count=3", "-o", folder, "--attachments", value);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        Directory.GetFiles(folder).Count(file =>
        {
            using var part = new PdfReader().Open(file);
            return part.Attachments.Count > 0;
        }).Should().Be(carrying);
    }

    [Theory]
    [InlineData("Missing argument: FILE.", "--by", "labels", "-o", "out")]
    [InlineData("Missing option: --by STRATEGY.", "FIVE", "-o", "out")]
    [InlineData("Missing option: -o OUT.", "FIVE", "--by", "labels")]
    [InlineData("Invalid strategy 'count=0': count=N or outline=N, N from 1, outline, labels, size=32MB, blank, or ranges=PAGES;PAGES...", "FIVE", "--by", "count=0", "-o", "out")]
    [InlineData("Invalid strategy 'outline=0'", "FIVE", "--by", "outline=0", "-o", "out")]
    [InlineData("Invalid strategy 'outlines'", "FIVE", "--by", "outlines", "-o", "out")]
    [InlineData("Invalid size '0'", "FIVE", "--by", "size=0", "-o", "out")]
    [InlineData("Invalid size '-1'", "FIVE", "--by", "size=-1", "-o", "out")]
    [InlineData("Invalid size 'MB'", "FIVE", "--by", "size=MB", "-o", "out")]
    [InlineData("Invalid size '1.5MB'", "FIVE", "--by", "size=1.5MB", "-o", "out")]
    [InlineData("Invalid size '9223372037GB'", "FIVE", "--by", "size=9223372037GB", "-o", "out")]
    [InlineData("Invalid strategy 'blank=1'", "FIVE", "--by", "blank=1", "-o", "out")]
    [InlineData("--keep-separators takes --by blank: no other split has separators.", "FIVE", "--by", "count=2", "--keep-separators", "--dry-run")]
    [InlineData("--front-matter takes --by outline", "FIVE", "--by", "count=2", "--front-matter", "own", "--dry-run")]
    [InlineData("Invalid value 'none' of --front-matter: own or first.", "FIVE", "--by", "outline", "--front-matter", "none", "--dry-run")]
    [InlineData("Invalid value 'keep' of --links: remote or drop.", "FIVE", "--by", "labels", "--links", "keep", "--dry-run")]
    [InlineData("Invalid pages ''", "FIVE", "--by", "ranges=1;", "-o", "out")]
    [InlineData("Invalid pages '9'", "FIVE", "--by", "ranges=1;9", "--dry-run")]
    [InlineData("Invalid pages '1,1': page 1 is named twice.", "FIVE", "--by", "ranges=1,1", "--dry-run")]
    [InlineData("Invalid pages 'label:a\\;b'", "FIVE", "--by", "ranges=label:a\\;b;2", "--dry-run")]
    [InlineData("Invalid value 'some' of --attachments: first, every or none.", "FIVE", "--by", "labels", "--dry-run", "--attachments", "some")]
    [InlineData("Invalid value '{page}' of --name: ", "FIVE", "--by", "labels", "--dry-run", "--name", "{page}")]
    public void A_command_line_split_cannot_act_on_ends_with_the_usage_code(string message, params string[] arguments)
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);

        var run = ToolRun.Of(["split", .. arguments.Select(argument => argument == "FIVE" ? five : argument)]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}").And.NotContain("(Parameter");
    }

    [Fact]
    public void A_limit_that_stops_the_write_says_which_parts_are_there_and_how_to_lift_it()
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var folder = Path.Combine(directory.Path, "parts");
        var limited = Application(new Diagnostics.PdfLimitExceededException(Diagnostics.PdfDiagnosticCode.LimitSplitCatalog, nameof(PdfReaderLimits.MaxSplitCatalogEntries), 1, "Too much. Raise PdfReaderLimits.MaxSplitCatalogEntries to read past it."));

        var toFolder = ToolRun.Of(limited, "split", five, "--by", "count=2", "-o", folder);
        var toArchive = ToolRun.Of(limited, "split", five, "--by", "count=2", "-o", folder + ".zip");

        toFolder.ExitCode.Should().Be(ToolExitCode.Unreadable);
        toFolder.Error.Should().StartWith($"adpdf: {five}: ").And.EndWith($" Run with --no-limits to read past it, for a file you trust. 1 of 3 parts were written in {folder}: remove them, or name another folder, before another run.\n");
        toArchive.ExitCode.Should().Be(ToolExitCode.Unreadable);
        toArchive.Error.Should().EndWith("for a file you trust.\n");

        if (!OperatingSystem.IsWindows())
        {
            var toDevice = ToolRun.Of(limited, "split", five, "--by", "count=2", "-o", "/dev/null");

            toDevice.ExitCode.Should().Be(ToolExitCode.Unreadable);
            toDevice.Error.Should().Be(toArchive.Error);
        }
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(NotSupportedException))]
    [InlineData(typeof(ArgumentOutOfRangeException))]
    public void An_output_that_fails_halfway_says_which_parts_are_there(Type failure)
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var folder = Path.Combine(directory.Path, "parts");

        var run = ToolRun.Of(Application((Exception)Activator.CreateInstance(failure, "It failed.")!), "split", five, "--by", "count=2", "-o", folder);

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        run.Error.Should().StartWith($"adpdf: {folder}: ").And.EndWith($" 1 of 3 parts were written in {folder}: remove them, or name another folder, before another run.\n");
    }

    [Theory]
    [InlineData("count=2")]
    [InlineData("ranges=1")]
    public void A_document_without_pages_is_unreadable_whatever_the_strategy(string by)
    {
        var run = ToolRun.Of("split", Corpus.PathOf("documents/damaged/reportlab-subscription-form-truncated-tail.pdf"), "--by", by, "--dry-run");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Contain("The document has no page");
    }

    [Fact]
    public void A_page_a_document_of_one_page_lacks_is_a_usage_error()
    {
        using var directory = new TempDirectory();
        var one = ToolPagesTests.Write(
            directory,
            "one.pdf",
            [
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 800] >>",
            ]);

        var run = ToolRun.Of("split", one, "--by", "ranges=1;9", "--dry-run");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith("adpdf: Invalid pages '9'");
    }

    [Theory]
    [InlineData("outline", "", 1, PdfSplitFrontMatter.OwnPart, PdfCrossPartLinks.Remote)]
    [InlineData("outline=2", "--front-matter own --links remote", 2, PdfSplitFrontMatter.OwnPart, PdfCrossPartLinks.Remote)]
    [InlineData("outline=1", "--front-matter first --links drop", 1, PdfSplitFrontMatter.FirstPart, PdfCrossPartLinks.Drop)]
    public void A_split_by_bookmark_hands_its_options_over(string by, string options, int level, PdfSplitFrontMatter frontMatter, PdfCrossPartLinks links)
    {
        PdfSplitOptions? given = null;
        var application = new ToolApplication([new SplitCommand(new DocumentOpener(), split =>
        {
            given = split;
            return new PdfSplitter(split);
        })]);

        var run = ToolRun.Of(application, ["split", Corpus.PathOf("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf"), "--by", by, .. options.Split(' ', StringSplitOptions.RemoveEmptyEntries), "--dry-run", "--json"]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        given!.Strategy.Should().BeOfType<PdfOutlineSplitStrategy>().Which.Level.Should().Be(level);
        given.FrontMatter.Should().Be(frontMatter);
        given.CrossPartLinks.Should().Be(links);
        using var json = JsonDocument.Parse(run.Output);
        json.RootElement.GetProperty("by").GetProperty("level").GetInt32().Should().Be(level);
    }

    [Fact]
    public void A_scanned_batch_is_split_at_its_blank_pages_left_out_or_kept()
    {
        var batch = Corpus.PathOf("documents/scan/qpdf-scan-batch-blank-separators.pdf");
        using var document = new PdfReader().Open(batch);

        foreach (var (options, separators) in (ReadOnlySpan<(string[], PdfSplitSeparators)>)[([], PdfSplitSeparators.Drop), (["--keep-separators"], PdfSplitSeparators.Keep)])
        {
            var plan = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.BySeparator(), Separators = separators }).Analyze(document);

            var run = ToolRun.Of(["split", batch, "--by", "blank", "--dry-run", "--json", .. options]);

            run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
            using var json = JsonDocument.Parse(run.Output);
            json.RootElement.GetProperty("by").GetRawText().Should().MatchRegex("^\\{\\s*\"kind\": ?\"blank\"\\s*\\}$");
            json.RootElement.GetProperty("parts").EnumerateArray().Select(part => part.GetProperty("pages").EnumerateArray().Select(page => page.GetInt32() - 1).ToArray())
                .Should().BeEquivalentTo(plan.Parts.Select(part => part.Pages.Select(page => (int)page).ToArray()), order => order.WithStrictOrdering());
        }
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("1000", 1_000)]
    [InlineData("128KB", 128_000)]
    [InlineData("32MB", 32_000_000)]
    [InlineData("32mb", 32_000_000)]
    [InlineData("9223372036GB", 9_223_372_036_000_000_000)]
    public void A_size_counts_its_units_by_the_thousand(string size, long length)
    {
        PdfSplitOptions? given = null;
        var application = new ToolApplication([new SplitCommand(new DocumentOpener(), split =>
        {
            given = split;
            return new PdfSplitter(split);
        })]);

        var run = ToolRun.Of(application, "split", Corpus.PathOf("documents/contract/qpdf-portfolio-fr-folders.pdf"), "--by", $"size={size}", "--dry-run");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        given!.Strategy.Should().BeOfType<PdfSizeSplitStrategy>().Which.MaxPartLength.Should().Be(length);
    }

    [Fact]
    public void A_page_longer_than_the_size_is_a_part_of_its_own_and_is_told()
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);

        var run = ToolRun.Of("split", five, "--by", "size=10", "-o", Path.Combine(directory.Path, "parts"));

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Contain(" into 5 parts in ").And.Contain("  split.page-over-size: 5\n");
    }

    [Fact]
    public void An_encrypted_document_is_unreadable()
    {
        var encrypted = Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf");

        var run = ToolRun.Of("split", encrypted, "--by", "count=1", "--dry-run");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {encrypted}: the document is encrypted, which this version cannot decrypt.\n");
    }

    [Fact]
    public void A_path_shows_no_control_character()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows takes no such name.");
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "fi\u001b[31mve.pdf", ToolPagesTests.FivePages);

        var dry = ToolRun.Of("split", five, "--by", "count=5", "--dry-run");
        var run = ToolRun.Of("split", five, "--by", "count=5", "-o", Path.Combine(directory.Path, "pa\u001b[31mrts"));

        dry.Output.Should().StartWith("Would split ").And.Contain("fi\\u001b[31mve.pdf").And.NotContain("\u001b");
        run.Output.Should().StartWith("Split ").And.Contain("fi\\u001b[31mve.pdf").And.Contain("pa\\u001b[31mrts").And.NotContain("\u001b");
    }

    [Fact]
    public void A_file_that_stops_being_read_while_it_is_analyzed_is_unreadable()
    {
        using var directory = new TempDirectory();
        var five = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var application = new ToolApplication([new SplitCommand(new DocumentOpener(), options => new Failing(options))]);

        var run = ToolRun.Of(application, "split", five, "--by", "labels", "--dry-run");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {five}: It failed.\n");
    }

    private static ToolApplication Application(Exception failure) =>
        new([new SplitCommand(new DocumentOpener(), options => new Halfway(options, failure))]);

    /// <summary>Writes the first part, then fails, as a full disk or a limit makes the splitter do.</summary>
    private sealed class Halfway(PdfSplitOptions options, Exception failure) : IPdfSplitter
    {
        private readonly PdfSplitter _splitter = new(options);

        public PdfSplitOptions Options => options;

        public IPdfSplitPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => _splitter.Analyze(document, progress, cancellationToken);

        public PdfSplitResult Write(IPdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            if (output is PdfFolderSplitOutput folder)
            {
                Directory.CreateDirectory(folder.Path);
                File.WriteAllBytes(Path.Combine(folder.Path, plan.Parts[0].FileName), []);
            }

            throw failure;
        }

        public ValueTask<PdfSplitResult> WriteAsync(IPdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Failing(PdfSplitOptions options) : IPdfSplitter
    {
        public PdfSplitOptions Options => options;

        public IPdfSplitPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => throw new IOException("It failed.");

        public PdfSplitResult Write(IPdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<PdfSplitResult> WriteAsync(IPdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
