using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's acceptance of the pages made of images: the JPEG and JPEG 2000 files the documents of the corpus hold, taken out of
/// them, become a page each with their bytes untouched.
/// </summary>
/// <remarks>
/// What independent tools say of the documents written — qpdf's <c>--check</c>, poppler's <c>pdfimages</c> — is the integration
/// suite's <c>ImagePageRefereeTests</c>.
/// </remarks>
public class CorpusImagePageTests
{
    private const string PrecinctsFile = "remote/pdfjs/acrobat8-jpx-precincts-issue5475.pdf";
    private const string PlatesFile = "remote/usgs/omnipage-usgs-professional-paper-1-1902.pdf";

    /// <summary>The document whose image dictionary was altered to a height its JPEG does not have.</summary>
    private const string AlteredHeight = "acrobat11-image-conversion-image-height-altered";

    private static readonly PdfImagePageOptions TrueSize = new() { PageSize = PdfImagePageSize.TrueSize };

    /// <summary>The committed documents, encrypted ones excepted until M16.</summary>
    private static IEnumerable<string> Committed => Corpus.PathsWhere(document => document.Origin != "remote" && !document.Expect.Encrypted);

    [Fact]
    public void Every_jpeg_becomes_a_page_without_re_encoding()
    {
        var (images, wrapped) = (0, 0);

        foreach (var image in Committed.SelectMany(file => EmbeddedImages.Of(file, "DCTDecode")))
        {
            images++;
            wrapped += image.Wrapped ? 1 : 0;

            using var made = ImagePage.Of(image.Bytes, TrueSize);

            Holds(made, image);
        }

        // The 56 of the milestone's table, and the three of the variant made of one of its documents by damaging it.
        images.Should().Be(59);
        wrapped.Should().Be(4, "a producer's Flate layer over a JPEG is taken off first");
    }

    [Theory]
    [InlineData("vendor/opf-format-corpus/imagemagick-false-pdfa1b-jpx.pdf", 2)] // the page's, and its thumbnail
    [InlineData(PrecinctsFile, 1)]
    [InlineData(PlatesFile, 125)]
    public void Every_jpeg_2000_becomes_a_page_without_re_encoding(string file, int count)
    {
        Assert.SkipUnless(Corpus.Paths.Contains(file), $"{file} is a remote document this machine did not fetch");
        var images = 0;

        foreach (var image in EmbeddedImages.Of(file, "JPXDecode"))
        {
            images++;

            using var made = ImagePage.Of(image.Bytes, TrueSize);

            Holds(made, image);
        }

        images.Should().Be(count);
    }

    [Fact]
    public void Image_pages_are_deterministic()
    {
        var files = Committed.SelectMany(file => (EmbeddedImage[])[.. EmbeddedImages.Of(file, "DCTDecode"), .. EmbeddedImages.Of(file, "JPXDecode")]).Select(image => image.Bytes).ToList();
        var parts = files.Select(bytes => PdfAssemblyPart.FromImage(() => new MemoryStream(bytes))).ToList();

        using var one = ImagePage.Of(parts);
        using var other = ImagePage.Of(parts);

        one.Document.Pages.Count.Should().Be(files.Count);
        other.Bytes.Should().Equal(one.Bytes);
    }

    private static void Holds(ImagePage made, EmbeddedImage image)
    {
        made.Document.Pages.Count.Should().Be(1, image.Name);
        made.Image.GetRawBytes().Span.SequenceEqual(image.Bytes).Should().BeTrue($"{image.Name}: the stream is the file byte for byte");
        made["Width"].Should().Be(image.Width?.ToString(CultureInfo.InvariantCulture), image.Name);

        if (!image.Name.StartsWith(AlteredHeight, StringComparison.Ordinal))
        {
            made["Height"].Should().Be(image.Height?.ToString(CultureInfo.InvariantCulture), image.Name);
        }

        made.Document.Diagnostics.Should().BeEmpty(image.Name);
    }

    /// <summary>
    /// The memory a volume of images takes: what their headers hold, not their data. A nested class, so that it runs alone in
    /// the <see cref="TimingCollection"/>: it measures the heap of the whole process.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        /// <summary>The most the retained heap may stand above what it was before the write, at any checkpoint.</summary>
        private const long Ceiling = 4 * 1024 * 1024;

        private static readonly int[] Tenths = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

        [Fact]
        public void A_volume_of_images_holds_their_headers_and_not_their_data()
        {
            // Forty images of 8 MB each: 320 MB written under a few.
            var parts = Enumerable.Range(1, 40)
                .Select(i => PdfAssemblyPart.FromImage(() => new SparseStream(ImageFiles.Jpeg(4000 + i, 3000, 3)[..^2], 8 * 1024 * 1024)))
                .ToList();

            Holds(parts, 320L * 1024 * 1024);
        }

        [Fact]
        public void The_volume_of_125_plates_holds_their_headers_and_not_their_data()
        {
            Assert.SkipUnless(Corpus.Paths.Contains(PlatesFile), $"{PlatesFile} is a remote document this machine did not fetch");
            var directory = Directory.CreateTempSubdirectory("adcodicem-plates-");

            try
            {
                var parts = new List<PdfAssemblyPart>();
                var length = 0L;

                foreach (var image in EmbeddedImages.Of(PlatesFile, "JPXDecode"))
                {
                    var path = Path.Combine(directory.FullName, $"{image.Name}.jp2");
                    File.WriteAllBytes(path, image.Bytes);
                    length += image.Bytes.Length;
                    parts.Add(PdfAssemblyPart.FromImage(path));
                }

                parts.Should().HaveCount(125);
                Holds(parts, length);
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        private static void Holds(List<PdfAssemblyPart> parts, long length)
        {
            var token = TestContext.Current.CancellationToken;
            var assembler = new PdfAssembler();
            var plan = assembler.Analyze(parts, cancellationToken: token);
            var counting = new CheckpointStream(long.MaxValue, []);
            _ = assembler.Write(plan, counting, cancellationToken: token);
            counting.Length.Should().BeGreaterThan(length);
            var before = CheckpointStream.Retained();
            var output = new CheckpointStream(counting.Length, Tenths);

            _ = assembler.Write(plan, output, cancellationToken: token);

            output.Checkpoints.Should().HaveCount(Tenths.Length);
            output.Checkpoints.Max().Should().BeLessThan(before + Ceiling, $"{parts.Count} images are {length:N0} B, and {before:N0} B were held before the write");
        }
    }
}
