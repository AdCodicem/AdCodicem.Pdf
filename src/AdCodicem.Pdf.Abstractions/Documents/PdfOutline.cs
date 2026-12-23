using System.Collections.ObjectModel;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A document's outline, the tree of bookmarks a viewer lists beside its pages (ISO 32000-1, 12.3.3). An immutable value, read
/// from a document by <see cref="IPdfDocument.Outline"/> or made of items a caller gives.
/// </summary>
/// <remarks>
/// <para>
/// An outline nests as deep as its file makes it: a caller that walks one read from a file it did not produce walks it from a
/// stack of its own, never by recursion.
/// </para>
/// <para>
/// Two outlines are equal where their items are, at every level.
/// </para>
/// </remarks>
public sealed record PdfOutline
{
    private readonly ReadOnlyCollection<PdfOutlineItem> _items;

    /// <summary>Initializes an outline of <paramref name="items"/>, each with the items below it.</summary>
    /// <param name="items">The items of the top level, in order; none for an empty outline.</param>
    /// <exception cref="ArgumentNullException"><paramref name="items"/> is null, or holds a null item.</exception>
    /// <exception cref="ArgumentException">The items, at every level, are more than <see cref="int.MaxValue"/>.</exception>
    public PdfOutline(IEnumerable<PdfOutlineItem> items)
    {
        _items = PdfOutlineItem.Copied(items, nameof(items));
        (Count, Depth) = PdfOutlineItem.Measure(_items, nameof(items));
    }

    /// <summary>Gets the outline that holds no item, a document without bookmarks'.</summary>
    public static PdfOutline Empty { get; } = new([]);

    /// <summary>Gets the items of the top level, in order.</summary>
    public IReadOnlyList<PdfOutlineItem> Items => _items;

    /// <summary>Gets how many items the outline holds, at every level.</summary>
    public int Count { get; }

    /// <summary>Gets how many levels the outline has: 0 for an empty one, 1 where no item has another below it.</summary>
    public int Depth { get; }

    /// <summary>Tells whether <paramref name="other"/> holds the same items, at every level.</summary>
    /// <param name="other">The outline to compare with.</param>
    /// <returns>Whether the two are equal.</returns>
    public bool Equals(PdfOutline? other) => other is not null && PdfOutlineItem.AreEqual(_items, other._items);

    /// <summary>Gives a hash of the top level's items, and of how many the outline holds.</summary>
    /// <returns>The hash.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(Count);

        foreach (var item in _items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }
}
