using System.Diagnostics;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// An image file opened as a document of a page for each of its frames, which every operation on documents then reads as any
/// other: its pages are copied, its image's data with them, from the file, never held whole, and never decoded unless no stream of a
/// PDF document holds it as it is.
/// </summary>
/// <param name="Document">The document, which owns the image file.</param>
/// <param name="Findings">What its pages could not take from the file, or took otherwise.</param>
/// <param name="Identity">What tells the file as it was read from the file changed since.</param>
/// <param name="Decoded">How many bytes each opening of the file and each writing of its pages decode of it: 0 for data copied as it is.</param>
/// <param name="Around">How many bytes are written around the image's data: what says and draws each of its pages.</param>
/// <param name="Again">How many bytes of the file its pages take past its length, whatever their data becomes, one image of it written twice included.</param>
internal sealed record ImageDocument(PdfDocument Document, IReadOnlyList<ImageFinding> Findings, UInt128 Identity, long Decoded, long Around, long Again)
{
    /// <summary>How the document written around an image is read: it is the library's own, and no guard cuts it.</summary>
    private static readonly PdfReaderOptions Own = new() { Limits = PdfReaderLimits.Unbounded };

    /// <summary>Opens the image file <paramref name="source"/> names.</summary>
    /// <param name="source">The file.</param>
    /// <param name="options">How it becomes pages.</param>
    /// <param name="limits">The guards it is read under.</param>
    /// <param name="cancellationToken">Cancels the walk of the file's headers, and the writing of its pages.</param>
    /// <param name="check">
    /// Whether data whose samples are made anew is read to its end first, so that what it lacks is among the findings: false for a
    /// file opened again, whose findings are known.
    /// </param>
    /// <param name="cost">Takes what the opening costs; null where nothing counts it.</param>
    /// <param name="isDrawn">
    /// Whether the page is made to be drawn on another: of a file of several images the first alone is looked at, and the page is as large
    /// as the image, however small or large that is.
    /// </param>
    /// <returns>The document, to dispose of.</returns>
    /// <exception cref="PdfImageException">The file cannot become a page.</exception>
    /// <exception cref="PdfLimitExceededException">The image takes more pieces of its file than the guard lets it, or samples made anew pass what a stream may decode to.</exception>
    /// <exception cref="InvalidOperationException">The factory gave no stream, or one that does not read and seek.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static ImageDocument Open(PdfImageSource source, PdfImagePageOptions options, PdfReaderLimits limits, CancellationToken cancellationToken, bool check = true, ImageCost? cost = null, bool isDrawn = false)
    {
        cost ??= new ImageCost();
        var file = OpenFile(source);
        PdfFileSource owned = file;

        try
        {
            var findings = new List<ImageFinding>();
            var budget = new ImagePieceBudget(new PdfLimitGuard(limits, throwOnLimit: true));
            var frames = Read(file, options, budget, check, isDrawn, findings, cost, cancellationToken);
            var pages = new ImagePageGeometry[frames.Count];
            var version = LeastVersion;

            for (var i = 0; i < pages.Length; i++)
            {
                pages[i] = ImagePageGeometry.Of(frames[i], i, options, findings, isDrawn);

                // A page past the units one may have takes a user unit, which PDF 1.6 brought.
                version = Math.Max(Math.Max(version, pages[i].UserUnit > 1 ? 16 : 0), Math.Max(frames[i].Version, frames[i].Profile?.Version ?? 0));
            }

            var builder = new ImageDocumentBuilder(version, budget);

            for (var i = 0; i < pages.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                builder.AddPage(frames[i], pages[i]);
            }

            owned = builder.Build(file, out var identity);
            return new ImageDocument(new PdfReader(Own).Open(owned, ownsSource: true, cancellationToken: cancellationToken), findings, identity, builder.Decoded + frames.Sum(frame => frame.ProfileLength), builder.Around, cost.Again + builder.Again);
        }
        catch
        {
            owned.Dispose();
            throw;
        }
    }

    /// <summary>The version of the document written around an image that needs none later: PDF 1.4.</summary>
    private const int LeastVersion = 14;

    /// <summary>Tells an image of a format the library makes a page of by its first bytes, twelve of them where the file has as many.</summary>
    public static bool Matches(ReadOnlySpan<byte> start) =>
        TiffContainer.Matches(start) || PngContainer.Matches(start) || JpegContainer.Matches(start) || Jpeg2000Container.Matches(start);

    private static IReadOnlyList<ImageFrame> Read(PdfFileSource file, PdfImagePageOptions options, ImagePieceBudget budget, bool check, bool firstAlone, List<ImageFinding> findings, ImageCost cost, CancellationToken cancellationToken)
    {
        using var cursor = new ImageCursor(file, cancellationToken);
        Span<byte> start = stackalloc byte[12];
        start = start[..(int)Math.Min(start.Length, cursor.Length)];
        var strip = options.Metadata == PdfImageMetadataPolicy.Strip;

        if (!cursor.TryRead(start))
        {
            start = [];
        }

        if (TiffContainer.Matches(start))
        {
            // Its tags stay behind whatever becomes of the metadata: a page holds what its frame's strips do.
            return TiffContainer.Read(file, cursor, budget, options, check, firstAlone, findings, cost, cancellationToken);
        }

        // Its chunks are no part of its data: what of them is lost is its container's to say.
        if (PngContainer.Matches(start))
        {
            return [PngContainer.Read(file, cursor, budget, options.AllowLosslessRewrites, check, findings, cost, cancellationToken)];
        }

        var frame =
            JpegContainer.Matches(start) ? JpegContainer.Read(cursor, budget, strip, findings)
            : Jpeg2000Container.Matches(start) ? Jpeg2000Container.Read(cursor, budget, strip, findings)
            : throw new PdfImageException(PdfImageFault.UnknownFormat, "The file is no image the library makes a page of: its first bytes are those of no JPEG, JPEG 2000, TIFF or PNG file.");

        if (frame.Tiles is [{ Data: ImagePieces data }] && data.Length < cursor.Length)
        {
            findings.Add(new ImageFinding(
                0,
                PdfOperationCode.ImageMetadataStripped,
                string.Create(CultureInfo.InvariantCulture, $"{CountText.Bytes(cursor.Length - data.Length)} of the image file that its pixels do not need, its metadata among them, were left out of the image's stream.")));
        }

        return [frame];
    }

    private static PdfFileSource OpenFile(PdfImageSource source) => source switch
    {
        PdfFilePath file => PdfFileSource.FromFile(file.Path),
        PdfStreamFactory streams => OpenStream(streams.Open),
        null => throw new UnreachableException("A source that names no file is refused where it is taken."),
    };

    private static StreamSource OpenStream(Func<Stream> open)
    {
        var stream = open() ?? throw new InvalidOperationException("An image's stream factory gave no stream.");

        if (!stream.CanRead || !stream.CanSeek)
        {
            stream.Dispose();
            throw new InvalidOperationException("An image's stream factory gave a stream that does not read and seek: the image is read where it is, never copied into memory. Write the image to a file first.");
        }

        try
        {
            return new StreamSource(stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }
}
