namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where each revision of a file ends, and whether the history they come from can be trusted: what a signature's coverage
/// is placed against (<see cref="SignatureCoverage"/>).
/// </summary>
/// <param name="ends">
/// Each revision's end, oldest first: the offset just past the <c>%%EOF</c> that follows its last section, its line end
/// included when there is one; −1 where the end is unknown.
/// </param>
/// <param name="isReliable">Whether the history was read from the file's chain of sections, not reconstructed by a rebuild.</param>
/// <param name="markers">
/// Where each revision's <c>%%EOF</c> marker ends, oldest first — a covered end anywhere from there to the revision's end
/// covers it —; null, or −1 for a revision, where only the end is known, a line end of at most two bytes then allowed
/// before it.
/// </param>
/// <param name="revisions">The revisions themselves, oldest first, whose views place an object as each revision had it; null where none can be opened.</param>
internal sealed class RevisionBoundaries(
    IReadOnlyList<long> ends, bool isReliable, IReadOnlyList<long>? markers = null, IReadOnlyList<PdfRevision>? revisions = null)
{
    /// <summary>Gets boundaries that place nothing: no revision known, the history unreliable.</summary>
    public static RevisionBoundaries Unknown { get; } = new([], isReliable: false);

    /// <summary>Gets each revision's end, oldest first; −1 where it is unknown.</summary>
    public IReadOnlyList<long> Ends => ends;

    /// <summary>Gets a value indicating whether the history was read from the file's chain of sections.</summary>
    public bool IsReliable => isReliable;

    /// <summary>Gets the revisions, oldest first, or null where none can be opened.</summary>
    public IReadOnlyList<PdfRevision>? Revisions => revisions;

    /// <summary>Gets where revision <paramref name="index"/>'s marker ends, or −1 when only its end is known.</summary>
    public long MarkerOf(int index) => markers is not null && index < markers.Count ? markers[index] : -1;
}
