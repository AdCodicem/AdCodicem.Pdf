namespace AdCodicem.Pdf.Documents;

/// <summary>A box the caller gives (<see cref="PdfBoxChange.Set"/>).</summary>
public sealed record PdfGivenBox : PdfBoxChange
{
    internal PdfGivenBox(PdfRectangle box) =>
        Box = box.IsEmpty ? throw new ArgumentException("A page's box covers an area.", nameof(box)) : box;

    /// <summary>Gets the box, in the page's own units and coordinates.</summary>
    public PdfRectangle Box { get; }
}
