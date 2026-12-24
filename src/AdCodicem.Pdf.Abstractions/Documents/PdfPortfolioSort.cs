namespace AdCodicem.Pdf.Documents;

/// <summary>A field a portfolio's members are sorted by.</summary>
/// <param name="Field">The field.</param>
/// <param name="Ascending">Whether the lowest value comes first.</param>
public sealed record PdfPortfolioSort(PdfPortfolioField Field, bool Ascending);
