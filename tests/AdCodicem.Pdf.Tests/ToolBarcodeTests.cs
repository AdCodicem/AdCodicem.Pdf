using System.Text.Json;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>barcode</c>, and the <c>--barcode</c> of <c>stamp</c> and <c>bates</c>, in-process (M10): the code each gives, their JSON and their exit codes.</summary>
public class ToolBarcodeTests
{
    [Theory]
    [InlineData("qr?data=A%26B%25C?", "qr", "--data", "A&B%C?")]
    [InlineData("qr?data=(91)A&gs1=yes&correct=high&width=80", "qr", "--data", "(91)A", "--gs1", "--correct", "high", "--width", "80")]
    [InlineData("code128?data=ABC-1&height=20&text=hide", "code128", "--data=ABC-1", "--height=20", "--hide-text")]
    [InlineData("pdf417?data=A&correct=5&height=40", "pdf417", "--data", "A", "--correct", "5", "--height", "40")]
    [InlineData("ean13?data=4006381333931", "ean13", "--data", "4006381333931")]
    public void A_code_is_drawn_on_a_page_of_its_size(string specification, params string[] arguments)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "code.pdf");

        var run = ToolRun.Of(["barcode", .. arguments, "-o", output]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().StartWith($"Drew a code, {arguments[0]}, of ").And.EndWith($" points into {output}: {new FileInfo(output).Length} bytes.\n");
        File.ReadAllBytes(output).Should().Equal(Drawn(specification));
    }

    [Fact]
    public void The_JSON_gives_the_size()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "code.pdf");

        var run = ToolRun.Of("barcode", "qr", "--data", "A", "--width", "58", "-o", output, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        CorpusToolTests.BarcodeSchema.Value.Evaluate(json.RootElement).IsValid.Should().BeTrue(run.Output);
        json.RootElement.GetProperty("symbology").GetString().Should().Be("qr");
        json.RootElement.GetProperty("width").GetDouble().Should().Be(58);
        json.RootElement.GetProperty("height").GetDouble().Should().Be(58);
        json.RootElement.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length);
    }

    [Theory]
    [InlineData("Missing argument: SYMBOLOGY.", "--data", "A")]
    [InlineData("Missing option: --data TEXT.", "qr")]
    [InlineData("Unexpected argument 'A': one SYMBOLOGY is expected.", "qr", "A", "--data", "A")]
    [InlineData("Invalid symbology 'QR': The symbology is one of code128, ean13, ", "QR", "--data", "A")]
    [InlineData("Invalid symbology 'qr?data=B': The symbology is one of", "qr?data=B", "--data", "A")]
    [InlineData("Invalid value '400638133393' of --data: These 12 digits lack their check digit, ", "ean13", "--data", "400638133393")]
    [InlineData("Invalid value '(01)1' of --data, at position 5: GTIN (01): the value has 14 characters", "qr", "--data", "(01)1", "--gs1")]
    [InlineData("Invalid value 'ABCDEFGHI\u00E9' of --data, at position 9: A Code 128 holds ASCII characters alone, and U+00E9 is none.", "code128", "--data", "ABCDEFGHI\u00E9")]
    [InlineData("Invalid value '%&?A\u00E9' of --data, at position 4: A Code 128 holds", "code128", "--data", "%&?A\u00E9")]
    [InlineData("Invalid value '\u00E9' of --data: A Code 128 holds", "code128", "--data", "\u00E9")]
    [InlineData("Invalid value '(91)%&?\u00E9' of --data, at position 7: INTERNAL (91)", "qr", "--data", "(91)%&?\u00E9", "--gs1")]
    [InlineData("Invalid value '1&text=hide' of --width: A width is a number of points", "code128", "--data", "A", "--width", "1&text=hide")]
    [InlineData("Invalid value '10' of --height: The symbology qr does not take height.", "qr", "--data", "A", "--height", "10")]
    [InlineData("Invalid value '9' of --correct: The correction of a pdf417", "pdf417", "--data", "A", "--correct", "9")]
    [InlineData("Option '--gs1' does not go with 'pdf417'.", "pdf417", "--data", "A", "--gs1")]
    [InlineData("Option '--hide-text' does not go with 'qr'.", "qr", "--data", "A", "--hide-text")]
    [InlineData("The code is 2 by 2 points, and a page's side is 3 points or more: give another --width or --height.", "qr", "--data", "A", "--width", "2")]
    [InlineData("Invalid value '14401' of --height: A code is 14,400 points wide and high at most", "code128", "--data", "A", "--height", "14401")]
    public void What_the_options_say_wrong_is_a_usage_error_and_nothing_is_written(string message, params string[] arguments)
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "code.pdf");

        var run = ToolRun.Of(["barcode", .. arguments, "-o", output]);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Output);
        run.Error.Should().StartWith($"adpdf: {message}");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_file_that_exists_is_replaced_when_asked()
    {
        using var directory = new TempDirectory();
        var output = ToolRun.WriteFile(directory, [1]);

        ToolRun.Of("barcode", "qr", "--data", "A", "-o", output).ExitCode.Should().Be(ToolExitCode.Usage);
        File.ReadAllBytes(output).Should().Equal(1);
        ToolRun.Of("barcode", "qr", "--data", "A", "-o", output, "--overwrite").ExitCode.Should().Be(ToolExitCode.Success);
        File.ReadAllBytes(output).Should().Equal(Drawn("qr?data=A"));
    }

    [Theory]
    [InlineData("qr?data={page}&width=80")]
    [InlineData("code128?data=ABC-1&width=120&height=30")]
    [InlineData("code128?data=ABC-1&text=hide")]
    public void Stamp_puts_a_code_and_a_plan_the_same(string specification)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ToolStampTests.ThreePages());
        var (output, planned) = (Path.Combine(directory.Path, "out.pdf"), Path.Combine(directory.Path, "planned.pdf"));
        var plan = Path.Combine(directory.Path, "plan.json");
        File.WriteAllText(plan, $$"""{ "marks": [{ "kind": "stamp", "elements": [{ "kind": "barcode", "barcode": "{{specification}}" }], "place": "topRight", "pages": "2" }] }""");

        var run = ToolRun.Of("stamp", input, "-o", output, "--barcode", specification, "--position", "top-right", "--pages", "2");
        var fromPlan = ToolRun.Of("stamp", input, "-o", planned, "--plan", plan);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        fromPlan.ExitCode.Should().Be(ToolExitCode.Success, fromPlan.Error);
        var read = BarcodeSpecification.Parse(specification);
        var builder = PdfStamp.CreateBuilder().AtTopRight().OnPages(PdfPageSelection.Parse("2"));
        var stamp = read.Code switch
        {
            LinearBarcode linear => builder.Barcode(linear, read.Width, read.Height, style => _ = read.ShowsText ? style : style.HideText()),
            MatrixBarcode matrix => builder.Barcode(matrix, read.Width),
        };
        using var document = new PdfReader().Open(input);
        new PdfStamper().Stamp(document, stamp.Build());
        using var written = new MemoryStream();
        document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite });
        File.ReadAllBytes(output).Should().Equal(written.ToArray());
        File.ReadAllBytes(planned).Should().Equal(written.ToArray());
    }

    [Theory]
    [InlineData("code128", "code128?data=")]
    [InlineData("code128?", "code128?data=")]
    [InlineData("code128?height=20&text=hide", "code128?height=20&text=hide&data=")]
    [InlineData("qr?width=40", "qr?width=40&data=")]
    public void Bates_puts_each_page_s_number_in_a_code(string given, string specification)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ToolStampTests.ThreePages());
        var folder = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of("bates", input, "-o", folder, "--prefix", "A&%", "--digits", "3", "--start", "998", "--barcode", given);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        var first = BarcodeSpecification.Parse(specification + "A%26%25998");
        var builder = PdfBatesNumbering.CreateBuilder().Prefixed("A&%").PaddedTo(3);
        builder = first.Code switch
        {
            LinearBarcode => builder.Barcode(page => Code128.Create(page.Bates), first.Width, first.Height, style => _ = first.ShowsText ? style : style.HideText()),
            MatrixBarcode => builder.Barcode(page => QrCode.Create(page.Bates), first.Width, first.Height),
        };
        using var document = new PdfReader().Open(input);
        new PdfStamper().Number(document, builder.Build(), PdfBatesNumber.Create(998));
        using var written = new MemoryStream();
        document.Save(written, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite });
        File.ReadAllBytes(Path.Combine(folder, "input.pdf")).Should().Equal(written.ToArray());
    }

    [Theory]
    [InlineData("code128?data=A", "the code says each page's number: leave its data out.")]
    [InlineData("code128?width=100&data=A", "the code says each page's number: leave its data out.")]
    [InlineData("ean13", "an EAN or a UPC is the number of an article")]
    [InlineData("upce?text=hide", "an EAN or a UPC is the number of an article")]
    [InlineData("code39", "at position 0, The symbology is one of")]
    [InlineData("qr?width=x", "at position 9, A width is a number")]
    [InlineData("qr?gs1=yes", "it cannot say 'A1'. No Application Identifier")]
    public void Bates_refuses_a_specification_that_cannot_say_a_number(string given, string message)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ToolStampTests.ThreePages());
        var folder = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of("bates", input, "-o", folder, "--prefix", "A", "--digits", "1", "--barcode", given);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: Invalid value '{given}' of --barcode: {message}");
        Directory.Exists(folder).Should().BeFalse();
    }

    [Fact]
    public void Bates_says_that_no_number_is_left_as_it_does_without_a_code()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ToolStampTests.ThreePages());
        string[] arguments = ["bates", input, "-o", Path.Combine(directory.Path, "out"), "--prefix", "A", "--digits", "1", "--start", "9223372036854775807"];

        var run = ToolRun.Of([.. arguments, "--barcode", "code128"]);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().Be(ToolRun.Of(arguments).Error).And.Contain("No Bates number is left");
    }

    [Fact]
    public void Bates_writes_nothing_where_a_later_number_cannot_be_said()
    {
        // GTINs: the first page's check digit is right, and the second's is wrong.
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ToolStampTests.ThreePages());
        var folder = Path.Combine(directory.Path, "out");

        var run = ToolRun.Of("bates", input, "-o", folder, "--prefix", "(01)", "--digits", "14", "--start", "9506000134352", "--barcode", "qr?gs1=yes");

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith("adpdf: Invalid value 'qr?gs1=yes' of --barcode: it cannot say '(01)09506000134353', at position 17. GTIN (01): the check digit");
        Directory.Exists(folder).Should().BeFalse();
    }

    [Theory]
    [InlineData("A%&?\u00E9", "code128", ", at position 4. A Code 128 holds ASCII")]
    [InlineData("(91)%&?\u00E9", "qr?gs1=yes", ", at position 7. INTERNAL (91)")]
    [InlineData("\u00E9", "code128?height=20", ". A Code 128 holds ASCII")]
    public void Bates_says_where_in_a_number_what_a_code_cannot_say_is(string prefix, string specification, string message)
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, ToolStampTests.ThreePages());

        var run = ToolRun.Of("bates", input, "-o", Path.Combine(directory.Path, "out"), "--prefix", prefix, "--digits", "2", "--barcode", specification);

        run.ExitCode.Should().Be(ToolExitCode.Usage, run.Error);
        run.Error.Should().StartWith($"adpdf: Invalid value '{specification}' of --barcode: it cannot say '{prefix}01'{message}");
    }

    private static byte[] Drawn(string text)
    {
        var specification = BarcodeSpecification.Parse(text);
        using var output = new MemoryStream();
        using var document = new PdfGenerator().Begin(output);
        document.AddPage(new PdfPageSize(specification.Width, specification.Height)).DrawBarcode(specification, 0, 0);
        document.Finish();
        return output.ToArray();
    }
}
