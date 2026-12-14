using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The walk a copy rewriter (<see cref="ICopyRewriter"/>) makes of a value's direct containers, with an explicit stack: each
/// container once, by identity, so that a value a caller made hold itself, or hold one container many times, is walked in
/// the time its containers take rather than without end.
/// </summary>
/// <remarks>
/// A value read from a file is a tree, each container held once; only a caller's value, through
/// <see cref="IPdfDocument.SetObject"/>, can hold one twice or hold itself.
/// </remarks>
internal sealed class ContainerWalk
{
    /// <summary>The containers a walk may remember before its memory is let go rather than cleared for the next.</summary>
    private const int KeptVisits = 1024;

    private Stack<PdfObject> _pending = new();
    private HashSet<PdfObject> _visited = new(ReferenceEqualityComparer.Instance);

    /// <summary>Adds <paramref name="entry"/> to the walk where it is a dictionary or an array not reached before.</summary>
    public void Push(PdfObject entry)
    {
        if (entry is PdfDictionary or PdfArray && _visited.Add(entry))
        {
            _pending.Push(entry);
        }
    }

    /// <summary>Takes the next container to walk, if one is left.</summary>
    public bool TryPop([MaybeNullWhen(false)] out PdfObject container) => _pending.TryPop(out container);

    /// <summary>Ends the walk, finished or not, so that the next starts with nothing reached.</summary>
    public void End()
    {
        // The memory of a large walk is let go rather than kept: cleared, a set keeps its room, and clearing it again would
        // take, on every later walk, the time of the large one.
        if (_visited.Count > KeptVisits)
        {
            _visited = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);
            _pending = new Stack<PdfObject>();
        }
        else
        {
            _visited.Clear();
            _pending.Clear();
        }
    }
}
