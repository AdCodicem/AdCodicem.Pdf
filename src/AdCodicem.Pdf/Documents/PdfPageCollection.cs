using System.Collections;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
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

    /// <summary>Gives the list of pages, walking the tree again when the document changed since it was walked.</summary>
    private PageList List()
    {
        if (_list is { } list && _version == _document.ChangeVersion)
        {
            return list;
        }

        list = new PageList(_document.ObjectCount);
        _version = _document.ChangeVersion;
        PageTreeWalk.Run(_document, list);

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
