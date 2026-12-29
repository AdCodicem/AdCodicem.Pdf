namespace AdCodicem.Pdf.Documents;

/// <summary>Makes new documents, a page at a time, written as they are made (ADR 72).</summary>
/// <remarks>
/// <c>PdfGenerator</c> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton: it holds its options and its fonts, which do not change, and serves any number of threads.
/// </remarks>
public interface IPdfGenerator
{
    /// <summary>Gets how this generator writes its documents.</summary>
    PdfGenerationOptions Options { get; }

    /// <summary>Begins a document.</summary>
    /// <param name="output">
    /// The stream it is written to, from where it stands, forward only, and left open. It is given nothing before the
    /// document's first page is added.
    /// </param>
    /// <returns>What writes the document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> does not write.</exception>
    IPdfDocumentWriter Begin(Stream output);
}
