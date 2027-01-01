using System.Text;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The verb <c>attachments</c> in-process (M06, slice 12): each action over M06's attachments API, the file names it writes
/// out, its text, its JSON, and its exit codes.
/// </summary>
public class ToolAttachmentsTests
{
    private const string Help = "Run 'adpdf --help' for the verbs, 'adpdf <verb> --help' for a verb's options.\n";

    public static TheoryData<string, string> FileNames => new()
    {
        { "terms.txt", "terms.txt" },
        { "../../etc/passwd", "passwd" },
        { "C:\\Windows\\win.ini", "win.ini" },
        { "a:b?c*d\"e<f>g|h.txt", "a_b_c_d_e_f_g_h.txt" },
        { "tab\there.txt", "tab_here.txt" },
        { "trailing. . ", "trailing" },
        { "..", "attachment-4" },
        { "dir/", "attachment-4" },
        { "", "attachment-4" },
        { "CON", "_CON" },
        { "nul.txt", "_nul.txt" },
        { "com1 .tar.gz", "_com1 .tar.gz" },
        { "console.txt", "console.txt" },
    };

    [Theory]
    [MemberData(nameof(FileNames))]
    public void A_file_is_written_out_under_its_last_segment_with_what_a_file_system_refuses_replaced(string fileName, string written)
    {
        AttachmentsCommand.SafeFileName(fileName, 4).Should().Be(written);
    }

    [Theory]
    [InlineData("real/note.txt")]
    [InlineData("alias/note.txt")]
    public void A_file_to_attach_is_never_replaced_by_the_document(string output)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets only some users make a link.");
        using var directory = new TempDirectory();
        var input = ToolPagesTests.Write(directory, "five.pdf", ToolPagesTests.FivePages);
        var note = Path.Combine(Directory.CreateDirectory(Path.Combine(directory.Path, "real")).FullName, "note.txt");
        File.WriteAllText(note, "note");
        Directory.CreateSymbolicLink(Path.Combine(directory.Path, "alias"), "real");

