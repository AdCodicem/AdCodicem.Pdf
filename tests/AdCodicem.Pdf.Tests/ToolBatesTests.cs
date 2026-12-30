using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The verb <c>bates</c> in-process (M09, slice 14): the numbers each document of a set is given, its map, its text, its JSON and its exit codes,
/// and that it writes every file or none, whichever step fails.
/// </summary>
public class ToolBatesTests
{
    [Fact]
    public void A_set_is_numbered_from_one_document_to_the_next()
    {
        using var directory = new TempDirectory();
        var (first, second, output) = Set(directory);
        var map = Path.Combine(output, "map.json");

        var run = ToolRun.Of("bates", first, second, "-o", output, "--prefix", "ABC", "--digits", "4", "--start", "9", "--position", "top-left", "--labels", "--map", map);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().StartWith($"{first}: ABC0009-ABC0011\n")
            .And.Contain($"\n{second}: ABC0012-ABC0014\n")
            .And.EndWith($"\nNumbered 6 pages of 2 files into {output}; next ABC0015.\n");
        var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").PaddedTo(4).AtTopLeft().MirrorInPageLabels().Build();
        File.ReadAllBytes(Path.Combine(output, "a.pdf")).Should().Equal(Numbered(first, numbering, 9, out var one));
        File.ReadAllBytes(Path.Combine(output, "b.pdf")).Should().Equal(Numbered(second, numbering, 12, out var two));
        PdfBatesMap.FromJson(File.ReadAllBytes(map)).Should().Be(new PdfBatesMap([new("a.pdf", one), new("b.pdf", two)]));
        Entries(output).Should().Equal("a.pdf", "b.pdf", "map.json");
    }

    [Fact]
    public void The_library_s_defaults_stand_where_no_option_says_otherwise()
    {
        using var directory = new TempDirectory();
        var (first, _, output) = Set(directory);

        var run = ToolRun.Of("bates", first, "-o", output, "--prefix", "", "--digits", "6", "--incremental");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().EndWith($"Numbered 3 pages of 1 file into {output}; next 000004.\n");
        File.ReadAllBytes(Path.Combine(output, "a.pdf")).Should().Equal(Numbered(first, new PdfBatesNumbering(), 1, out _, PdfSaveMode.Incremental));
    }

