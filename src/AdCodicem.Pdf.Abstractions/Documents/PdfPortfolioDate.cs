namespace AdCodicem.Pdf.Documents;

/// <summary>A date a member of a portfolio gives for a field.</summary>
/// <param name="Date">The date, read as <see cref="PdfAttachment.CreationDate"/> is.</param>
public sealed record PdfPortfolioDate(DateTimeOffset Date) : PdfPortfolioValue;
