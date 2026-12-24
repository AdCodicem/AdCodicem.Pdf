using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where a document's page tree lists a page object it listed before, which no valid tree does and viewers show again: a part
/// cannot hold one object twice, its two copies would share their content.
/// </summary>
/// <remarks>
/// A page with no number — written in its node's array, or standing for a kid that is none — is no object two places name, and
/// repeats none.
/// </remarks>
internal sealed class RepeatedPages
{
    /// <summary>By the page a part starts with, the page it ends before at the latest.</summary>
    private readonly int[] _ends;

    /// <summary>Finds the pages <paramref name="list"/> repeats.</summary>
    /// <param name="list">The document's pages.</param>
    public RepeatedPages(PageList list)
    {
        _ends = new int[list.Count];
        var next = new Dictionary<PdfObjectId, int>();
        var end = list.Count;

        for (var page = list.Count - 1; page >= 0; page--)
        {
            if (list[page].Id is { Number: > 0 } id)
            {
                if (next.TryGetValue(id, out var again))
                {
                    end = Math.Min(end, again);
                }

                next[id] = page;
            }

            _ends[page] = end;
        }
    }

    /// <summary>Gets how many parts a repeated page started.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the first page that started a part so, and that part.</summary>
    public (int Page, int Part) First { get; private set; }

    /// <summary>
    /// Gives the page a part that starts with <paramref name="start"/> ends before at the latest: the first whose object it holds
    /// already, or the number of pages.
    /// </summary>
    public int End(int start) => _ends[start];

    /// <summary>Notes that <paramref name="page"/> starts part <paramref name="part"/> because the part before holds its object.</summary>
    public void Start(int page, int part)
    {
        if (Count++ == 0)
        {
            First = (page, part);
        }
    }

    /// <summary>Gives the pages of <paramref name="list"/>, each object where it is listed first; null where none is repeated.</summary>
    public static List<int>? Once(PageList list)
    {
        var pages = new List<int>(list.Count);
        var met = new HashSet<PdfObjectId>();

        for (var page = 0; page < list.Count; page++)
        {
            if (list[page].Id is not { Number: > 0 } id || met.Add(id))
            {
                pages.Add(page);
            }
        }

        return pages.Count == list.Count ? null : pages;
    }
}
