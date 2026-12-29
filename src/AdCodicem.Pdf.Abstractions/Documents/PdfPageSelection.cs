using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Which pages of a document an operation takes, and in which order: parsed from a text, <c>1-3,6,z</c>, or written as a
/// collection expression, <c>[0..3, 5, ^1]</c>. Immutable, and compared by its items.
/// </summary>
/// <remarks>
/// <para>
/// <b>In C#</b>, an item is an index or a range with C#'s own meaning — pages counted from 0, a range's end excluded,
/// <c>^1</c> the last page —, a <see cref="PdfPageIndex"/>, or a <see cref="PdfPageRange"/>, whose last page is included.
/// </para>
/// <para>
/// <b>In text</b>, pages count from 1, <c>z</c> is the last page and <c>r2</c> the second from the end; the items are
/// separated by commas:
/// </para>
/// <list type="bullet">
/// <item><description><c>7</c>, <c>1-3</c>, <c>5-z</c>: a page or a run of pages, its last included, backward where the last
/// comes before the first — <c>z-1</c> reverses the document;</description></item>
/// <item><description><c>label:iv</c>, <c>label:iv..xii</c>: the first page that shows a label
/// (<see cref="IPdfPageCollection.Labels"/>), or the run from it to the next page that shows the second label — to the
/// first page that shows it, backward, where none follows;</description></item>
/// <item><description><c>outline:Annexes/Exhibit 3</c>: the pages of a bookmark (<see cref="IPdfDocument.Outline"/>), named by
/// the titles that lead to it, from its page to the page before the next one a bookmark of its level leads to;</description></item>
/// <item><description><c>:odd</c> and <c>:even</c> after an item keep its pages of odd or even number, counted from 1 in the
/// document;</description></item>
/// <item><description><c>!</c> before an item takes its pages out of those the items before it named.</description></item>
/// </list>
/// <para>
/// In a label or a title, a backslash gives the character after it as it is: a comma, a <c>..</c> in a label, a <c>/</c> in
/// a title, or the colon of a final <c>:odd</c>.
/// </para>
/// </remarks>
[CollectionBuilder(typeof(PdfPageSelection), nameof(Create))]
public sealed class PdfPageSelection : IEquatable<PdfPageSelection>
{
    /// <summary>The longest text read: a selection of every page of a document of ten thousand, one by one, takes less.</summary>
    internal const int MaxTextLength = 65_536;

    /// <summary>The most items a text holds.</summary>
    internal const int MaxItems = 10_000;

    private readonly PdfPageSelectionItem[] _items;

    private PdfPageSelection(PdfPageSelectionItem[] items)
    {
        _items = items;
        Items = Array.AsReadOnly(items);
    }

    /// <summary>Gets the selection of every page of a document, in order, whatever their number: <c>[0..]</c>.</summary>
    public static PdfPageSelection EveryPage { get; } = Create(Range.All);

    /// <summary>Gets the items, in order.</summary>
    public ReadOnlyCollection<PdfPageSelectionItem> Items { get; }

    /// <summary>Gives the selection of <paramref name="items"/>: what a collection expression calls.</summary>
    /// <param name="items">The items, in order; none for a selection that names no page.</param>
    /// <returns>The selection.</returns>
    public static PdfPageSelection Create(params ReadOnlySpan<PdfPageSelectionItem> items) => new(items.ToArray());

    /// <summary>Reads the selection <paramref name="text"/> writes.</summary>
    /// <param name="text">The text, such as <c>1-3,6,z</c>.</param>
    /// <returns>The selection, of one item at least.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="PdfPageSelectionException">The text is no selection: the exception says why, and where.</exception>
    public static PdfPageSelection Parse(string text) =>
        TryParse(text, out var selection, out var error) ? selection : throw new PdfPageSelectionException(error);

    /// <summary>Reads the selection <paramref name="text"/> writes, where it is one.</summary>
    /// <param name="text">The text, such as <c>1-3,6,z</c>.</param>
    /// <param name="selection">The selection, of one item at least; null where the text is none.</param>
    /// <returns>Whether the text is a selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static bool TryParse(string text, [NotNullWhen(true)] out PdfPageSelection? selection) => TryParse(text, out selection, out _);

    /// <summary>Reads the selection <paramref name="text"/> writes, where it is one, or says why it is not.</summary>
    /// <param name="text">The text, such as <c>1-3,6,z</c>.</param>
    /// <param name="selection">The selection, of one item at least; null where the text is none.</param>
    /// <param name="error">Why the text is no selection, and where; null where it is one.</param>
    /// <returns>Whether the text is a selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public static bool TryParse(string text, [NotNullWhen(true)] out PdfPageSelection? selection, [NotNullWhen(false)] out PdfPageSelectionError? error)
    {
        ArgumentNullException.ThrowIfNull(text);
        selection = PageSelectionParser.TryParse(text, out var items, out error) ? new PdfPageSelection(items) : null;
        return selection is not null;
    }

    /// <summary>Gives the pages the selection names in <paramref name="document"/>, in the order it names them.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The pages, each once, where it is first named: at most the document's.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An item names a page the document does not have.</exception>
    /// <exception cref="ArgumentException">An item names a label no page shows, or a bookmark the outline lacks or that leads to no page.</exception>
    public IReadOnlyList<PdfPageIndex> Resolve(IPdfDocument document) => Resolve(document, out _);

    /// <summary>
    /// Gives the pages the selection names in <paramref name="document"/>, in the order it names them, and whether it names one
    /// twice, which an operation that places pages refuses.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="repeated">The first of the pages given that is named again, or null where none is.</param>
    /// <returns>The pages, each once, where it is first named: at most the document's.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An item names a page the document does not have.</exception>
    /// <exception cref="ArgumentException">An item names a label no page shows, or a bookmark the outline lacks or that leads to no page.</exception>
    public IReadOnlyList<PdfPageIndex> Resolve(IPdfDocument document, out PdfPageIndex? repeated)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pages = PageSelectionResolver.Resolve(_items, document, "The selection", nameof(document), out var again);
        repeated = PdfPageIndex.From(again);
        return Array.AsReadOnly(Array.ConvertAll(pages, PdfPageIndex.Create));
    }

    /// <summary>Gives the pages as <see cref="Resolve(IPdfDocument, out PdfPageIndex?)"/> does, for an operation that names itself in its refusals.</summary>
    /// <param name="document">The document.</param>
    /// <param name="who">What names the pages, as a refusal's sentence begins.</param>
    /// <param name="parameter">The parameter a refusal names.</param>
    /// <param name="repeated">The first of the pages given that is named again, or null.</param>
    internal int[] Resolve(IPdfDocument document, string who, string parameter, out int? repeated) =>
        PageSelectionResolver.Resolve(_items, document, who, parameter, out repeated);

    /// <summary>Gives the items one after the other: what a spread, <c>[.. selection, 5]</c>, calls.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<PdfPageSelectionItem> GetEnumerator() => Items.GetEnumerator();

    /// <inheritdoc/>
    public bool Equals(PdfPageSelection? other) => other is not null && _items.AsSpan().SequenceEqual(other._items);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as PdfPageSelection);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);

        foreach (var item in _items)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gives the items as <see cref="PdfPageSelectionItem.ToString"/> writes them, separated by commas: a parsed selection's own text, numbers normalized.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => string.Join(',', _items);
}
