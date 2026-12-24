using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The data of a stream an image file holds as no stream of a PDF document does: made as it is read, and none of it held. It is an
/// image's plain samples, which the save that writes them compresses, or bytes the frame's filter decodes, copied as they are.
/// </summary>
/// <param name="Length">How many bytes there are, known before any is made.</param>
/// <param name="Samples">The shape of the plain samples; null for bytes that are encoded, whose frame names the filter.</param>
/// <param name="Open">
/// Opens the data over the image file, from its start: a stream read forward, which gives <paramref name="Length"/> bytes, the
/// same ones each time it is opened. It does not own the file.
/// </param>
internal sealed record ImageComputedData(long Length, SampleRows? Samples, Func<PdfFileSource, Stream> Open)
{
    /// <summary>Gives the plain samples of an image of <paramref name="height"/> rows, for the save to compress.</summary>
    public static ImageComputedData OfSamples(SampleRows rows, int height, Func<PdfFileSource, Stream> open) => new(checked(rows.Length * height), rows, open);
}
