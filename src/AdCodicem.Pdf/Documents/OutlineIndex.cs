using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The outline of a document split, walked once for all its parts (<see cref="DocumentReads.Outline"/>): which item is where, and
/// the page each leads to, so that a part reads its own items again and no other.
/// </summary>
/// <remarks>
/// It holds numbers alone, an item's object and its parent: as many as the walk enters, each an object of its own, whose number
/// <see cref="PdfReaderLimits.MaxIndexEntries"/> bounds.
/// </remarks>
/// <param name="pages">The items each part keeps for the page they lead to; the first entry is the outline's root.</param>
/// <param name="items">The items, in the order of the walk: an item before those below it, and these before its next; the first is the root.</param>
/// <param name="met">The first entries the walk reported of what is no item.</param>
/// <param name="unlisted">How many more it reported.</param>
internal sealed class OutlineIndex(PageEntries pages, OutlineIndex.Item[] items, PdfOperationEntry[] met, int unlisted)
{
    /// <summary>Gets the items; the first is the outline's root.</summary>
    public Item[] Items { get; } = items;

    /// <summary>Gets the first entries the walk reported of what is no item.</summary>
    public PdfOperationEntry[] Met { get; } = met;

    /// <summary>Gets how many more entries than <see cref="Met"/> the walk reported.</summary>
    public int Unlisted { get; } = unlisted;

    /// <summary>
    /// Gives the items a part whose pages are <paramref name="held"/> keeps, in the order of the walk: those that lead to them,
    /// or to no page, and the items above each.
    /// </summary>
    public List<int> Of(IEnumerable<PdfObjectId> held)
    {
        var kept = pages.Of(held);
        var known = new HashSet<int>(kept, SeededComparer.Instance) { 0 };

        for (var at = 0; at < kept.Count; at++)
        {
            if (known.Add(Items[kept[at]].Parent))
            {
                kept.Add(Items[kept[at]].Parent);
            }
        }

        kept.Sort();
        return kept;
    }

    /// <summary>An item of the outline.</summary>
    /// <param name="Source">The object that holds it.</param>
    /// <param name="Parent">The place of the item above it; 0, the root, for one at the top.</param>
    /// <param name="Open">Whether the items below it show.</param>
    /// <param name="HasDestination">Whether it leads somewhere of its own.</param>
    internal readonly record struct Item(PdfObjectId Source, int Parent, bool Open, bool HasDestination);
}
