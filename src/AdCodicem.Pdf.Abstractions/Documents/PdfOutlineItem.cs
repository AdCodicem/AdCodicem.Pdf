using System.Collections.ObjectModel;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An item of a document's outline, what a viewer lists as a bookmark (ISO 32000-1, 12.3.3): its title, where it leads, how it
/// is shown, and the items below it. Immutable: <c>with</c> gives another item.
/// </summary>
/// <remarks>
/// Two items are equal where their titles, their targets, their looks and all the items below them are.
/// </remarks>
public sealed record PdfOutlineItem
{
    // Fields rather than each property's own: the library's items, whose texts it decoded, are made without the checks.
    private readonly string _title;
    private readonly ReadOnlyCollection<PdfOutlineItem> _children = ReadOnlyCollection<PdfOutlineItem>.Empty;

    /// <summary>Initializes an item.</summary>
    /// <param name="title">The item's title.</param>
    /// <param name="target">Where the item leads; nowhere by default, as an item that only groups others does.</param>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="title"/> holds a lone surrogate, which no text string encodes.</exception>
    public PdfOutlineItem(string title, PdfOutlineTarget? target = null)
    {
        _title = Checked(title, nameof(title));
        Target = target;
    }

    /// <summary>
    /// Initializes an item of a document's outline, its title decoded by the library, which holds no lone surrogate: it is not
    /// read again, so that items sharing a long one cost no more than one.
    /// </summary>
    internal PdfOutlineItem(string title, PdfOutlineItem[] children)
    {
        _title = title;
        _children = children.Length == 0 ? ReadOnlyCollection<PdfOutlineItem>.Empty : Array.AsReadOnly(children);
        (Count, Depth) = Measure(_children, nameof(children));
    }

    /// <summary>Gets the item's title; empty where a document's item gives none.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value holds a lone surrogate, which no text string encodes.</exception>
    public string Title
    {
        get => _title;
        init => _title = Checked(value, nameof(Title));
    }

    /// <summary>
    /// Gets where the item leads; null for nowhere: an item that only groups others, or, in a document read, one whose
    /// destination is none ISO 32000 defines or lands on no page of the document.
    /// </summary>
    public PdfOutlineTarget? Target { get; init; }

    /// <summary>Gets a value indicating whether a viewer shows the items below this one as it opens the document; false by default.</summary>
    public bool IsOpen { get; init; }

    /// <summary>Gets the color the title is shown in; null for the viewer's own, black in most.</summary>
    public PdfRgbColor? Color { get; init; }

    /// <summary>Gets a value indicating whether the title is shown in bold.</summary>
    public bool IsBold { get; init; }

    /// <summary>Gets a value indicating whether the title is shown in italic.</summary>
    public bool IsItalic { get; init; }

    /// <summary>Gets the items below this one, in order; empty by default. The list given is copied.</summary>
    /// <exception cref="ArgumentNullException">The value is null, or holds a null item.</exception>
    /// <exception cref="ArgumentException">The items below it, at every level, are more than <see cref="int.MaxValue"/>.</exception>
    public IReadOnlyList<PdfOutlineItem> Children
    {
        get => _children;
        init
        {
            _children = Copied(value, nameof(Children));
            (Count, Depth) = Measure(_children, nameof(Children));
        }
    }

    /// <summary>Gets where the item was read, kept by one made from it; null for one a caller made. It takes no part in equality.</summary>
    internal PdfOutlineOrigin? Origin { get; init; }

    /// <summary>Gets how many items are below this one, at every level.</summary>
    internal int Count { get; private init; }

    /// <summary>Gets how many levels of items are below this one.</summary>
    internal int Depth { get; private init; }

    /// <summary>Gives this item with <paramref name="item"/> after those right below it.</summary>
    /// <param name="item">The item, with the items below it.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is null.</exception>
    /// <exception cref="ArgumentException">The items would be more than <see cref="int.MaxValue"/>.</exception>
    public PdfOutlineItem Add(PdfOutlineItem item) => Insert(_children.Count, item);

    /// <summary>Gives this item with <paramref name="item"/> among those right below it, at <paramref name="index"/>.</summary>
    /// <param name="index">The item's place, counted from 0; their count to put it after them all.</param>
    /// <param name="item">The item, with the items below it.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or past their count.</exception>
    /// <exception cref="ArgumentException">The items would be more than <see cref="int.MaxValue"/>.</exception>
    public PdfOutlineItem Insert(int index, PdfOutlineItem item) => With(Inserted(_children, index, item));

    /// <summary>Gives this item with <paramref name="item"/> in place of the one at <paramref name="index"/> of those right below it.</summary>
    /// <param name="index">The place of the item replaced, counted from 0.</param>
    /// <param name="item">The item, with the items below it: those below the one replaced go with it.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is that of no item.</exception>
    /// <exception cref="ArgumentException">The items would be more than <see cref="int.MaxValue"/>.</exception>
    public PdfOutlineItem Replace(int index, PdfOutlineItem item) => With(Replaced(_children, index, item));

    /// <summary>Gives this item with an item of those right below it moved, the items below it with it.</summary>
    /// <param name="from">The item's place, counted from 0.</param>
    /// <param name="to">The place it is at once moved.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="from"/> or <paramref name="to"/> is the place of no item.</exception>
    public PdfOutlineItem Move(int from, int to) => With(Moved(_children, from, to));

