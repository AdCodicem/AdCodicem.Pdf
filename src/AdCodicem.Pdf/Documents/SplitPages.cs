using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace AdCodicem.Pdf.Documents;

/// <summary>The pages of one part a strategy found, counted from 0, in order, and the part's title.</summary>
/// <param name="Pages">The pages.</param>
/// <param name="Title">The title.</param>
internal readonly record struct SplitPages(int[] Pages, string Title)
{
    /// <summary>
    /// Gets the items of the document's outline that are the part's own, each with those below it; null where no bookmark cut
    /// the document, or a repeated page started the part, which then carries the items that lead to its pages.
    /// </summary>
    public IReadOnlyList<PdfOutlineItem>? Outline { get; init; }

    /// <summary>
    /// Gets how far the part's pages leave unused resources behind, as when the part was measured; null where it was not
    /// measured: the write then finds how far to go.
    /// </summary>
    public PruneExtent? PruneUntil { get; init; }

    /// <summary>The most characters of a page's label a title takes: a label may be as long as the reader's limit.</summary>
    private const int MaxLabel = 100;

    /// <summary>
    /// The most characters of a bookmark's title the parts repeated pages start take, more than a file's name holds: a title may
    /// be megabytes long, and a page be listed again as often as the file has objects, so that the two would multiply.
    /// </summary>
    private const int MaxAgain = 200;

    /// <summary>The most runs of pages a title lists.</summary>
    private const int MaxRuns = 8;

    /// <summary>Gives the pages from <paramref name="start"/> up to <paramref name="end"/>, excluded, titled by their numbers.</summary>
    public static SplitPages Numbered(int start, int end) =>
        Titled(start, end, end - start == 1 ? Text($"Page {start + 1}") : Text($"Pages {start + 1}-{end}"));

    /// <summary>Gives the pages from <paramref name="start"/> up to <paramref name="end"/>, excluded, titled <paramref name="title"/>.</summary>
    public static SplitPages Titled(int start, int end, string title) => new(Run(start, end), title);

    /// <summary>
    /// Gives <paramref name="pages"/> titled by their numbers, a run of pages that follow one another as its first and its last:
    /// <c>Pages 1-3,86</c>; the first runs alone where there are many.
    /// </summary>
    public static SplitPages Listed(int[] pages)
    {
        var title = new StringBuilder(pages.Length == 1 ? "Page " : "Pages ");
        var runs = 0;

        for (var i = 0; i < pages.Length; i++)
        {
            if (runs++ == MaxRuns)
            {
                _ = title.Append('…');
                break;
            }

            var first = i;

            while (i + 1 < pages.Length && pages[i + 1] == pages[i] + 1)
            {
                i++;
            }

            _ = title.Append(CultureInfo.InvariantCulture, $"{pages[first] + 1}");

            if (i > first)
            {
                _ = title.Append(CultureInfo.InvariantCulture, $"-{pages[i] + 1}");
            }

            if (i + 1 < pages.Length)
            {
                _ = title.Append(',');
            }
        }

        return new SplitPages(pages, title.ToString());
    }

    /// <summary>
    /// Gives the pages from <paramref name="start"/> up to <paramref name="end"/>, excluded, titled by their labels; by their
    /// numbers where one of the two labels a title takes is empty.
    /// </summary>
    public static SplitPages Labeled(int start, int end, PdfPageLabels labels)
    {
        var first = Label(labels, start);
        var last = Label(labels, end - 1);
        return first.Length == 0 || last.Length == 0
            ? Numbered(start, end)
            : new SplitPages(Run(start, end), end - start == 1 ? $"Page {first}" : $"Pages {first}-{last}");
    }

    /// <summary>Gives the label of page <paramref name="page"/>, cut where it is long.</summary>
    public static string Label(PdfPageLabels labels, int page)
    {
        return Cut(labels.GetLabel((PdfPageIndex)page), MaxLabel);
    }

    /// <summary>Gives the title of a part that goes on with one titled <paramref name="title"/>, cut where it is long.</summary>
    public static string Again(string title) => Cut(title.TrimStart(), MaxAgain);

    /// <summary>Gives the first <paramref name="most"/> characters of <paramref name="text"/> at most, no surrogate pair cut in two.</summary>
    private static string Cut(string text, int most) =>
        text.Length <= most ? text : text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)];

    private static int[] Run(int start, int end)
    {
        var pages = new int[end - start];

        for (var i = 0; i < pages.Length; i++)
        {
            pages[i] = start + i;
        }

        return pages;
    }

    private static string Text(DefaultInterpolatedStringHandler text) => string.Create(CultureInfo.InvariantCulture, ref text);
}
