using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// What the pages made of one image file may cost, in pieces, under <see cref="PdfLimit.ImagePieces"/>: every piece held, and
/// what the document written around the image repeats of the file, which can name the same bytes any number of times.
/// </summary>
/// <param name="guard">The guards the image is read under.</param>
internal sealed class ImagePieceBudget(PdfLimitGuard guard)
{
    /// <summary>
    /// How many bytes repeated count for one piece: past the tables the strips of a JPEG share as writers have them, some 600
    /// bytes, so that these never cost more than the strips do.
    /// </summary>
    private const int BytesOfPiece = 1024;

    /// <summary>Gets the guards the image is read under.</summary>
    public PdfLimitGuard Guard => guard;

    private readonly long _most = guard.Bound(PdfLimit.ImagePieces);
    private long _pieces;
    private long _repeated;

    /// <summary>Takes <paramref name="count"/> pieces.</summary>
    /// <exception cref="PdfLimitExceededException">Fewer are left.</exception>
    public void Take(long count)
    {
        // Nothing is counted past the guard, so that neither sum overflows.
        if (count > _most - _pieces - (_repeated / BytesOfPiece))
        {
            throw guard.Refusal(PdfLimit.ImagePieces, $"The pages of the image file take more than {CountText.Of(_most, "piece", "pieces")} of it.");
        }

        _pieces += count;
    }

    /// <summary>Checks that a stream made of the file, of <paramref name="bytes"/> bytes once decoded, is one a reader decodes.</summary>
    /// <exception cref="PdfLimitExceededException">It is longer than the guard.</exception>
    public void Decode(long bytes)
    {
        if (bytes > guard.Bound(PdfLimit.DecodedStream))
        {
            throw guard.Refusal(PdfLimit.DecodedStream, $"The samples of the image take {CountText.Bytes(bytes)}, more than a stream may decode to.");
        }
    }

    /// <summary>Takes what writing <paramref name="bytes"/> bytes of the file once more costs.</summary>
    /// <exception cref="PdfLimitExceededException">Less is left.</exception>
    public void Repeat(long bytes)
    {
        _repeated += bytes;
        Take(0);
    }
}
