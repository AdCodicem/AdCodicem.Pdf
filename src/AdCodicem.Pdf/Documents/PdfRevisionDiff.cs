using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The objects that differ between two revisions of a document, by identifier, each list sorted by object number
/// (<see cref="PdfRevisionHistory.Compare"/>).
/// </summary>
/// <remarks>
/// Object streams and cross-reference streams are containers, never listed: the objects an object stream holds are compared
/// one by one, whatever stream holds them in either revision.
/// </remarks>
public sealed class PdfRevisionDiff
{
    internal PdfRevisionDiff(
        IReadOnlyList<PdfObjectId> added, IReadOnlyList<PdfObjectId> changed, IReadOnlyList<PdfObjectId> rewrittenUnchanged, IReadOnlyList<PdfObjectId> freed)
    {
        Added = added;
        Changed = changed;
        RewrittenUnchanged = rewrittenUnchanged;
        Freed = freed;
    }

    /// <summary>Gets the objects the newer revision defines and the older does not, under the newer one's identifiers.</summary>
    public IReadOnlyList<PdfObjectId> Added { get; }

    /// <summary>
    /// Gets the objects a revision after the older one redefined to something else, or under another generation, under the
    /// newer one's identifiers.
    /// </summary>
    public IReadOnlyList<PdfObjectId> Changed { get; }

    /// <summary>
    /// Gets the objects a revision after the older one redefined to the same value — written again identical, or a stream
    /// recompressed to the same decoded data under the same filters —, under the newer one's identifiers.
    /// </summary>
    public IReadOnlyList<PdfObjectId> RewrittenUnchanged { get; }

    /// <summary>Gets the objects the older revision defines and the newer one frees, under the older one's identifiers.</summary>
    public IReadOnlyList<PdfObjectId> Freed { get; }

    /// <summary>Gets a value indicating whether nothing differs: no object added, changed or freed.</summary>
    public bool IsEmpty => Added.Count == 0 && Changed.Count == 0 && Freed.Count == 0;
}
