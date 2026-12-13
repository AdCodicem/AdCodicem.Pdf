using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// One change a repair will make, and the finding that justifies it (ADR 62): a repair nobody asked for is a corruption, so
/// every remedy names its finding, what it changes and what it loses.
/// </summary>
public sealed class PdfRepairRemedy
{
    /// <summary>
    /// Initializes a remedy as a repairer's plan holds one: a caller's test builds with it the report a substitute of
    /// <see cref="IPdfRepairer"/> returns (ADR 64). <see cref="IPdfRepairPlan.Without"/> takes out only a remedy of its own
    /// plan.
    /// </summary>
    /// <param name="kind">What the remedy does.</param>
    /// <param name="finding">The finding that justifies it.</param>
    /// <param name="description">What it changes, for people.</param>
    /// <param name="lossDescription">What applying it loses, for people, or null when it loses nothing.</param>
    /// <param name="revision">The index of the revision whose bytes hold what it changes, or null.</param>
    /// <param name="requiresRebuild">
    /// Whether only a rebuild applies it; a <see cref="PdfRepairRemedyKind.RewriteHeader"/> always requires one.
    /// </param>
    /// <param name="isInevitable">Whether the repair the plan was made for applies it whatever the plan says.</param>
    /// <exception cref="ArgumentNullException"><paramref name="finding"/> or <paramref name="description"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="kind"/> is not one of <see cref="PdfRepairRemedyKind"/>, or <paramref name="revision"/> is negative.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="isInevitable"/> is true for a remedy a rebuild does not always apply: the page tree's.
    /// </exception>
    public PdfRepairRemedy(
        PdfRepairRemedyKind kind,
        PdfValidationFinding finding,
        string description,
        string? lossDescription = null,
        int? revision = null,
        bool requiresRebuild = false,
        bool isInevitable = false)
        : this(kind, Checked(kind, finding, description, revision, isInevitable), revision, description, lossDescription, requiresRebuild, isInevitable)
    {
    }

    internal PdfRepairRemedy(
        PdfRepairRemedyKind kind,
        PdfValidationFinding finding,
        int? revision,
        string description,
        string? lossDescription,
        bool requiresRebuild = false,
        bool forRebuild = false)
    {
        RequiresRebuild = requiresRebuild || RemedyCatalog.NeedsRebuild(kind);
        IsInevitable = forRebuild && RemedyCatalog.RebuildApplies(kind);
        Kind = kind;
        Finding = finding;
        Revision = revision;
        Description = description;
        LossDescription = lossDescription;
    }

    /// <summary>Gets what the remedy does.</summary>
    public PdfRepairRemedyKind Kind { get; }

    /// <summary>
    /// Gets the finding of the structural profile that justifies the remedy: one the validation kept, or one made from its
    /// count of a rule (<see cref="IPdfRepairPlan.Validation"/>).
    /// </summary>
    public PdfValidationFinding Finding { get; }

    /// <summary>Gets the object the remedy changes, or null when it changes the file as a whole: its finding's object.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Naming",
        "CA1720:Identifiers should not contain type names",
        Justification = "The remedy names the object of the file it changes, as ISO 32000 calls it, as PdfValidationLocation.Object does.")]
    public PdfObjectId? Object => Finding.Location.Object;

    /// <summary>
    /// Gets the index of the revision, in <see cref="Documents.IPdfDocument.GetRevisions"/>, whose bytes hold what the remedy
    /// changes, or null when it concerns no single place of the file or the place lies in no revision the history knows.
    /// </summary>
    /// <remarks>
    /// A conservative repair never rewrites a revision: every remedy lands in the one revision it appends, which
    /// <see cref="PdfRepairReport.Revision"/> names. A remedy whose revision a signature covers changes, in that new revision,
    /// what the signature signed, and the write guard judges it (ADR 60).
    /// </remarks>
    public int? Revision { get; }

    /// <summary>
    /// Gets a value indicating whether only <see cref="PdfRepairMode.Rebuild"/> applies the remedy: it needs bytes of the file
    /// to move; or it brings back objects the analysis could not reach — the pages a lost page tree root held —, whose own
    /// damage only a rebuild, which writes each object it reaches afresh, mends; or it writes the index again for a fault
    /// written in the bytes of a revision a signature's byte range reaches the end of, or of an older one — a trailer's
    /// <c>/Size</c>, an entry's offset —: an update's index must name that revision for the signature to go on covering it,
    /// and so leaves the fault in the chain.
    /// </summary>
    public bool RequiresRebuild { get; }

    /// <summary>
    /// Gets a value indicating whether the repair the plan was made for applies the remedy whatever the plan says, so that
    /// <see cref="IPdfRepairPlan.Without"/> refuses to take it out: true in a plan a <see cref="PdfRepairMode.Rebuild"/>
    /// repairer made, for every remedy but the page tree's — the full rewrite writes every stream under the length of its
    /// data, the header at the file's first byte, a fresh index and trailer, each object as the reader recovered it, and null
    /// for a reference to nothing —; false in a plan a <see cref="PdfRepairMode.Conservative"/> repairer made, which applies
    /// only what the plan holds.
    /// </summary>
    public bool IsInevitable { get; }

    /// <summary>Gets what the remedy will change, in English, for people: it may be reworded.</summary>
    public string Description { get; }

    /// <summary>
    /// Gets what applying the remedy loses, in English, for people, or null when it loses nothing: it may be reworded. What a
    /// repair did lose is listed in <see cref="PdfRepairReport.Losses"/>.
    /// </summary>
    public string? LossDescription { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Kind} for {Finding.RuleId} at {Finding.Location}: {Description}";

    /// <summary>Checks what a caller gives the public constructor, and returns the finding.</summary>
    private static PdfValidationFinding Checked(
        PdfRepairRemedyKind kind, PdfValidationFinding finding, string description, int? revision, bool isInevitable)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(description);

        if (kind is < PdfRepairRemedyKind.RewriteHeader or > PdfRepairRemedyKind.DeriveId)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is not one of PdfRepairRemedyKind.");
        }

        if (revision is { } index)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(revision));
        }

        if (isInevitable && !RemedyCatalog.RebuildApplies(kind))
        {
            throw new ArgumentException($"A rebuild does not always apply {kind}.", nameof(isInevitable));
        }

        return finding;
    }
}