    /// <summary>Gives this item without the item at <paramref name="index"/> of those right below it, nor those below it.</summary>
    /// <param name="index">The item's place, counted from 0.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is that of no item.</exception>
    public PdfOutlineItem RemoveAt(int index) => With(Without(_children, index));

    /// <summary>Tells whether <paramref name="other"/> is an item like this one, and so is every item below it.</summary>
    /// <param name="other">The item to compare with.</param>
    /// <returns>Whether the two are equal.</returns>
    public bool Equals(PdfOutlineItem? other) => other is not null && AreEqual([this], [other]);

    /// <summary>Gives a hash of the item's own values, and of how many items are below it.</summary>
    /// <returns>The hash.</returns>
    public override int GetHashCode() => HashCode.Combine(_title, Target, IsOpen, Color, IsBold, IsItalic, _children.Count, Count);

    /// <summary>
    /// Tells whether two lists of items are equal, the items below them included: compared from a stack of their own, since an
    /// outline nests as deep as its file makes it.
    /// </summary>
    internal static bool AreEqual(IReadOnlyList<PdfOutlineItem> left, IReadOnlyList<PdfOutlineItem> right)
    {
        var pending = new Stack<(IReadOnlyList<PdfOutlineItem> Left, IReadOnlyList<PdfOutlineItem> Right)>();
        pending.Push((left, right));

        while (pending.TryPop(out var pair))
        {
            if (ReferenceEquals(pair.Left, pair.Right))
            {
                continue;
            }

            if (pair.Left.Count != pair.Right.Count)
            {
                return false;
            }

            for (var at = 0; at < pair.Left.Count; at++)
            {
                var (one, two) = (pair.Left[at], pair.Right[at]);

                if (one._title != two._title || one.Target != two.Target || one.IsOpen != two.IsOpen || one.Color != two.Color
                    || one.IsBold != two.IsBold || one.IsItalic != two.IsItalic || one.Count != two.Count)
                {
                    return false;
                }

                pending.Push((one._children, two._children));
            }
        }

        return true;
    }

    /// <summary>Copies the items a caller gives, refusing a null one.</summary>
    internal static ReadOnlyCollection<PdfOutlineItem> Copied(IEnumerable<PdfOutlineItem> items, string name)
    {
        ArgumentNullException.ThrowIfNull(items, name);
        PdfOutlineItem[] copied = [.. items];

        foreach (var item in copied)
        {
            ArgumentNullException.ThrowIfNull(item, name);
        }

        return copied.Length == 0 ? ReadOnlyCollection<PdfOutlineItem>.Empty : Array.AsReadOnly(copied);
    }

    /// <summary>
    /// Gives how many items <paramref name="items"/> are, with those below them, and how many levels they fill, each item
    /// having counted its own when it was made.
    /// </summary>
    internal static (int Count, int Depth) Measure(ReadOnlyCollection<PdfOutlineItem> items, string name)
    {
        long count = items.Count;
        var depth = 0;

        foreach (var item in items)
        {
            count += item.Count;
            depth = Math.Max(depth, item.Depth + 1);
        }

        return count <= int.MaxValue
            ? ((int)count, depth)
            : throw new ArgumentException("The items, with those below them, are more than an outline counts.", name);
    }

    /// <summary>Gives <paramref name="items"/> with <paramref name="item"/> at <paramref name="index"/>.</summary>
    internal static List<PdfOutlineItem> Inserted(ReadOnlyCollection<PdfOutlineItem> items, int index, PdfOutlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, items.Count);
        List<PdfOutlineItem> edited = [.. items];
        edited.Insert(index, item);
        return edited;
    }

    /// <summary>Gives <paramref name="items"/> with <paramref name="item"/> in place of the one at <paramref name="index"/>.</summary>
    internal static List<PdfOutlineItem> Replaced(ReadOnlyCollection<PdfOutlineItem> items, int index, PdfOutlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ThrowIfNone(items, index, nameof(index));
        List<PdfOutlineItem> edited = [.. items];
        edited[index] = item;
        return edited;
    }

    /// <summary>Gives <paramref name="items"/> with the one at <paramref name="from"/> at <paramref name="to"/>.</summary>
    internal static List<PdfOutlineItem> Moved(ReadOnlyCollection<PdfOutlineItem> items, int from, int to)
    {
        ThrowIfNone(items, from, nameof(from));
        ThrowIfNone(items, to, nameof(to));
        List<PdfOutlineItem> edited = [.. items];
        edited.RemoveAt(from);
        edited.Insert(to, items[from]);
        return edited;
    }

    /// <summary>Gives <paramref name="items"/> without the one at <paramref name="index"/>.</summary>
    internal static List<PdfOutlineItem> Without(ReadOnlyCollection<PdfOutlineItem> items, int index)
    {
        ThrowIfNone(items, index, nameof(index));
        List<PdfOutlineItem> edited = [.. items];
        edited.RemoveAt(index);
        return edited;
    }

    private static void ThrowIfNone(ReadOnlyCollection<PdfOutlineItem> items, int index, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, items.Count, name);
    }

    private PdfOutlineItem With(List<PdfOutlineItem> children) => this with { Children = children };

    private static string Checked(string title, string name)
    {
        ArgumentNullException.ThrowIfNull(title, name);
        PdfOutlineTarget.ThrowIfLoneSurrogate(title, name);
        return title;
    }
}
