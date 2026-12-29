namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A page of another document in a stamp: a letterhead under a letter, a sheet that says "COPY" over a deed. It is drawn as its reader
/// sees it, upright and cut to its visible part, as text and lines, never as an image.
/// </summary>
/// <remarks>
/// <para>
/// The caller opens the document, and disposes of it after the last save of the document stamped: each save reads the page's data
/// from it. It is another document than the one stamped, opened by the library's own reader, neither encrypted nor marked itself.
/// </para>
/// <para>
/// What a page shows beside its content stays behind: its annotations, its links included, which the save's report counts
/// (<see cref="PdfOperationCode.ImposedAnnotationsDropped"/>), and its logical structure, a stamp being no part of what a
/// document says. Its layers come with it, shown or hidden as its document has them. A page with no content draws nothing.
/// </para>
/// <para>
/// No signature comes with a page of a signed document, nor what a signature shows on it, which is an annotation: the page is drawn, not
/// copied as a document. <see cref="PdfSaveOptions.Signatures"/> is about the document stamped, and refuses no page for the signatures of its own.
/// </para>
/// <para>Two are equal where they name the same open document, page and size.</para>
/// </remarks>
public sealed record PdfStampPage : PdfStampElement
{
    /// <summary>Names a page of an open document.</summary>
    /// <param name="document">The document, which stays open until the last save of the one stamped.</param>
    /// <param name="index">The page; the first by default.</param>
    /// <param name="size">The size it is drawn at; <see cref="PdfStampSize.TrueSize"/> when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    public PdfStampPage(IPdfDocument document, PdfPageIndex index = default, PdfStampSize? size = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        Document = document;
        Index = index;
        Size = size ?? PdfStampSize.TrueSize;
    }

    /// <summary>Gets the document the page is of.</summary>
    public IPdfDocument Document { get; }

    /// <summary>Gets the page's index in <see cref="Document"/>.</summary>
    public PdfPageIndex Index { get; }

    /// <summary>Gets the size the page is drawn at.</summary>
    public PdfStampSize Size { get; }
}
