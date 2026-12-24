namespace AdCodicem.Pdf.Documents;

/// <summary>A text a member of a portfolio gives for a field.</summary>
/// <param name="Text">The text.</param>
public sealed record PdfPortfolioText(string Text) : PdfPortfolioValue;
