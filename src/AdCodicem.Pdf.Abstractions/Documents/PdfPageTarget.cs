namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The opening of a page of the document (ISO 32000-1, 12.3.2 and 12.6.4.2), made with
/// <see cref="PdfLinkTarget.ToPage(PdfDestination)"/>.
/// </summary>
public sealed record PdfPageTarget : PdfLinkTarget
{
    internal PdfPageTarget(PdfDestination destination) => Destination = destination;

    /// <summary>Gets the page, and how it is shown.</summary>
    public PdfDestination Destination { get; }
}
