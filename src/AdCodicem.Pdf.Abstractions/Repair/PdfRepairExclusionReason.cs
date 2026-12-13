namespace AdCodicem.Pdf.Repair;

/// <summary>Why a repair leaves a finding alone.</summary>
public enum PdfRepairExclusionReason
{
    /// <summary>
    /// The finding is outside structural repair: a font, metadata, a destination, encryption, a signature's own defects,
    /// conformance — what bringing a sound document up to a standard or reading its content would address (M15, M16, M21).
    /// </summary>
    OutOfScope,

    /// <summary>Putting it right would invent content the file never held: a required entry, a value of the right type.</summary>
    WouldInventContent,

    /// <summary>What the finding reports is gone from the file, and no structural change brings it back: it is reported as lost.</summary>
    NotRestorable,

    /// <summary>The finding informs and reports no fault: there is nothing to put right.</summary>
    Informational,

    /// <summary>
    /// The remedy needs bytes of the file to move or to change, which an incremental update cannot do —
    /// <see cref="PdfRepairRemedy.RequiresRebuild"/> says which —: <see cref="PdfRepairMode.Rebuild"/> applies it. That
    /// includes a fault written in the bytes of a signed revision, or of an older one, which the chain has to keep (the
    /// remedy's <see cref="PdfRepairRemedy.Revision"/> names it): a rebuild of a signed document is refused unless the
    /// caller sets <see cref="PdfRepairOptions.AllowInvalidatingSignatures"/>, and it then breaks the signature.
    /// </summary>
    NeedsRebuild,

    /// <summary>The caller removed the remedy from the plan (<see cref="IPdfRepairPlan.Without"/>).</summary>
    RemovedByCaller,
}
