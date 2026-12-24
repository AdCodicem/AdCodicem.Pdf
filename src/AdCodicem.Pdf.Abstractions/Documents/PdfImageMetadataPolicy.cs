namespace AdCodicem.Pdf.Documents;

/// <summary>What becomes of the metadata an image file holds — EXIF, XMP, IPTC, comments, thumbnails.</summary>
public enum PdfImageMetadataPolicy
{
    /// <summary>
    /// It stays in the image's stream, which holds the file's bytes unchanged: what evidence asks for. A photograph's EXIF data
    /// can hold the camera's serial number and the place it was taken. A PNG file's cannot stay, the stream holding its samples
    /// alone: it is left out and reported, as <see cref="Strip"/> does.
    /// </summary>
    Keep = 0,

    /// <summary>
    /// It is left out of the image's stream, and reported (<see cref="PdfOperationCode.ImageMetadataStripped"/>): the bytes are
    /// no longer the file's, the pixels are. Only what decodes the image and its colors stays; whatever follows the image in
    /// the file goes too. Comments in the headers of a JPEG 2000 file's tile-parts stay, and so does what cannot be told
    /// from the image's data: in a damaged file, or after a last tile-part that leaves its length out.
    /// </summary>
    Strip,
}
