using System.Globalization;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>Reports the marks whose drawing a save scaled down to fit their pages (<see cref="PdfOperationCode.MarkScaledDown"/>), in one entry each.</summary>
/// <param name="entries">Receives the entries.</param>
internal sealed class ScaledMarks(List<PdfOperationEntry> entries)
{
    /// <summary>From what scale a drawing is as large as asked: what computing its place loses, or a page a hair smaller, is no news.</summary>
    private const double Whole = 0.999;

    private readonly List<PdfOperationEntry> _entries = entries;

    /// <summary>What was met of each mark, by the mark itself, not by what it holds, which each page would compare.</summary>
    private readonly Dictionary<PdfMark, Met> _met = new(ReferenceEqualityComparer.Instance);

    /// <summary>Takes note that the drawing of <paramref name="mark"/> is scaled by <paramref name="scale"/> on the page at <paramref name="index"/>.</summary>
    public void Look(PdfMark mark, PdfPageIndex index, double scale)
    {
        if (scale > Whole)
        {
            return;
        }

        // A save writes the pages in an order of its own.
        _met[mark] = _met.TryGetValue(mark, out var met)
            ? new Met(Math.Min(met.First, index.Value), met.Pages + 1, Math.Min(met.Scale, scale))
            : new Met(index.Value, 1, scale);
    }

    /// <summary>Adds the entries, once the last page is written.</summary>
    public void Finish()
    {
        foreach (var (first, pages, scale) in _met.Values)
        {
            _entries.Add(new PdfOperationEntry(
                PdfOperationCode.MarkScaledDown,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"A mark was larger than its room on {CountText.Pages(pages)}, the first at index {first}: it was scaled down, its drawing with it, to {scale:0.##%} of the size asked at the smallest. A code in it may be too small to scan."),
                (PdfPageIndex)first));
        }
    }

    /// <summary>What was met of a mark.</summary>
    /// <param name="First">The index of the first page where its drawing is scaled down.</param>
    /// <param name="Pages">How many there are.</param>
    /// <param name="Scale">The smallest scale among them.</param>
    private readonly record struct Met(int First, int Pages, double Scale);
}
