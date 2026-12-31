namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The changes the revisions after a signature made, each with its class, and their verdict against the permissions in force
/// (<see cref="IPdfDocument.ClassifyChanges"/>).
/// </summary>
/// <remarks>
/// The changes are those between the revision the signature closes and the newest, set against each other as
/// <see cref="IPdfRevisionHistory.Compare"/> sets them — object streams and cross-reference streams compared object by
/// object, never listed —, with one difference: an object the signed revision does not define is added, even where its
/// entry points to bytes before the signed revision's end. A verdict describes changes, never whether a signature is valid.
/// </remarks>
public sealed class PdfSignatureChanges
{
    internal PdfSignatureChanges(PdfSignatureInfo signature, PdfChangeVerdict verdict, IReadOnlyList<PdfObjectChange> changes)
    {
        Signature = signature;
        Verdict = verdict;
        Changes = changes;
    }

    /// <summary>Initializes the changes of a signature that were not classified, for <paramref name="reason"/>.</summary>
    internal PdfSignatureChanges(PdfSignatureInfo signature, PdfNotAnalyzedReason reason)
        : this(signature, PdfChangeVerdict.NotAnalyzed, []) => NotAnalyzedReason = reason;

    /// <summary>Gets the signature whose later changes these are.</summary>
    public PdfSignatureInfo Signature { get; }

    /// <summary>Gets what the changes amount to.</summary>
    public PdfChangeVerdict Verdict { get; }

    /// <summary>Gets why the changes were not classified; null unless <see cref="Verdict"/> is <see cref="PdfChangeVerdict.NotAnalyzed"/>.</summary>
    public PdfNotAnalyzedReason? NotAnalyzedReason { get; }

    /// <summary>
    /// Gets the changes, by object number; empty where the verdict is <see cref="PdfChangeVerdict.NotAnalyzed"/>, and where
    /// nothing came after the signature.
    /// </summary>
    public IReadOnlyList<PdfObjectChange> Changes { get; }

    /// <summary>
    /// Gets a value indicating whether the names the lock check made reached the bound one object may weigh, the changed
    /// fields past it taken as locked (#768): what the write guard's refusal then says (#775).
    /// </summary>
    internal bool NameBoundReached { get; init; }

    /// <summary>
    /// Gets a value indicating whether a change the permissions allow stands here that a metadata change may stand beside:
    /// what tells, of an earlier revision, whether the metadata it wrote was accompanied (#1488).
    /// </summary>
    internal bool AccompaniesMetadata { get; init; }
}
