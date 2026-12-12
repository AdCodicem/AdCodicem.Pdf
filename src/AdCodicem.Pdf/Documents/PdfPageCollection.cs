using System.Collections;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The pages of a document (<see cref="PdfDocument.Pages"/>), in the order its page tree lists them.
/// </summary>
/// <remarks>
/// The page tree is walked when the collection is first read, and again once the document has changed since: the list
/// keeps a few bytes a page, and the page itself (<see cref="PdfPage"/>) is read when asked for, what it inherits taken
/// from the nodes its path from the root went through.
/// </remarks>
public sealed class PdfPageCollection : IReadOnlyList<PdfPage>
{
    private readonly PdfDocument _document;
    private PageList? _list;
    private int _version;

    internal PdfPageCollection(PdfDocument document) => _document = document;

    /// <summary>Gets how many pages the document has.</summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public int Count => List().Count;

    /// <summary>Gets the page at <paramref name="index"/>, from 0.</summary>
    /// <param name="index">The page's index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or not less than <see cref="Count"/>.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public PdfPage this[int index]
    {
        get
        {
            var list = List();
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, list.Count);
            return Make(list, index);
        }
    }

    /// <summary>Gives the pages, in order, each read when the enumeration reaches it.</summary>
    /// <returns>An enumerator over the pages.</returns>
    /// <exception cref="InvalidOperationException">The document changed since the enumeration started.</exception>
    public IEnumerator<PdfPage> GetEnumerator()
    {
        var list = List();
        var version = _document.ChangeVersion;

        for (var index = 0; ; index++)
        {
            if (_document.ChangeVersion != version)
            {
                throw new InvalidOperationException("The document changed while its pages were enumerated: enumerate them again.");
            }

            if (index >= list.Count)
            {
                yield break;
            }

            yield return Make(list, index);
        }
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// Turns page <paramref name="index"/> by <paramref name="degrees"/> clockwise, writing the page's own <c>/Rotate</c>, so
    /// that an inherited rotation is never changed for the page's siblings. The edit waits in the document's change set for
    /// the save.
    /// </summary>
    /// <param name="index">The page's index.</param>
    /// <param name="degrees">A multiple of 90, negative to turn it counterclockwise.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="index"/> is outside the pages, or <paramref name="degrees"/> is not a multiple of 90.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own — it stands for a kid that is no page, or is written in its node's array — or the
    /// document cannot change (<see cref="PdfDocument.IsReadOnly"/>, or busy with a save or a validation).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public void Rotate(int index, int degrees)
    {
        if (degrees % 90 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "A page turns by a multiple of 90 degrees.");
        }

        var page = this[index];

        if (page.Id is not { } id || _document.GetObject(id) is not PdfDictionary dictionary)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"Page {index} is no page object of its own, and cannot be turned alone: repair the document's page tree first."));
        }

        var turned = dictionary.Clone();
        turned.Set(PdfName.Rotate, PdfInteger.Create((((page.Rotate + (degrees % 360)) % 360) + 360) % 360));
        _document.SetObject(id, turned);
        Settle();
    }

    /// <summary>
    /// Removes the pages at <paramref name="indexes"/>, each index counted before any is removed, from the page tree and from
    /// the document's objects. Every
    /// owner of a reference to a page removed drops it — a link on a page that stays, an outline item's destination, a named
    /// destination, the open action, the content of structure elements, a field's widgets, an article's beads —, and the
    /// save's <see cref="PdfSaveResult.Report"/> lists each (<see cref="PdfOperationCodes"/>). The edit waits in the
    /// document's change set for the save.
    /// </summary>
    /// <param name="indexes">The pages' indexes, each once.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is outside the pages.</exception>
    /// <exception cref="ArgumentException">An index is given twice.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page tree is not one an edit can change in place — a node or a page listed twice, a kid that is no page, a node
    /// written inside another object; repair it first (<see cref="Repair.PdfRepairer"/>) — or the document cannot change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public void RemoveAt(params ReadOnlySpan<int> indexes)
    {
        var list = Editable();
        var order = indexes.ToArray();
        Array.Sort(order);

        for (var at = 0; at < order.Length; at++)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(order[at], nameof(indexes));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(order[at], list.Count, nameof(indexes));

            if (at > 0 && order[at] == order[at - 1])
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Page {order[at]} is given twice."), nameof(indexes));
            }
        }

        var removed = new Dictionary<int, int>(order.Length, SeededComparer.Instance);
        var pages = new PdfObjectId[order.Length];
        var editor = new PageTreeEditor(_document, list);

        // Every page found in its node before the first change, so that a refusal leaves the document as it was.
        foreach (var index in order)
        {
            editor.Check(list[index]);
        }

        for (var at = order.Length - 1; at >= 0; at--)
        {
            var slot = list[order[at]];
            removed[slot.Id.Number] = order[at];
            pages[at] = slot.Id;
            editor.TakeOut(slot);
            list.RemoveSlot(order[at]);
        }

        Settle();
        new PageReferenceCleaner(_document, list, removed).Clean();

        // The page objects go too: an update would otherwise leave pages no tree lists, which a validation reports. A
        // reference left to one, which no owner the cleaner knows holds, reads as null.
        foreach (var page in pages)
        {
            _document.RemoveObject(page);
        }

        Settle();
    }

    /// <summary>
    /// Moves page <paramref name="from"/> to <paramref name="to"/>, its index once moved. A page that lands under another node
    /// takes the attributes it inherited as its own entries, so that it keeps its boxes, its rotation and its resources. The
    /// edit waits in the document's change set for the save.
    /// </summary>
    /// <param name="from">The page's index.</param>
    /// <param name="to">The index the page has once moved.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="from"/> or <paramref name="to"/> is outside the pages.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page tree is not one an edit can change in place (<see cref="RemoveAt"/>), or the document cannot change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public void Move(int from, int to)
    {
        var list = Editable();
        ArgumentOutOfRangeException.ThrowIfNegative(from);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(from, list.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(to);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(to, list.Count);

        if (from == to)
        {
            return;
        }

        var page = Make(list, from);
        var slot = list[from];
        var editor = new PageTreeEditor(_document, list);
        editor.Check(slot);
        editor.Check(list[to]);

        if (to + 1 < list.Count)
        {
            editor.Check(list[to + 1]);
        }
        var reference = editor.TakeOut(slot);
        list.RemoveSlot(from);
        var node = editor.PutIn(to, reference);

        if (node != slot.Node)
        {
            editor.Adopt(slot.Id, node, page);
        }

        list.InsertSlot(to, slot with { Node = node });
        Settle();
    }

    /// <summary>
    /// Inserts a blank page of <paramref name="size"/> at <paramref name="index"/>, with no content and empty resources. The
    /// edit waits in the document's change set for the save.
    /// </summary>
    /// <param name="index">The index the new page has: from 0 to <see cref="Count"/>.</param>
    /// <param name="size">The page's media box.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or past <see cref="Count"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document has no page tree, or one an edit cannot change in place (<see cref="RemoveAt"/>), or cannot change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public void InsertBlank(int index, PdfRectangle size)
    {
        var list = Editable();
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, list.Count);

        var editor = new PageTreeEditor(_document, list);

        if (index < list.Count)
        {
            editor.Check(list[index]);
        }
        else if (list.Count > 0)
        {
            editor.Check(list[list.Count - 1]);
        }

        var node = editor.Target(index);
        var page = new PdfDictionary(4);
        page.Set(PdfName.Type, PdfName.Page);
        page.Set(PdfName.Parent, _document.ReferenceTo(list.NodeAt(node).Id));
        page.Set(PdfName.MediaBox, new PdfArray([Number(size.Left), Number(size.Bottom), Number(size.Right), Number(size.Top)]));
        page.Set(PdfName.Resources, new PdfDictionary(0));
        var target = list.NodeAt(node);

        // What the node above would give the page instead of its own size and rotation.
        if (target.CropBox >= 0)
        {
            page.Set(PdfName.CropBox, page.GetRaw(PdfName.MediaBox)!);
        }

        if (target.Rotate >= 0)
        {
            page.Set(PdfName.Rotate, PdfInteger.Zero);
        }

        var reference = _document.AddObject(page);
        editor.PutIn(index, reference);
        list.InsertSlot(index, new PageList.Slot(reference.Id, -1, node));
        Settle();
    }

    /// <summary>Adds a blank page of <paramref name="size"/> after the last (<see cref="InsertBlank"/>).</summary>
    /// <param name="size">The page's media box.</param>
    /// <exception cref="InvalidOperationException">
    /// The document has no page tree, or one an edit cannot change in place (<see cref="RemoveAt"/>), or cannot change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public void AddBlank(PdfRectangle size) => InsertBlank(Count, size);

    /// <summary>Gives the list of pages, refusing a tree an edit cannot change in place.</summary>
    private PageList Editable()
    {
        var list = List();

        if (!list.Regular || list.NodeCount == 0)
        {
            throw new InvalidOperationException(list.NodeCount == 0
                ? "The document has no page tree node to edit: its catalog names no /Pages node."
                : "The page tree lists a node or a page twice, holds a kid that is no page, or writes a node or a page inside another object: an edit cannot change it in place. Repair the document first (PdfRepairer), which derives the tree again.");
        }

        return list;
    }

    /// <summary>Keeps the list as the edit left it: the change it recorded is the list's own.</summary>
    private void Settle() => _version = _document.ChangeVersion;

    private static PdfObject Number(double value) =>
        value == Math.Floor(value) && Math.Abs(value) < 1e15 ? PdfInteger.Create((long)value) : new PdfReal(value);

    /// <summary>Gives the list of pages, walking the tree again when the document changed since it was walked.</summary>
    private PageList List()
    {
        if (_list is { } list && _version == _document.ChangeVersion)
        {
            return list;
        }

        list = new PageList(_document.ObjectCount);
        _version = _document.ChangeVersion;
        if (PageTreeWalk.Run(_document, list).Partial)
        {
            // A guard cut the tree, or lost a kid: an edit writing back what was read would drop what was not.
            list.MarkIrregular();
        }

        if (list.Cut)
        {
            _document.Diagnostics.RecordWarning(
                PdfDiagnosticCodes.PagesRepeatsCut,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The page tree lists nodes or pages again past the {_document.ObjectCount} objects the index holds: its pages are listed up to the {list.Count}th, the rest left out."));
        }

        return _list = list;
    }

    private PdfPage Make(PageList list, int index)
    {
        var slot = list[index];

        if (slot.IsBlank || Read(list, slot.Id, slot.Held) is not { } page)
        {
            return PdfPage.StandIn(index);
        }

        var node = slot.Node >= 0 ? list.NodeAt(slot.Node) : PageList.Node.None;
        return new PdfPage(
            index,
            slot.Id.Number > 0 ? slot.Id : null,
            page,
            new PdfPage.Inherited(
                Value(list, page, PdfName.MediaBox, node.MediaBox),
                Value(list, page, PdfName.CropBox, node.CropBox),
                Value(list, page, PdfName.Rotate, node.Rotate),
                Value(list, page, PdfName.Resources, node.Resources)));
    }

    /// <summary>Gives the page's own value of <paramref name="key"/>, or that of node <paramref name="giver"/> above it.</summary>
    private PdfObject? Value(PageList list, PdfDictionary page, PdfName key, int giver)
    {
        if (PdfPage.Present(page.GetRaw(key)) is { } own)
        {
            return own;
        }

        if (giver < 0)
        {
            return null;
        }

        var node = list.NodeAt(giver);
        return Read(list, node.Id, node.Held) is { } dictionary ? PdfPage.Present(dictionary.GetRaw(key)) : null;
    }

    /// <summary>Reads the dictionary of object <paramref name="id"/>, or the one held at <paramref name="held"/>.</summary>
    private PdfDictionary? Read(PageList list, PdfObjectId id, int held) =>
        held >= 0
            ? list.HeldAt(held)
            : _document.GetObject(id) switch
            {
                PdfDictionary dictionary => dictionary,
                PdfStream stream => stream.Dictionary,
                _ => null,
            };
}
