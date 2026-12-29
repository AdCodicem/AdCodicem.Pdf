namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An image file in a stamp: a logo, a scanned signature. It is drawn upright, as the orientation its file states asks, and holds the
/// file's own data wherever PDF can.
/// </summary>
/// <remarks>
/// <para>
/// The formats are those a page is made of (<see cref="PdfAssemblyPart.FromImage(string, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/>);
/// of a file of several images, the first is drawn. The document stamped opens the file once, and closes it when it is disposed of: leave
/// the file unchanged until then. What could not be taken from the file, or was taken otherwise, is in the save's report, under the
/// <c>image.*</c> codes of <see cref="PdfOperationCode"/>.
/// </para>
/// <para>
/// One source is written once, whatever the number of pages and of stamps that draw it, as long as no stamp is refused in between, and the document's other edits leave what
/// it became alone. Two sources that name one path are one; two made of a factory are two.
/// </para>
/// </remarks>
public sealed record PdfStampImage : PdfStampElement
{
    /// <summary>Names an image file.</summary>
    /// <param name="source">The image file.</param>
    /// <param name="size">The size it is drawn at; <see cref="PdfStampSize.TrueSize"/> when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is its type's default, which names no file.</exception>
    public PdfStampImage(PdfImageSource source, PdfStampSize? size = null)
    {
        ArgumentNullException.ThrowIfNull(source.Value, nameof(source));
        Source = source;
        Size = size ?? PdfStampSize.TrueSize;
    }

    /// <summary>Gets the image file.</summary>
    public PdfImageSource Source { get; }

    /// <summary>Gets the size the image is drawn at.</summary>
    public PdfStampSize Size { get; }
}
