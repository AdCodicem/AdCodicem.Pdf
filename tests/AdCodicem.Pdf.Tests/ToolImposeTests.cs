using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;
using NSubstitute;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>impose</c> in-process (M09, slice 14): its layouts, its text, its JSON and its exit codes.</summary>
public class ToolImposeTests
{
    [Theory]
    [InlineData(new[] { 0, 1, 2 }, "--grid", "2x2")]
    [InlineData(new[] { 0, 1, 2 }, "--grid", "2X2", "--order", "across")]
    [InlineData(new[] { 0, 1, 2 }, "--grid", "2x2", "--order", "down")]
    [InlineData(new[] { -1, 0, 1, 2 }, "--booklet")]
    public void The_json_says_what_each_cell_holds(int[] pages, params string[] layout)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of(["impose", input, "-o", output, "--json", .. layout]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        json.RootElement.GetProperty("pages").GetInt32().Should().Be(3);
        json.RootElement.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length);
        var cells = json.RootElement.GetProperty("sheets").EnumerateArray().SelectMany(sheet => sheet.GetProperty("cells").EnumerateArray()).ToList();
        cells.Should().HaveCount(4);
        cells.Where(cell => cell.TryGetProperty("pageIndex", out _) || layout[0] == "--booklet")
            .Select(cell => cell.TryGetProperty("pageIndex", out var page) ? page.GetInt32() : -1).Should().Equal(pages);
        ToolRun.Compact(json.RootElement.GetProperty("layout")).Should().Be(layout[0] == "--booklet"
            ? """{"kind":"booklet"}"""
            : $$"""{"kind":"grid","columns":2,"rows":2,"order":"{{(layout is [.., "down"] ? "down" : "across")}}"}""");
    }

    [Fact]
    public void A_grid_read_down_puts_the_second_page_under_the_first()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("impose", input, "-o", output, "--grid", "2x2", "--order", "down", "--sheet", "400x400", "--json");

        using var json = JsonDocument.Parse(run.Output);
        var sheet = json.RootElement.GetProperty("sheets")[0];
        ToolRun.Compact(sheet).Should().StartWith(
            """{"width":400,"height":400,"cells":[{"area":[0,200,200,400],"pageIndex":0,"bounds":[0,200,200,400],"scale":1,"turned":false},{"area":[0,0,200,200],"pageIndex":1,""")
            .And.EndWith(""",{"area":[200,0,400,200]}]}""");
        ToolPagesTests.Widths(output).Should().Equal(400);
    }

    [Theory]
    [InlineData("1x1", "Laid 3 pages on 3 sheets into ")]
    [InlineData("3x1", "Laid 3 pages on 1 sheet into ")]
    public void The_text_counts_the_pages_and_the_sheets(string grid, string text)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var single = Path.Combine(directory.Path, "one.pdf");

        ToolRun.Of("impose", input, "-o", output, "--grid", grid).Output.Should().StartWith($"{text}{output}: {new FileInfo(output).Length} bytes.\n");
        ToolRun.Of("pages", input, "-o", single, "select", "1");

        ToolRun.Of("impose", single, "-o", output, "--overwrite", "--booklet").Output.Should().StartWith($"Laid 1 page on 2 sheets into {output}: ").And.Contain("  geometry.");
    }

    [Theory]
    [InlineData("Missing argument: IN.", "-o", "out.pdf", "--booklet")]
    [InlineData("Missing option: -o OUT.", "in.pdf", "--booklet")]
    [InlineData("Missing option: --grid GRID, or --booklet.", "in.pdf", "-o", "out.pdf")]
    [InlineData("Options '--grid' and '--booklet' do not go together.", "in.pdf", "-o", "out.pdf", "--booklet", "--grid", "1x2")]
    [InlineData("Option '--order' goes with --grid only.", "in.pdf", "-o", "out.pdf", "--booklet", "--order", "down")]
    [InlineData("Invalid order 'up': across or down.", "in.pdf", "-o", "out.pdf", "--grid", "1x2", "--order", "up")]
    [InlineData("Invalid grid '2': COLUMNSxROWS, as in 2x1, each from 1 to 100.", "in.pdf", "-o", "out.pdf", "--grid", "2")]
    [InlineData("Invalid grid '0x1': ", "in.pdf", "-o", "out.pdf", "--grid", "0x1")]
    [InlineData("Invalid grid '1x101': ", "in.pdf", "-o", "out.pdf", "--grid", "1x101")]
    [InlineData("Invalid grid '1x1x1': ", "in.pdf", "-o", "out.pdf", "--grid", "1x1x1")]
    [InlineData("Invalid value '-1' of --margins: a number of points, up to 14400.", "in.pdf", "-o", "out.pdf", "--booklet", "--margins=-1")]
    [InlineData("Invalid value '14401' of --spacing: ", "in.pdf", "-o", "out.pdf", "--booklet", "--spacing", "14401")]
    [InlineData("Invalid size 'a0': a4, letter, ", "in.pdf", "-o", "out.pdf", "--booklet", "--sheet", "a0")]
    public void A_command_line_impose_cannot_act_on_ends_with_the_usage_code(string message, params string[] arguments)
    {
        var run = ToolRun.Of(["impose", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}");
    }

    [Fact]
    public void Margins_spacing_borders_and_upright_pages_are_the_imposer_s_options()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        PdfImpositionOptions? asked = null;
        var application = new ToolApplication([new ImposeCommand(new DocumentOpener(), options => new PdfImposer(asked = options))]);

        ToolRun.Of(application, "impose", input, "-o", output, "--grid", "2x1").ExitCode.Should().Be(ToolExitCode.Success);
        asked.Should().Be(PdfImpositionOptions.Default with { Layout = PdfImpositionLayout.Grid(2, 1), SaveOptions = asked!.SaveOptions });
        ToolRun.Of(application, "impose", input, "-o", output, "--overwrite", "--grid", "2x1", "--margins", "20.5", "--spacing", "10", "--borders", "--keep-upright").ExitCode.Should().Be(ToolExitCode.Success);

        (asked.Margin, asked.CellSpacing, asked.Borders, asked.TurnPages).Should().Be((20.5, 10, true, false));
    }

    [Fact]
    public void Margins_that_leave_no_room_are_a_usage_error()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("impose", input, "-o", output, "--booklet", "--sheet", "a4", "--margins", "500");

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith("adpdf: The sheets have no room: The margins and the space between cells leave less than a point for a cell of the sheet.\n");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_document_without_a_page_is_no_input()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 0 /Kids [] >>")
            .BuildClassic(1));
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("impose", input, "-o", output, "--booklet");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {input}: The document has no page: a sheet is made of one at least.\n");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_file_that_is_no_longer_read_is_the_input_s_fault()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var imposer = Substitute.For<IPdfImposer>();
        imposer.Analyze(null!).ReturnsForAnyArgs(_ => throw new IOException("The device is gone."));

        var run = ToolRun.Of(new ToolApplication([new ImposeCommand(new DocumentOpener(), _ => imposer)]), "impose", input, "-o", output, "--booklet");

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {input}: The device is gone.\n");
    }

    [Fact]
    public void A_certified_document_is_laid_only_as_the_caller_allows()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var certified = Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf");

        var refused = ToolRun.Of("impose", certified, "-o", output, "--booklet");
        File.Exists(output).Should().BeFalse();
        var allowed = ToolRun.Of("impose", certified, "-o", output, "--booklet", "--allow-invalidating-signatures");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().EndWith("\nPass --allow-invalidating-signatures to write it anyway.\n");
        allowed.ExitCode.Should().Be(ToolExitCode.Success, allowed.Error);
    }

    /// <summary>Three pages of 200 points a side.</summary>
    private static (string Input, string Output) Files(TempDirectory directory) => (
        ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 3 /MediaBox [0 0 200 200] /Kids [3 0 R 4 0 R 5 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(1)),
        Path.Combine(directory.Path, "out.pdf"));
}
