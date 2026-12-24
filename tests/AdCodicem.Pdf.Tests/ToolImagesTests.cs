using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>The verb <c>images</c> in-process (M07, slice 13): its pages, its options, its text, its JSON and its exit codes.</summary>
public class ToolImagesTests
{
    [Fact]
    public void Images_makes_a_page_of_each_file_in_the_order_given()
    {
        using var directory = new TempDirectory();
        var (wide, tall, output) = Files(directory);

        var run = ToolRun.Of("images", "-o", output, tall, wide, tall);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        Sizes(output).Should().Equal((72, 144), (144, 72), (72, 144));
        run.Output.Should().Be($"Made 3 pages of 3 images into {output}: {new FileInfo(output).Length} bytes.\n");
    }

    [Fact]
    public void One_image_is_counted_as_one_and_what_was_assumed_of_it_by_code()
    {
        using var directory = new TempDirectory();
        var bare = ToolRun.WriteFile(directory, Png(96, 192), "bare.png");
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of("images", "-o", output, bare);

        run.Output.Should().Be($"Made 1 page of 1 image into {output}: {new FileInfo(output).Length} bytes.\n  image.resolution-assumed: 1\n");
        Sizes(output).Should().Equal((72, 144));
    }

    [Theory]
    [InlineData(841.89, 420.94)]
    [InlineData(1438.91, 719.45, "--size", "TRUE")]
    [InlineData(841.89, 420.94, "--size", "up-to-a4")]
    [InlineData(595.28, 841.89, "--size", "A4")]
    [InlineData(612, 792, "--size", "letter")]
    [InlineData(300, 200, "--size", "300x200")]
    public void The_page_has_the_size_asked(double width, double height, params string[] size)
    {
        // 1,439 by 719 points at its true size, past an A4 sheet: the default scales it down, as up-to-a4 does, and turns the
        // sheet to follow it; a size given does not turn.
        using var directory = new TempDirectory();
        var image = ToolRun.WriteFile(directory, Png(200, 100, PngFiles.PhysicalSize(394, 394, 1)), "large.png");
        var output = Path.Combine(directory.Path, "out.pdf");

        var run = ToolRun.Of(["images", "-o", output, image, .. size]);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var document = new PdfReader().Open(output);
        document.Pages[(PdfPageIndex)0].MediaBox.Width.Should().BeApproximately(width, 0.01);
        document.Pages[(PdfPageIndex)0].MediaBox.Height.Should().BeApproximately(height, 0.01);
    }

    [Fact]
    public void Each_option_is_the_librarys()
    {
        // A photograph turned by its EXIF data, which states no resolution.
        using var directory = new TempDirectory();
        var image = ToolRun.WriteFile(directory, ImageFiles.Jpeg(100, 50, 3, ImageFiles.Exif(orientation: 6)), "photo.jpg");
        var output = Path.Combine(directory.Path, "out.pdf");

        Written().Should().Equal(Library(new PdfImagePageOptions()));
        Written("--ignore-exif").Should().Equal(Library(new PdfImagePageOptions { Orientation = PdfImageOrientation.AsStored }))
            .And.NotEqual(Library(new PdfImagePageOptions()));
        Written("--strip-metadata").Should().Equal(Library(new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip }))
            .And.NotEqual(Library(new PdfImagePageOptions()));
        Written("--resolution", "150.5").Should().Equal(Library(new PdfImagePageOptions { FallbackResolution = 150.5 }))
            .And.NotEqual(Library(new PdfImagePageOptions()));
        Written("--size", "a4", "--margin", "36.5").Should().Equal(Library(new PdfImagePageOptions { PageSize = PdfImagePageSize.Fit(PageSizes.A4, 36.5) }))
            .And.NotEqual(Library(new PdfImagePageOptions { PageSize = PdfImagePageSize.Fit(PageSizes.A4) }));
        Written("--no-rewrites").Should().Equal(Library(new PdfImagePageOptions()), "a JPEG file is never encoded otherwise");

        byte[] Written(params string[] options)
        {
            var run = ToolRun.Of(["images", "-o", output, image, .. options]);
            run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
            return File.ReadAllBytes(output);
        }

