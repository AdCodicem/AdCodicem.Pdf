using System.Text.Json;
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
/// An entry of a page that is no annotation is left out, which the document's diagnostics say (<see cref="PdfDiagnosticCode.AnnotationEntryIgnored"/>).
/// What an annotation writes wrong is read as absent.
/// </para>
/// <para>
/// A file may have its pages name the same annotations, and its annotations the same texts, without end: past
/// <see cref="PdfReaderLimits.MaxContentCheckLength"/> read, the annotations left are not listed, which the diagnostics say, or the reading throws
/// (<see cref="PdfReaderOptions.ThrowOnLimit"/>).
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

    /// <summary>
    /// Writes the annotations as one JSON object, as <c>annotations-1.json</c> describes it: pages counted from 1, and each annotation with what it says,
    /// where it lies and the replies made to it.
    /// </summary>
    /// <remarks>
    /// They are read and written page after page. A reply is among the <c>replies</c> of what it answers, down to 16 levels; one deeper, or that answers an
    /// annotation the page does not list, or whose thread closes in a circle, is listed on its own and says what it answers (<c>repliesTo</c>).
    /// Where a limit of the reader (<see cref="PdfReaderLimits"/>) cut what leads to the annotations, so that some may be missing, <c>isComplete</c> says it,
    /// false; it is absent otherwise. It is the last member, since that is known only once they are read: a program that streams the JSON meets it after the
    /// list. What a limit cut of an annotation that is listed is said by the document's diagnostics alone.
    /// </remarks>
    /// <param name="writer">Where to write; its options decide the layout. It is flushed, not disposed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="writer"/> is where no value can start.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: what its annotations say needs the file key.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void WriteJson(Utf8JsonWriter writer);

    /// <summary>
    /// Gives the annotations as JSON, as <see cref="WriteJson"/> writes it, indented by two spaces, each line ended by a line feed whatever the platform:
    /// the same annotations give the same text everywhere.
    /// </summary>
    /// <remarks>More than 10,000 annotations are written on one line. The text is held whole: write those of a large document with <see cref="WriteJson"/>.</remarks>
    /// <returns>The JSON text.</returns>
    /// <exception cref="PdfEncryptedException">The document is encrypted: what its annotations say needs the file key.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    string ToJson();
}
