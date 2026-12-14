using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads a document's page labels from its catalog's <c>/PageLabels</c> number tree (M06, slice 5), as
/// <see cref="IPdfPageCollection.Labels"/> says.
/// </summary>
/// <remarks>
/// The tree's keys within the pages are kept, the last value met for a key winning: at most one per page, however many the
/// tree holds. Each range's longest label is weighed against <see cref="PdfReaderLimits.MaxPageLabelLength"/>, the first
/// that passes it reported; not for an edit, which carries ranges and makes no label's text.
/// </remarks>
internal static class PageLabelReader
{
    /// <summary>The catalog's key.</summary>
    public static readonly PdfName PageLabels = PdfName.Get("PageLabels");

    /// <summary>Reads the labels of <paramref name="document"/>'s first <paramref name="pages"/> pages.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">How many pages the document has.</param>
    /// <param name="weigh">Whether the labels are weighed against the guard: not for an edit.</param>
    /// <returns>The labels: <see cref="PdfPageLabels.None"/> where no key of the tree falls within the pages.</returns>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A label passes the guard, and the document asked to throw.</exception>
    public static PdfPageLabels Read(PdfDocument document, int pages, bool weigh = true)
    {
        if (pages == 0 || document.Catalog?.GetRaw(PageLabels) is not { } root)
        {
            return PdfPageLabels.None;
        }

        var collector = new Collector(new Dictionary<int, PdfObject>(SeededComparer.Instance), pages);
        NumberTree.Read(root, ref collector);

        if (collector.Values.Count == 0)
        {
            return PdfPageLabels.None;
        }

        var keys = new int[collector.Values.Count];
        collector.Values.Keys.CopyTo(keys, 0);
        Array.Sort(keys);
        var ranges = new PdfPageLabelRange[keys.Length];

        for (var at = 0; at < keys.Length; at++)
        {
            ranges[at] = Range(keys[at], collector.Values[keys[at]]);
        }

        var guard = document.Reader.Guard;
        var bound = guard.Bound(PdfLimit.PageLabelLength);

        for (var at = 0; weigh && at < ranges.Length; at++)
        {
            var last = (at + 1 < ranges.Length ? (int)ranges[at + 1].StartIndex : pages) - 1;
            var length = PdfPageLabels.Longest(PdfPageLabels.Start(ranges[at]), last - (int)ranges[at].StartIndex + 1);

            if (length > bound)
            {
                guard.Reach(
                    PdfLimit.PageLabelLength,
                    null,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The page labels' range at page {(int)ranges[at].StartIndex} gives a label of {length} characters, past the {bound} a label is given: each label past it is cut there."),
                    -1);
                break;
            }
        }

        return new PdfPageLabels(ranges, bound);
    }

    /// <summary>Gives the range that the tree's value <paramref name="value"/> at page <paramref name="start"/> starts.</summary>
    private static PdfPageLabelRange Range(int start, PdfObject value)
    {
        if (value.AsDictionary() is not { } label)
        {
            return new PdfPageLabelRange((PdfPageIndex)start, PdfPageLabelStyle.None);
        }

        var style = PageLabelBuilder.StyleOf(label.GetRaw(PageLabelBuilder.S).AsName());
        var prefix = label.GetRaw(PageLabelBuilder.P).AsString()?.ToText();
        var first = label.GetRaw(PageLabelBuilder.St).AsInteger() is { } number && number >= 1 ? number : 1;
        return new PdfPageLabelRange((PdfPageIndex)start, style, prefix, first);
    }

    /// <summary>Keeps the tree's values at keys within the pages, the last met for a key.</summary>
    private readonly struct Collector(Dictionary<int, PdfObject> values, int pages) : NumberTree.IVisitor
    {
        public Dictionary<int, PdfObject> Values => values;

        public bool Visit(long key, PdfObject value)
        {
            if (key >= 0 && key < pages)
            {
                values[(int)key] = value;
            }

            return true;
        }
    }
}
