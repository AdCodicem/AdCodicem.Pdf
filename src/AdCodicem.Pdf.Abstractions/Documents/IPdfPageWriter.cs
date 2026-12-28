namespace AdCodicem.Pdf.Documents;

/// <summary>Draws on a page of a new document (<see cref="IPdfDocumentWriter.AddPage"/>).</summary>
/// <remarks>The next page added, or the end of the document, finishes it.</remarks>
public interface IPdfPageWriter : IPdfCanvas
{
    /// <summary>Gets the page's size.</summary>
    PdfPageSize Size { get; }
}
