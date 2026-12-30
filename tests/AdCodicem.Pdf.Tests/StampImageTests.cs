using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using static AdCodicem.Pdf.TestSupport.TiffFile;

namespace AdCodicem.Pdf.Tests;

/// <summary>M09's sixth slice: the image files a stamp draws, held open, read as they are written and closed.</summary>
public class StampImageTests
{
    private static readonly PdfStamper Stamper = new();

    [Fact]
    public async Task An_image_is_never_held_whole_while_it_is_written()
    {
        using var document = Open();
        using var output = new AsyncOnlyWriteStream();
        Stamper.Stamp(document, Stamp(() => new MemoryStream(Large())));

        _ = await document.SaveAsync(output, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite }, cancellationToken: TestContext.Current.CancellationToken);

        output.Written.Length.Should().BeGreaterThan(16 * 1024 * 1024);
        output.LargestWrite.Should().BeLessThan(1024 * 1024);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_save_canceled_while_an_image_is_copied_stops_reading_it(bool asynchronous)
    {
        using var canceled = new CancellationTokenSource();
        using var document = Open();
        var stream = new CountedStream(Large());
        Stamper.Stamp(document, Stamp(() => stream));
        var before = stream.Total;
        stream.OnRead = total =>
        {
            if (total - before > 1024 * 1024)
            {
                canceled.Cancel();
            }
        };

        var save = async () => _ = asynchronous
            ? await document.SaveAsync(new MemoryStream(), cancellationToken: canceled.Token)
            : document.Save(new MemoryStream(), cancellationToken: canceled.Token);

        await save.Should().ThrowAsync<OperationCanceledException>();
        (stream.Total - before).Should().BeLessThan(5 * 1024 * 1024, "the image is of 16");
    }

    [Fact]
    public void A_stamp_whose_second_image_is_refused_leaves_the_version_and_the_report_and_its_first_comes_later()
    {
        using var document = Open();
        var streams = new List<MemoryStream>();
        var deep = PdfImageSource.FromStream(() =>
        {
            streams.Add(new MemoryStream(Deep()));
            return streams[^1];
        });
        var refused = PdfStamp.CreateBuilder().Image(deep).Image(PdfImageSource.FromStream(() => new MemoryStream("no image"u8.ToArray()))).Build();

        FluentActions.Invoking(() => Stamper.Stamp(document, refused)).Should().Throw<PdfImageException>();

        streams.Should().ContainSingle().Which.CanRead.Should().BeFalse();
        var (untouched, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);
        untouched.Dispose();
        (result.Version, result.Report.Entries.Count).Should().Be((PdfVersion.Pdf14, 0));

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(deep).Build());
        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Images(saved).Should().Be(1);
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void The_version_rises_to_what_the_image_needs(PdfSaveMode mode)
    {
        using var document = Open();
        Stamper.Stamp(document, Stamp(() => new MemoryStream(Deep())));

        var (saved, result) = OverlaidDocument.Save(document, mode);

        using (saved)
        {
            (result.Version, saved.Version).Should().Be((PdfVersion.Pdf15, PdfVersion.Pdf15));
            result.Diagnostics.Single(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised).Message.Should().EndWith(": an image drawn on a page needs it.");
        }
    }

    [Fact]
    public void A_tiff_is_drawn_by_its_first_frame_whatever_the_others_hold()
    {
        // A smaller copy, the image, and one no filter of PDF reads.
        var file = new TiffFile();
        _ = file.Directory([Longs(254, 1), .. Frame(4)]).Directory(Frame(4)).Directory(Frame(99));
        using var document = Open();
        Stamper.Stamp(document, Stamp(() => new MemoryStream(file.ToArray())));

        var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (saved)
        {
            Images(saved).Should().Be(1);
        }

        result.Report.Entries.Should().BeEmpty();

        (int Tag, int Type, long[] Values)[] Frame(int compression) =>
        [
            Shorts(256, 144), Shorts(257, 72), Shorts(259, compression), Shorts(262, 0), Longs(273, file.Put([0x26, 0xA1, 0x5B, 0x37, 0x10])),
            Longs(279, 5), Fraction(282, 144), Fraction(283, 144),
        ];
    }

    [Fact]
    public void A_file_two_stamps_name_is_written_once_and_a_save_over_it_is_refused()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        var image = ImageFiles.Jpeg(10, 10, 1);
        File.WriteAllBytes(path, image);

