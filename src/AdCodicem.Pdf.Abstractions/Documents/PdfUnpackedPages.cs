namespace AdCodicem.Pdf.Documents;

/// <summary>A member whose pages the volume holds.</summary>
/// <param name="PageCount">How many pages it gives.</param>
/// <param name="Part">The number of the part it is in the volume, counted from 0, which the report's entries name.</param>
public sealed record PdfUnpackedPages(int PageCount, int Part) : PdfUnpackOutcome;
