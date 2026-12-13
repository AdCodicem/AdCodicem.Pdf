namespace AdCodicem.Pdf.Documents;

/// <summary>How far a long operation has gone, as it reports it to the <see cref="IProgress{T}"/> a caller gives it.</summary>
/// <remarks>
/// An operation reports when it starts a stage, with nothing completed, when it ends the stage, and between, at most once
/// for each percent of the stage's total, or, the total unknown, once for each 1,000 units. A stage that ends gives its
/// total, the number of units completed when the total was not known before.
/// </remarks>
/// <param name="Stage">What the operation is doing.</param>
/// <param name="Completed">The units of the stage completed so far.</param>
/// <param name="Total">The units the stage has in all, or −1 while that is not known.</param>
public readonly record struct PdfProgress(PdfProgressStage Stage, long Completed, long Total);
