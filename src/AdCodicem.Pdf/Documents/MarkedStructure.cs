using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What the marks put as annotations since the document was opened changed of its logical structure, and what each object was before: once they are all taken back,
/// the structure is what it was, down to the form its file gave it.
/// </summary>
/// <remarks>
/// Any other edit of one of those objects builds on what the marks made of it: nothing is put back then, and what a mark taken back leaves is an empty place. Those put
/// after it are followed anew, from what it made.
/// </remarks>
internal sealed class MarkedStructure
{
    /// <summary>The objects changed, by number, each with the change recorded before; null for none.</summary>
    private readonly Dictionary<int, PdfChange?> _before = new(SeededComparer.Instance);

    /// <summary>The numbers of the annotations.</summary>
    private readonly HashSet<int> _marks = new(SeededComparer.Instance);

    /// <summary>The number of the structure's root; null where it is no object.</summary>
    private int? _root;

    private bool _isChanging;

    /// <summary>Gives another that holds the same.</summary>
    public MarkedStructure Clone()
    {
        var copy = new MarkedStructure { _root = _root };
        copy._marks.UnionWith(_marks);

        foreach (var (number, change) in _before)
        {
            copy._before.Add(number, change);
        }

        return copy;
    }

    /// <summary>Follows <paramref name="edit"/>, which gives <paramref name="mark"/> its place.</summary>
    public void Put(PdfObjectId mark, Action edit)
    {
        Follow(edit);
        _ = _marks.Add(mark.Number);
    }

    /// <summary>Follows <paramref name="edit"/>, which takes the places of <paramref name="marks"/> out, where they are among those followed.</summary>
    public void Take(HashSet<PdfObjectId> marks, Action edit)
    {
        if (!marks.All(mark => _marks.Contains(mark.Number)))
        {
            edit();
            return;
        }

        Follow(edit);
        _marks.ExceptWith(marks.Select(static mark => mark.Number));

        // They were all there are, under another root: what they did is not put back.
        if (_marks.Count == 0)
        {
            _before.Clear();
        }
    }

    /// <summary>Whether <paramref name="marks"/> are all there are, and nothing else changed what they did, nor the <paramref name="root"/> it is under.</summary>
    public bool IsAllOf(HashSet<PdfObjectId> marks, int? root) => _root == root && _marks.SetEquals(marks.Select(static mark => mark.Number));

    /// <summary>
    /// Follows object <paramref name="root"/>, the root of the structure, which has the change <paramref name="change"/>, null for none, as one of those changed: another edit of
    /// it is one of the structure. Where the marks before were under another, what they did is no longer followed.
    /// </summary>
    public void Under(int? root, PdfChange? change)
    {
        if (_root != root && _marks.Count > 1)
        {
            _before.Clear();
            _marks.Clear();
        }

        _root = root;

        if (root is { } number)
        {
            _ = _before.TryAdd(number, change);
        }
    }

    /// <summary>Notes that object <paramref name="number"/>, which had the change <paramref name="before"/>, null for none, is about to have another, or none.</summary>
    public void Note(int number, PdfChange? before)
    {
        if (_isChanging)
        {
            _ = _before.TryAdd(number, before);
        }
        else if (_before.ContainsKey(number))
        {
            _before.Clear();
            _marks.Clear();
        }
    }

    /// <summary>Gives what each object was, and forgets it.</summary>
    public KeyValuePair<int, PdfChange?>[] Release()
    {
        KeyValuePair<int, PdfChange?>[] before = [.. _before];
        _before.Clear();
        _marks.Clear();
        return before;
    }

    private void Follow(Action edit)
    {
        _isChanging = true;

        try
        {
            edit();
        }
        finally
        {
            _isChanging = false;
        }
    }
}
