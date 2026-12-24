using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The data of a stream an image file holds as no stream of a PDF document does: made as it is read, and none of it held. It is an
/// image's plain samples, which the save that writes them compresses, or bytes the frame's filter decodes, copied as they are.
/// </summary>
/// <param name="length">How many bytes there are, known before any is made.</param>
/// <param name="source">Where in the image file the data is made from, which tells it from data made alike from elsewhere.</param>
/// <param name="open">
/// Opens the data over the image file, from its start: a stream read forward, which gives <paramref name="length"/> bytes, the
/// same ones each time it is opened. It does not own the file.
/// </param>
/// <param name="samples">The shape of the plain samples; none for bytes that are encoded, whose frame names the filter.</param>
internal sealed class ImageComputedData(long length, ImagePieces source, Func<PdfFileSource, Stream> open, SampleRows? samples = null)
{
    /// <summary>Gets how many bytes there are.</summary>
    public long Length => length;

    /// <summary>Gets the shape of the plain samples; null for bytes that are encoded.</summary>
    public SampleRows? Samples => samples;

    /// <summary>Gets where in the image file the data is made from.</summary>
    public ImagePieces Source => source;

    /// <summary>Gets what opens the data over the image file.</summary>
    public Func<PdfFileSource, Stream> Open => open;

    /// <summary>Gives the plain samples of an image of <paramref name="height"/> rows, for the save to compress.</summary>
    public static ImageComputedData OfSamples(SampleRows rows, int height, ImagePieces source, Func<PdfFileSource, Stream> open) => new(checked(rows.Length * height), source, open, rows);
}
