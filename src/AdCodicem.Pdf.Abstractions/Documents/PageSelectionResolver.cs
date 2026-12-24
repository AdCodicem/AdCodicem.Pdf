using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Finds the pages a <see cref="PdfPageSelection"/> names in a document. Memory follows the document's page count, and
/// its bookmarks where one is named, whatever the items repeat; time, the pages the items name, each label and each bookmark looked for once.
/// </summary>
internal static class PageSelectionResolver
{
    /// <summary>Gives the pages <paramref name="items"/> name in <paramref name="document"/>, in order, each once, where it is first named.</summary>
    /// <param name="items">The items.</param>
    /// <param name="document">The document.</param>
    /// <param name="who">What names the pages, as a refusal's sentence begins.</param>
    /// <param name="parameter">The parameter a refusal names.</param>
    /// <param name="repeated">The first of the pages given that is named again, or null.</param>
    /// <exception cref="ArgumentOutOfRangeException">An item names a page the document does not have.</exception>
    /// <exception cref="ArgumentException">An item names a label no page shows, or a bookmark the outline lacks or that leads to no page.</exception>
    public static int[] Resolve(PdfPageSelectionItem[] items, IPdfDocument document, string who, string parameter, out int? repeated)
    {
        var count = document.Pages.Count;
        var labeled = Labeled(items, document);
        var outline = PageSelectionOutline.Of(items, document);

        // The pages in the order they are named, and where each stands among them, from 1; 0 for a page not named, or taken out:
        // what is left of it before is passed over, and dropped once such leftovers are as many as the pages.
        var pages = new List<int>();
        var places = new int[count];
        var again = new bool[count];

        foreach (var item in items)
        {
            if (Bounds(item, count, labeled, outline, who, parameter) is not var (first, last))
            {
                continue;
            }

            var step = first <= last ? 1 : -1;

            for (var page = first; page != last + step; page += step)
            {
                // Page 1 is index 0: a page of odd number has an even index.
                if (item.Parity != PageSelectionParity.All && (page % 2 == 0) != (item.Parity == PageSelectionParity.Odd))
                {
                    continue;
                }

                if (item.Excluded)
                {
                    places[page] = 0;
                    again[page] = false;
                }
                else if (places[page] != 0)
                {
                    again[page] = true;
                }
                else
                {
                    if (pages.Count >= 2L * count)
                    {
                        Compact(pages, places);
                    }

                    pages.Add(page);
                    places[page] = pages.Count;
                }
            }
        }

        Compact(pages, places);
        var at = pages.FindIndex(page => again[page]);
        repeated = at < 0 ? null : pages[at];
        return [.. pages];
    }

    /// <summary>Drops from <paramref name="pages"/> what does not stand where <paramref name="places"/> says.</summary>
    private static void Compact(List<int> pages, int[] places)
    {
        var kept = 0;

        for (var at = 0; at < pages.Count; at++)
        {
            var page = pages[at];

            if (places[page] == at + 1)
            {
                pages[kept++] = page;
                places[page] = kept;
            }
        }

        pages.RemoveRange(kept, pages.Count - kept);
    }

    /// <summary>Gives the pages that show each label <paramref name="items"/> name, in order, found in one pass; null where they name none.</summary>
    private static Dictionary<string, List<int>>? Labeled(PdfPageSelectionItem[] items, IPdfDocument document)
    {
        Dictionary<string, List<int>>? labeled = null;

        foreach (var item in items)
        {
            if (item.Target == PageSelectionTarget.Label)
            {
                labeled ??= new(StringComparer.Ordinal);
                _ = labeled.TryAdd(PageSelectionParser.Unescape(item.Name), []);
                _ = item.LastName is { } last && labeled.TryAdd(PageSelectionParser.Unescape(last), []);
            }
        }

        if (labeled is not null)
        {
            document.Pages.Labels.Find(labeled, document.Pages.Count);
        }

        return labeled;
    }

    /// <summary>Gives the first and the last page <paramref name="item"/> names, before its parity; null for an empty range.</summary>
    private static (int First, int Last)? Bounds(PdfPageSelectionItem item, int count, Dictionary<string, List<int>>? labeled, PageSelectionOutline? outline, string who, string parameter)
    {
        switch (item.Target)
        {
            case PageSelectionTarget.Label:
                var first = Shown(item.Name!)[0];

                if (item.LastName is null)
                {
                    return (first, first);
                }

                // The next page that shows it from the first one, or the first page that does.
                var ends = Shown(item.LastName);
                var next = ends.BinarySearch(first);
                next = next < 0 ? ~next : next;
                return (first, ends[next < ends.Count ? next : 0]);

            case PageSelectionTarget.Outline:
                var pages = outline!.Pages(item.Name!, count, out var fault);
                return fault is null ? pages : throw new ArgumentException(Text($"{who} names the bookmark '{item.Name}', {fault}."), parameter);

            case PageSelectionTarget.Range:
                var (start, end) = (Offset(item.First, count), Offset(item.Last, count));

                if (start < 0 || end > count || start > end)
                {
                    throw new ArgumentOutOfRangeException(
                        parameter,
                        Text($"{who} names the pages {item}, counted from 0, and the document has {count} {(count == 1 ? "page" : "pages")}."));
                }

                return start == end ? null : (start, end - 1);

            default:
                return (Page(item.First), Page(item.Last));
        }

        int Page(Index index)
        {
            var page = Offset(index, count);
            return page >= 0 && page < count
                ? page
                : throw new ArgumentOutOfRangeException(
                    parameter,
                    count == 0 ? Text($"{who} names a page, {(PdfPageSelectionItem)index}, and the document has none.")
                    : index.IsFromEnd ? Text($"{who} names page {index.Value} from the end, and the document has {count} {(count == 1 ? "page" : "pages")}.")
                    : Text($"{who} names page {index.Value + 1L}, past the last page, {count}."));
        }

        List<int> Shown(string escaped)
        {
            var label = PageSelectionParser.Unescape(escaped);
            var pages = labeled![label];
            return pages.Count > 0
                ? pages
                : throw new ArgumentException(Text($"{who} names the label '{label}', which no page of the document shows."), parameter);
        }
    }

    // Not Index.GetOffset, which leaves what is out of bounds unspecified: a count is never negative, so that this never wraps.
    private static int Offset(Index index, int count) => index.IsFromEnd ? count - index.Value : index.Value;

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