        byte[] Library(PdfImagePageOptions options)
        {
            using var written = Expected(image, options);
            return written.ToArray();
        }
    }

    [Fact]
    public void The_json_names_each_file_and_its_pages()
    {
        using var directory = new TempDirectory();
        var (wide, tall, output) = Files(directory);

        var run = ToolRun.Of("images", "-o", output, wide, tall, "--json");

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = System.Text.Json.JsonDocument.Parse(run.Output);
        json.RootElement.GetProperty("images").EnumerateArray().Select(image => (image.GetProperty("file").GetString(), image.GetProperty("pages").GetInt32()))
            .Should().Equal((wide, 1), (tall, 1));
        json.RootElement.EnumerateObject().Select(member => member.Name)
            .Should().Equal("$schema", "images", "pages", "bytesWritten", "report", "diagnostics", "suppressedDiagnostics");
        json.RootElement.GetProperty("pages").GetInt32().Should().Be(2);
        json.RootElement.GetProperty("bytesWritten").GetInt64().Should().Be(new FileInfo(output).Length);
    }

    [Fact]
    public void Each_frame_of_a_tiff_file_is_a_page_counted_under_its_file()
    {
        using var directory = new TempDirectory();
        var (wide, _, output) = Files(directory);
        var scan = Corpus.PathOf("documents/scan/pillow-examiner-guidance-g4.tif");

        var text = ToolRun.Of("images", "-o", output, scan, wide);
        var json = ToolRun.Of("images", "-o", output, scan, wide, "--json");

        using var document = new PdfReader().Open(output);
        var pages = document.Pages.Count;
        pages.Should().BeGreaterThan(2);
        text.Output.Should().StartWith($"Made {pages} pages of 2 images into ");
        using var written = System.Text.Json.JsonDocument.Parse(json.Output);
        written.RootElement.GetProperty("images").EnumerateArray().Select(image => image.GetProperty("pages").GetInt32()).Should().Equal(pages - 1, 1);
    }

    [Fact]
    public void A_tiff_file_that_must_be_encoded_otherwise_is_refused_in_the_tools_words()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, "out.pdf");
        var plain = Corpus.PathOf("documents/scan/tiffcp-drawing-uncompressed.tif");

        var run = ToolRun.Of("images", "-o", output, plain, "--no-rewrites");

        run.ExitCode.Should().Be(ToolExitCode.Refused, run.Error);
        run.Error.Should().StartWith($"adpdf: refused: {plain}: ").And.Contain(", which --no-rewrites refuses: ").And.NotContain(nameof(PdfImagePageOptions));
    }

    [Fact]
    public void An_image_that_must_be_encoded_otherwise_is_refused_when_asked()
    {
        using var directory = new TempDirectory();
        var (wide, _, output) = Files(directory);
        var interlaced = ToolRun.WriteFile(directory, PngFiles.File(8, 8, 8, 2, PngFiles.Samples(8, 8, 8, 2), interlaced: true), "interlaced.png");

        var refused = ToolRun.Of("images", "-o", output, wide, interlaced, "--no-rewrites");
        File.Exists(output).Should().BeFalse();
        var made = ToolRun.Of("images", "-o", output, wide, interlaced);

        refused.ExitCode.Should().Be(ToolExitCode.Refused);
        refused.Error.Should().StartWith($"adpdf: refused: {interlaced}: ").And.EndWith(", which --no-rewrites refuses.\n")
            .And.NotContain(nameof(PdfImagePageOptions));
        made.Output.Should().Contain("  image.rewritten: 1\n");
    }

    [Theory]
    [InlineData("%PDF-1.7")]
    [InlineData("")]
    public void A_file_that_is_no_image_is_named(string content)
    {
        using var directory = new TempDirectory();
        var (wide, tall, output) = Files(directory);
        var other = ToolRun.WriteFile(directory, System.Text.Encoding.ASCII.GetBytes(content), "other.pdf");

        var run = ToolRun.Of("images", "-o", output, wide, other, tall);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {other}: ").And.NotContain("Part ");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void A_missing_image_is_named()
    {
        using var directory = new TempDirectory();
        var (wide, _, output) = Files(directory);
        var missing = Path.Combine(directory.Path, "missing.png");

        var run = ToolRun.Of("images", "-o", output, wide, missing);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().StartWith($"adpdf: {missing}: ");
    }

    [Theory]
    [InlineData(typeof(PdfFormatException))]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(NotSupportedException))]
    public void Whatever_stops_the_reading_of_an_image_names_its_file(Type failure)
    {
        using var directory = new TempDirectory();
        var (wide, _, output) = Files(directory);
        var application = new ToolApplication([new ImagesCommand(options => new Failing(options, () => (Exception)Activator.CreateInstance(failure, "It failed.")!, alone: true))]);

        var run = ToolRun.Of(application, "images", "-o", output, wide);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be($"adpdf: {wide}: It failed.\n");
    }

    [Fact]
    public void An_output_the_user_may_not_read_is_not_replaced()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess, "Needs a file its user may not read, which Windows and root do not have.");
        using var directory = new TempDirectory();
        var (wide, tall, _) = Files(directory);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(tall, UnixFileMode.None);
        }

        ToolRun.Of("images", "-o", tall, wide).ExitCode.Should().Be(ToolExitCode.Usage);
    }

    [Fact]
    public void An_image_accepted_once_read_alone_is_an_input_that_changed()
    {
        // The service fails on the images together, never on one: what it said is given as it said it.
        using var directory = new TempDirectory();
        var (wide, tall, output) = Files(directory);
        var application = new ToolApplication([new ImagesCommand(options => new Failing(options, () => new IOException("The file changed."), alone: false))]);

        var run = ToolRun.Of(application, "images", "-o", output, wide, tall);

        run.ExitCode.Should().Be(ToolExitCode.Unreadable);
        run.Error.Should().Be("adpdf: The file changed.\n");
    }

    [Fact]
    public void The_output_is_never_one_of_the_images()
    {
        using var directory = new TempDirectory();
        var (wide, tall, _) = Files(directory);
        var before = File.ReadAllBytes(tall);

        var run = ToolRun.Of("images", "-o", tall, wide, tall);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {tall}: is one of the images, which the document would replace.\n");
        File.ReadAllBytes(tall).Should().Equal(before);
    }

    [Fact]
    public void The_first_image_a_shell_expands_after_the_option_is_not_replaced()
    {
        // 'adpdf images -o *.png' is run as 'images -o tall.png wide.png'.
        using var directory = new TempDirectory();
        var (wide, tall, output) = Files(directory);
        var damaged = ToolRun.WriteFile(directory, PngFiles.Signature, "damaged.png");
        var unsupported = ToolRun.WriteFile(directory, [.. "GIF89a"u8], "unsupported.gif");
        var one = ToolRun.WriteFile(directory, [1], "one.bin");
        var late = ToolRun.WriteFile(directory, [.. new byte[1020], .. "%PDF-1.7"u8], "late.bin");

        foreach (var image in (string[])[tall, damaged, unsupported, one, late])
        {
            var before = File.ReadAllBytes(image);
            var run = ToolRun.Of("images", "-o", image, wide);
            run.ExitCode.Should().Be(ToolExitCode.Usage);
            run.Error.Should().StartWith($"adpdf: {image}: exists and does not read as a PDF file, which the document would replace.");
            File.ReadAllBytes(image).Should().Equal(before);
        }

        // One that cannot be opened is not replaced either: a move over it would not say so.
        using (new FileStream(tall, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ToolRun.Of("images", "-o", tall, wide).ExitCode.Should().Be(ToolExitCode.Usage);
        }

        // An empty file, the document of an earlier run, and one whose header is not its first bytes, are replaced.
        var led = ToolRun.WriteFile(directory, [.. new byte[1019], .. "%PDF-1.7"u8], "led.pdf");
        ToolRun.Of("images", "-o", led, wide).ExitCode.Should().Be(ToolExitCode.Success);
        File.WriteAllBytes(output, []);
        ToolRun.Of("images", "-o", output, wide).ExitCode.Should().Be(ToolExitCode.Success);
        ToolRun.Of("images", "-o", output, tall).ExitCode.Should().Be(ToolExitCode.Success);
        Sizes(output).Should().Equal((72, 144));
    }

    [Theory]
    [InlineData("Missing argument: IMAGE, one or more.", "-o", "out.pdf")]
    [InlineData("Missing option: -o OUT.", "a.png")]
    [InlineData("Invalid size 'a5': up-to-a4, true, a4, letter, or WIDTHxHEIGHT in points, each up to 14400.", "-o", "out.pdf", "a.png", "--size", "a5")]
    [InlineData("Invalid size '2x2': a page is 3 points wide and high at least.", "-o", "out.pdf", "a.png", "--size", "2x2")]
    [InlineData("Invalid margin 'wide': a number of points, 0 or more.", "-o", "out.pdf", "a.png", "--size", "a4", "--margin", "wide")]
    [InlineData("Invalid margin '-1': a number of points, 0 or more.", "-o", "out.pdf", "a.png", "--size", "a4", "--margin", "-1")]
    [InlineData("Invalid margin '400': it leaves no room for the image.", "-o", "out.pdf", "a.png", "--size", "a4", "--margin", "400")]
    [InlineData("Option '--margin' goes with a page to fit the image in: --size a4, letter or WIDTHxHEIGHT.", "-o", "out.pdf", "a.png", "--margin", "36")]
    [InlineData("Option '--margin' goes with a page to fit the image in: --size a4, letter or WIDTHxHEIGHT.", "-o", "out.pdf", "a.png", "--size", "true", "--margin", "0")]
    [InlineData("Invalid resolution '5': dots per inch, from 10 to 20000.", "-o", "out.pdf", "a.png", "--resolution", "5")]
    [InlineData("Invalid resolution 'high': dots per inch, from 10 to 20000.", "-o", "out.pdf", "a.png", "--resolution", "high")]
    public void A_command_line_images_cannot_act_on_ends_with_the_usage_code(string message, params string[] arguments)
    {
        var run = ToolRun.Of(["images", .. arguments]);

        run.ExitCode.Should().Be(ToolExitCode.Usage);
        run.Error.Should().StartWith($"adpdf: {message}\n");
    }

    [Fact]
    public void The_help_says_a_photographs_location_stays_without_the_option()
    {
        ToolRun.Of("images", "--help").Output.Should().Contain("Without it, a photograph's location stays in the PDF file.");
    }

    // 2 by 1 inch and 1 by 2 at 100 dots per inch, near enough: 3,937 samples a meter.
    private static (string Wide, string Tall, string Output) Files(TempDirectory directory) =>
        (ToolRun.WriteFile(directory, Png(200, 100, PngFiles.PhysicalSize(3937, 3937, 1)), "wide.png"),
         ToolRun.WriteFile(directory, Png(100, 200, PngFiles.PhysicalSize(3937, 3937, 1)), "tall.png"),
         Path.Combine(directory.Path, "out.pdf"));

    private static byte[] Png(int width, int height, params byte[][] chunks) =>
        PngFiles.File(width, height, 8, 0, PngFiles.Samples(width, height, 8, 0), false, chunks);

    private static (int Width, int Height)[] Sizes(string path)
    {
        using var document = new PdfReader().Open(path);
        return [.. document.Pages.Select(page => ((int)Math.Round(page.MediaBox.Width), (int)Math.Round(page.MediaBox.Height)))];
    }

    private static MemoryStream Expected(string image, PdfImagePageOptions options)
    {
        var assembler = new PdfAssembler();
        var written = new MemoryStream();
        _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromImage(image, options)], cancellationToken: TestContext.Current.CancellationToken), written);
        return written;
    }

    /// <summary>Refuses several parts, and one alone where asked.</summary>
    private sealed class Failing(PdfAssemblyOptions options, Func<Exception> failure, bool alone) : IPdfAssembler
    {
        private readonly PdfAssembler _assembler = new(options);

        public PdfAssemblyOptions Options => _assembler.Options;

        public IPdfAssemblyPlan Analyze(IReadOnlyList<PdfAssemblyPart> parts, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
            parts.Count == 1 && !alone ? _assembler.Analyze(parts, progress, cancellationToken) : throw failure();

        public PdfOperationReport Write(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
            _assembler.Write(plan, output, progress, cancellationToken);

        public ValueTask<PdfOperationReport> WriteAsync(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
            _assembler.WriteAsync(plan, output, progress, cancellationToken);
    }
}
