using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// One change a repair will make, and the finding that justifies it (ADR 62): a repair nobody asked for is a corruption, so
/// every remedy names its finding, what it changes and what it loses.
/// </summary>
public sealed class PdfRepairRemedy
{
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
    /// Gets the finding of the structural profile that justifies the remedy: one of the validation's, or, for a remedy that
    /// acts on the whole document whose every finding lies past the validation's cap, one made from its count, which locates
    /// nothing (<see cref="PdfRepairPlan.Validation"/>).
    /// </summary>
    public PdfValidationFinding Finding { get; }

    /// <summary>Gets the object the remedy changes, or null when it changes the file as a whole: its finding's object.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Naming",
        "CA1720:Identifiers should not contain type names",
        Justification = "The remedy names the object of the file it changes, as ISO 32000 calls it, as PdfValidationLocation.Object does.")]
    public PdfObjectId? Object => Finding.Location.Object;

    /// <summary>
    /// Gets the index of the revision, in <see cref="Documents.PdfDocument.GetRevisions"/>, whose bytes hold what the remedy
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
    /// <see cref="PdfRepairPlan.Without"/> refuses to take it out: true in a plan a <see cref="PdfRepairMode.Rebuild"/>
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
}
