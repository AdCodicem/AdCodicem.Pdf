namespace AdCodicem.Pdf.Documents;

/// <summary>A member that is a portfolio itself, unpacked in turn under its own bookmark.</summary>
/// <param name="Members">What becomes of each of its members, in the volume's order.</param>
/// <remarks>Two are equal where they hold the same list.</remarks>
public sealed record PdfUnpackedPortfolio(IReadOnlyList<PdfUnpackedMember> Members) : PdfUnpackOutcome;
