using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Which entries of a list a split reads once — a document's named destinations, its outline's items — each of its parts keeps:
/// by the page each leads to, so that a part looks at its own and never at the others. Four bytes a page and four an entry.
/// </summary>
/// <param name="indexes">The place of each page in the document, by its object.</param>
/// <param name="pages">How many pages the document has.</param>
internal sealed class PageEntries(Dictionary<PdfObjectId, int> indexes, int pages)
{
    /// <summary>The last entry that leads to each page, by the page, one more than its place; 0 for none.</summary>
    private readonly int[] _last = new int[pages];

    /// <summary>The entry before each one that leads to the same page, one more than its place; 0 for none.</summary>
    private readonly List<int> _before = [];

    /// <summary>The entries every part keeps: they lead to no page a part could lack.</summary>
    private readonly List<int> _everywhere = [];

    /// <summary>Gets how many entries were added.</summary>
    public int Count => _before.Count;

    /// <summary>Adds the next entry, which leads to page <paramref name="page"/> of the document.</summary>
    public void Add(PdfObjectId page)
    {
        var index = indexes[page];
        _before.Add(_last[index]);
        _last[index] = _before.Count;
    }

    /// <summary>Adds the next entry, which every part keeps, or, <paramref name="kept"/> false, none keeps for itself.</summary>
    public void Add(bool kept)
    {
        if (kept)
        {
            _everywhere.Add(_before.Count);
        }

        _before.Add(0);
    }

    /// <summary>Gives the entries a part whose pages are <paramref name="held"/>, each once, keeps, in no order.</summary>
    public List<int> Of(IEnumerable<PdfObjectId> held)
    {
        List<int> kept = [.. _everywhere];

        foreach (var page in held)
        {
            for (var at = _last[indexes[page]]; at > 0; at = _before[at - 1])
            {
                kept.Add(at - 1);
            }
        }

        return kept;
    }
}
