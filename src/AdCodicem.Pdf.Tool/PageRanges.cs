using System.Globalization;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// The pages a verb acts on, as the command line writes them: page numbers counted from 1, <c>z</c> for the last page,
/// <c>a-b</c> for every page from <c>a</c> to <c>b</c> — backward when <c>b</c> comes before <c>a</c> —, the items
/// separated by commas, as in <c>1-3,7,z</c>. M07 brings the full selection grammar.
/// </summary>
internal sealed class PageRanges
{
    // A bound of 0 stands for z, the last page: a page number is never 0.
    private const int Last = 0;

    private readonly (int First, int Final)[] _items;

    private PageRanges(string text, (int First, int Final)[] items)
    {
        Text = text;
        _items = items;
    }

    /// <summary>The ranges as the command line wrote them.</summary>
    public string Text { get; }

    /// <summary>Reads <paramref name="text"/>.</summary>
    /// <exception cref="ToolUsageException">The text is not a list of page numbers and ranges.</exception>
    public static PageRanges Parse(string text)
    {
        var items = new List<(int, int)>();

        foreach (var range in text.AsSpan().Split(','))
        {
            var item = text.AsSpan(range);
            var dash = item.IndexOf('-');
            var first = Bound(text, dash < 0 ? item : item[..dash]);
            var final = dash < 0 ? first : Bound(text, item[(dash + 1)..]);
            items.Add((first, final));
        }

        return new PageRanges(text, [.. items]);
    }

    /// <summary>
    /// The pages the ranges name, as indexes counted from 0, in the order written, each once: a page named again is skipped,
    /// or refused when <paramref name="refuseRepeats"/> is set, where its place in the order would be ambiguous. A page number goes up to
    /// <paramref name="count"/>, the document's, or one past it when <paramref name="pastLast"/> is set — the place after
    /// the last page, where a blank page is added —; <c>z</c> is page <paramref name="count"/> all the same.
    /// </summary>
    /// <exception cref="ToolUsageException">
    /// A page number is past the last one allowed, the document has no page for <c>z</c>, or a page is named twice where
    /// <paramref name="refuseRepeats"/> is set.
    /// </exception>
    public IReadOnlyList<int> Resolve(int count, bool pastLast = false, bool refuseRepeats = false)
    {
        var highest = pastLast ? count + 1 : count;
        var pages = new List<int>();
        var named = new bool[highest];

        foreach (var (first, final) in _items)
        {
            var from = Index(first, count, highest);
            var to = Index(final, count, highest);
            var step = to >= from ? 1 : -1;

            for (var index = from; ; index += step)
            {
                if (!named[index])
                {
                    named[index] = true;
                    pages.Add(index);
                }
                else if (refuseRepeats)
                {
                    throw new ToolUsageException($"Invalid pages '{Text.Printable()}': page {index + 1} is named twice.");
                }

                if (index == to)
                {
                    break;
                }
            }
        }

        return pages;
    }

    private static int Bound(string text, ReadOnlySpan<char> bound)
    {
        if (bound is "z")
        {
            return Last;
        }

        if (bound.Length == 0 || bound[0] is < '0' or > '9'
            || !int.TryParse(bound, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number == 0)
        {
            throw new ToolUsageException($"Invalid pages '{text.Printable()}': write page numbers from 1, z for the last page, a-b for a range, commas between them, as in 1-3,7,z.");
        }

        return number;
    }

    private int Index(int bound, int count, int highest)
    {
        if (bound == Last)
        {
            return count > 0 ? count - 1 : throw new ToolUsageException($"Invalid pages '{Text.Printable()}': the document has no page.");
        }

        if (bound > highest)
        {
            throw new ToolUsageException(highest == count
                ? $"Invalid pages '{Text.Printable()}': page {bound} is past the last page, {count}."
                : $"Invalid pages '{Text.Printable()}': page {bound} is past {highest}, the place after the last page.");
        }

        return bound - 1;
    }
}
