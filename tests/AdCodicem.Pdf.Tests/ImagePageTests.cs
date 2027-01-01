using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// #1118: an image file becomes a page, as a part of an assembly or inserted in an open document — its size, its orientation,
/// what is reported, and what is refused, whatever its format.
/// </summary>
public class ImagePageTests
{
    private static readonly PdfImagePageOptions TrueSize = new() { PageSize = PdfImagePageSize.TrueSize };

    [Fact]
    public void An_image_becomes_a_page_of_its_true_size_with_the_files_own_bytes()
    {
        var file = ImageFiles.Jpeg(600, 300, 3, ImageFiles.Jfif(1, 100, 100));

        using var made = ImagePage.Of(file);

        made.Document.Pages.Count.Should().Be(1);
        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 432, 216));
        made.Matrix.Should().Equal(432, 0, 0, 216, 0, 0);
        made.Image.GetRawBytes().ToArray().Should().Equal(file);
        made.Report.Entries.Should().BeEmpty();
        made.Report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Severity >= PdfDiagnosticSeverity.Warning);
        made.Document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(1000, 1000, 595.2756, 595.2756)] // 720 points a side, past the sheet's width
    [InlineData(1700, 2200, 595.2756, 770.3566)] // US Letter at 200 dots an inch: 612 by 792
    [InlineData(2200, 1700, 770.3566, 595.2756)] // the same on its side
    [InlineData(3307, 4677, 595.26, 841.86)] // A4 at 400 dots an inch, a pixel short on one side
    public void A_page_larger_than_an_a4_sheet_is_scaled_down_to_it_and_reported(int width, int height, double pageWidth, double pageHeight)
    {
        var dpi = width == 1000 ? 100 : width == 3307 ? 400 : 200;

        using var made = ImagePage.Of(ImageFiles.Jpeg(width, height, 1, ImageFiles.Jfif(1, dpi, dpi)));

        made.Page.MediaBox.Width.Should().BeApproximately(pageWidth, 0.01);
        made.Page.MediaBox.Height.Should().BeApproximately(pageHeight, 0.01);
        made.Codes.Should().Equal(width == 3307 ? [] : [PdfOperationCode.ImageScaledDown]);
    }

    [Theory]
    [InlineData(100, 0)] // 210.1 mm wide by 297.0: within half a millimeter of the sheet
    [InlineData(103, 1)] // 210.8 mm wide
    public void A_page_half_a_millimeter_past_an_a4_sheet_counts_as_within_it(int tenths, int entries)
    {
        // 254 dots an inch are 100 a centimeter: 2,100 columns are 210 mm.
        var width = 2100 + ((tenths - 100) * 2) + 1;

        using var made = ImagePage.Of(ImageFiles.Jpeg(width, 2970, 1, ImageFiles.Jfif(2, 100, 100)));

        made.Codes.Should().HaveCount(entries);
    }

    [Fact]
    public void A_true_size_page_has_no_limit()
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(1700, 2200, 1, ImageFiles.Jfif(1, 200, 200)), TrueSize);

        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 612, 792));
        made.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(200, 100, 20, 100, 160, 80, 20, 60)] // as wide as the margins let it
    [InlineData(100, 200, 20, 100, 80, 160, 60, 20)] // as high
    [InlineData(100, 100, 0, 100, 200, 200, 0, 0)] // scaled up, no margin
    public void A_page_that_fits_a_box_centers_the_image_within_its_margins(int width, int height, double margin, int dpi, double imageWidth, double imageHeight, double x, double y)
    {
        var options = new PdfImagePageOptions { PageSize = PdfImagePageSize.Fit(new PdfRectangle(10, 10, 210, 210), margin) };

        using var made = ImagePage.Of(ImageFiles.Jpeg(width, height, 1, ImageFiles.Jfif(1, dpi, dpi)), options);

        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 200, 200), "the box gives a size, and the page's corner is the origin");
        made.Matrix.Should().Equal(imageWidth, 0, 0, imageHeight, x, y);
        made.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_page_that_fits_a_box_reports_no_resolution_it_did_not_use()
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(200, 100, 1), new PdfImagePageOptions { PageSize = PdfImagePageSize.Fit(PdfRectangle.A4) });

        made.Report.Entries.Should().BeEmpty();
        made.Page.MediaBox.Width.Should().BeApproximately(PdfRectangle.A4.Width, 0.001);
    }

    [Theory]
    [InlineData(null, 96, 100, 50)]
    [InlineData(200.0, 200, 48, 24)]
    public void An_image_that_states_no_resolution_takes_the_fallback_and_says_so(double? fallback, double used, double width, double height)
    {
        var options = fallback is { } value ? new PdfImagePageOptions { FallbackResolution = (PdfResolution)value } : null;
        var (columns, rows) = fallback is null ? (133, 67) : (133, 67);

        using var made = ImagePage.Of(ImageFiles.Jpeg(columns, rows, 1), options);

        made.Page.MediaBox.Width.Should().BeApproximately(width, 0.5);
        made.Page.MediaBox.Height.Should().BeApproximately(height, 0.5);
        var entry = made.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.ImageResolutionAssumed);
        entry.PageIndex.Should().Be((PdfPageIndex)0);
        entry.Part.Should().Be(0);
        entry.Message.Should().Contain(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{used} dots per inch"));
    }

    public static TheoryData<int, double[]> Orientations => new()
    {
        // The image is 100 by 50 points as stored; its corners are where the unit square's go. Its first row is at the top of
        // the square, its first column at the left.
        { 1, [100, 0, 0, 50, 0, 0] },
        { 2, [-100, 0, 0, 50, 100, 0] },
        { 3, [-100, 0, 0, -50, 100, 50] },
        { 4, [100, 0, 0, -50, 0, 50] },
        { 5, [0, -100, -50, 0, 50, 100] },
        { 6, [0, -100, 50, 0, 0, 100] },
        { 7, [0, 100, 50, 0, 0, 0] },
        { 8, [0, 100, -50, 0, 50, 0] },
    };

    [Theory]
    [MemberData(nameof(Orientations))]
    public void Each_exif_orientation_is_drawn_by_its_matrix(int orientation, double[] matrix)
    {
        var file = ImageFiles.Jpeg(100, 50, 3, ImageFiles.Jfif(1, 72, 72), ImageFiles.Exif(orientation));

        using var made = ImagePage.Of(file);

        made.Matrix.Should().Equal(matrix);
        made.Page.MediaBox.Should().Be(orientation >= 5 ? new PdfRectangle(0, 0, 50, 100) : new PdfRectangle(0, 0, 100, 50));
        made.Page.Rotate.Should().Be(PdfPageRotation.None);
        made.Image.GetRawBytes().ToArray().Should().Equal(file);

        // Where the first stored pixel shows, by EXIF's table: the 0th row's side, then the 0th column's.
        var (x, y) = (matrix[2] + matrix[4], matrix[3] + matrix[5]);
        var (width, height) = (made.Page.MediaBox.Width, made.Page.MediaBox.Height);
        (x < width / 2 ? "left" : "right", y > height / 2 ? "top" : "bottom").Should().Be(orientation switch
        {
            1 or 5 => ("left", "top"),
            2 or 6 => ("right", "top"),
            3 or 7 => ("right", "bottom"),
            _ => ("left", "bottom"),
        });
    }

    [Fact]
    public void An_image_drawn_as_stored_ignores_the_orientation_it_states()
    {
        var file = ImageFiles.Jpeg(100, 50, 3, ImageFiles.Jfif(1, 72, 72), ImageFiles.Exif(6));

        using var made = ImagePage.Of(file, new PdfImagePageOptions { Orientation = PdfImageOrientation.AsStored });

        made.Matrix.Should().Equal(100, 0, 0, 50, 0, 0);
    }

    [Fact]
    public void A_page_past_14400_units_takes_a_user_unit_and_the_version_that_has_one()
    {
        // 30,000 points wide: three units of 10,000 points.
        using var made = ImagePage.Of(ImageFiles.Jpeg(30_000, 300, 1, ImageFiles.Jfif(1, 72, 72)), TrueSize);

        made.Page.UserUnit.Should().Be(3);
        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 10_000, 100));
        made.Matrix.Should().Equal(10_000, 0, 0, 100, 0, 0);
        made.Codes.Should().Equal(PdfOperationCode.ImagePageSizeLimited);
        made.Document.Version.Should().Be(PdfVersion.Pdf16);
    }

    [Fact]
    public void A_page_of_14400_units_takes_none()
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(14_400, 300, 1, ImageFiles.Jfif(1, 72, 72)), TrueSize);

        made.Page.UserUnit.Should().Be(1);
        made.Report.Entries.Should().BeEmpty();
        made.Document.Version.Should().Be(PdfVersion.Pdf14);
    }

    [Fact]
    public void A_page_below_3_units_is_widened_to_them_the_image_centered()
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(1, 10, 1, ImageFiles.Jfif(1, 72, 72)));

        made.Page.MediaBox.Should().Be(new PdfRectangle(0, 0, 3, 10));
        made.Matrix.Should().Equal(1, 0, 0, 10, 1, 0);
        made.Codes.Should().Equal(PdfOperationCode.ImagePageSizeLimited);
    }

    [Fact]
    public void Image_parts_and_documents_follow_one_another_each_reported_at_its_page()
    {
        var image = ImageFiles.Jpeg(96, 96, 1);
        using var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));
        var count = document.Pages.Count;

        using var made = ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(image)), PdfAssemblyPart.FromDocument(document), PdfAssemblyPart.FromImage(() => new MemoryStream(image))]);

        made.Document.Pages.Count.Should().Be(count + 2);
        made.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ImageResolutionAssumed)
            .Select(entry => ((int)entry.PageIndex!.Value, entry.Part)).Should().Equal((0, 0), (count + 1, 2));
    }

    [Fact]
    public void An_image_a_collation_moves_is_reported_at_the_page_it_becomes()
    {
        static PdfAssemblyPart Image(byte components) => PdfAssemblyPart.FromImage(() => new MemoryStream(ImageFiles.Jpeg(96, 96, components)));
        using var pages = ImagePage.Of([Image(1), Image(3), Image(4)]);

        using var made = ImagePage.Of([PdfAssemblyPart.FromDocument(pages.Document), Image(1)], new PdfAssemblyOptions { PageOrder = PdfPageOrder.Collate() });

        // Between the first and the second page of the document; the uneven counts come first, being of the whole.
        made.Report.Entries.Select(entry => (entry.Code, (int?)entry.PageIndex, entry.Part)).Should().Equal(
            (PdfOperationCode.PageCountsUneven, null, null), (PdfOperationCode.ImageResolutionAssumed, 1, 1));
    }

    [Fact]
    public void An_image_given_twice_is_written_once()
    {
        var file = ImageFiles.Jpeg(96, 48, 3, ImageFiles.Jfif(1, 96, 96), ImageFiles.IccSegment(1, 1, ImageFiles.Icc("RGB")));

        using var made = ImagePage.Of([PdfAssemblyPart.FromImage(() => new MemoryStream(file)), PdfAssemblyPart.FromImage(() => new MemoryStream(file))]);

        made.Document.Pages.Count.Should().Be(2);
        Occurrences(made.Bytes, file).Should().Be(1);
    }

    [Fact]
    public void One_file_made_a_page_two_ways_gives_two_pages_each_its_own()
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllBytes(path, ImageFiles.Jpeg(100, 50, 3, ImageFiles.Jfif(1, 72, 72), ImageFiles.Exif(6)));

            using var made = ImagePage.Of([
                PdfAssemblyPart.FromImage(path),
                PdfAssemblyPart.FromImage(path, new PdfImagePageOptions { Orientation = PdfImageOrientation.AsStored }),
                PdfAssemblyPart.FromImage(path)]);

            made.Document.Pages.Select(page => page.MediaBox.Width).Should().Equal(50, 100, 50);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_same_image_and_options_write_the_same_bytes()
    {
        var file = ImageFiles.Jpeg(96, 48, 3, ImageFiles.IccSegment(1, 1, ImageFiles.Icc("RGB")));

        using var one = ImagePage.Of(file);
        using var other = ImagePage.Of(file);

        other.Bytes.Should().Equal(one.Bytes);
    }

    [Fact]
    public void Every_stream_a_factory_gives_is_disposed_and_read_from_its_start()
    {
        var file = ImageFiles.Jpeg(96, 48, 3);
        var streams = new List<TrackedStream>();
        var part = PdfAssemblyPart.FromImage(() =>
        {
            streams.Add(new TrackedStream(file) { Position = 5 });
            return streams[^1];
        });

        using var made = ImagePage.Of([part]);

        streams.Should().HaveCount(3, "the analysis opens the image once, and the write twice").And.OnlyContain(stream => stream.Disposed);
        made.Image.GetRawBytes().ToArray().Should().Equal(file);
    }

    [Fact]
    public void An_analysis_asks_a_stream_for_nothing_past_its_length()
    {
        var file = ImageFiles.Jpeg(96, 48, 3);
        var stream = new TrackedStream(file);

        _ = new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => stream, new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip })]);

        stream.Furthest.Should().Be(file.Length);
    }

    [Fact]
    public void A_stream_that_gives_a_byte_less_than_its_length_ends_where_its_bytes_do()
    {
        // The last comment ends at the last byte given, a 255: the byte after it is none of the file's, whatever the buffer
        // held before it.
        byte[] start = [.. ImageFiles.Jpeg(96, 48, 3)[..^9]];
        start = [.. start, .. Enumerable.Repeat((byte)0x55, (16 * 1024) - start.Length - 5)];
        byte[] end = [0xFF, 0xD0, .. Enumerable.Repeat((byte)0x55, 1000), .. ImageFiles.Segment(0xFE, new byte[100]), 0xFF];
        byte[] file = [.. start, .. ImageFiles.Segment(0xFE, new byte[10]), .. end];

        using var made = ImagePage.Of([PdfAssemblyPart.FromImage(() => new TrackedStream(file) { Missing = 1 }, new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip })]);

        made.Image.GetRawBytes().ToArray().Should().Equal([.. start, .. end]);
        made.Codes.Should().Contain(PdfOperationCode.ImageDataTruncated);
    }

    [Fact]
    public void An_image_with_no_resolution_larger_than_a_sheet_reports_what_was_assumed_then_what_was_scaled()
    {
        using var made = ImagePage.Of(ImageFiles.Jpeg(2000, 3000, 1));

        made.Codes.Should().Equal(PdfOperationCode.ImageResolutionAssumed, PdfOperationCode.ImageScaledDown);
    }

    [Fact]
    public void A_factory_that_gives_no_stream_or_one_that_does_not_seek_is_refused_its_stream_disposed()
    {
        var forward = new TrackedStream(ImageFiles.Jpeg(96, 48, 3)) { Seeks = false };
        var assembler = new PdfAssembler();

        FluentActions.Invoking(() => assembler.Analyze([PdfAssemblyPart.FromImage(() => forward)])).Should().Throw<InvalidOperationException>().WithMessage("*seek*");
        FluentActions.Invoking(() => assembler.Analyze([PdfAssemblyPart.FromImage(() => null!)])).Should().Throw<InvalidOperationException>().WithMessage("*no stream*");

        forward.Disposed.Should().BeTrue();
    }

    [Fact]
    public void A_stream_whose_length_cannot_be_read_is_disposed()
    {
        var broken = new TrackedStream([]) { LengthFails = true };

        FluentActions.Invoking(() => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => broken)])).Should().Throw<IOException>();

        broken.Disposed.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("%PDF-1.7\n")]
    [InlineData("GIF89a")]
    [InlineData("\u00FF\u00D8")]
    public void A_file_of_no_format_known_is_refused_naming_the_part(string start)
    {
        var bytes = Encoding.Latin1.GetBytes(start);
        var image = ImageFiles.Jpeg(96, 48, 3);
        var streams = new List<TrackedStream>();
        var analyze = () => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(image)), PdfAssemblyPart.FromImage(() => Added(streams, bytes))]);

        var refused = analyze.Should().Throw<PdfImageException>().WithMessage("Part 1 *").Which;

        refused.Fault.Should().Be(PdfImageFault.UnknownFormat);
        refused.InnerException.Should().BeOfType<PdfImageException>();
        streams.Should().ContainSingle().Which.Disposed.Should().BeTrue();
    }

    [Fact]
    public void An_image_file_changed_between_the_analysis_and_the_write_is_refused()
    {
        var current = ImageFiles.Jpeg(96, 48, 3);
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(current))]);
        current = ImageFiles.Jpeg(48, 96, 3);

        var write = () => assembler.Write(plan, new MemoryStream());

        write.Should().Throw<ArgumentException>().WithMessage("*not the one analyzed*");
    }

    [Fact]
    public void A_page_past_the_images_frames_is_refused()
    {
        var part = PdfAssemblyPart.FromImage(() => new MemoryStream(ImageFiles.Jpeg(96, 48, 3)), null, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] });

        FluentActions.Invoking(() => new PdfAssembler().Analyze([part])).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_canceled_analysis_reads_no_image()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        var analyze = () => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(ImageFiles.Jpeg(96, 48, 3)))], cancellationToken: canceled.Token);

        analyze.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void An_analysis_canceled_while_it_walks_an_image_stops_and_disposes_its_stream()
    {
        using var canceled = new CancellationTokenSource();
        var file = ImageFiles.Jpeg(96, 48, 3);
        var stream = new TrackedStream([.. file[..^2], .. new byte[1024 * 1024], 0xFF, 0xD9]) { OnRead = total => Cancel(total > 100_000) };

        var analyze = () => new PdfAssembler().Analyze(
            [PdfAssemblyPart.FromImage(() => stream, new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip })],
            cancellationToken: canceled.Token);

        analyze.Should().Throw<OperationCanceledException>();
        stream.Disposed.Should().BeTrue();
        stream.Total.Should().BeLessThan(200_000);

        void Cancel(bool now)
        {
            if (now)
            {
                canceled.Cancel();
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_write_canceled_while_an_image_is_read_stops_and_disposes_its_stream(bool asynchronous)
    {
        using var canceled = new CancellationTokenSource();
        var streams = new List<TrackedStream>();
        byte[] file = [.. ImageFiles.Jpeg(96, 48, 3)[..^2], .. new byte[8 * 1024 * 1024], 0xFF, 0xD9];
        var writing = false;
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromImage(() =>
        {
            streams.Add(new TrackedStream(file) { OnRead = total => Cancel(writing && total > 1024 * 1024) });
            return streams[^1];
        })]);
        writing = true;

        var write = async () => _ = asynchronous
            ? await assembler.WriteAsync(plan, new MemoryStream(), cancellationToken: canceled.Token)
            : assembler.Write(plan, new MemoryStream(), cancellationToken: canceled.Token);

        await write.Should().ThrowAsync<OperationCanceledException>();
        streams.Should().OnlyContain(stream => stream.Disposed);
        streams[^1].Total.Should().BeLessThan(3 * 1024 * 1024, "an image is hundreds of megabytes long at times");

        void Cancel(bool now)
        {
            if (now)
            {
                canceled.Cancel();
            }
        }
    }

    [Fact]
    public async Task An_asynchronous_write_gives_the_same_bytes()
    {
        var part = PdfAssemblyPart.FromImage(() => new MemoryStream(ImageFiles.Jpeg(96, 48, 3)));
        var assembler = new PdfAssembler();
        var output = new MemoryStream();

        _ = await assembler.WriteAsync(assembler.Analyze([part]), output, cancellationToken: TestContext.Current.CancellationToken);

        using var made = ImagePage.Of([part]);
        output.ToArray().Should().Equal(made.Bytes);
    }

    [Fact]
    public void An_image_file_that_is_one_no_more_when_written_is_refused_as_an_image()
    {
        var current = ImageFiles.Jpeg(96, 48, 3);
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromImage(() => new MemoryStream(current))]);
        current = "GIF89a"u8.ToArray();

        FluentActions.Invoking(() => assembler.Write(plan, new MemoryStream())).Should().Throw<PdfImageException>().Which.Fault.Should().Be(PdfImageFault.UnknownFormat);
    }

    [Fact]
    public void A_part_made_of_an_image_says_what_it_reads()
    {
        var options = new PdfImagePageOptions { FallbackResolution = (PdfResolution)300 };

        Func<Stream> open = () => Stream.Null;

        var file = PdfAssemblyPart.FromImage("scan.jpg");
        var stream = PdfAssemblyPart.FromImage(open, options);

        file.Source.Value.Should().Be(new PdfImagePart(PdfImageSource.FromFile("scan.jpg")));
        var image = stream.Source.Value.Should().BeOfType<PdfImagePart>().Subject;
        image.Source.Value.Should().Be(new PdfStreamFactory(open));
        image.Options.Should().BeSameAs(options);
    }

    [Fact]
    public void A_source_that_names_no_file_is_refused_where_it_is_taken()
    {
        using var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));

        FluentActions.Invoking(() => new PdfImagePart(default)).Should().Throw<ArgumentNullException>().WithParameterName("source");
        FluentActions.Invoking(() => document.Pages.InsertImage((PdfPageIndex)0, default)).Should().Throw<ArgumentNullException>().WithParameterName("source");
        FluentActions.Invoking(() => PdfImageSource.FromStream(null!)).Should().Throw<ArgumentNullException>().WithParameterName("openStream");
        FluentActions.Invoking(() => new PdfStreamFactory(null!)).Should().Throw<ArgumentNullException>().WithParameterName("open");
    }

    [Fact]
    public void Options_no_page_can_follow_are_refused_and_named()
    {
        FluentActions.Invoking(() => PdfAssemblyPart.FromImage("")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => PdfAssemblyPart.FromImage((string)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfAssemblyPart.FromImage((Func<Stream>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfImagePageOptions { PageSize = null! }).Should().Throw<ArgumentNullException>().WithParameterName("PageSize");
        FluentActions.Invoking(() => new PdfImagePageOptions { Orientation = (PdfImageOrientation)2 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Orientation");
        FluentActions.Invoking(() => new PdfImagePageOptions { Metadata = (PdfImageMetadataPolicy)2 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Metadata");

        foreach (var resolution in (PdfResolution[])[(PdfResolution)9.99, (PdfResolution)20_000.01, default])
        {
            FluentActions.Invoking(() => new PdfImagePageOptions { FallbackResolution = resolution }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("FallbackResolution");
        }

        new PdfImagePageOptions { FallbackResolution = (PdfResolution)10 }.FallbackResolution.Value.Should().Be(10);
        new PdfImagePageOptions { FallbackResolution = (PdfResolution)20_000 }.FallbackResolution.Value.Should().Be(20_000);
    }

    [Fact]
    public void A_box_or_a_margin_that_leaves_no_page_or_no_image_is_refused()
    {
        FluentActions.Invoking(() => PdfImagePageSize.Fit(new PdfRectangle(0, 0, 2.9, 100))).Should().Throw<ArgumentException>().WithParameterName("box");
        FluentActions.Invoking(() => PdfImagePageSize.Fit(new PdfRectangle(0, 0, 100, 2.9))).Should().Throw<ArgumentException>().WithParameterName("box");
        FluentActions.Invoking(() => PdfImagePageSize.Fit(new PdfRectangle(0, 0, 100, 50), -1)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("margin");
        FluentActions.Invoking(() => PdfImagePageSize.Fit(new PdfRectangle(0, 0, 100, 50), 24.6)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("margin");
        FluentActions.Invoking(() => PdfImagePageSize.Fit(new PdfRectangle(0, 0, 100, 50), double.NaN)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("margin");

        var fit = PdfImagePageSize.Fit(new PdfRectangle(0, 0, 3, 3), 1).Should().BeOfType<PdfFittedImagePageSize>().Subject;

        (fit.Box, fit.Margin).Should().Be((new PdfRectangle(0, 0, 3, 3), 1));
        PdfImagePageSize.TrueSize.Should().BeOfType<PdfTrueImagePageSize>();
        PdfImagePageSize.TrueSizeUpToA4.Should().BeOfType<PdfA4LimitedImagePageSize>();
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void An_image_inserted_in_an_open_document_is_a_page_of_its_save(PdfSaveMode mode)
    {
        var file = ImageFiles.Jpeg(96, 48, 3);
        var stream = new TrackedStream(file);
        var output = new MemoryStream();
        PdfSaveResult result;

        using (var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf"))))
        {
            var count = document.Pages.Count;
            document.Pages.InsertImage((PdfPageIndex)count, PdfImageSource.FromStream(() => stream));

            document.Pages.Count.Should().Be(count + 1);
            document.Pages[(PdfPageIndex)count].MediaBox.Should().Be(new PdfRectangle(0, 0, 72, 36));
            result = document.Save(output, new PdfSaveOptions { Mode = mode });
            stream.Disposed.Should().BeFalse("the document reads the image until it is disposed");

            var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ImageResolutionAssumed).Which;
            entry.PageIndex.Should().Be((PdfPageIndex)count);
        }

        stream.Disposed.Should().BeTrue();
        using var saved = new PdfReader().Open(output.ToArray());
        ImagePage.ImageOf(saved.Pages[(PdfPageIndex)(saved.Pages.Count - 1)]).GetRawBytes().ToArray().Should().Equal(file);
    }

    [Fact]
    public void An_image_inserted_first_keeps_the_pages_after_it()
    {
        using var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));
        var first = document.Pages[(PdfPageIndex)0].Id;

        document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(96, 48, 3))), TrueSize);

        document.Pages[(PdfPageIndex)1].Id.Should().Be(first);
    }

    [Fact]
    public void The_report_names_the_page_an_insertion_made_whatever_later_edits_move()
    {
        using var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));
        document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(96, 48, 3))));
        document.Pages.InsertBlank((PdfPageIndex)0, PdfRectangle.A4);

        var result = document.Save(new MemoryStream());

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ImageResolutionAssumed).Which.PageIndex.Should().Be((PdfPageIndex)0);
    }

    [Fact]
    public void An_insertion_follows_the_limits_of_the_document_and_stops_once_it_is_disposed()
    {
        var limits = PdfReaderLimits.Default with { MaxImagePieces = 1 };
        var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));
        var source = PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(96, 48, 3, ImageFiles.Segment(0xFE, 1), ImageFiles.Segment(0xDB, 1))));
        var insert = () => document.Pages.InsertImage((PdfPageIndex)0, source, new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip });

        insert.Should().Throw<PdfLimitExceededException>();
        document.Dispose();
        insert.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_stream_that_fails_to_close_leaves_no_other_image_open()
    {
        var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));
        var (failing, other) = (new TrackedStream(ImageFiles.Jpeg(96, 48, 3)) { DisposeFails = true }, new TrackedStream(ImageFiles.Jpeg(48, 96, 3)));
        document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => failing));
        document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => other));

        FluentActions.Invoking(document.Dispose).Should().Throw<IOException>().WithMessage("*close*");

        other.Disposed.Should().BeTrue();
    }

    [Fact]
    public void An_image_refused_changes_nothing_and_its_stream_is_disposed()
    {
        using var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));
        var count = document.Pages.Count;
        var unknown = new TrackedStream("GIF89a"u8.ToArray());

        FluentActions.Invoking(() => document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => unknown))).Should().Throw<PdfImageException>();
        FluentActions.Invoking(() => document.Pages.InsertImage((PdfPageIndex)0, default)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.Pages.InsertImage((PdfPageIndex)(count + 1), PdfImageSource.FromStream(() => throw new InvalidOperationException("not opened"))))
            .Should().Throw<ArgumentOutOfRangeException>();

        document.Pages.Count.Should().Be(count);
        unknown.Disposed.Should().BeTrue();
    }

    [Fact]
    public void An_insertion_the_document_refuses_disposes_the_image()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(File.ReadAllBytes(Corpus.PathOf(Encrypted)));
        var stream = new TrackedStream(ImageFiles.Jpeg(96, 48, 3));

        FluentActions.Invoking(() => document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromStream(() => stream))).Should().Throw<PdfEncryptedException>();

        stream.Disposed.Should().BeTrue();
    }

    [Fact]
    public void A_save_over_the_image_file_inserted_is_refused()
    {
        var path = Path.GetTempFileName();

        try
        {
            var file = ImageFiles.Jpeg(96, 48, 3);
            File.WriteAllBytes(path, file);
            using var document = new PdfReader().Open(File.ReadAllBytes(Corpus.PathOf("documents/invoice/chromium-invoice-fr.pdf")));
            document.Pages.InsertImage((PdfPageIndex)0, PdfImageSource.FromFile(path));

            FluentActions.Invoking(() => document.Save(path)).Should().Throw<ArgumentException>();

            File.ReadAllBytes(path).Should().Equal(file);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Only_the_headers_of_a_large_image_are_read_to_plan_its_page()
    {
        // 256 MB of coded data that no buffer of the analysis may follow.
        var header = ImageFiles.Jpeg(5000, 5000, 3)[..^9];
        var stream = new SparseStream(header, 256L * 1024 * 1024);

        var allocated = Allocations.Least(() => new PdfAssembler().Analyze([PdfAssemblyPart.FromImage(() => stream)]), out var plan);

        plan.PageCount.Should().Be(1);
        allocated.Should().BeLessThan(256 * 1024);
        stream.BytesRead.Should().BeLessThan(1024 * 1024);
    }

    private static string Encrypted => Corpus.PathsWhere(document => document.Expect.Encrypted && document.Origin != "remote" && document.Expect.Pages > 0)[0];

    private static TrackedStream Added(List<TrackedStream> streams, byte[] bytes)
    {
        streams.Add(new TrackedStream(bytes));
        return streams[^1];
    }

    private static int Occurrences(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> searched)
    {
        var count = 0;

        while (bytes.IndexOf(searched) is >= 0 and var at)
        {
            count++;
            bytes = bytes[(at + 1)..];
        }

        return count;
    }

    private sealed class TrackedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public bool Disposed { get; private set; }

        public bool Seeks { get; init; } = true;

        public bool LengthFails { get; init; }

        public bool DisposeFails { get; init; }

        /// <summary>Gets how many bytes the length counts that no read gives.</summary>
        public int Missing { get; init; }

        /// <summary>Called before each read with how many bytes those before asked for.</summary>
        public Action<long>? OnRead { get; init; }

        /// <summary>Gets how many bytes the reads asked for.</summary>
        public long Total { get; private set; }

        public override bool CanSeek => Seeks;

        public override long Length => LengthFails ? throw new IOException("The length cannot be read.") : base.Length + Missing;

        /// <summary>Gets the furthest a read asked for bytes.</summary>
        public long Furthest { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);

            if (DisposeFails)
            {
                throw new IOException("The stream does not close.");
            }
        }

        public override int Read(Span<byte> buffer)
        {
            Reading(buffer.Length);
            return base.Read(buffer);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Reading(count);
            return base.Read(buffer, offset, count);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Reading(buffer.Length);
            return base.ReadAsync(buffer, cancellationToken);
        }

        private void Reading(int asked)
        {
            OnRead?.Invoke(Total);
            Total += asked;
            Furthest = Math.Max(Furthest, Position + asked);
        }
    }
}
