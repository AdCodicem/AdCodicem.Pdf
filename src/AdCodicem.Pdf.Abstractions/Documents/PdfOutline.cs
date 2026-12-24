using System.Buffers;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.Json;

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
/// An edit — <see cref="Add"/>, <see cref="Insert"/>, <see cref="Replace"/>, <see cref="Move"/>, <see cref="RemoveAt"/> —
/// gives another outline, and leaves this one as it is; an item has the same ones for the items below it.
/// <see cref="IPdfDocument.SetOutline"/> puts an outline in a document, and <see cref="PdfAssemblyOptions.Outline"/> gives one
/// to a document made of parts.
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

    /// <summary>The deepest outline <see cref="ToJson"/> indents: a book's has some six levels.</summary>
    private const int IndentedDepth = 16;

    /// <summary>
    /// How many items <see cref="ToJson"/> indents: an item's lines each cost their indentation, which has an outline a reader's
    /// default bound lets through hold more than a string can.
    /// </summary>
    private const int IndentedCount = 10_000;

    /// <summary>Gets the outline that holds no item, a document without bookmarks'.</summary>
    public static PdfOutline Empty { get; } = new([]);

    /// <summary>Gets the items of the top level, in order.</summary>
    public IReadOnlyList<PdfOutlineItem> Items => _items;

    /// <summary>Gets how many items the outline holds, at every level.</summary>
    public int Count { get; }

    /// <summary>Gets how many levels the outline has: 0 for an empty one, 1 where no item has another below it.</summary>
    public int Depth { get; }

    /// <summary>
    /// Gets a value indicating whether a limit of the reader stopped the reading of the document (<see cref="PdfReaderLimits.MaxOutlineLength"/>), the
    /// items past it left out: kept by an outline made from it.
    /// </summary>
    internal bool IsCut { get; init; }

    /// <summary>Gives the outline with <paramref name="item"/> after the top level.</summary>
    /// <remarks>Each edit copies the level: make an outline of many items from their list.</remarks>
    /// <param name="item">The item, with the items below it.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is null.</exception>
    /// <exception cref="ArgumentException">The items would be more than <see cref="int.MaxValue"/>.</exception>
    public PdfOutline Add(PdfOutlineItem item) => Insert(_items.Count, item);

    /// <summary>Gives the outline with <paramref name="item"/> among the top level, at <paramref name="index"/>.</summary>
    /// <param name="index">The item's place, counted from 0; their count to put it after them all.</param>
    /// <param name="item">The item, with the items below it.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or past their count.</exception>
    /// <exception cref="ArgumentException">The items would be more than <see cref="int.MaxValue"/>.</exception>
    public PdfOutline Insert(int index, PdfOutlineItem item) => With(PdfOutlineItem.Inserted(_items, index, item));

    /// <summary>Gives the outline with <paramref name="item"/> in place of the one at <paramref name="index"/> of the top level.</summary>
    /// <param name="index">The place of the item replaced, counted from 0.</param>
    /// <param name="item">The item, with the items below it: those below the one replaced go with it.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="item"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is that of no item.</exception>
    /// <exception cref="ArgumentException">The items would be more than <see cref="int.MaxValue"/>.</exception>
    public PdfOutline Replace(int index, PdfOutlineItem item) => With(PdfOutlineItem.Replaced(_items, index, item));

    /// <summary>Gives the outline with an item of the top level moved, the items below it with it.</summary>
    /// <param name="from">The item's place, counted from 0.</param>
    /// <param name="to">The place it is at once moved.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="from"/> or <paramref name="to"/> is the place of no item.</exception>
    public PdfOutline Move(int from, int to) => With(PdfOutlineItem.Moved(_items, from, to));

    /// <summary>Gives the outline without the item at <paramref name="index"/> of the top level, nor those below it.</summary>
    /// <param name="index">The item's place, counted from 0.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is that of no item.</exception>
    public PdfOutline RemoveAt(int index) => With(PdfOutlineItem.Without(_items, index));

    /// <summary>
    /// Writes the outline as one JSON object, as <c>outline-1.json</c> describes it: a page counted from 1, with its label where
    /// <paramref name="labels"/> has one, a member only where it says something. An action no other target says
    /// (<see cref="PdfOtherTarget"/>) is written as its type alone, and a destination that could not be read as <c>GoTo</c>, the
    /// action it equals. An item whose action holds more than where it leads, or leads to a place in another file that could not
    /// be read, says <c>partial</c>. An item that names an element of its document's logical structure says <c>structure</c>, not which. A label is
    /// cut to its first 128 characters.
    /// </summary>
    /// <param name="writer">Where to write; its options decide the layout, and how deep it lets the outline nest. It is flushed, not disposed.</param>
    /// <param name="labels">The labels of the document's pages (<see cref="IPdfPageCollection.Labels"/>), for a person to read: an import ignores them. None by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is null.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="writer"/> is where no value can start, or the outline nests deeper than its options let it.
    /// </exception>
    public void WriteJson(Utf8JsonWriter writer, PdfPageLabels? labels = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        OutlineJson.Write(this, writer, labels ?? PdfPageLabels.None);
        writer.Flush();
    }

    /// <summary>
    /// Gives the outline as JSON, as <see cref="WriteJson"/> writes it, indented by two spaces, each line ended by a line feed
    /// whatever the platform: the same outline gives the same text everywhere.
    /// </summary>
    /// <remarks>
    /// An outline of more than 16 levels, or of more than 10,000 items, is written on one line: what indents it would outweigh
    /// what it says. The text is held whole; of an outline read under a raised <see cref="PdfReaderLimits.MaxOutlineLength"/>, which may hold more than a
    /// string can, write the JSON with <see cref="WriteJson"/>.
    /// </remarks>
    /// <param name="labels">The labels of the document's pages, as <see cref="WriteJson"/> takes them. None by default.</param>
    /// <returns>The JSON text.</returns>
    public string ToJson(PdfPageLabels? labels = null)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var options = Validation.ValidationReportJson.Options with { MaxDepth = int.MaxValue, Indented = Depth <= IndentedDepth && Count <= IndentedCount };

        using (var writer = new Utf8JsonWriter(buffer, options))
        {
            WriteJson(writer, labels);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Reads an outline from JSON, as <see cref="WriteJson"/> writes it and <c>outline-1.json</c> describes it. A member the
    /// schema does not know is passed over. An action JSON names without holding it is left out, its item read without a
    /// target, which <paramref name="report"/> says (<see cref="PdfOperationCode.OutlineActionDropped"/>), as it says which items
    /// lost a part of their action (<see cref="PdfOperationCode.OutlineActionShortened"/>) and how many the structure element they
    /// named (<see cref="PdfOperationCode.OutlineStructureDropped"/>).
    /// </summary>
    /// <param name="utf8Json">The JSON, in UTF-8, with or without a byte order mark.</param>
    /// <param name="report">What the outline does not hold of the JSON; empty where it holds all of it.</param>
    /// <param name="options">The bounds to read within; <see cref="PdfOutlineJsonOptions.Default"/> by default.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="JsonException">
    /// The text is not JSON, or not an outline's — another version, an item without a title, a member of another type or given
    /// twice, an item that leads to two places —, or passes one of <paramref name="options"/>' bounds.
    /// </exception>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public static PdfOutline FromJson(ReadOnlySpan<byte> utf8Json, out PdfOperationReport report, PdfOutlineJsonOptions? options = null)
    {
        (var outline, report) = OutlineJson.Read(utf8Json, options ?? PdfOutlineJsonOptions.Default);
        return outline;
    }

    /// <summary>Reads an outline from JSON, within the bounds <paramref name="configure"/> sets.</summary>
    /// <param name="utf8Json">The JSON, in UTF-8, with or without a byte order mark.</param>
    /// <param name="report">What the outline does not hold of the JSON; empty where it holds all of it.</param>
    /// <param name="configure">Sets the bounds to change, from <see cref="PdfOutlineJsonOptions.Default"/>.</param>
    /// <returns>The outline.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="JsonException">As the overload that takes the options says.</exception>
    public static PdfOutline FromJson(ReadOnlySpan<byte> utf8Json, out PdfOperationReport report, Action<PdfOutlineJsonOptionsBuilder> configure) =>
        FromJson(utf8Json, out report, PdfOutlineJsonOptionsBuilder.Apply(PdfOutlineJsonOptions.Default, configure));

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

    /// <summary>
    /// Says what keeps the outline from being written in a document of <paramref name="pages"/> pages: an item that leads to
    /// none of them, or shows one in a rectangle that lacks a side; null for nothing.
    /// </summary>
    internal string? Fault(long pages)
    {
        var number = 0;
        var pending = new Stack<PdfOutlineItem>();
        Push(_items);

        while (pending.TryPop(out var item))
        {
            number++;
            PdfDestination? shown = item.Target switch
            {
                PdfPageTarget page => page.Destination,
                PdfRemoteTarget { Destination.Value: PdfDestination page } => page,
                PdfEmbeddedTarget { Destination.Value: PdfDestination page } => page,
                PdfRemoteTarget or PdfEmbeddedTarget or PdfNamedDestinationTarget or PdfUriTarget or PdfOtherTarget or null => null,
            };

            if (item.Target is PdfPageTarget && shown!.Page.Value >= pages)
            {
                return string.Create(CultureInfo.InvariantCulture, $"Item {number} of the outline, counted from 1 in its order, leads to page {shown.Page.Value}, counted from 0, of a document of {pages} page(s): give a page the document has.");
            }

            if (shown is { Fit: var fit, Left: var left, Bottom: var bottom, Right: var right, Top: var top } && fit == PdfDestinationFit.FitR
                && (left is null || bottom is null || right is null || top is null))
            {
                return string.Create(CultureInfo.InvariantCulture, $"Item {number} of the outline, counted from 1 in its order, shows a FitR that lacks one of Left, Bottom, Right and Top: the rectangle needs its four.");
            }

            Push(item.Children);
        }

        return null;

        void Push(IReadOnlyList<PdfOutlineItem> items)
        {
            for (var at = items.Count - 1; at >= 0; at--)
            {
                pending.Push(items[at]);
            }
        }
    }

    private PdfOutline With(List<PdfOutlineItem> items) => new(items) { IsCut = IsCut };
}
