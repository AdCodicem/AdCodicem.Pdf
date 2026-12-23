namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An outline item that opens a page of its document (ISO 32000-1, 12.3.2 and 12.6.4.2), made with
/// <see cref="PdfOutlineTarget.ToPage(PdfDestination)"/>.
/// </summary>
public sealed record PdfPageTarget : PdfOutlineTarget
{
    internal PdfPageTarget(PdfDestination destination) => Destination = destination;

    /// <summary>Gets the page, and how it is shown.</summary>
    public PdfDestination Destination { get; }
}
