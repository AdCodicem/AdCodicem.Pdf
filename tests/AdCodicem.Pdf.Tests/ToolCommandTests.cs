using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The verbs <c>info</c>, <c>validate</c> and <c>repair</c> in-process (M06, slice 12): their text, their JSON byte for byte
/// where it must be stable, and their exit codes.
/// </summary>
public class ToolCommandTests
{
    private const string Trailer = "<< /Size 4 /Root 1 0 R >>";

    private static string Contract => Corpus.PathOf("documents/contract/chromium-contract-fr.pdf");

    private static string Signed => Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf");

    private static string Encrypted => Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf");

    private static string NoIndex => Corpus.PathOf("documents/damaged/invoice-no-xref.pdf");

    [Fact]
    public void Info_writes_what_the_file_says_about_itself_as_its_schema_describes_byte_for_byte()
    {
        using var directory = new TempDirectory();
        var path = ToolRun.WriteFile(directory, PdfTemplate.SoundWith(Trailer, "<< /Size 4 /Root 1 0 R /Info << /Title (Contrat) /Producer (Hand) /CreationDate (D:20261212) >> >>"));

        var run = ToolRun.Of("info", path, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Error.Should().BeEmpty();
        run.Output.Should().Be(
            """
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-info-1.json",
              "version": "1.7",
              "encrypted": false,
              "objects": 4,
              "metadata": {
                "title": "Contrat",
                "producer": "Hand",
                "creationDate": "D:20261212"
              },
              "pages": 1,
              "outline": {
                "count": 0,
                "depth": 0
              },
              "attachments": {
                "count": 0,
                "associated": 0
              },
              "revisions": {
                "count": 1,
                "reliable": true,
                "trailingBytes": 0
              },
              "signatures": [],
              "reader": {
                "repaired": false,
                "diagnostics": []
              }
            }

            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Info_names_each_signature_with_its_coverage()
    {
        var run = ToolRun.Of("info", Signed);

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().Contain("Revisions:      2\n").And.Contain("Signatures:     1\n  approval 'Signature1': wholeFile, closes revision 1\n");

        using var json = JsonDocument.Parse(ToolRun.Of("info", Signed, "--json").Output);
        var signature = json.RootElement.GetProperty("signatures")[0];
        signature.GetProperty("kind").GetString().Should().Be("approval");
        signature.GetProperty("field").GetString().Should().Be("Signature1");
        signature.GetProperty("coverage").GetString().Should().Be("wholeFile");
        signature.GetProperty("revision").GetInt32().Should().Be(1);
        signature.GetProperty("subFilter").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Info_reads_an_encrypted_file_for_what_needs_no_decryption()
    {
        var run = ToolRun.Of("info", Encrypted);
        var json = ToolRun.Of("info", Encrypted, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().Contain("Encrypted:      yes\n").And.NotContain("Pages:", "the page tree may be encrypted").And.NotContain("Bookmarks:", "their titles are encrypted").And.NotContain("Attachments:", "the files' names are encrypted");
        run.Output.Should().Contain("Objects:").And.NotContainAny(["Title:", "Creator:", "Producer:", "CreationDate:", "ModDate:"], "the document information's strings are encrypted");
        json.ExitCode.Should().Be(ToolExitCode.Success);
        using var written = JsonDocument.Parse(json.Output);
        written.RootElement.GetProperty("metadata").EnumerateObject().Should().BeEmpty("the document information's strings are encrypted");
        written.RootElement.TryGetProperty("pages", out _).Should().BeFalse();
        using var document = new PdfReader(PdfReaderOptions.Default with { ThrowOnEncrypted = false }).Open(Encrypted);
        document.Info.GetText(PdfName.Get("Producer")).Should().NotBeNull("the file has a producer, which is withheld");
    }

    [Fact]
    public void Info_gives_the_pages_their_labels_how_the_document_opens_and_its_files()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageMode /UseOutlines /PageLayout /TwoColumnLeft /Outlines << /First 8 0 R >> /AF [6 0 R] /PageLabels << /Nums [0 << /S /r >> 2 << /S /D /P (A-) /St 5 >>] >> /Names << /EmbeddedFiles << /Names [(a) 6 0 R (b) 7 0 R] >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>")
            .WithObject(6, "<< /Type /Filespec /F (a.xml) /AFRelationship /Alternative >>")
            .WithObject(7, "<< /Type /Filespec /F (b.txt) >>")
            .WithObject(8, "<< /Title (One) /First 9 0 R /Next 10 0 R >>")
            .WithObject(9, "<< /Title (Below) >>")
            .WithObject(10, "<< /Title (Two) >>")
            .BuildClassic(rootNumber: 1));

        var text = ToolRun.Of("info", input);
        var json = ToolRun.Of("info", input, "--json");

        text.Output.Should().Contain("Pages:          3, labeled in 2 ranges\nPage mode:      UseOutlines\nPage layout:    TwoColumnLeft\nBookmarks:      3, 2 levels deep\nAttachments:    2, 1 associated\n");
        json.Output.Should().Contain(
            """
              "pages": 3,
              "pageLabels": [
                {
                  "startIndex": 0,
                  "style": "lowerRoman",
                  "firstNumber": 1
                },
                {
                  "startIndex": 2,
                  "style": "decimal",
                  "prefix": "A-",
                  "firstNumber": 5
                }
              ],
              "pageMode": "UseOutlines",
              "pageLayout": "TwoColumnLeft",
              "outline": {
                "count": 3,
                "depth": 2
              },
              "attachments": {
                "count": 2,
                "associated": 1
              },
            """.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void Info_names_one_label_range_in_the_singular()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /D >>] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>")
            .BuildClassic(rootNumber: 1));

        ToolRun.Of("info", input).Output.Should().Contain("Pages:          1, labeled in 1 range\nBookmarks:      0\nAttachments:    0\n");
    }

    [Fact]
    public void Info_says_what_the_reader_repaired_and_escapes_what_a_terminal_would_obey()
    {
        using var directory = new TempDirectory();
        var damaged = PdfTemplate.Sound
            .Replace(Trailer, "<< /Size 4 /Root 1 0 R /Info << /Title <FEFF0061001B005B0032004A0062> >> >>", StringComparison.Ordinal)
            .Replace("startxref\n{xref:1}", "startxref\n7", StringComparison.Ordinal);
        var path = ToolRun.WriteFile(directory, PdfTemplate.Build(damaged));

        var run = ToolRun.Of("info", path);

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().Contain("Title:          a\\u001b[2Jb\n").And.NotContain("\u001b");
        run.Output.Should().Contain("Reader:         repaired on opening, ");
    }

    [Fact]
    public void Info_text_without_a_version_says_so()
    {
        using var directory = new TempDirectory();
        var path = ToolRun.WriteFile(directory, PdfTemplate.Build(PdfTemplate.Sound.Replace("%PDF-1.7\n", "", StringComparison.Ordinal)));

        var text = ToolRun.Of("info", path);
        using var json = JsonDocument.Parse(ToolRun.Of("info", path, "--json").Output);

        text.Output.Should().StartWith("Version:        unknown\n");
        json.RootElement.GetProperty("version").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public void Validate_writes_the_validation_reports_json_and_answers_success_without_errors()
    {
        var run = ToolRun.Of("validate", Contract, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().Be(ReportJson(Contract, PdfValidatorOptions.Default) + "\n");
    }

    [Fact]
    public void Validate_answers_findings_on_an_error_and_lists_each_finding()
    {
        var run = ToolRun.Of("validate", NoIndex);

        run.ExitCode.Should().Be(ToolExitCode.Findings);
        run.Output.Should().StartWith("error       file.startxref-missing  ")
            .And.EndWith("\n\nstructural 1: errors 1, warnings 0, information 0\n");
    }

    [Fact]
    public void Validate_takes_the_profile_by_name_and_leaves_the_content_rules_out_on_request()
    {
        var run = ToolRun.Of("validate", Contract, "--profile", "STRUCTURAL", "--no-content", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().Be(ReportJson(Contract, PdfValidatorOptions.Default with { IncludeContentRules = false }) + "\n");
        ToolRun.Of("validate", Contract).Output.Should().Be("structural 1: errors 0, warnings 0, information 0\n");
    }

    [Fact]
    public void Validate_reads_an_encrypted_files_structure()
    {
        ToolRun.Of("validate", Encrypted).ExitCode.Should().NotBe(ToolExitCode.Unreadable);
    }

    [Fact]
    public void Repair_writes_the_repaired_file_and_its_report()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "repaired.pdf");

        var run = ToolRun.Of("repair", NoIndex, "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().StartWith($"Repaired into {output}: conservative, ")
            .And.Contain("\nApplied:\n  rebuildIndex            file.startxref-missing  ");

        using var repaired = new PdfReader().Open(output);
        new PdfValidator().Validate(repaired).HasErrors.Should().BeFalse();
    }

    [Fact]
    public void Repair_json_is_the_report_of_the_repair_the_library_makes()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "repaired.pdf");
        var input = Corpus.PathOf("documents/damaged/invoice-truncated-tail.pdf");

        var run = ToolRun.Of("repair", input, "--output", output, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        using var json = JsonDocument.Parse(run.Output);
        var root = json.RootElement;
        root.GetProperty("$schema").GetString().Should().Be(RepairCommand.SchemaUri);
        root.GetProperty("mode").GetString().Should().Be("conservative");
        root.GetProperty("revision").GetInt32().Should().Be(0);
        root.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length);
        root.GetProperty("leavesFaults").GetBoolean().Should().BeFalse();
        root.GetProperty("applied").EnumerateArray().Select(remedy => remedy.GetProperty("kind").GetString())
            .Should().Equal("rebuildIndex", "rebuildIndex", "nullReference");
        var nulled = root.GetProperty("applied")[2];
        nulled.GetProperty("object").GetProperty("number").GetInt32().Should().Be(2);
        nulled.GetProperty("loss").GetString().Should().NotBeNullOrEmpty();
        root.GetProperty("losses").EnumerateArray().Select(loss => loss.GetProperty("kind").GetString())
            .Should().Equal("streamData", "reference", "reference");
        root.GetProperty("losses")[0].GetProperty("position").GetInt64().Should().BePositive();
        root.GetProperty("losses")[1].GetProperty("pageIndex").GetInt32().Should().Be(0);
        root.GetProperty("skippedRules").GetArrayLength().Should().Be(0, "the analysis decoded the streams");
        run.Output.Should().EndWith("}\n");
    }

    [Fact]
    public void Repair_without_the_content_rules_says_it_did_not_check_the_streams()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "repaired.pdf");
        var input = Corpus.PathOf("documents/damaged/invoice-truncated-tail.pdf");

        var text = ToolRun.Of("repair", input, "-o", output, "--no-content");
        var json = ToolRun.Of("repair", input, "-o", output, "--overwrite", "--no-content", "--json");

        text.ExitCode.Should().Be(ToolExitCode.Success);
        text.Output.Should().Contain("\nLost:\n  streamData              ", "the stream the file cut short is a fault of its structure, which the analysis still reads")
            .And.EndWith("\nContent not checked: stream.data-lost, stream.data-malformed, stream.checked-in-part, signature.forbidden-change, "
                + "signature.unexplained-change, signature.checked-in-part left out; a stream whose data does not decode, and a change made after a signature, "
                + "are not reported.\n");
        using var document = JsonDocument.Parse(json.Output);
        document.RootElement.GetProperty("skippedRules").EnumerateArray().Select(rule => rule.GetString())
            .Should().Equal(ValidationProfile.Structural.ContentRuleIds.Select(rule => rule.Value));
    }

    [Fact]
    public void Repair_text_names_what_it_lost()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "repaired.pdf");

        var run = ToolRun.Of("repair", Corpus.PathOf("documents/damaged/invoice-truncated-tail.pdf"), "-o", output, "--mode", "Rebuild");

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().StartWith($"Repaired into {output}: rebuild, ").And.Contain("\nLost:\n  streamData              ");
    }

    [Fact]
    public void Repair_of_a_sound_file_writes_it_as_it_was()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "same.pdf");

        var run = ToolRun.Of("repair", Contract, "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().Be($"Nothing to repair: {output} written as it was ({new FileInfo(Contract).Length} bytes).\n");
        File.ReadAllBytes(output).Should().Equal(File.ReadAllBytes(Contract));
    }

    [Fact]
    public void Repair_may_write_over_its_input()
    {
        using var directory = new TempDirectory();
        var path = ToolRun.WriteFile(directory, File.ReadAllBytes(NoIndex));

        ToolRun.Of("repair", path, "-o", path).ExitCode.Should().Be(ToolExitCode.Success);

        using (var repaired = new PdfReader().Open(path))
        {
            repaired.WasRepaired.Should().BeFalse();
        }

        Directory.GetFiles(directory.Path).Should().Equal(path);
        OutputFile.SameFile(path, Path.Combine(directory.Path, ".", "input.pdf")).Should().BeTrue();
        OutputFile.SameFile(path, Path.Combine(directory.Path, "other.pdf")).Should().BeFalse();
    }

    [Fact]
    public void A_rebuild_of_a_signed_file_is_refused_unless_the_caller_insists()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "rebuilt.pdf");

        var refused = ToolRun.Of("repair", Signed, "-o", output, "--mode", "rebuild");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Output.Should().BeEmpty();
        refused.Error.Should().StartWith("adpdf: refused: ").And.EndWith("Pass --mode conservative to keep what is signed, or --allow-invalidating-signatures to write it anyway.\n");
        File.Exists(output).Should().BeFalse();

        ToolRun.Of("repair", Signed, "-o", output, "--mode", "rebuild", "--allow-invalidating-signatures").ExitCode.Should().Be(ToolExitCode.Success);
        File.Exists(output).Should().BeTrue();
    }

    [Fact]
    public void Repair_of_an_encrypted_file_ends_with_the_unreadable_code()
    {
        using var directory = new TempDirectory();

        var run = ToolRun.Of("repair", Encrypted, "-o", Path.Combine(directory.Path, "out.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {Encrypted}: the document is encrypted, which this version cannot decrypt.\n");
    }

    [Fact]
    public void An_output_that_cannot_be_written_ends_with_its_own_code()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "missing-directory", "out.pdf");

        var run = ToolRun.Of("repair", NoIndex, "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        run.Output.Should().BeEmpty();
        run.Error.Should().StartWith($"adpdf: {output}: ");
    }

    [Fact]
    public void A_conservative_repair_that_needs_a_number_past_the_last_the_input_names_ends_with_the_unreadable_code_and_a_rebuild_writes_it()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, HighNumberFile.Of(2147483647, 2147483647), "input.pdf");
        var output = Path.Combine(directory.Path, "out.pdf");

        var refused = ToolRun.Of("repair", input, "-o", output);

        refused.ExitCode.Should().Be(ToolExitCode.Unreadable, refused.Error);
        refused.Error.Should().StartWith($"adpdf: {input}: ").And.EndWith("Run with --mode rebuild, which numbers the objects again.\n");
        File.Exists(output).Should().BeFalse("nothing is written");

        var rebuilt = ToolRun.Of("repair", input, "-o", output, "--mode", "rebuild");

        rebuilt.ExitCode.Should().Be(ToolExitCode.Success, rebuilt.Error);
        using var document = new PdfReader().Open(output);
        document.Attachments.Count.Should().Be(1);
    }

    [Fact]
    public void Only_an_error_the_repair_leaves_as_a_fault_answers_findings()
    {
        using var document = new PdfReader().Open(NoIndex);
        var repairer = new PdfRepairer();
        var plan = repairer.Analyze(document);
        var remedy = plan.Remedies.Single(remedy => remedy.Finding.Severity == PdfValidationSeverity.Error);
        using var output = new MemoryStream();

        var report = repairer.Apply(plan.Without(remedy), output);

        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller);
        RepairCommand.LeavesErrors(report).Should().BeTrue();
        RepairCommand.LeavesErrors(repairer.Apply(plan, new MemoryStream())).Should().BeFalse();
    }

    [Fact]
    public void Repair_text_lists_what_it_left_alone_and_says_faults_remain()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("repair", Corpus.PathOf("documents/damaged/invoice-junk-prefix.pdf"), "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success, "a warning left alone is no error");
        run.Output.Should().StartWith("Nothing to repair: ")
            .And.Contain("\nLeft alone:\n  needsRebuild            file.header-offset  ")
            .And.EndWith("\n\nThe file still has faults the repair could not mend.\n");

        using var json = JsonDocument.Parse(ToolRun.Of("repair", Corpus.PathOf("documents/damaged/invoice-junk-prefix.pdf"), "-o", output, "--overwrite", "--json").Output);
        var left = json.RootElement.GetProperty("leftAlone")[0];
        left.GetProperty("reason").GetString().Should().Be("needsRebuild");
        left.GetProperty("ruleId").GetString().Should().Be("file.header-offset");
        left.GetProperty("severity").GetString().Should().Be("warning");
        left.GetProperty("message").GetString().Should().NotBeNullOrEmpty();
        json.RootElement.TryGetProperty("revision", out _).Should().BeFalse("a repair that applies nothing writes no revision");
    }

    [Fact]
    public void Repair_answers_findings_when_it_leaves_an_error_and_writes_the_saves_diagnostics()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");

        ToolRun.Of("repair", Corpus.PathOf("vendor/opf-format-corpus/distiller7-pscript5-census-housing-units-2005.pdf"), "-o", output)
            .ExitCode.Should().Be(ToolExitCode.Findings);

        var run = ToolRun.Of("repair", Corpus.PathOf("documents/damaged/pdfmaker707-word-va-esig-developer-guide-zeroed-block.pdf"), "-o", output, "--overwrite", "--json");
        using var json = JsonDocument.Parse(run.Output);
        var diagnostic = json.RootElement.GetProperty("diagnostics")[0];
        diagnostic.GetProperty("severity").GetString().Should().Be("warning");
        diagnostic.GetProperty("code").GetString().Should().Be("write.pages-lost", "a conservative repair does not gather the pages a lost page tree held");
        diagnostic.TryGetProperty("position", out _).Should().BeFalse("the diagnostic names no place in the file");
    }

    [Fact]
    public void An_encrypted_file_a_repair_cannot_write_back_ends_with_the_unreadable_code()
    {
        using var directory = new TempDirectory();
        var command = new RepairCommand(new EncryptedOpener());

        var run = ToolRun.Of(new ToolApplication([command]), "repair", Encrypted, "-o", Path.Combine(directory.Path, "out.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {Encrypted}: the document is encrypted, which this version cannot write back.\n");
    }

    private static string ReportJson(string path, PdfValidatorOptions options)
    {
        using var document = new PdfReader().Open(path);
        using var buffer = new MemoryStream();
        new PdfValidator(options).Validate(document).WriteJson(buffer);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Opens every file, an encrypted one included, whatever the verb asks.</summary>
    private sealed class EncryptedOpener : IDocumentOpener
    {
        public IPdfDocument Open(string path, bool allowEncrypted, bool unbounded) =>
            new PdfReader(PdfReaderOptions.Default with { ThrowOnEncrypted = false }).Open(path);
    }
}