        try
        {
            using (var document = Open())
            {
                Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromFile(path)).Build());
                Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromFile(Path.GetRelativePath(Environment.CurrentDirectory, path))).KnownAs("second").Build());

                using (var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written)
                {
                    Images(saved).Should().Be(1, "both stamps name one file");
                }

                FluentActions.Invoking(() => document.Save(path)).Should().Throw<ArgumentException>().WithParameterName("path");
            }

            File.ReadAllBytes(path).Should().Equal(image);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void The_same_file_in_two_stamps_is_written_once(PdfSaveMode mode)
    {
        using var document = Open();
        var image = PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(10, 10, 1)));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(image, PdfStampSize.Wide(20)).Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(image).KnownAs("second").Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(image).KnownAs("third").Build());

        var (saved, result) = OverlaidDocument.Save(document, mode);

        using (saved)
        {
            Images(saved).Should().Be(1);
        }

        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ImageResolutionAssumed);
    }

    [Fact]
    public void Images_a_loop_gives_by_the_variable_it_changes_are_each_drawn()
    {
        using var document = Open();
        byte[][] files = [ImageFiles.Jpeg(10, 10, 1), ImageFiles.Jpeg(30, 10, 1)];

        // The two delegates are of one method and one variable, and equal.
        for (var i = 0; i < files.Length; i++)
        {
            Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(() => new MemoryStream(files[i])), PdfStampSize.High(10)).KnownAs($"image {i}").Build());
        }

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        Shapes(saved).Select(shape => Math.Round(shape.Across.X - shape.Origin.X, 3)).Should().Equal(10, 30);
    }

    /// <summary>A page has 3 to 14,400 units on a side; an image drawn on one is as large as it is.</summary>
    [Theory]
    [InlineData(20, 600)]
    [InlineData(20_000, 72)]
    public void An_image_no_page_could_be_made_of_is_drawn_at_the_size_asked(int pixels, int resolution)
    {
        using var document = Open();
        var file = ImageFiles.Jpeg(pixels, pixels, 1, ImageFiles.Jfif(1, resolution, resolution));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(() => new MemoryStream(file)), PdfStampSize.Wide(90)).Build());

        var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (saved)
        {
            var shape = Shapes(saved).Should().ContainSingle().Subject;
            (shape.Across.X - shape.Origin.X).Should().BeApproximately(90, 0.01);
            (shape.Up.Y - shape.Origin.Y).Should().BeApproximately(90, 0.01);
            shape.IsWhole.Should().BeTrue();
        }

        (result.Version, result.Report.Entries.Count).Should().Be((PdfVersion.Pdf14, 0));
    }

    [Fact]
    public void An_image_whose_factory_stamps_it_as_well_is_drawn_by_both_stamps()
    {
        using var document = Open();
        PdfStamp? stamp = null;
        var nested = false;
        stamp = Stamp(() =>
        {
            if (!nested)
            {
                nested = true;
                Stamper.Stamp(document, stamp! with { Id = PdfMarkId.Create("nested") });
            }

            return new MemoryStream(Deep());
        });
        Stamper.Stamp(document, stamp);

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Split(' ').Count(name => name == "Do").Should().Be(2);
    }

    private static PdfDocument Open() => new PdfReader().Open(Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(ImposedDocument.Of(1)).Replace("%PDF-1.7", "%PDF-1.4", StringComparison.Ordinal)));

    private static PdfStamp Stamp(Func<Stream> image) => PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(image)).Build();

    private static byte[] Large() => [.. ImageFiles.Jpeg(96, 48, 3, ImageFiles.Jfif(1, 72, 72))[..^2], .. new byte[16 * 1024 * 1024], 0xFF, 0xD9];

    /// <summary>Gives a PNG of 16 bits a sample, which PDF 1.5 brought, and its resolution with it.</summary>
    private static byte[] Deep() => PngFiles.File(1, 1, 16, 0, [0x12, 0x34], false, PngFiles.Chunk("pHYs", [0, 0, 0x0B, 0x13, 0, 0, 0x0B, 0x13, 1]));

    private static List<DrawnShape> Shapes(PdfDocument saved)
    {
        var page = StampedPage.Of(saved);
        return DrawnShape.Of(page.Suffix, page.Resources);
    }

    /// <summary>Gives how many image objects <paramref name="document"/> holds.</summary>
    private static int Images(PdfDocument document) =>
        Enumerable.Range(1, document.ObjectCount - 1).Count(number => document.GetObject(number) is PdfStream { Dictionary: var entries } && entries.Get(PdfName.Subtype) is PdfName { Value: "Image" });

    private sealed class CountedStream(byte[] bytes) : MemoryStream(bytes)
    {
        public Action<long>? OnRead { get; set; }

        /// <summary>Gets how many bytes the reads asked for.</summary>
        public long Total { get; private set; }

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
        }
    }
}
