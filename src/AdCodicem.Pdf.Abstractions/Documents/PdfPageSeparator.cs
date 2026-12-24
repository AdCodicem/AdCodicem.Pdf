namespace AdCodicem.Pdf.Documents;

/// <summary>What tells a page that separates two parts from the others.</summary>
internal closed record PdfPageSeparator;

/// <summary>A page blank by its content.</summary>
internal sealed record PdfBlankPageSeparator : PdfPageSeparator;

/// <summary>A page the caller's own code takes for one.</summary>
/// <param name="IsSeparator">The code.</param>
internal sealed record PdfChosenPageSeparator(Func<PdfPage, bool> IsSeparator) : PdfPageSeparator;
