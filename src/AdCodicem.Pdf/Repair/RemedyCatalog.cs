using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Which remedy answers each rule of the structural profile, or why its finding is left alone: the table of M05's design,
/// keyed off the stable <see cref="PdfValidationFinding.RuleId"/> (ADR 45, ADR 62).
/// </summary>
/// <remarks>
/// A rule this table does not name — one a later profile adds — is left alone as out of scope until a remedy is written for
/// it: a change no finding of a known rule justifies is not made.
/// </remarks>
internal static class RemedyCatalog
{
    /// <summary>
    /// Gives the remedy for a finding of <paramref name="ruleId"/>, or the reason it is left alone.
    /// </summary>
    /// <returns>True and the remedy's kind; or false and the reason the finding is left alone.</returns>
    public static bool TryGetRemedy(string ruleId, out PdfRepairRemedyKind kind, out PdfRepairExclusionReason reason)
    {
        (PdfRepairRemedyKind? Kind, PdfRepairExclusionReason Reason) answer = ruleId switch
        {
            PdfValidationRuleIds.FileHeaderMissing or
            PdfValidationRuleIds.FileHeaderOffset or
            PdfValidationRuleIds.FileHeaderVersionInvalid => (PdfRepairRemedyKind.RewriteHeader, default),

            PdfValidationRuleIds.FileEofMissing or
            PdfValidationRuleIds.FileStartXRefMissing or
            PdfValidationRuleIds.FileStartXRefWrong or
            PdfValidationRuleIds.FileTrailerMissing or
            PdfValidationRuleIds.FileTrailerMalformed or
            PdfValidationRuleIds.FileTrailerValueWrong or
            PdfValidationRuleIds.FileRootDirect or
            PdfValidationRuleIds.XRefSectionMalformed or
            PdfValidationRuleIds.XRefEntryTypeReserved or
            PdfValidationRuleIds.XRefSectionNotFound or
            PdfValidationRuleIds.XRefSectionShifted or
            PdfValidationRuleIds.XRefSectionUnconfirmed or
            PdfValidationRuleIds.XRefSubsectionMissing or
            PdfValidationRuleIds.XRefEntryWidthWrong or
            PdfValidationRuleIds.XRefChainLoop or
            PdfValidationRuleIds.XRefChainEmpty or
            PdfValidationRuleIds.XRefHybridStreamWrong or
            PdfValidationRuleIds.XRefHybridStreamStale or
            PdfValidationRuleIds.XRefEntryBroken or
            PdfValidationRuleIds.XRefEntryShifted or
            PdfValidationRuleIds.XRefEntryUnconfirmed or
            PdfValidationRuleIds.XRefGenerationMismatch or
            PdfValidationRuleIds.XRefObjectStreamCircular or
            PdfValidationRuleIds.XRefObjectStreamBroken or
            PdfValidationRuleIds.XRefObjectStreamValueWrong or
            PdfValidationRuleIds.XRefOffsetImprecise or
            PdfValidationRuleIds.XRefObjectPastSize => (PdfRepairRemedyKind.RebuildIndex, default),

            PdfValidationRuleIds.FileRootInvalid => (PdfRepairRemedyKind.AdoptCatalog, default),
            PdfValidationRuleIds.FileSizeWrong => (PdfRepairRemedyKind.RecomputeSize, default),

            PdfValidationRuleIds.ObjectReferenceMissing => (PdfRepairRemedyKind.NullReference, default),

            PdfValidationRuleIds.ObjectEndObjMissing => (PdfRepairRemedyKind.ReconstructObject, default),

            PdfValidationRuleIds.PageTreeCycle or
            PdfValidationRuleIds.PageTreeNodeRepeated or
            PdfValidationRuleIds.PageTreeKidsMissing or
            PdfValidationRuleIds.PageTreeKidInvalid or
            PdfValidationRuleIds.PageTreeCountMismatch or
            PdfValidationRuleIds.PageTreeParentWrong => (PdfRepairRemedyKind.RederivePageTree, default),

            PdfValidationRuleIds.PageTreePageOrphaned => (PdfRepairRemedyKind.ReattachPage, default),

            PdfValidationRuleIds.StreamLengthWrong or
            PdfValidationRuleIds.StreamEndStreamMissing or
            PdfValidationRuleIds.StreamEndUnconfirmed or
            PdfValidationRuleIds.StreamKeywordEolWrong => (PdfRepairRemedyKind.RecomputeStreamLength, default),

            PdfValidationRuleIds.MetadataIdMissing or
            PdfValidationRuleIds.MetadataIdInvalid => (PdfRepairRemedyKind.DeriveId, default),

            // A chain of references that loops or runs too deep names objects the file holds: nulling one would drop content,
            // and nothing tells which link is the wrong one.
            PdfValidationRuleIds.StreamDataLost or
            PdfValidationRuleIds.ObjectReferenceChainUnresolved => (null, PdfRepairExclusionReason.NotRestorable),

            PdfValidationRuleIds.ObjectKeyMissing or
            PdfValidationRuleIds.ObjectValueTypeWrong or
            PdfValidationRuleIds.ObjectTypeValueWrong or
            PdfValidationRuleIds.PageTreeMediaBoxInvalid or
            PdfValidationRuleIds.PageTreeResourcesMissing => (null, PdfRepairExclusionReason.WouldInventContent),

            PdfValidationRuleIds.XRefCheckedInPart or
            PdfValidationRuleIds.StreamCheckedInPart or
            PdfValidationRuleIds.SignatureCheckedInPart or
            PdfValidationRuleIds.SignatureUnsignedPlaceholder or
            PdfValidationRuleIds.ObjectKeyDeprecated => (null, PdfRepairExclusionReason.Informational),

            _ => (null, PdfRepairExclusionReason.OutOfScope),
        };

        kind = answer.Kind.GetValueOrDefault();
        reason = answer.Reason;
        return answer.Kind.HasValue;
    }

