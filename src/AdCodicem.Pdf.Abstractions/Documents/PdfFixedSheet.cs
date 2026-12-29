namespace AdCodicem.Pdf.Documents;

/// <summary>Sheets of a given size (<see cref="PdfImpositionSheet.Of"/>): each page is scaled, up or down, to the largest that fits its cell, and centered in it.</summary>
public sealed record PdfFixedSheet : PdfImpositionSheet
{
    internal PdfFixedSheet(PdfPageSize size) => Size = size;

    /// <summary>Gets the size of the sheets.</summary>
    public PdfPageSize Size { get; }
}
