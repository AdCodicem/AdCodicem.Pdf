using System.Globalization;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A reader guard a valid file reaches while a verb reads or writes it: one the library cannot go past ends the run with the
/// unreadable code and a message the tool's user can act on, never a stack trace, one reported names the option where the
/// tool writes it, and <c>--no-limits</c> reads the file whole.
/// </summary>
public class ToolLimitTests
{
    private const string Remedy = "Run with --no-limits to read past it, for a file you trust.\n";

    [Theory]
    [InlineData("merge")]
    [InlineData("pages rotate")]
    [InlineData("pages rotate --incremental")]
    [InlineData("pages remove")]
    [InlineData("pages select")]
    [InlineData("attachments add")]
    [InlineData("qrbill")]
    public void A_guard_a_valid_file_reaches_while_a_verb_writes_ends_with_the_unreadable_code_and_the_option_that_lifts_it(string verb)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, LengthsInTurn());
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of(Arguments(verb, input, output, directory));

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Output.Should().BeEmpty();
        run.Error.Should().StartWith("adpdf: ").And.EndWith(Remedy).And.NotContain("PdfReaderLimits").And.NotContain("   at ");
        run.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Should().ContainSingle();
        Directory.GetFiles(directory.Path).Select(Path.GetFileName).Should().BeEquivalentTo("input.pdf", "attached.txt");
    }

    [Theory]
    [InlineData("merge")]
    [InlineData("pages rotate --incremental")]
    [InlineData("attachments add")]
    [InlineData("qrbill")]
    public void The_option_reads_the_file_without_the_reader_s_guards(string verb)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, LengthsInTurn());
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of([.. Arguments(verb, input, output, directory), "--no-limits"]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var written = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Unbounded }).Open(output);
        written.Pages.Count.Should().Be(verb == "qrbill" ? Pages + 1 : Pages);
    }

    [Theory]
    [InlineData("info")]
    [InlineData("validate")]
    [InlineData("repair")]
    [InlineData("pages")]
    [InlineData("merge")]
    [InlineData("attachments")]
    [InlineData("collate")]
    [InlineData("normalize")]
    [InlineData("impose")]
    [InlineData("stamp")]
    [InlineData("bates")]
    [InlineData("images")]
    [InlineData("qrbill")]
    [InlineData("outline")]
    [InlineData("split")]
    [InlineData("unpack")]
    public void Every_verb_takes_the_option(string verb)
    {
        ToolRun.Of(verb, "--help").Output.Should().Contain("  --no-limits ");
    }

    [Fact]
    public void A_guard_s_refusal_names_the_option_or_says_that_nothing_lifts_it()
    {
        var exception = new PdfLimitExceededException(
            PdfDiagnosticCode.LimitObject, nameof(PdfReaderLimits.MaxObjectLength), 10, "An object runs past 10 bytes. Raise PdfReaderLimits.MaxObjectLength to read past it.");

        ToolApplication.ForTheTool(exception).Should().Be("An object runs past 10 bytes. Run with --no-limits to read past it, for a file you trust.");
        ToolApplication.ForTheTool(new PdfLimitExceededException(PdfDiagnosticCode.LimitObject, nameof(PdfReaderLimits.MaxObjectLength), int.MaxValue, "At the most."))
            .Should().Be("At the most.");
        ToolApplication.ForTheTool(new PdfFormatException("No object.")).Should().Be("No object.");
        ToolApplication.ForTheTool(new PdfLimitExceededException(
                PdfDiagnosticCode.LimitObjectStreamDecodes, nameof(PdfReaderLimits.MaxObjectStreamDecodePasses), int.MaxValue, "The save decoded again. PdfReaderLimits.MaxObjectStreamDecodePasses is already at the most the reader can hold."))
            .Should().Be("The save decoded again. The reader cannot read past it, whatever the options.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_guard_reported_while_a_verb_reads_names_the_option(bool json)
    {
        // A valid file whose labels run in letters from 200,000: each is some 7,700 letters, past the reader's default bound on
        // a label, which listing them reports.
        using var directory = new TempDirectory();
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /A /St 200000 >>] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");
        var input = ToolRun.WriteFile(directory, builder.BuildClassic(rootNumber: 1));

        var run = ToolRun.Of(json ? ["info", input, "--json"] : ["info", input]);
        var lifted = ToolRun.Of(json ? ["info", input, "--json", "--no-limits"] : ["info", input, "--no-limits"]);

        run.ExitCode.Should().Be(ToolExitCode.Success);
        run.Output.Should().Contain(PdfDiagnosticCode.LimitPageLabel.Value)
            .And.Contain("Run with --no-limits to read past it, for a file you trust.").And.NotContain("PdfReaderLimits");
        lifted.ExitCode.Should().Be(ToolExitCode.Success);
        lifted.Output.Should().NotContain("limit.");
    }

    [Fact]
    public void The_memory_a_split_holds_to_leave_unused_resources_behind_is_lifted_by_the_option()
    {
        // A form whose content uses names its resources do not hold, longer together than the search holds at the default:
        // 1,100 of 65,000 characters, which deflate into a few hundred kilobytes.
        using var directory = new TempDirectory();
        var content = new MemoryStream();

        using (var deflating = new System.IO.Compression.ZLibStream(content, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
        {
            for (var i = 0; i < 1_100; i++)
            {
                deflating.Write(System.Text.Encoding.ASCII.GetBytes($"/{i.ToString(CultureInfo.InvariantCulture).PadRight(65_000, 'a')} BMC EMC "));
            }
        }

        var hexadecimal = Convert.ToHexString(content.ToArray()) + ">";
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 9 9] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R /Resources << /Font << /Unused 6 0 R >> /XObject << /F 7 0 R >> >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Length 5 >>\nstream\n/F Do\nendstream")
            .WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>")
            .WithObject(7, $"<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << >> /Filter [/ASCIIHexDecode /FlateDecode] /Length {hexadecimal.Length} >>\nstream\n{hexadecimal}\nendstream");
        var input = ToolRun.WriteFile(directory, builder.BuildClassic(rootNumber: 1));

        var limited = ToolRun.Of("split", input, "--by", "count=1", "-o", Path.Combine(directory.Path, "limited"), "--json");
        var lifted = ToolRun.Of("split", input, "--by", "count=1", "-o", Path.Combine(directory.Path, "lifted"), "--json", "--no-limits");

        limited.ExitCode.Should().Be(ToolExitCode.Success, limited.Error);
        (limited.Output + limited.Error).Should().Contain(PdfOperationCode.ResourcesKept.Value).And.Contain("takes more memory than it may without --no-limits.").And.NotContain("PdfReaderLimits");
        lifted.ExitCode.Should().Be(ToolExitCode.Success, lifted.Error);
        (lifted.Output + lifted.Error).Should().NotContain(PdfOperationCode.ResourcesKept.Value).And.NotContain("limit.");
    }

    [Fact]
    public void A_guard_s_report_names_the_option_and_no_other_report_changes()
    {
        const string Cut = "A stream decodes past 1 MB.";

        ToolApplication.ForTheTool(Reported(PdfDiagnosticCode.LimitDecodedStream, $"{Cut} Raise PdfReaderLimits.MaxDecodedStreamLength to read past it."))
            .Should().Be($"{Cut} Run with --no-limits to read past it, for a file you trust.");
        ToolApplication.ForTheTool(Reported(PdfDiagnosticCode.LimitDecodedStream, $"{Cut} PdfReaderLimits.MaxDecodedStreamLength is already at the most the reader can hold."))
            .Should().Be($"{Cut} The reader cannot read past it, whatever the options.");
        ToolApplication.ForTheTool(Reported(PdfDiagnosticCode.LimitDecodedStream, $"{Cut} PdfReaderLimits.Max Length is already at the most the reader can hold."))
            .Should().EndWith("PdfReaderLimits.Max Length is already at the most the reader can hold.");
        ToolApplication.ForTheTool(Reported(PdfDiagnosticCode.LimitDecodedStream, $"{Cut} Raise PdfReaderLimits.Max Length to read past it."))
            .Should().EndWith("Raise PdfReaderLimits.Max Length to read past it.", "two words are no property's name");
        ToolApplication.ForTheTool(Reported(PdfDiagnosticCode.FilterFailed, $"{Cut} Raise PdfReaderLimits.MaxDecodedStreamLength to read past it."))
            .Should().EndWith("Raise PdfReaderLimits.MaxDecodedStreamLength to read past it.", "a message no guard wrote is the file's text");
        ToolApplication.ForTheTool(Reported(PdfDiagnosticCode.LimitDecodedStream, "Raise PdfReaderLimits.X to read past it! Raise it."))
            .Should().EndWith("Raise it.");
    }

    private static PdfDiagnostic Reported(PdfDiagnosticCode code, string message) => new(PdfDiagnosticSeverity.Warning, code, message);

    /// <summary>The pages of <see cref="LengthsInTurn"/>.</summary>
    private const int Pages = 60;

    private static string[] Arguments(string verb, string input, string output, TempDirectory directory)
    {
        var attached = ToolRun.WriteFile(directory, "x"u8.ToArray(), "attached.txt");
        return verb switch
        {
            "merge" => ["merge", "-o", output, input],
            "attachments add" => ["attachments", input, "add", attached, "-o", output],
            "qrbill" => ["qrbill", ToolRun.WriteFile(directory, [.. ToolQrBillTests.Bill], "attached.txt"), "--language", "de", "--append-to", input, "-o", output],
            // Select keeps every page, in reverse: one page kept alone would read one length.
            _ => [.. verb.Split(' ') is [var pages, var action, .. var rest] ? new[] { pages, input, "-o", output, action, action == "select" ? "z-1" : "1" }.Concat(rest) : []],
        };
    }

    /// <summary>
    /// A valid file of <see cref="Pages"/> pages whose content streams' <c>/Length</c> lie in turn in two object streams that
    /// decode to 17 MB each: a write reads every length, and decodes the two streams again and again past the reader's
    /// default guard on how often an object stream decodes again, which listing the pages does not reach.
    /// </summary>
    private static byte[] LengthsInTurn()
    {
        const string Content = "0 0 m 9 9 l S";
        var file = new HandWrittenFile(version: "1.5");
        var kids = string.Join(' ', Enumerable.Range(0, Pages).Select(k => string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 R")));
        var offsets = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{kids}] /Count {Pages} /MediaBox [0 0 612 792] >>")),
        };

        for (var k = 0; k < Pages; k++)
        {
            offsets[100 + k] = file.Object(100 + k, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent 2 0 R /Contents {200 + k} 0 R /Resources << >> >>"));
            offsets[200 + k] = file.Object(200 + k, string.Create(CultureInfo.InvariantCulture, $"<< /Length {300 + k} 0 R >>\nstream\n{Content}\nendstream"));
        }

        var length = Content.Length.ToString(CultureInfo.InvariantCulture);
        offsets[10] = file.PaddedObjectStream(10, [.. Enumerable.Range(0, Pages).Where(k => k % 2 == 0).Select(k => (300 + k, length))], 17 * 1024 * 1024);
        offsets[11] = file.PaddedObjectStream(11, [.. Enumerable.Range(0, Pages).Where(k => k % 2 == 1).Select(k => (300 + k, length))], 17 * 1024 * 1024);
        file.CompressedCrossReferenceStream(
            400,
            401,
            number => number switch
            {
                >= 300 and < 400 => (2, 10 + ((number - 300) % 2), (number - 300) / 2),
                _ when offsets.TryGetValue(number, out var at) => (1, at, 0),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        return file.Bytes;
    }
}
