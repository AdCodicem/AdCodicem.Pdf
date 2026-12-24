using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The verb <c>merge</c> in-process (M06, slice 12): its parts and the pages each gives, its text, its JSON, its output
/// written whole or not at all, and its exit codes.
/// </summary>
public class ToolMergeTests
{
    /// <summary>Two pages, 600 and 700 points wide.</summary>
    private static readonly string[] TwoPages =
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 700 800] >>",
    ];

    [Fact]
    public void Merge_puts_the_parts_one_after_the_other_each_with_the_pages_it_names()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);

        var run = ToolRun.Of("merge", "-o", output, $"{five}:z,1-2", two, $"{two}:2");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        ToolPagesTests.Widths(output).Should().Equal(500, 100, 200, 600, 700, 700);
        run.Output.Should().StartWith($"Merged 3 parts into {output}: 6 pages, {new FileInfo(output).Length} bytes.\n");
    }

    [Fact]
    public void A_range_written_backward_gives_its_pages_backward()
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);

        ToolRun.Of("merge", "-o", output, $"{five}:z-1").ExitCode.Should().Be(ToolExitCode.Success);

        ToolPagesTests.Widths(output).Should().Equal(500, 400, 300, 200, 100);
    }

    [Fact]
    public void Merge_json_counts_each_parts_pages_and_lists_the_report_by_part()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);

        var run = ToolRun.Of("merge", "-o", output, $"{five}:1", two, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            $$"""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-1.json",
              "parts": [
                {
                  "sourcePages": 5,
                  "pages": 1
                },
                {
                  "sourcePages": 2,
                  "pages": 2
                }
              ],
              "pages": 3,
              "bytesWritten": {{new FileInfo(output).Length}},
              "report": [
                {
                  "code": "assembly.named-destination-removed",
                  "part": 0,
                  "message": "The named destination /chapter went to page 1 of its document, which was not copied: it was left out."
                }
              ],
              "diagnostics": [],
              "suppressedDiagnostics": 0
            }

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Merge_lists_what_reading_a_part_raised_as_the_service_reports_it()
    {
        // Two parts, two files of the same bytes, have their startxref spelled wrong: reading each rebuilds its index, which
        // the report's diagnostics give under its part. The JSON lists them as the report's own JSON does; the text counts
        // them by code with the entries, each code raised by both parts counted twice.
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);
        var bytes = File.ReadAllBytes(two);
        var at = Encoding.Latin1.GetString(bytes).LastIndexOf("startxref", StringComparison.Ordinal);
        bytes[at + 1] = (byte)'x';
        var broken = ToolRun.WriteFile(directory, bytes, "broken.pdf");
        var again = ToolRun.WriteFile(directory, bytes, "again.pdf");

        var json = ToolRun.Of("merge", "-o", output, five, broken, again, "--json");
        var text = ToolRun.Of("merge", "-o", output, "--overwrite", five, broken, again);

        var assembler = new PdfAssembler();
        var parts = new[] { PdfAssemblyPart.FromFile(five), PdfAssemblyPart.FromFile(broken), PdfAssemblyPart.FromFile(again) };
        var report = assembler.Write(assembler.Analyze(parts, cancellationToken: TestContext.Current.CancellationToken), new MemoryStream());
        report.Diagnostics.Select(diagnostic => diagnostic.Part).Distinct().Should().Equal(1, 2);
        json.ExitCode.Should().Be(ToolExitCode.Success, json.Error);
        using var written = JsonDocument.Parse(json.Output);
        using var expected = JsonDocument.Parse(report.ToJson());
        ToolRun.Compact(written.RootElement.GetProperty("diagnostics")).Should().Be(ToolRun.Compact(expected.RootElement.GetProperty("diagnostics")));
        written.RootElement.GetProperty("suppressedDiagnostics").GetInt32().Should().Be(report.SuppressedCount);

        text.ExitCode.Should().Be(ToolExitCode.Success, text.Error);
        var counts = report.Diagnostics.GroupBy(diagnostic => diagnostic.Diagnostic.Code.Value).Select(group => (group.Key, Count: group.Count())).ToList();
        counts.Should().OnlyContain(code => code.Count == 2);
        text.Output.Should().Be(
            $"Merged 3 parts into {output}: 9 pages, {new FileInfo(output).Length} bytes.\n" + string.Concat(counts.Select(code => $"  {code.Key}: {code.Count}\n")));
    }

    [Fact]
    public void Merge_may_write_over_one_of_its_parts()
    {
        using var directory = new TempDirectory();
        var (five, two, _) = Files(directory);

        ToolRun.Of("merge", "-o", two, two, five).ExitCode.Should().Be(ToolExitCode.Success);

        ToolPagesTests.Widths(two).Should().Equal(600, 700, 100, 200, 300, 400, 500);
        Directory.GetFiles(directory.Path).Should().HaveCount(2);
    }

    [Fact]
    public void A_path_that_names_a_file_as_it_stands_is_the_whole_file_even_with_a_colon()
    {
        using var directory = new TempDirectory();
        var odd = ToolPagesTests.Write(directory, "case:1.pdf", TwoPages);

        AssemblyParts.Split(odd).Should().Be((odd, (PdfPageSelection?)null));
        AssemblyParts.Split(@"C:\case\a.pdf").Path.Should().Be(@"C:\case\a.pdf");
        AssemblyParts.Split("a.pdf:").Pages.Should().BeNull();
        AssemblyParts.Split(":1").Pages.Should().BeNull();
        AssemblyParts.Split("a.pdf:intro").Pages.Should().BeNull();

        AssemblyParts.Split("a.pdf:2-z").Should().Be(("a.pdf", PdfPageSelection.Parse("2-z")));
        AssemblyParts.Split(@"C:\a.pdf:label:1..3:odd").Should().Be((@"C:\a.pdf", PdfPageSelection.Parse("label:1..3:odd")), "the first colon a selection follows ends the path");
        AssemblyParts.Split(odd + ":1:even").Should().Be((odd, PdfPageSelection.Parse("1:even")), "the longest start that names a file is the path");

        var output = Path.Combine(directory.Path, "out.pdf");
        ToolRun.Of("merge", "-o", output, odd).ExitCode.Should().Be(ToolExitCode.Success);
        ToolPagesTests.Widths(output).Should().Equal(600, 700);
    }

    [Theory]
    [InlineData("Missing argument: IN, one or more.", false)]
    [InlineData("Invalid pages '9': The selection names page 9, past the last page, 5.", true, ":9")]
    [InlineData("Invalid pages '1,1': page 1 is named twice.", true, ":1,1")]
    [InlineData("Invalid pages '1--2', at character 3: a page is expected", false, ":1--2")]
    [InlineData("Invalid pages 'intro', at character 1: a page is expected", false, ":intro")]
    [InlineData("Invalid pages 'label:x': The selection names the label 'x', which no page of the document shows.", true, ":label:x")]
    public void Merge_refuses_a_command_line_that_names_no_part_or_pages_a_part_lacks(string message, bool namesThePart, params string[] suffix)
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);
        string[] parts = suffix.Length == 0 ? [] : [five + suffix[0]];

        var run = ToolRun.Of(["merge", "-o", output, .. parts]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {(namesThePart ? five + ": " : "")}{message}");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void Merge_needs_an_output_that_names_a_file()
    {
        using var directory = new TempDirectory();
        var (five, _, _) = Files(directory);

        var run = ToolRun.Of("merge", five);
        var empty = ToolRun.Of("merge", "-o", "", five);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith("adpdf: Missing option: -o OUT.");
        var folder = ToolRun.Of("merge", "-o", directory.Path + Path.DirectorySeparatorChar, five);
        var root = ToolRun.Of("merge", "-o", Path.GetPathRoot(directory.Path)!, five);
        var existing = ToolRun.Of("merge", "-o", directory.Path, five);
        var dot = ToolRun.Of("merge", "-o", Path.Combine(directory.Path, "new", "."), five);
        var dots = ToolRun.Of("merge", "-o", Path.Combine(directory.Path, "missing", "deeper", ".."), five);
        var missing = ToolRun.Of("merge", "-o", Path.Combine(directory.Path, "missing") + Path.DirectorySeparatorChar, five);

        folder.ExitCode.Should().Be(ToolExitCode.Usage, folder.Error);
        folder.Error.Should().StartWith($"adpdf: {directory.Path}{Path.DirectorySeparatorChar}: names a folder, not a file to write.");
        root.ExitCode.Should().Be(ToolExitCode.Usage, root.Error);
        existing.ExitCode.Should().Be(ToolExitCode.Usage, existing.Error);
        existing.Error.Should().StartWith($"adpdf: {directory.Path}: names a folder, not a file to write.");
        dot.ExitCode.Should().Be(ToolExitCode.Usage, dot.Error);
        File.Exists(Path.Combine(directory.Path, "new")).Should().BeFalse();
        dots.ExitCode.Should().Be(ToolExitCode.Usage, dots.Error);
        missing.ExitCode.Should().Be(ToolExitCode.Usage, missing.Error);
        empty.ExitCode.Should().Be(ToolExitCode.Usage, empty.Error);
        empty.Error.Should().StartWith("adpdf: Option '--output' is given empty: OUT names nothing.");
    }

    [Fact]
    public void A_part_that_cannot_be_read_ends_with_the_unreadable_code_and_writes_nothing()
    {
        using var directory = new TempDirectory();
        var (five, _, output) = Files(directory);

        var missing = ToolRun.Of("merge", "-o", output, five, Path.Combine(directory.Path, "missing.pdf"));
        missing.ExitCode.Should().Be(ToolExitCode.Unreadable);

        var encrypted = ToolRun.Of("merge", "-o", output, five, Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));
        encrypted.ExitCode.Should().Be(ToolExitCode.Unreadable);
        encrypted.Error.Should().EndWith("A part cannot be encrypted until M16.\n");

        var ranged = ToolRun.Of("merge", "-o", output, Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf") + ":1");
        ranged.ExitCode.Should().Be(ToolExitCode.Unreadable);

        var empty = ToolRun.Of("merge", "-o", output, ToolRun.WriteFile(directory, [], "empty.pdf"));
        empty.ExitCode.Should().Be(ToolExitCode.Unreadable);

        Directory.GetFiles(directory.Path).Should().BeEquivalentTo([five, Path.Combine(directory.Path, "two.pdf"), Path.Combine(directory.Path, "empty.pdf")]);
    }

    [Fact]
    public void An_output_that_cannot_be_written_ends_with_its_own_code_and_leaves_nothing_beside()
    {
        using var directory = new TempDirectory();
        var (five, _, _) = Files(directory);
        var output = Path.Combine(directory.Path, "missing", "out.pdf");

        var run = ToolRun.Of("merge", "-o", output, five);

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        run.Error.Should().StartWith($"adpdf: {output}: ");
    }

    [Fact]
    public void A_certified_part_is_refused_unless_the_caller_allows_its_certification_voided()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var certified = Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf");

        var refused = ToolRun.Of("merge", "-o", output, certified);

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().Contain("are certified").And.Contain("--allow-invalidating-signatures");
        Directory.GetFiles(directory.Path).Should().BeEmpty("nothing is written");

        var merged = ToolRun.Of("merge", "-o", output, certified, "--allow-invalidating-signatures", "--json");

        merged.ExitCode.Should().Be(ToolExitCode.Success, merged.Error);
        merged.Output.Should().Contain("assembly.certification-voided").And.Contain("assembly.signature-not-carried");
        using var written = new PdfReader().Open(output);
        written.GetSignatures().Should().BeEmpty("no signature survives a merge");
    }

    [Fact]
    public void A_write_that_fails_halfway_leaves_the_output_as_it_was()
    {
        using var directory = new TempDirectory();
        var (five, two, output) = Files(directory);
        File.WriteAllText(output, "before");
        var application = new ToolApplication([new MergeCommand(new DocumentOpener(), _ => new FailingAssembler())]);

        var run = ToolRun.Of(application, "merge", "-o", output, "--overwrite", five, two);

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        File.ReadAllText(output).Should().Be("before");
        Directory.GetFiles(directory.Path).Should().HaveCount(3);
    }

    private static (string Five, string Two, string Output) Files(TempDirectory directory) =>
        (ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages),
         ToolPagesTests.Write(directory, "two.pdf", TwoPages),
         Path.Combine(directory.Path, "out.pdf"));

    /// <summary>Plans as the library does, and fails its write once it has begun, as a full disk would.</summary>
    private sealed class FailingAssembler : IPdfAssembler
    {
        private readonly PdfAssembler _assembler = new();

        public PdfAssemblyOptions Options => _assembler.Options;

        public IPdfAssemblyPlan Analyze(IReadOnlyList<PdfAssemblyPart> parts, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
            _assembler.Analyze(parts, progress, cancellationToken);

        public PdfOperationReport Write(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
        {
            output.WriteByte((byte)'%');
            throw new IOException("There is not enough space on the disk.");
        }

        public ValueTask<PdfOperationReport> WriteAsync(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The tool writes synchronously.");
    }

    [Theory]
    [InlineData("merge")]
    [InlineData("collate")]
    public void A_link_to_another_part_leads_into_the_document_unless_it_is_kept(string verb)
    {
        using var directory = new TempDirectory();
        var a = ToolPagesTests.Write(directory, "a.pdf",
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 800] /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /GoToR /F (b.pdf) /D [1 /Fit] >> >>",
        ]);
        var b = ToolPagesTests.Write(directory, "b.pdf", ToolPagesTests.FivePages);
        var output = Path.Combine(directory.Path, "out.pdf");

        Made().Should().Be(1);
        Made("--links", "internal").Should().Be(1);
        Made("--links", "keep").Should().Be(0);

        var refused = ToolRun.Of(verb, "-o", output, "--overwrite", a, b, "--links", "drop");
        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Should().Contain("Invalid value 'drop' of --links: internal or keep.");

        int Made(params string[] options)
        {
            var run = ToolRun.Of([verb, "-o", output, "--overwrite", a, b, "--json", .. options]);
            run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
            using var json = JsonDocument.Parse(run.Output);
            return json.RootElement.GetProperty("report").EnumerateArray().Count(entry => entry.GetProperty("code").GetString() == "link.made-internal");
        }
    }

    [Theory]
    [InlineData("merge", ":1")]
    [InlineData("collate", ":1")]
    [InlineData("split", "")]
    public void What_the_pages_taken_do_not_use_is_left_behind_unless_it_is_kept(string verb, string pages)
    {
        using var directory = new TempDirectory();
        var input = ToolPagesTests.Write(directory, "in.pdf",
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /Resources << /Font << /F1 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 800] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 800] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        ]);

        KeepsTheFont().Should().BeFalse();
        KeepsTheFont("--keep-unused-resources").Should().BeTrue();

        bool KeepsTheFont(params string[] options)
        {
            var output = Path.Combine(directory.Path, verb == "split" ? $"out{options.Length}" : "out.pdf");
            string[] own = verb == "split" ? ["--by", "count=1", "--name", "{index}"] : ["--overwrite"];
            var run = ToolRun.Of([verb, input + pages, "-o", output, .. own, .. options]);
            run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
            using var document = new PdfReader().Open(verb == "split" ? Directory.GetFiles(output)[0] : output);
            return document.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.Get("Font")).GetDictionary(PdfName.Get("F1")) is not null;
        }
    }
}
