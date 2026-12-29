using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Puts marks on the pages of an existing document, around what they show already, which it leaves as it is (ADR 74): a stamp for now.
/// </summary>
/// <remarks>
/// <para>
/// A call records the marks among the document's edits, beside those of its pages, and changes nothing else: the document's save,
/// full or incremental, writes them, and its result's <see cref="PdfSaveResult.Report"/> says what a page left open that had to
/// be closed before a mark could be drawn. A character none of the fonts has is drawn as a box, which the result's
/// <see cref="PdfSaveResult.Diagnostics"/> say (<see cref="PdfDiagnosticCode.TextCodePointNotCovered"/>). A mark follows its page where it is moved, and goes with it where it is removed. A document marked is not copied from, once saved either
/// (<see cref="IPdfPageCollection.Extract"/>, a merge, a split): open the file saved for that.
/// </para>
/// <para>
/// <c>PdfStamper</c> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton: it holds its options and its fonts, which do not change, and serves any number of threads.
/// </para>
/// </remarks>
public interface IPdfStamper
{
    /// <summary>Gets how this stamper puts marks on documents.</summary>
    PdfStampOptions Options { get; }

    /// <summary>Puts a stamp on the pages it names.</summary>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="stamp">The stamp.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="stamp"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened, or the stamp's pages name a label or a bookmark the
    /// document lacks.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The stamp's pages name one the document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or the
    /// document is a revision's view, or is being read or saved.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="ObjectDisposedException">The document is closed.</exception>
    /// <remarks>Where it throws, no page was marked.</remarks>
    void Stamp(IPdfDocument document, PdfStamp stamp);
}
