using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Tells which actions read from a document (<see cref="PdfOtherTarget"/>) it can be given again, for one edit of it.</summary>
/// <param name="document">The document edited.</param>
internal sealed class HeldActions(PdfDocument document)
{
    private readonly PdfDocument _document = document;
    private readonly ContainerWalk _walk = new();

    /// <summary>Whether each action the document held still refers to objects it has: read once however many share it.</summary>
    private readonly Dictionary<PdfDictionary, bool> _whole = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether each object an action or an item names leads to one taken out: found once however many name it.</summary>
    private readonly Dictionary<PdfObjectId, bool> _gone = [];

    private readonly ReferenceChain _chain = new();

    /// <summary>
    /// Tells whether the document holds the action of <paramref name="target"/>, and what it refers to: an insertion of pages
    /// forgets what an earlier one added and nothing reached, which an outline read before may still name.
    /// </summary>
    public bool IsHeld(PdfOtherTarget target)
    {
        if (!ReferenceEquals(target.Document, _document.Identity))
        {
            return false;
        }

        if (!_whole.TryGetValue(target.Action, out var whole))
        {
            whole = (target.Reference is not { } reference || !IsGone(reference)) && IsWhole(target.Action);
            _whole.Add(target.Action, whole);
        }

        return whole;
    }

    /// <summary>Tells whether no reference <paramref name="action"/> holds, however deep in it, is to an object taken out since.</summary>
    private bool IsWhole(PdfDictionary action)
    {
        var whole = true;
        _walk.Push(action);

        while (whole && _walk.TryPop(out var container))
        {
            if (container is PdfDictionary dictionary)
            {
                foreach (var (_, entry) in dictionary)
                {
                    whole = whole && Follow(entry);
                }
            }
            else
            {
                foreach (var entry in (PdfArray)container)
                {
                    whole = whole && Follow(entry);
                }
            }
        }

        _walk.End();
        return whole;

        bool Follow(PdfObject entry)
        {
            _walk.Push(entry);
            return entry is not PdfReference held || !IsGone(held);
        }
    }

    /// <summary>
    /// Tells whether <paramref name="reference"/> is to an object taken out since, or leads to one through objects that hold a
    /// reference each, which no valid file writes: followed as far as a reference is resolved, each read once.
    /// </summary>
    public bool IsGone(PdfReference reference)
    {
        if (!_gone.TryGetValue(reference.Id, out var gone))
        {
            gone = _document.Changes is { Count: > 0 } && _chain.Holder(reference) is { } holder && _document.IsTakenOut(holder);
            _gone.Add(reference.Id, gone);
        }

        return gone;
    }
}
