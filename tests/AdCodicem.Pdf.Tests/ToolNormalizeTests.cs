using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>normalize</c> in-process (M09, slice 14): what each option does, its text, its JSON and its exit codes.</summary>
public class ToolNormalizeTests
{
    [Theory]
    [InlineData("a4", 595.276, 841.89)]
    [InlineData("A4", 595.276, 841.89)]
    [InlineData("letter", 612, 792)]
    [InlineData("300x400.5", 300, 400.5)]
    public void Fit_gives_every_page_the_size(string size, double width, double height)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("normalize", input, "-o", output, "--fit", size);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().StartWith($"Normalized 3 of 3 pages into {output}: full rewrite, {new FileInfo(output).Length} bytes.\n");
        Boxes(output, page => page.MediaBox).Should().AllBeEquivalentTo(new PdfRectangle(0, 0, width, height));
    }

    [Fact]
    public void Margins_leave_the_edges_of_the_size_empty()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        ToolRun.Of("normalize", input, "-o", output, "--fit", "300x300", "--margins", "50", "--boxes", "trim=0,0,200,200").ExitCode.Should().Be(ToolExitCode.Success);

        Boxes(output, page => page.TrimBox)[0].Should().Be(new PdfRectangle(50, 50, 250, 250), "the 200 points of the page take what the margins leave");
    }

    [Theory]
    [InlineData("10", 10, 10, 190, 190)]
    [InlineData("10,20,30,40.5", 10, 40.5, 170, 180)]
    [InlineData("box=-5,150,100.5,20", 0, 20, 100.5, 150)]
    public void Crop_cuts_margins_or_keeps_a_box(string area, double left, double bottom, double right, double top)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        ToolRun.Of("normalize", input, "-o", output, "--crop", area, "--pages", "1").ExitCode.Should().Be(ToolExitCode.Success);

        Boxes(output, page => page.CropBox).Should().Equal(new PdfRectangle(left, bottom, right, top), new PdfRectangle(0, 0, 200, 200), new PdfRectangle(0, 0, 200, 200));
    }

    [Fact]
    public void Boxes_are_given_and_removed_by_name()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var given = Path.Combine(directory.Path, "given.pdf");

        ToolRun.Of("normalize", input, "-o", given, "--boxes", "media=0,0,180,190;crop=1,1,170,170;bleed=2,2,160,160;trim=3,3,150,150;art=4,4,140,140").ExitCode.Should().Be(ToolExitCode.Success);
        ToolRun.Of("normalize", given, "-o", output, "--boxes", "crop=remove;bleed=remove;trim=remove;art=remove").ExitCode.Should().Be(ToolExitCode.Success);

        Boxes(given, page => page.MediaBox)[0].Should().Be(new PdfRectangle(0, 0, 180, 190));
        Boxes(given, page => page.CropBox)[0].Should().Be(new PdfRectangle(1, 1, 170, 170));
        Boxes(given, page => page.BleedBox)[0].Should().Be(new PdfRectangle(2, 2, 160, 160));
        Boxes(given, page => page.TrimBox)[0].Should().Be(new PdfRectangle(3, 3, 150, 150));
        Boxes(given, page => page.ArtBox)[0].Should().Be(new PdfRectangle(4, 4, 140, 140));
        Boxes(output, page => page.ArtBox)[0].Should().Be(new PdfRectangle(0, 0, 180, 190), "a box a page lacks is its media box");
    }

    [Theory]
    [InlineData(300, 300)]
    [InlineData(200, 200, "--scale", "only-shrink")]
    [InlineData(400, 300, "--scale", "fill")]
    public void The_scale_says_how_a_page_meets_the_size(double width, double height, params string[] scale)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        ToolRun.Of(["normalize", input, "-o", output, "--fit", "400x300", "--boxes", "trim=0,0,200,200", .. scale]).ExitCode.Should().Be(ToolExitCode.Success);

        var trim = Boxes(output, page => page.TrimBox)[0];
        (trim.Width, trim.Height).Should().Be((width, height));
    }

    [Fact]
    public void What_is_given_in_the_page_s_units_is_read_before_they_change()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [100 100 300 400] /UserUnit 2 /Rotate 90 >>")
            .BuildClassic(1));
        var output = Path.Combine(directory.Path, "out.pdf");

        ToolRun.Of("normalize", input, "-o", output, "--move-origin", "--fold-user-unit", "--flatten-rotation", "--crop", "box=100,100,150,400").ExitCode.Should().Be(ToolExitCode.Success);

        using var document = new PdfReader().Open(output);
        var page = document.Pages[(PdfPageIndex)0];
        page.UserUnit.Should().Be(1);
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 600, 400));
        page.CropBox.Should().Be(new PdfRectangle(0, 300, 600, 400), "the left edge of a page turned clockwise is the upper one its reader sees");
    }

    [Fact]
    public void Flatten_rotation_writes_the_page_upright()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);
        var turned = Path.Combine(directory.Path, "turned.pdf");
        ToolRun.Of("pages", input, "-o", turned, "rotate", "1").ExitCode.Should().Be(ToolExitCode.Success);

        var run = ToolRun.Of("normalize", turned, "-o", output, "--flatten-rotation", "--incremental");

        run.Output.Should().Contain(": incremental update, ");
        using var document = new PdfReader().Open(output);
        document.Pages.Select(page => page.Rotate).Should().AllBeEquivalentTo(PdfPageRotation.None);
        File.ReadAllBytes(output).AsSpan().StartsWith(File.ReadAllBytes(turned)).Should().BeTrue("an update leaves what it follows as it is");
    }

    [Fact]
    public void The_json_lists_the_changes_in_the_order_they_were_made()
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of("normalize", input, "-o", output, "--fit", "a4", "--move-origin", "--flatten-rotation", "--fold-user-unit", "--crop", "5", "--boxes", "art=remove", "--pages", "2,r1", "--json");

        using var json = JsonDocument.Parse(run.Output);
        ToolRun.Compact(json.RootElement).Should().StartWith(
            $"{{\"$schema\":\"{NormalizeCommand.SchemaUri}\",\"changes\":[\"boxes\",\"crop\",\"foldUserUnit\",\"flattenRotation\",\"moveOrigin\",\"fit\"],\"named\":2,\"pages\":3,\"mode\":\"fullRewrite\",\"version\":\"1.7\",\"bytesWritten\":{new FileInfo(output).Length},\"report\":[");
    }

    [Theory]
    [InlineData("Missing argument: IN.", "-o", "out.pdf", "--fit", "a4")]
    [InlineData("Missing option: -o OUT.", "in.pdf", "--fit", "a4")]
    [InlineData("Nothing to change: give --fit, --crop, --boxes, --flatten-rotation, --move-origin or --fold-user-unit, one at least.", "in.pdf", "-o", "out.pdf")]
    [InlineData("Option '--margins' goes with --fit only.", "in.pdf", "-o", "out.pdf", "--crop", "1", "--margins", "2")]
    [InlineData("Option '--scale' goes with --fit only.", "in.pdf", "-o", "out.pdf", "--crop", "1", "--scale", "fill")]
    [InlineData("Invalid scale 'grow': only-shrink or fill.", "in.pdf", "-o", "out.pdf", "--fit", "a4", "--scale", "grow")]
    [InlineData("Invalid margins '-1': a number of points, as in 20.", "in.pdf", "-o", "out.pdf", "--fit", "a4", "--margins=-1")]
    [InlineData("Invalid size 'a0': a4, letter, or WIDTHxHEIGHT in points, each up to 14400.", "in.pdf", "-o", "out.pdf", "--fit", "a0")]
    [InlineData("Invalid size '2x100': a page's side is at least 3 points.", "in.pdf", "-o", "out.pdf", "--fit", "2x100")]
    [InlineData("Invalid area '1,2,3': N or LEFT,TOP,RIGHT,BOTTOM, the points to cut, or box=X0,Y0,X1,Y1, two corners of what is kept.", "in.pdf", "-o", "out.pdf", "--crop", "1,2,3")]
    [InlineData("Invalid area '1,-2,3,4': N or", "in.pdf", "-o", "out.pdf", "--crop", "1,-2,3,4")]
    [InlineData("Invalid area 'box=1,1,1,5': N or", "in.pdf", "-o", "out.pdf", "--crop", "box=1,1,1,5")]
    [InlineData("Invalid area 'box=1,1,x,5': N or", "in.pdf", "-o", "out.pdf", "--crop", "box=1,1,x,5")]
    [InlineData("Invalid box 'trim': BOX=X0,Y0,X1,Y1, two corners in the page's own units, or BOX=remove.", "in.pdf", "-o", "out.pdf", "--boxes", "trim")]
    [InlineData("Invalid box 'trim=0,0,0,9': BOX=", "in.pdf", "-o", "out.pdf", "--boxes", "trim=0,0,0,9")]
    [InlineData("Invalid box '': BOX=", "in.pdf", "-o", "out.pdf", "--boxes", "art=remove;")]
    [InlineData("Option '--boxes' gives the art box twice.", "in.pdf", "-o", "out.pdf", "--boxes", "art=remove;art=0,0,9,9")]
    [InlineData("A page has a media box: it is given, never removed.", "in.pdf", "-o", "out.pdf", "--boxes", "media=remove")]
    [InlineData("Unknown box 'slug': media, crop, bleed, trim or art.", "in.pdf", "-o", "out.pdf", "--boxes", "slug=remove")]
    public void A_command_line_normalize_cannot_act_on_ends_with_the_usage_code(string message, params string[] arguments)
    {
        var run = ToolRun.Of(["normalize", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}");
    }

    [Fact]
    public void A_number_too_long_for_any_page_is_none()
    {
        var run = ToolRun.Of("normalize", "in.pdf", "-o", "out.pdf", "--crop", new string('9', 400));

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith("adpdf: Invalid area '999");
    }

    [Theory]
    [InlineData("Option '--crop' cannot be followed: The area leaves nothing of page 1.", "--crop", "100")]
    [InlineData("Option '--fit' cannot be followed: Margins of 50 points leave nothing of a size of 100 x 100.", "--fit", "100x100", "--margins", "50")]
    [InlineData("Option '--boxes' cannot be followed: The /TrimBox given has nothing in common with the media box of page 1.", "--boxes", "trim=300,300,400,400")]
    [InlineData("Invalid pages '4': ", "--fit", "a4", "--pages", "4")]
    public void What_the_pages_cannot_take_ends_with_the_usage_code_and_no_output(string message, params string[] options)
    {
        using var directory = new TempDirectory();
        var (input, output) = Files(directory);

        var run = ToolRun.Of(["normalize", input, "-o", output, .. options]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_page_that_is_no_object_of_its_own_is_left_out_with_pages()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 2 /MediaBox [0 0 200 200] /Kids [3 0 R << /Type /Page /Parent 2 0 R >>] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(1));
        var output = Path.Combine(directory.Path, "out.pdf");

        var refused = ToolRun.Of("normalize", input, "-o", output, "--fit", "a4");
        var named = ToolRun.Of("normalize", input, "-o", output, "--fit", "a4", "--pages", "1");

        refused.ExitCode.Should().Be(ToolExitCode.Unreadable);
        refused.Error.Should().StartWith($"adpdf: {input}: Page 2 is no page object of its own").And.EndWith("or leave it out with --pages.\n");
        named.ExitCode.Should().Be(ToolExitCode.Success, named.Error);
    }

    [Fact]
    public void A_signed_document_is_changed_only_as_the_caller_allows()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var signed = Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf");

        var refused = ToolRun.Of("normalize", signed, "-o", output, "--fit", "letter");
        File.Exists(output).Should().BeFalse();
        var update = ToolRun.Of("normalize", signed, "-o", output, "--fit", "letter", "--incremental");
        var allowed = ToolRun.Of("normalize", signed, "-o", output, "--overwrite", "--fit", "letter", "--allow-invalidating-signatures");

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().Be(
            "adpdf: refused: The document holds a signature, the signature field 73 0 R, which a full rewrite invalidates by rewriting the bytes it covers.\n"
            + "Pass --incremental to keep what is signed, or --allow-invalidating-signatures to write it anyway.\n");
        update.ExitCode.Should().Be(ToolExitCode.Success, update.Error);
        allowed.ExitCode.Should().Be(ToolExitCode.Success, allowed.Error);
    }

    private static PdfRectangle[] Boxes(string path, Func<PdfPage, PdfRectangle> box)
    {
        using var document = new PdfReader().Open(path);
        return [.. document.Pages.Select(page => box(page))];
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
