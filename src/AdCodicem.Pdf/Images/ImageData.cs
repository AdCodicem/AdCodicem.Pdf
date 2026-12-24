using System.Diagnostics;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The data of a stream made of an image file: stretches of the file, as it encodes them (<see cref="ImagePieces"/>), or
/// bytes made of it as they are read (<see cref="ImageComputedData"/>).
/// </summary>
internal union ImageData(ImagePieces, ImageComputedData)
{
    /// <summary>Gets how many bytes there are.</summary>
    public long Length => this switch
    {
        ImagePieces pieces => pieces.Length,
        ImageComputedData computed => computed.Length,
        null => throw new UnreachableException("An image has data."),
    };
}