    /// <summary>
    /// Whether a remedy of <paramref name="kind"/> acts on the whole document, whichever finding of its rules asks for it: the
    /// page tree derived again, and the index written again. Such a remedy is planned from the rules the validation counted,
    /// so that one whose every finding lies past the validation's cap is planned all the same (#832); a remedy for one object
    /// needs its finding.
    /// </summary>
    public static bool ActsOnWholeDocument(PdfRepairRemedyKind kind) =>
        kind is PdfRepairRemedyKind.RederivePageTree or PdfRepairRemedyKind.RebuildIndex;

    /// <summary>Whether a remedy of <paramref name="kind"/> needs bytes of the file to move, which only a rebuild can do.</summary>
    public static bool NeedsRebuild(PdfRepairRemedyKind kind) => kind == PdfRepairRemedyKind.RewriteHeader;

    /// <summary>
    /// Whether a full rewrite applies a remedy of <paramref name="kind"/> whatever the plan says: it writes every stream under
    /// the length of its data, the header at the file's first byte, a fresh index and trailer — its <c>/Size</c>, its
    /// <c>/Root</c> as the reader found the catalog, an <c>/ID</c> —, each object as the reader recovered it, and null for a
    /// reference to nothing. Only the page tree's remedies are its own to apply or not.
    /// </summary>
    public static bool RebuildApplies(PdfRepairRemedyKind kind) =>
        kind is not (PdfRepairRemedyKind.RederivePageTree or PdfRepairRemedyKind.ReattachPage);

    /// <summary>What a remedy of <paramref name="kind"/> changes, for people.</summary>
    public static string Describe(PdfRepairRemedyKind kind) => kind switch
    {
        PdfRepairRemedyKind.RewriteHeader => "Writes the header at the file's first byte, naming a version ISO 32000 defines.",
        PdfRepairRemedyKind.RebuildIndex => "Writes the cross-reference index and its trailer again, from the objects where the reader found them.",
        PdfRepairRemedyKind.RecomputeStreamLength => "Writes the stream again under the length of the data it really holds.",
        PdfRepairRemedyKind.ReconstructObject => "Writes the object again as the reader recovered it.",
        PdfRepairRemedyKind.NullReference => "Writes null in place of each reference to an object the file lacks or could not read.",
        PdfRepairRemedyKind.RederivePageTree => "Derives the page tree again from the pages that exist.",
        PdfRepairRemedyKind.ReattachPage => "Attaches the page nothing in the page tree reaches at the tree's end.",
        PdfRepairRemedyKind.AdoptCatalog => "Names in the trailer's /Root the catalog the reader found by scanning the file.",
        PdfRepairRemedyKind.RecomputeSize => "Writes the trailer's /Size from the index.",
        _ => "Writes the trailer's /ID, derived from the bytes written.",
    };

    /// <summary>What applying a remedy of <paramref name="kind"/> loses, for people, or null when it loses nothing.</summary>
    public static string? LossOf(PdfRepairRemedyKind kind) => kind switch
    {
        PdfRepairRemedyKind.RewriteHeader => "The bytes before the header.",
        PdfRepairRemedyKind.RebuildIndex => "In a rebuild, any definition of an object other than the one the reader kept; a conservative repair keeps them in the bytes it copies. In both, each object in use the reader could not produce.",
        PdfRepairRemedyKind.RederivePageTree => "The kids that name no page, or a page or a node the tree lists already, which readers count as pages.",
        PdfRepairRemedyKind.ReconstructObject => "Whatever the object held past where the reader could read it.",
        PdfRepairRemedyKind.NullReference => "The references themselves, which named nothing the file holds.",
        _ => null,
    };
}