        var refused = ToolRun.Of("attachments", input, "add", note, "-o", Path.Combine(directory.Path, output));
        var itself = ToolRun.Of("attachments", input, "add", input, "-o", input);

        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Should().Contain("is a file to attach");
        File.ReadAllText(note).Should().Be("note");
        itself.ExitCode.Should().Be(ToolExitCode.Success, itself.Error);
    }

    [Fact]
    public void A_long_file_name_is_cut_to_240_bytes_and_keeps_its_extension()
    {
        AttachmentsCommand.SafeFileName(new string('a', 300) + ".xml", 1).Should().Be(new string('a', 236) + ".xml");
        AttachmentsCommand.SafeFileName(new string('a', 300) + "." + new string('b', 30), 1).Should().Be(new string('a', 240));
        AttachmentsCommand.SafeFileName(new string('é', 300) + ".xml", 1).Should().Be(new string('é', 118) + ".xml", "é takes two bytes");
        AttachmentsCommand.SafeFileName(string.Concat(Enumerable.Repeat("😀", 100)), 1).Should().Be(string.Concat(Enumerable.Repeat("😀", 60)), "a character is never split");
    }

    [Fact]
    public void Help_names_the_verb_and_its_actions()
    {
        ToolRun.Of("--help").Output.Should().Contain("  attachments List, extract, attach or remove the files a document carries.\n");
        ToolRun.Of("attachments", "--help").Output.Should().StartWith("Usage: adpdf attachments FILE list | extract [N...] -o DIR | add PATH... -o OUT | remove N... -o OUT [options]\n");
    }

    [Fact]
    public void Extract_from_a_document_that_carries_no_file_writes_none()
    {
        using var directory = new TempDirectory();
        var input = ToolPagesTests.Write(directory, "plain.pdf", ToolPagesTests.FivePages);
        var output = Path.Combine(directory.Path, "out");

        ToolRun.Of("attachments", input, "extract", "-o", output).Output.Should().Be($"Extracted 0 attachments into {output}.\n");
        Directory.GetFiles(output).Should().BeEmpty();
    }

    [Fact]
    public void A_key_no_pdf_text_string_can_hold_is_a_usage_error()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var source = Source(directory, "a.txt", "a");

        var run = ToolRun.Of("attachments", input, "add", source, "--key", "\uD800", "-o", input);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().Contain(": no PDF text string can hold it.\n");
    }

    [Fact]
    public void List_names_an_annotation_s_file_and_a_file_associated_without_a_relationship()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AF [6 0 R] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Annots [4 0 R] >>")
            .WithObject(4, "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AF [5 0 R] >>")
            .WithObject(5, "<< /Type /Filespec /F (note.txt) /AFRelationship /Supplement >>")
            .WithObject(6, "<< /Type /Filespec /F (plain.txt) >>")
            .BuildClassic(rootNumber: 1));

        var run = ToolRun.Of("attachments", input, "list");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            $"""
            2 attachments in {input}:
                1  document: plain.txt, associated, not embedded
                2  annotation 4 0 on page 1: note.txt, associated as Supplement, not embedded

            """);
    }

    [Fact]
    public void List_numbers_every_file_at_every_level()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);

        var run = ToolRun.Of("attachments", input, "list");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            $"""
            4 attachments in {input}:
                1  document: ../../evil.xml (key data.xml), text/xml, 4 bytes, associated as Alternative
                2  document: outside.txt (key link), not embedded
                3  document: terms.txt (key terms), 5 bytes
                4  page 1: CON.txt

            """);
    }

    [Fact]
    public void List_writes_each_file_in_its_json()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);

        var run = ToolRun.Of("attachments", input, "list", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            """
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-attachments-1.json",
              "action": "list",
              "attachments": [
                {
                  "number": 1,
                  "level": "document",
                  "key": "data.xml",
                  "fileName": "../../evil.xml",
                  "mimeType": "text/xml",
                  "size": 4,
                  "creationDate": "2026-12-01T09:00:00+01:00",
                  "checkSum": "00112233445566778899aabbccddeeff",
                  "associated": true,
                  "relationship": "Alternative",
                  "embedded": true
                },
                {
                  "number": 2,
                  "level": "document",
                  "key": "link",
                  "fileName": "outside.txt",
                  "associated": false,
                  "embedded": false
                },
                {
                  "number": 3,
                  "level": "document",
                  "key": "terms",
                  "fileName": "terms.txt",
                  "description": "Terms",
                  "size": 5,
                  "associated": false,
                  "embedded": true
                },
                {
                  "number": 4,
                  "level": "page",
                  "pageIndex": 0,
                  "annotation": {
                    "number": 9,
                    "generation": 0
                  },
                  "fileName": "CON.txt",
                  "associated": false,
                  "embedded": true
                }
              ],
              "diagnostics": []
            }

            """);
    }

    [Fact]
    public void List_says_when_a_document_carries_no_file()
    {
        using var directory = new TempDirectory();
        var input = ToolPagesTests.Write(directory, "plain.pdf", ToolPagesTests.FivePages);

        var run = ToolRun.Of("attachments", input, "list");

        run.Output.Should().Be($"0 attachments in {input}.\n");
    }

    [Fact]
    public void Extract_writes_every_embedded_file_in_the_directory_under_a_safe_name()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var output = Path.Combine(directory.Path, "out", "files");

        var run = ToolRun.Of("attachments", input, "extract", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            $"""
            Extracted 3 attachments into {output}:
                1  evil.xml, 4 bytes
                3  terms.txt, 5 bytes
                4  _CON.txt, 3 bytes
                2  outside.txt: skipped, the document names the file but does not embed it

            """);
        File.ReadAllText(Path.Combine(output, "evil.xml")).Should().Be("<x/>");
        File.ReadAllText(Path.Combine(output, "terms.txt")).Should().Be("terms");
        File.ReadAllText(Path.Combine(output, "_CON.txt")).Should().Be("con");
        Directory.GetFiles(directory.Path, "*", SearchOption.AllDirectories).Should().HaveCount(4, "the input and the three files, nothing where a name points");
    }

    [Fact]
    public void Extract_writes_the_files_named_in_the_order_named_and_reports_them_in_its_json()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var output = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of("attachments", input, "extract", "3", "2", "3", "-o", output, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            $$"""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-attachments-1.json",
              "action": "extract",
              "files": [
                {
                  "number": 3,
                  "fileName": "terms.txt",
                  "writtenAs": "terms.txt",
                  "bytes": 5
                }
              ],
              "skipped": [
                {
                  "number": 2,
                  "fileName": "outside.txt",
                  "reason": "notEmbedded"
                }
              ],
              "diagnostics": []
            }

            """);
        Directory.GetFiles(output).Should().ContainSingle();
    }

    [Fact]
    public void Extract_gives_two_files_of_one_name_two_names()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var added = Path.Combine(directory.Path, "added.pdf");
        var terms = Source(directory, "terms.txt", "other");
        ToolRun.Of("attachments", input, "add", terms, "--key", "more", "-o", added).ExitCode.Should().Be(ToolExitCode.Success);
        var output = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of("attachments", added, "extract", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        File.ReadAllText(Path.Combine(output, "terms.txt")).Should().Be("other", "the key more comes before the key terms");
        File.ReadAllText(Path.Combine(output, "terms~2.txt")).Should().Be("terms");
    }

    [Fact]
    public void Extract_writes_nothing_when_a_file_exists_already()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var output = Path.Combine(directory.Path, "out");
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "terms.txt"), "mine");

        var run = ToolRun.Of("attachments", input, "extract", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
        run.Error.Should().Be($"adpdf: {Path.Combine(output, "terms.txt")}: the file exists already; nothing was extracted.\n");
        Directory.GetFiles(output).Should().ContainSingle();
        File.ReadAllText(Path.Combine(output, "terms.txt")).Should().Be("mine");
    }

    [Fact]
    public void Extract_into_a_file_fails_as_output()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);

        var run = ToolRun.Of("attachments", input, "extract", "-o", input);

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
    }

    [Fact]
    public void Extract_writes_a_file_as_far_as_it_decodes_and_says_where_it_stopped()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(broken) 4 0 R] >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>")
            .WithObject(4, "<< /Type /Filespec /F (broken.bin) /EF << /F 5 0 R >> >>")
            .Stream(5, "/Type /EmbeddedFile /Filter /Unknown", "data")
            .BuildClassic(rootNumber: 1));
        var output = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of("attachments", input, "extract", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().StartWith($"Extracted 1 attachment into {output}:\n    1  broken.bin, 4 bytes\n  warning          filter.unsupported  The filter /Unknown");
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(ArgumentOutOfRangeException))]
    public void A_file_that_cannot_be_written_whole_is_not_left(Type failure)
    {
        // The last is what a file longer than its file system holds gives on Linux.
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "a.txt");

        var write = () => AttachmentsCommand.Write(() => new Broken(ToolOutputTests.Of(failure)), path);

        write.Should().Throw<ToolOutputException>().WithMessage($"{path}: It failed.");
        Directory.GetFiles(directory.Path).Should().BeEmpty();
    }

    [Fact]
    public void A_file_there_is_neither_written_over_nor_deleted()
    {
        using var directory = new TempDirectory();
        var path = Source(directory, "a.txt", "a");

        var write = () => AttachmentsCommand.Write(() => new MemoryStream([1]), path);

        write.Should().Throw<ToolOutputException>();
        File.ReadAllText(path).Should().Be("a");
    }

    [Fact]
    public void Add_attaches_a_file_to_the_document_with_what_the_options_say()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var output = Path.Combine(directory.Path, "out.pdf");
        var xml = Source(directory, "factur-x.xml", "<invoice/>");

        var run = ToolRun.Of(
            "attachments", input, "add", xml, "-o", output, "--key", "invoice", "--mime", "text/xml", "--description", "The invoice",
            "--relationship", "Data");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be($"Attached 1 attachment into {output}: 5 attachments, full rewrite, {new FileInfo(output).Length} bytes.\n       document: factur-x.xml (key invoice), text/xml, associated as Data\n");

        using var document = new PdfReader().Open(output);
        var added = document.Attachments.Find("invoice")!;
        added.FileName.Should().Be("factur-x.xml");
        added.Description.Should().Be("The invoice");
        added.MimeType.Should().Be((PdfMediaType)"text/xml");
        added.Relationship.Should().Be(PdfAssociatedFileRelationship.Data);
        added.IsAssociated.Should().BeTrue();
        ReadAll(added).Should().Be("<invoice/>");
    }

    [Fact]
    public void Add_takes_an_empty_description_as_free_text_may_be()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var output = Path.Combine(directory.Path, "out.pdf");
        var xml = Source(directory, "factur-x.xml", "<invoice/>");

        var run = ToolRun.Of("attachments", input, "add", xml, "-o", output, "--key", "invoice", "--description", "");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var document = new PdfReader().Open(output);
        document.Attachments.Find("invoice")!.Description.Should().Be("");
    }

    [Fact]
    public void Add_attaches_files_to_a_page_and_reports_them_in_its_json()
    {
        using var directory = new TempDirectory();
        var input = ToolPagesTests.Write(directory, "plain.pdf", ToolPagesTests.FivePages);
        var output = Path.Combine(directory.Path, "out.pdf");
        var first = Source(directory, "a.txt", "a");
        var second = Source(directory, "b.txt", "bb");

        var run = ToolRun.Of("attachments", input, "add", first, second, "--page", "2", "-o", output, "--incremental", "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            $$"""
            {
              "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-attachments-1.json",
              "action": "add",
              "attachments": [
                {
                  "level": "page",
                  "pageIndex": 1,
                  "fileName": "a.txt",
                  "associated": true,
                  "relationship": "Unspecified",
                  "embedded": true
                },
                {
                  "level": "page",
                  "pageIndex": 1,
                  "fileName": "b.txt",
                  "associated": true,
                  "relationship": "Unspecified",
                  "embedded": true
                }
              ],
              "count": {
                "before": 0,
                "after": 2
              },
              "mode": "incremental",
              "version": "1.7",
              "bytesWritten": {{new FileInfo(output).Length}},
              "report": [],
              "diagnostics": []
            }

            """);

        using var document = new PdfReader().Open(output);
        document.Attachments.Select(attachment => (attachment.Page, ReadAll(attachment))).Should().Equal(((PdfPageIndex)1, "a"), ((PdfPageIndex)1, "bb"));
    }

    [Fact]
    public void Add_refuses_a_key_the_document_holds_unless_told_to_rename()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var output = Path.Combine(directory.Path, "out.pdf");
        var terms = Source(directory, "terms", "new");

        var refused = ToolRun.Of("attachments", input, "add", terms, "-o", output);

        refused.ExitCode.Should().Be(ToolExitCode.Usage);
        refused.Error.Should().Be($"adpdf: {input}: the document holds a file under the key terms already: pass --key for another key, or --rename.\n{Help}");
        File.Exists(output).Should().BeFalse();

        ToolRun.Of("attachments", input, "add", terms, "-o", output, "--rename").ExitCode.Should().Be(ToolExitCode.Success);

        using var document = new PdfReader().Open(output);
        ReadAll(document.Attachments.Find("terms~2")!).Should().Be("new");
    }

    [Fact]
    public void Remove_takes_the_files_named_out_of_the_document_it_reads()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);

        var run = ToolRun.Of("attachments", input, "remove", "4", "1", "-o", input, "--incremental");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            $"""
            Removed 2 attachments into {input}: 2 attachments, incremental update, {new FileInfo(input).Length} bytes.
                   page 1: CON.txt
                   document: ../../evil.xml (key data.xml), text/xml, 4 bytes, associated as Alternative

            """);
        Directory.GetFiles(directory.Path).Should().ContainSingle("the file written beside the input is moved over it");

        using var document = new PdfReader().Open(input);
        document.Attachments.Select(attachment => attachment.Key).Should().Equal("link", "terms");
    }

    [Fact]
    public void Remove_takes_a_pin_listed_at_two_levels_out_once()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Annots [4 0 R] >>")
            .WithObject(4, "<< /Subtype /FileAttachment /Rect [0 0 9 9] /FS 5 0 R /AF [5 0 R 7 0 R] >>")
            .WithObject(5, "<< /Type /Filespec /F (a.txt) /EF << /F 6 0 R >> >>")
            .WithObject(6, "<< /Type /EmbeddedFile /Length 1 >>\nstream\nx\nendstream")
            .WithObject(7, "<< /Type /Filespec /F (b.txt) /EF << /F 6 0 R >> >>")
            .BuildClassic(rootNumber: 1));

        var run = ToolRun.Of("attachments", input, "remove", "1", "2", "3", "-o", input);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var document = new PdfReader().Open(input);
        document.Attachments.Should().BeEmpty();
    }

    [Fact]
    public void Remove_does_not_say_a_file_is_gone_that_it_no_longer_finds()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, """
                << /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Annots [
                << /Subtype /FileAttachment /Rect [0 0 9 9] /FS << /Type /Filespec /F (a.txt) /EF << /F 4 0 R >> >> >>
                << /Subtype /FileAttachment /Rect [9 9 18 18] /FS << /Type /Filespec /F (b.txt) /EF << /F 5 0 R >> >> >>] >>
                """)
            .WithObject(4, "<< /Type /EmbeddedFile /Length 1 >>\nstream\nx\nendstream")
            .WithObject(5, "<< /Type /EmbeddedFile /Length 1 >>\nstream\ny\nendstream")
            .BuildClassic(rootNumber: 1));
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("attachments", input, "remove", "1", "2", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable, run.Error);
        run.Error.Should().Contain("attachment 2 is no longer found").And.Contain("one at a time");
        File.Exists(output).Should().BeFalse();
        ToolRun.Of("attachments", input, "remove", "2", "1", "-o", output).ExitCode.Should().Be(ToolExitCode.Success);
    }

    [Fact]
    public void Remove_does_not_take_the_file_of_one_pin_for_that_of_another()
    {
        using var directory = new TempDirectory();
        // The array of files of the first pin is the list of annotations of the second page: the third page shows the second pin again.
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 7 0 R 10 0 R] /Count 3 /MediaBox [0 0 100 100] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>")
            .WithObject(4, "<< /Subtype /FileAttachment /Rect [0 0 9 9] /FS 5 0 R /AF 11 0 R >>")
            .WithObject(5, "<< /Type /Filespec /F (a.txt) /EF << /F 6 0 R >> >>")
            .WithObject(6, "<< /Type /EmbeddedFile /Length 1 >>\nstream\nx\nendstream")
            .WithObject(7, "<< /Type /Page /Parent 2 0 R /Annots 11 0 R >>")
            .WithObject(8, "<< /Subtype /FileAttachment /Rect [0 0 9 9] /FS 9 0 R >>")
            .WithObject(9, "<< /Type /Filespec /F (b.txt) /EF << /F 6 0 R >> >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Annots [8 0 R] >>")
            .WithObject(11, "[8 0 R]")
            .BuildClassic(rootNumber: 1));
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("attachments", input, "remove", "1", "3", "-o", output);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable, run.Error);
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void List_shows_a_file_associated_with_an_annotation_written_in_its_page()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Annots [<< /Subtype /Square /Rect [0 0 9 9] /AF [4 0 R] >>] >>")
            .WithObject(4, "<< /Type /Filespec /F (a.txt) /EF << /F 5 0 R >> >>")
            .WithObject(5, "<< /Type /EmbeddedFile /Length 1 >>\nstream\nx\nendstream")
            .BuildClassic(rootNumber: 1));

        var run = ToolRun.Of("attachments", input, "list");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Contain("annotation on page 1: a.txt");
    }

    [Fact]
    public void Remove_reports_its_edit_in_its_json()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("attachments", input, "remove", "2", "-o", output, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Contain("\"action\": \"remove\",").And.Contain("\"before\": 4,\n    \"after\": 3").And.Contain("\"mode\": \"fullRewrite\"");
    }

    [Theory]
    [InlineData("attachments")]
    [InlineData("attachments", "{0}")]
    [InlineData("attachments", "{0}", "show")]
    [InlineData("attachments", "{0}", "list", "1")]
    [InlineData("attachments", "{0}", "list", "-o", "out")]
    [InlineData("attachments", "{0}", "list", "--incremental")]
    [InlineData("attachments", "{0}", "extract")]
    [InlineData("attachments", "{0}", "extract", "-o", "out", "--key", "k")]
    [InlineData("attachments", "{0}", "extract", "0", "-o", "out")]
    [InlineData("attachments", "{0}", "extract", "+1", "-o", "out")]
    [InlineData("attachments", "{0}", "extract", "5", "-o", "out")]
    [InlineData("attachments", "{0}", "extract", "x", "-o", "out")]
    [InlineData("attachments", "{0}", "remove", "-o", "out")]
    [InlineData("attachments", "{0}", "remove", "1")]
    [InlineData("attachments", "{0}", "remove", "1", "-o", "out", "--mime", "text/xml")]
    [InlineData("attachments", "{0}", "add", "-o", "out")]
    [InlineData("attachments", "{0}", "add", "{0}", "{0}", "-o", "out", "--key", "k")]
    [InlineData("attachments", "{0}", "add", "{0}", "-o", "out", "--page", "1", "--key", "k")]
    [InlineData("attachments", "{0}", "add", "{0}", "-o", "out", "--page", "1", "--rename")]
    [InlineData("attachments", "{0}", "add", "{0}", "-o", "out", "--page", "2")]
    [InlineData("attachments", "{0}", "add", "{0}", "-o", "out", "--page", "0")]
    [InlineData("attachments", "{0}", "add", "{0}", "-o", "out", "--mime", "xml")]
    [InlineData("attachments", "{0}", "add", "{0}", "-o", "out", "--relationship=")]
    public void Wrong_arguments_are_usage_errors(params string[] arguments)
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);

        var run = ToolRun.Of([.. arguments.Select(argument => argument.Replace("{0}", input, StringComparison.Ordinal))]);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Output);
        run.Error.Should().StartWith("adpdf: ").And.EndWith(Help);
    }

    [Fact]
    public void A_number_past_the_files_says_how_many_there_are()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var plain = ToolPagesTests.Write(directory, "plain.pdf", ToolPagesTests.FivePages);

        ToolRun.Of("attachments", input, "remove", "5", "-o", input).Error.Should().StartWith("adpdf: Invalid attachment number '5': the document carries 4 attachments.");
        ToolRun.Of("attachments", plain, "remove", "1", "-o", plain).Error.Should().StartWith("adpdf: Invalid attachment number '1': the document carries no file.");
    }

    [Fact]
    public void A_file_to_attach_that_does_not_exist_is_an_unreadable_input()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);
        var missing = Path.Combine(directory.Path, "missing.txt");

        var run = ToolRun.Of("attachments", input, "add", missing, "-o", input);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {missing}: no such file.\n");
    }

    [Fact]
    public void An_unreadable_document_is_an_unreadable_input()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, "not a pdf"u8.ToArray());

        ToolRun.Of("attachments", input, "list").ExitCode.Should().Be(ToolExitCode.Unreadable);
    }

    [Fact]
    public void A_catalog_held_in_the_trailer_asks_for_a_repair()
    {
        using var directory = new TempDirectory();
        var bytes = new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>")
            .BuildClassic(rootNumber: 1, trailerEntries: string.Empty);
        var text = Encoding.Latin1.GetString(bytes).Replace("/Root 1 0 R", "/Root << /Type /Catalog /Pages 2 0 R >>", StringComparison.Ordinal);
        var input = ToolRun.WriteFile(directory, Encoding.Latin1.GetBytes(text));
        var source = Source(directory, "a.txt", "a");

        var run = ToolRun.Of("attachments", input, "add", source, "-o", Path.Combine(directory.Path, "out.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.Unreadable, run.Error);
        run.Error.Should().EndWith("Run adpdf repair first.\n");
    }

    [Theory]
    [InlineData(2147483642, 2147483643L, "add", 2)]
    [InlineData(2147483647, 2147483647L, "remove", 0)]
    public void An_update_that_needs_a_number_past_the_last_the_input_names_ends_with_the_unreadable_code_and_a_full_rewrite_writes_it(int high, long size, string action, int left)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, HighNumberFile.Of(high, size), "input.pdf");
        var output = Path.Combine(directory.Path, "out.pdf");
        string[] arguments = ["attachments", input, action, action == "add" ? Source(directory, "b.txt", "b") : "1", "-o", output];

        var refused = ToolRun.Of([.. arguments, "--incremental"]);

        refused.ExitCode.Should().Be(ToolExitCode.Unreadable, refused.Error);
        refused.Error.Should().StartWith($"adpdf: {input}: ").And.EndWith("Save without --incremental, which numbers the objects again.\n");
        File.Exists(output).Should().BeFalse("nothing is written");

        var rewritten = ToolRun.Of(arguments);

        rewritten.ExitCode.Should().Be(ToolExitCode.Success, rewritten.Error);
        using var document = new PdfReader().Open(output);
        document.Attachments.Count.Should().Be(left);
    }

    [Fact]
    public void Add_to_a_document_whose_pdf_a_claim_the_file_breaks_is_refused_until_the_options_meet_it()
    {
        using var directory = new TempDirectory();
        var input = Claiming(directory, "3");
        var output = Path.Combine(directory.Path, "out.pdf");
        var xml = Source(directory, "factur-x.xml", "<invoice/>");

        var refused = ToolRun.Of("attachments", input, "add", xml, "-o", output);

        refused.ExitCode.Should().Be(ToolExitCode.Refused, refused.Error);
        refused.Error.Should().StartWith("adpdf: refused: The document claims PDF/A-3, which asks an embedded file for its media type");
        File.Exists(output).Should().BeFalse();

        var run = ToolRun.Of("attachments", input, "add", xml, "-o", output, "--mime", "text/xml", "--relationship", "Data");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var document = new PdfReader().Open(output);
        document.Attachments.Single().Relationship.Should().Be(PdfAssociatedFileRelationship.Data);
    }

    [Fact]
    public void Add_vouches_for_a_file_of_pdf_a_where_told_to()
    {
        using var directory = new TempDirectory();
        var input = Claiming(directory, "2");
        var output = Path.Combine(directory.Path, "out.pdf");
        var part = Source(directory, "part.pdf", "%PDF-1.7");

        ToolRun.Of("attachments", input, "add", part, "-o", output).ExitCode.Should().Be(ToolExitCode.Refused);

        var run = ToolRun.Of("attachments", input, "add", part, "-o", output, "--pdfa");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var document = new PdfReader().Open(output);
        document.Attachments.Single().FileName.Should().Be("part.pdf");
    }

    [Fact]
    public void An_output_in_a_missing_directory_is_not_written()
    {
        using var directory = new TempDirectory();
        var input = Carrying(directory);

        var run = ToolRun.Of("attachments", input, "remove", "1", "-o", Path.Combine(directory.Path, "missing", "out.pdf"));

        run.ExitCode.Should().Be(ToolExitCode.OutputFailed);
    }

    /// <summary>
    /// Three files in the name tree — one associated and named as a path, one only named, not embedded —, and a
    /// <c>FileAttachment</c> annotation's file, named as a device of Windows, on the one page.
    /// </summary>
    private static string Carrying(TempDirectory directory) => ToolRun.WriteFile(directory, new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(data.xml) 6 0 R (link) 8 0 R (terms) 4 0 R] >> >> /AF [6 0 R] >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Annots [9 0 R] >>")
        .WithObject(4, "<< /Type /Filespec /F (terms.txt) /UF (terms.txt) /Desc (Terms) /EF << /F 5 0 R >> >>")
        .Stream(5, "/Type /EmbeddedFile /Params << /Size 5 >>", "terms")
        .WithObject(6, "<< /Type /Filespec /F (../../evil.xml) /AFRelationship /Alternative /EF << /F 7 0 R >> >>")
        .Stream(7, "/Type /EmbeddedFile /Subtype /text#2Fxml /Params << /Size 4 /CreationDate (D:20261201090000+01'00') /CheckSum <00112233445566778899AABBCCDDEEFF> >>", "<x/>")
        .WithObject(8, "<< /Type /Filespec /F (outside.txt) >>")
        .WithObject(9, "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 10 0 R >>")
        .WithObject(10, "<< /Type /Filespec /F (CON.txt) /EF << /F 11 0 R >> >>")
        .Stream(11, "/Type /EmbeddedFile", "con")
        .BuildClassic(rootNumber: 1));

    /// <summary>A document of one page whose metadata claims PDF/A of <paramref name="part"/>, at level b.</summary>
    private static string Claiming(TempDirectory directory, string part) => ToolRun.WriteFile(directory, new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>")
        .Stream(4, "/Type /Metadata /Subtype /XML", $"""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="{part}" pdfaid:conformance="B"/>
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """)
        .BuildClassic(rootNumber: 1));

    private static string Source(TempDirectory directory, string name, string text)
    {
        var path = Path.Combine(directory.Path, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static string ReadAll(PdfAttachment attachment)
    {
        using var reader = new StreamReader(attachment.OpenRead());
        return reader.ReadToEnd();
    }

    /// <summary>Gives a byte, then fails.</summary>
    private sealed class Broken(Exception failure) : MemoryStream([1])
    {
        public override void CopyTo(Stream destination, int bufferSize)
        {
            destination.WriteByte(1);
            throw failure;
        }
    }
}