    [Fact]
    public void The_JSON_gives_each_document_s_numbers()
    {
        using var directory = new TempDirectory();
        var (first, second, output) = Set(directory);

        var run = ToolRun.Of("bates", first, second, "-o", output, "--prefix", "A", "--digits", "2", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.BatesSchema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue();
        var documents = json.RootElement.GetProperty("documents");
        documents[0].GetProperty("input").GetString().Should().Be(first);
        documents[0].GetProperty("output").GetString().Should().Be(Path.Combine(output, "a.pdf"));
        documents[0].GetProperty("last").GetInt64().Should().Be(3);
        documents[1].GetProperty("first").GetInt64().Should().Be(4);
        documents[1].GetProperty("last").GetInt64().Should().Be(6);
        json.RootElement.GetProperty("next").GetInt64().Should().Be(7);
    }

    [Theory]
    [InlineData("Missing argument: IN, one file at least.", "-o", "{out}", "--prefix", "A", "--digits", "2")]
    [InlineData("Missing option: -o DIR.", "{a}", "--prefix", "A", "--digits", "2")]
    [InlineData("Missing option: --prefix TEXT.", "{a}", "-o", "{out}", "--digits", "2")]
    [InlineData("Missing option: --digits N.", "{a}", "-o", "{out}", "--prefix", "A")]
    [InlineData("Invalid value '0' of --digits: ", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "0")]
    [InlineData("Invalid value '20' of --digits: ", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "20")]
    [InlineData("Invalid value 'six' of --digits: It is no whole number", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "six")]
    [InlineData("Invalid value '0' of --start: ", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "2", "--start", "0")]
    [InlineData("Invalid value '9223372036854775808' of --start: It is no whole number, or too large a one.", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "2", "--start", "9223372036854775808")]
    [InlineData("Invalid value 'A\\u000a' of --prefix: ", "{a}", "-o", "{out}", "--prefix", "A\n", "--digits", "2")]
    [InlineData("Invalid value 'top' of --position: top-left, ", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "2", "--position", "top")]
    [InlineData("{a} and {a} have one name, and would be one file in {out}.", "{a}", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "2")]
    [InlineData("{folder}/: names no file.", "{folder}/", "-o", "{out}", "--prefix", "A", "--digits", "2")]
    [InlineData("{folder}/.: names no file.", "{folder}/.", "-o", "{out}", "--prefix", "A", "--digits", "2")]
    [InlineData("{folder}/x/..: names no file.", "{folder}/x/..", "-o", "{out}", "--prefix", "A", "--digits", "2")]
    [InlineData("{a}: is one of the documents; name another file after --map.", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "2", "--map", "{a}")]
    [InlineData("{out}/a.pdf: is one of the documents; name another file after --map.", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "2", "--map", "{out}/a.pdf")]
    [InlineData("{out}/: names a folder, not a file to write.", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "2", "--map", "{out}/")]
    [InlineData("{b}: is a file, not a folder to write in.", "{a}", "-o", "{b}", "--prefix", "A", "--digits", "2")]
    [InlineData("{b}: exists. Pass --overwrite to replace it", "{a}", "-o", "{out}", "--prefix", "A", "--digits", "2", "--map", "{b}")]
    public void What_the_options_say_wrong_is_a_usage_error_and_nothing_is_written(string message, params string[] options)
    {
        using var directory = new TempDirectory();
        var (first, second, output) = Set(directory);
        string Placed(string text) => text.Replace("{a}", first, StringComparison.Ordinal).Replace("{b}", second, StringComparison.Ordinal)
            .Replace("{out}", output, StringComparison.Ordinal).Replace("{folder}", directory.Path, StringComparison.Ordinal);

        var run = ToolRun.Of(["bates", .. options.Select(Placed)]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {Placed(message)}");
        Entries(directory.Path).Should().Equal("a.pdf", "b.pdf");
    }

    [Fact]
    public void A_file_that_exists_is_replaced_only_when_asked_an_input_too()
    {
        using var directory = new TempDirectory();
        var (first, second, _) = Set(directory);
        var before = File.ReadAllBytes(first);

        var refused = ToolRun.Of("bates", first, second, "-o", directory.Path, "--prefix", "A", "--digits", "2");
        var kept = File.ReadAllBytes(first);
        var written = ToolRun.Of("bates", first, second, "-o", directory.Path, "--prefix", "A", "--digits", "2", "--overwrite");

        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Should().StartWith($"adpdf: {first}: exists. Pass --overwrite to replace it");
        kept.Should().Equal(before);
        written.ExitCode.Should().Be(ToolExitCode.Success, written.Error);
        written.Error.Should().BeEmpty();
        MarksOf(first).Should().Equal("bates");
        MarksOf(second).Should().Equal("bates");
        Entries(directory.Path).Should().Equal("a.pdf", "b.pdf");
    }

    [Fact]
    public void A_document_that_cannot_be_read_leaves_none_written_nor_the_folder()
    {
        using var directory = new TempDirectory();
        var (first, _, _) = Set(directory);
        var broken = ToolRun.WriteFile(directory, "no PDF"u8.ToArray(), "broken.pdf");
        var output = Path.Combine(directory.Path, "out", "deeper");

        var run = ToolRun.Of("bates", first, broken, "-o", output, "--prefix", "A", "--digits", "2", "--map", Path.Combine(output, "map.json"));

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {broken}: ");
        Entries(directory.Path).Should().Equal("a.pdf", "b.pdf", "broken.pdf");
    }

    [Fact]
    public void A_folder_something_else_was_put_in_meanwhile_stays()
    {
        using var directory = new TempDirectory();
        var (first, second, output) = Set(directory);
        var application = WithEach(path =>
        {
            if (path == second)
            {
                File.WriteAllText(Path.Combine(output, "other"), "theirs");
                throw new ToolInputException("stopped");
            }
        });

        var run = ToolRun.Of(application, "bates", first, second, "-o", output, "--prefix", "A", "--digits", "2");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        Entries(output).Should().Equal("other");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_that_cannot_take_its_name_has_the_others_taken_back(bool replaces)
    {
        // The second of three: the first is named already, and the third and the map are not yet.
        using var directory = new TempDirectory();
        var (first, second, output) = Set(directory);
        var third = ToolRun.WriteFile(directory, ToolStampTests.ThreePages(), "c.pdf");
        Directory.CreateDirectory(output);
        var before = replaces ? "what was there"u8.ToArray() : null;

        if (before is not null)
        {
            File.WriteAllBytes(Path.Combine(output, "a.pdf"), before);
        }

        var application = WithEach(path =>
        {
            if (path == third)
            {
                Directory.CreateDirectory(Path.Combine(output, "b.pdf"));
            }
        });

        var run = ToolRun.Of(application, "bates", first, second, third, "-o", output, "--prefix", "A", "--digits", "2", "--overwrite", "--map", Path.Combine(output, "map.json"));

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        run.Error.Should().StartWith($"adpdf: {Path.Combine(output, "b.pdf")}: ").And.NotContain("left");
        run.Output.Should().BeEmpty();
        Entries(output).Should().Equal(replaces ? ["a.pdf", "b.pdf"] : ["b.pdf"]);

        if (before is not null)
        {
            File.ReadAllBytes(Path.Combine(output, "a.pdf")).Should().Equal(before);
        }
    }

    [Fact]
    public void A_file_that_appears_while_the_set_is_numbered_is_not_replaced_unasked()
    {
        using var directory = new TempDirectory();
        var (first, second, output) = Set(directory);
        var application = WithEach(path =>
        {
            if (path == second)
            {
                File.WriteAllText(Path.Combine(output, "b.pdf"), "theirs");
            }
        });

        var run = ToolRun.Of(application, "bates", first, second, "-o", output, "--prefix", "A", "--digits", "2");

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        File.ReadAllText(Path.Combine(output, "b.pdf")).Should().Be("theirs");
        Entries(output).Should().Equal("b.pdf");
    }

    [Fact]
    public void What_cannot_be_taken_back_is_said_with_where_the_file_it_replaced_is()
    {
        using var directory = new TempDirectory();
        var place = ToolRun.WriteFile(directory, "old"u8.ToArray(), "a.pdf");
        using var file = new ReplacedOutput(place, overwrite: true);
        _ = file.Write(static stream =>
        {
            stream.Write("new"u8);
            return true;
        });
        file.CommitKeeping();
        var kept = Directory.GetFiles(directory.Path, ".adpdf.*").Should().ContainSingle().Subject;
        File.ReadAllText(kept).Should().Be("old");
        File.Delete(place);
        Directory.CreateDirectory(place);

        var left = file.TakeBack();

        left.Should().StartWith($"{place} is left written, and the file it replaced is {kept}: ");
        File.ReadAllText(kept).Should().Be("old");
        Directory.Delete(place);
        file.TakeBack().Should().BeNull();
        File.ReadAllText(place).Should().Be("old");
        Entries(directory.Path).Should().Equal("a.pdf");
    }

    [Fact]
    public void Two_names_the_folder_holds_as_one_are_refused()
    {
        // One name written twice stands for two a file system folds into one, which the system the tests run on may not have.
        using var directory = new TempDirectory();
        using var set = new OutputSet(directory.Path);

        set.RefuseOneName(["x/a.pdf", "x/b.pdf"]);
        var refused = () => set.RefuseOneName(["x/a.pdf", "x/b.pdf", "y/a.pdf"]);

        refused.Should().Throw<ToolUsageException>().WithMessage($"x/a.pdf and y/a.pdf have one name, and would be one file in {directory.Path}.");
        Entries(directory.Path).Should().BeEmpty();
    }

    [Fact]
    public void A_file_that_cannot_be_put_in_its_place_leaves_the_one_it_would_replace()
    {
        using var directory = new TempDirectory();
        var place = ToolRun.WriteFile(directory, "old"u8.ToArray(), "a.pdf");
        using var file = new ReplacedOutput(place, overwrite: true);

        // Nothing was written: the old file is moved away, and the new is not there to take its place.
        var commit = file.CommitKeeping;

        commit.Should().Throw<ToolOutputException>().Which.Message.Should().StartWith($"{place}: ").And.NotContain("replace is");
        File.ReadAllText(place).Should().Be("old");
        Entries(directory.Path).Should().Equal("a.pdf");
    }

    [Fact]
    public void A_set_that_cannot_be_taken_back_whole_says_what_is_left()
    {
        using var directory = new TempDirectory();
        var first = Path.Combine(directory.Path, "a.pdf");
        using var set = new OutputSet(directory.Path);
        var written = new ReplacedOutput(first, overwrite: false);
        _ = written.Write(static stream => true);
        set.Add(written);
        set.Add(new Meanwhile(() =>
        {
            File.Delete(first);
            Directory.CreateDirectory(first);
        }));
        set.Add(new ReplacedOutput(Path.Combine(directory.Path, "b.pdf"), overwrite: false));

        var commit = () => set.Commit(TextWriter.Null);

        commit.Should().Throw<ToolOutputException>().Which.Message.Should().StartWith($"{Path.Combine(directory.Path, "b.pdf")}: ").And.Contain($" {first} is left written: ");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_link_is_replaced_and_put_back_as_the_link_it_was(bool leads)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets no plain user make a link.");
        using var directory = new TempDirectory();
        var target = Path.Combine(directory.Path, "target");
        var place = Path.Combine(directory.Path, "a.pdf");

        if (leads)
        {
            File.WriteAllText(target, "old");
        }

        File.CreateSymbolicLink(place, target);
        using var file = new ReplacedOutput(place, overwrite: true);
        _ = file.Write(static stream =>
        {
            stream.Write("new"u8);
            return true;
        });

        file.CommitKeeping();

        File.ReadAllText(place).Should().Be("new");
        new FileInfo(place).LinkTarget.Should().BeNull();
        file.TakeBack().Should().BeNull();
        new FileInfo(place).LinkTarget.Should().Be(target);
        File.Exists(target).Should().Be(leads);
    }

    [Fact]
    public void A_map_whose_name_the_folder_cannot_hold_is_refused_before_a_document_is_read()
    {
        using var directory = new TempDirectory();
        var missing = Path.Combine(directory.Path, "missing.pdf");
        var output = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of("bates", missing, "-o", output, "--prefix", "A", "--digits", "2", "--map", Path.Combine(output, new string('x', 252) + ".json"));

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed, run.Error);
        run.Error.Should().StartWith($"adpdf: {output}: ");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_folder_that_cannot_be_made_is_an_output_that_failed()
    {
        using var directory = new TempDirectory();
        var (first, _, _) = Set(directory);
        var under = Path.Combine(first, "out");

        var run = ToolRun.Of("bates", first, "-o", under, "--prefix", "A", "--digits", "2");

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        run.Error.Should().StartWith($"adpdf: {under}: ");
    }

    [Fact]
    public void A_file_replaced_that_cannot_be_deleted_is_told_and_the_set_is_written()
    {
        using var directory = new TempDirectory();
        var place = ToolRun.WriteFile(directory, "old"u8.ToArray(), "a.pdf");
        using var set = new OutputSet(directory.Path);
        var written = new ReplacedOutput(place, overwrite: true);
        _ = written.Write(static stream =>
        {
            stream.Write("new"u8);
            return true;
        });
        var kept = string.Empty;
        set.Add(written);
        set.Add(new Meanwhile(() =>
        {
            // A folder has the name of the file kept: deleting it as a file is refused.
            kept = Directory.GetFiles(directory.Path, ".adpdf.*").Should().ContainSingle().Subject;
            File.Delete(kept);
            Directory.CreateDirectory(kept);
        }));
        using var notes = new StringWriter();

        set.Commit(notes);

        notes.ToString().Should().StartWith($"adpdf: {place} is written, and the file it replaced is left as {kept}: ");
        File.ReadAllText(place).Should().Be("new");
    }

    [Fact]
    public void The_map_may_be_the_standard_output()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no such name.");
        using var directory = new TempDirectory();
        var (first, _, output) = Set(directory);

        var run = ToolRun.Of("bates", first, "-o", output, "--prefix", "A", "--digits", "2", "--map", "/dev/stdout");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        PdfBatesMap.FromJson(System.Text.Encoding.UTF8.GetBytes(run.Output)).Entries.Should().ContainSingle().Which.Name.Should().Be("a.pdf");
        run.Error.Should().Contain("Numbered 3 pages");
    }

    [Fact]
    public void Numbers_are_replaced_unless_that_is_refused()
    {
        using var directory = new TempDirectory();
        var (first, _, output) = Set(directory);
        ToolRun.Of("bates", first, "-o", directory.Path, "--prefix", "A", "--digits", "2", "--overwrite").ExitCode.Should().Be(ToolExitCode.Success);

        var refused = ToolRun.Of("bates", first, "-o", output, "--prefix", "B", "--digits", "2", "--refuse-replacement");
        var made = Directory.Exists(output);
        var replaced = ToolRun.Of("bates", first, "-o", output, "--prefix", "B", "--digits", "2");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().StartWith($"adpdf: refused: {first}: Page ").And.EndWith("Leave out --refuse-replacement to replace it.\n");
        made.Should().BeFalse();
        replaced.ExitCode.Should().Be(ToolExitCode.Success, replaced.Error);
        MarksOf(Path.Combine(output, "a.pdf")).Should().Equal("bates");
    }

    [Theory]
    [InlineData("vendor/zugferd/pypdf2-facturx-python-false-pdfa3b.pdf", "--remove-broken-claims")]
    [InlineData("documents/signed/pyhanko-contract-fr-signed.pdf", "--allow-invalidating-signatures")]
    public void A_document_whose_claim_or_signature_would_break_is_refused_by_its_name(string file, string option)
    {
        using var directory = new TempDirectory();
        var (first, _, output) = Set(directory);
        var input = Corpus.PathOf(file);
        string[] arguments = ["bates", first, input, "-o", output, "--prefix", "A", "--digits", "2"];

        var refused = ToolRun.Of(arguments);
        var made = Directory.Exists(output);
        var written = ToolRun.Of([.. arguments, option]);

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().StartWith($"adpdf: refused: {input}: ").And.Contain(option).And.NotContain("RemoveBrokenClaims");
        refused.Error.Split(input).Should().HaveCount(2, "the input is named once");
        made.Should().BeFalse();
        written.ExitCode.Should().Be(ToolExitCode.Success, written.Error);
    }

    [Fact]
    public void A_set_that_has_no_number_left_is_a_usage_error()
    {
        using var directory = new TempDirectory();
        var (first, _, output) = Set(directory);

        var run = ToolRun.Of("bates", first, "-o", output, "--prefix", "A", "--digits", "2", "--start", "9223372036854775806");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {first}: ");
        Directory.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_page_that_cannot_be_numbered_is_the_input_s_fault()
    {
        using var directory = new TempDirectory();
        var (first, _, output) = Set(directory);
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>] >>")
            .BuildClassic(1), "direct.pdf");

        var run = ToolRun.Of("bates", first, input, "-o", output, "--prefix", "A", "--digits", "2");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {input}: ");
        Directory.Exists(output).Should().BeFalse();
    }

    /// <summary>Two documents of three pages, and a folder that is not there yet.</summary>
    private static (string First, string Second, string Output) Set(TempDirectory directory) =>
        (ToolRun.WriteFile(directory, ToolStampTests.ThreePages(), "a.pdf"), ToolRun.WriteFile(directory, ToolStampTests.ThreePages(), "b.pdf"), Path.Combine(directory.Path, "out"));

    private static string[] Entries(string folder) => [.. Directory.EnumerateFileSystemEntries(folder).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    private static string[] MarksOf(string file)
    {
        using var document = new PdfReader().Open(file);
        return [.. new PdfStamper().Find(document).Select(static mark => mark.Id.Value)];
    }

    private static byte[] Numbered(string input, PdfBatesNumbering numbering, long first, out PdfBatesRange range, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var document = new PdfReader().Open(input);
        range = new PdfStamper().Number(document, numbering, (PdfBatesNumber)first);
        var written = new MemoryStream();
        document.Save(written, new PdfSaveOptions { Mode = mode });
        return written.ToArray();
    }

    /// <summary>The verb, whose opener does <paramref name="before"/> as each document is about to be opened: what happens to the folder while the verb runs.</summary>
    private static ToolApplication WithEach(Action<string> before) => new([new BatesCommand(new Watched(before), static options => new PdfStamper(options: options))]);

    /// <summary>An output whose commit does something to the folder, between two files taking their names.</summary>
    private sealed class Meanwhile(Action happens) : OutputFile("meanwhile")
    {
        public override string TemporaryDirectory => string.Empty;

        public override TResult Write<TResult>(Func<string, TResult> toPath, Func<Stream, TResult> toStream) => toStream(Open());

        public override void Commit() => happens();

        public override void Dispose()
        {
        }

        protected override Stream Open() => Stream.Null;
    }

    private sealed class Watched(Action<string> before) : IDocumentOpener
    {
        public IPdfDocument Open(string path, bool allowEncrypted, bool unbounded)
        {
            before(path);
            return new DocumentOpener().Open(path, allowEncrypted, unbounded);
        }
    }
}
