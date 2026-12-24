namespace AdCodicem.Pdf.Documents;

/// <summary>A number a member of a portfolio gives for a field.</summary>
/// <param name="Number">The number.</param>
public sealed record PdfPortfolioNumber(double Number) : PdfPortfolioValue;
