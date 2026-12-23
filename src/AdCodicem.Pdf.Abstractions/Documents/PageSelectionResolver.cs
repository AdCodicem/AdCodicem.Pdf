using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Finds the pages a <see cref="PdfPageSelection"/> names in a document. Memory follows the document's page count, whatever the
/// items repeat; time, the items times the pages.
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
    /// <exception cref="ArgumentException">An item names a label no page shows.</exception>
    public static int[] Resolve(PdfPageSelectionItem[] items, IPdfDocument document, string who, string parameter, out int? repeated)
    {
        var count = document.Pages.Count;
        var pages = new List<int>();
        var named = new bool[count];
        var again = new bool[count];
        PdfPageLabels? labels = null;

        foreach (var item in items)
        {
            if (item.Target == PageSelectionTarget.Label)
            {
                labels ??= document.Pages.Labels;
            }

            if (Bounds(item, count, labels, who, parameter) is not var (first, last))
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
                    named[page] = again[page] = false;
                }
                else if (named[page])
                {
                    again[page] = true;
                }
                else
                {
                    named[page] = true;
                    pages.Add(page);
                }
            }

            if (item.Excluded)
            {
                _ = pages.RemoveAll(page => !named[page]);
            }
        }

        var at = pages.FindIndex(page => again[page]);
        repeated = at < 0 ? null : pages[at];
        return [.. pages];
    }

    /// <summary>Gives the first and the last page <paramref name="item"/> names, before its parity; null for an empty range.</summary>
    private static (int First, int Last)? Bounds(PdfPageSelectionItem item, int count, PdfPageLabels? labels, string who, string parameter)
    {
        switch (item.Target)
        {
            case PageSelectionTarget.Label:
                var first = Labeled(item.Name!, 0) ?? throw Unlabeled(item.Name!);
                return (first, item.LastName is { } name ? Labeled(name, first) ?? Labeled(name, 0) ?? throw Unlabeled(name) : first);

            case PageSelectionTarget.Range:
                var (start, end) = (Offset(item.First, count), Offset(item.Last, count));

                if (start < 0 || end > count || start > end)
                {
                    throw new ArgumentOutOfRangeException(
                        parameter,
                        Text($"{who} names the pages {item}, counted from 0, and the document has {count} {(count == 1 ? "page" : "pages")}."));
                }

                return start == end ? null : ((int)start, (int)end - 1);

            default:
                return (Page(item.First), Page(item.Last));
        }

        int Page(Index index)
        {
            var page = Offset(index, count);
            return page >= 0 && page < count
                ? (int)page
                : throw new ArgumentOutOfRangeException(
                    parameter,
                    count == 0 ? Text($"{who} names a page, {(PdfPageSelectionItem)index}, and the document has none.")
                    : index.IsFromEnd ? Text($"{who} names page {index.Value} from the end, and the document has {count} {(count == 1 ? "page" : "pages")}.")
                    : Text($"{who} names page {index.Value + 1L}, past the last page, {count}."));
        }

        int? Labeled(string escaped, int from)
        {
            var label = PageSelectionParser.Unescape(escaped);

            for (var page = from; page < count; page++)
            {
                if (labels!.Shows(page, label))
                {
                    return page;
                }
            }

            return null;
        }

        ArgumentException Unlabeled(string escaped) =>
            new(Text($"{who} names the label '{PageSelectionParser.Unescape(escaped)}', which no page of the document shows."), parameter);
    }

    // Index.GetOffset wraps where an index from the end is past the start.
    private static long Offset(Index index, int count) => index.IsFromEnd ? count - (long)index.Value : index.Value;

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
