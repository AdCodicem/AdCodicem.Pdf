namespace AdCodicem.Pdf.Documents;

/// <summary>What the plan of an unpacking makes of one member (<see cref="IPdfUnpackPlan.Members"/>).</summary>
/// <param name="Member">The member, as its portfolio gives it.</param>
/// <param name="Title">The title of its bookmark, or the one it would have.</param>
/// <param name="Outcome">What becomes of it.</param>
public sealed record PdfUnpackedMember(PdfPortfolioMember Member, string Title, PdfUnpackOutcome Outcome);
