using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// The annotations of a document's pages (ADR 76), those an <see cref="IPdfAnnotator"/> wrote since it was opened included: page after page, each page's
/// in the order of its <c>/Annots</c>, which is the order they are drawn in.
/// </summary>
/// <remarks>
/// <para>
/// Enumerating reads them one at a time and keeps none, whatever their number. It goes on after an edit of the document from the page it is at. A page
/// the tree gives several times is read once, where it is first.
/// </para>
/// <para>
/// An entry that is no annotation is left out, and what an annotation writes wrong is read as absent. The document's diagnostics say so
/// (<see cref="PdfDiagnosticCode.AnnotationEntryIgnored"/>).
/// </para>
/// </remarks>
public interface IPdfAnnotationCollection : IEnumerable<PdfAnnotation>
{
    /// <summary>Gives the annotations of one page, read one at a time as they are enumerated.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Its annotations, in the order they are drawn in.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> names no page of the document.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: what its annotations say needs the file key.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    IEnumerable<PdfAnnotation> OnPage(PdfPageIndex page);
}
