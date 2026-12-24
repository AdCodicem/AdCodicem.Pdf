using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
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
/// <param name="Decoded">How many bytes each opening of the file and each writing of its page decode of it: 0 for data copied as it is.</param>
internal sealed record ImageDocument(PdfDocument Document, IReadOnlyList<ImageFinding> Findings, UInt128 Identity, long Decoded)
{
    /// <summary>How the document written around an image is read: it is the library's own, and no guard cuts it.</summary>
    private static readonly PdfReaderOptions Own = new() { Limits = PdfReaderLimits.Unbounded };

    /// <summary>Opens the image file <paramref name="source"/> names.</summary>
    /// <param name="source">The file.</param>
    /// <param name="options">How it becomes pages.</param>
    /// <param name="limits">The guards it is read under.</param>
    /// <param name="cancellationToken">Cancels the walk of the file's headers.</param>
    /// <param name="check">
    /// Whether data whose samples are made anew is read to its end first, so that what it lacks is among the findings: false for a
    /// file opened again, whose findings are known.
    /// </param>
    /// <param name="decoded">Takes how many bytes the opening decoded, a file it refuses included; null where nothing counts them.</param>
    /// <returns>The document, to dispose of.</returns>
    /// <exception cref="PdfImageException">The file cannot become a page.</exception>
    /// <exception cref="PdfLimitExceededException">The image takes more pieces of its file than the guard lets it, or samples made anew pass what a stream may decode to.</exception>
    /// <exception cref="InvalidOperationException">The factory gave no stream, or one that does not read and seek.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static ImageDocument Open(PdfImageSource source, PdfImagePageOptions options, PdfReaderLimits limits, CancellationToken cancellationToken, bool check = true, StrongBox<long>? decoded = null)
    {
        var file = OpenFile(source);
        PdfFileSource owned = file;

        try
        {
            var findings = new List<ImageFinding>();
            var frame = Read(file, options, new PdfLimitGuard(limits, throwOnLimit: true), check, findings, decoded ?? new StrongBox<long>(), cancellationToken);
            var geometry = ImagePageGeometry.Of(frame, 0, options, findings);

            // A page past the units one may have takes a user unit, which PDF 1.6 brought.
            var builder = new ImageDocumentBuilder(Math.Max(Math.Max(frame.Version, frame.Profile?.Version ?? 0), geometry.UserUnit > 1 ? 16 : LeastVersion));
            builder.AddPage(frame, geometry);
            owned = builder.Build(file, out var identity);
            return new ImageDocument(new PdfReader(Own).Open(owned, ownsSource: true, cancellationToken: cancellationToken), findings, identity, DecodedBy(frame));
        }
        catch
        {
            owned.Dispose();
            throw;
        }
    }

    /// <summary>The version of the document written around an image that needs none later: PDF 1.4.</summary>
    private const int LeastVersion = 14;

    private static long DecodedBy(ImageFrame frame) =>
        frame.ProfileLength + (frame.Data is ImageComputedData made ? made.Length : 0) + (frame.SoftMask?.Data.Length ?? 0);

    /// <summary>Tells an image of a format the library makes a page of by its first bytes, twelve of them where the file has as many.</summary>
    public static bool Matches(ReadOnlySpan<byte> start) => PngContainer.Matches(start) || JpegContainer.Matches(start) || Jpeg2000Container.Matches(start);

    private static ImageFrame Read(PdfFileSource file, PdfImagePageOptions options, PdfLimitGuard guard, bool check, List<ImageFinding> findings, StrongBox<long> decoded, CancellationToken cancellationToken)
    {
        using var cursor = new ImageCursor(file, cancellationToken);
        Span<byte> start = stackalloc byte[12];
        start = start[..(int)Math.Min(start.Length, cursor.Length)];
        var strip = options.Metadata == PdfImageMetadataPolicy.Strip;

        if (!cursor.TryRead(start))
        {
            start = [];
        }

        // Its chunks are no part of its data: what of them is lost is its container's to say.
        if (PngContainer.Matches(start))
        {
            return PngContainer.Read(file, cursor, guard, options.AllowLosslessRewrites, check, findings, decoded, cancellationToken);
        }

        var frame =
            JpegContainer.Matches(start) ? JpegContainer.Read(cursor, guard, strip, findings)
            : Jpeg2000Container.Matches(start) ? Jpeg2000Container.Read(cursor, guard, strip, findings)
            : throw new PdfImageException(PdfImageFault.UnknownFormat, "The file is no image the library makes a page of: its first bytes are those of none of a JPEG, a JPEG 2000 and a PNG file.");

        if (frame.Data is ImagePieces data && data.Length < cursor.Length)
        {
            findings.Add(new ImageFinding(
                0,
                PdfOperationCode.ImageMetadataStripped,
                string.Create(CultureInfo.InvariantCulture, $"{CountText.Bytes(cursor.Length - data.Length)} of the image file that its pixels do not need, its metadata among them, were left out of the image's stream.")));
        }

        return frame;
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
