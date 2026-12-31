using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>Gets what the document's edits reported beyond what was asked of them, which a save carries in its result.</summary>
    internal PdfOperationReport PendingReport => _changes?.Report() ?? PdfOperationReport.Empty;

    /// <summary>Makes a reference to object <paramref name="id"/> that resolves through this document.</summary>
    internal PdfReference ReferenceTo(PdfObjectId id) => new(id, _objectSource);

    /// <summary>Records what an edit did beyond what was asked of it, for the save's report.</summary>
    internal void Report(PdfOperationEntry entry) => StartEdit().Report(entry);

    /// <summary>Records what an edit reported beyond what was asked of it, unless one before reported the same.</summary>
    internal void ReportOnce(PdfOperationEntry entry) => StartEdit().ReportOnce(entry);

    /// <summary>Records what came with a page or an image brought for a mark.</summary>
    internal void Carry(PageEdit.Carried carried) => StartEdit().Carry(carried);

    /// <summary>Records a mark put on the pages whose objects <paramref name="pages"/> numbers, each once.</summary>
    internal void Mark(ReadOnlySpan<int> pages, Func<PageEdit.PlacedMarks, PageEdit.PlacedMarks> put)
    {
        StartEdit().Mark(pages, put);
        Changed();
    }

    /// <summary>Removes the mark known as <paramref name="id"/> from pages.</summary>
    /// <param name="pages">The number of each page's object, and whether the file has the mark on it.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="layers">The layers the file says that mark brought.</param>
    internal void Unmark(Dictionary<int, bool> pages, PdfMarkId id, HashSet<PdfObjectId> layers)
    {
        ChangesMark? before = layers.Count > 0 || Changes?.Layers.Any() == true ? MarkChanges() : null;

        try
        {
            var edit = StartEdit();

            foreach (var (page, isInFile) in pages)
            {
                edit.Unmark(page, id, isInFile);
            }

            edit.SettleMarks();
            Changed();
            LetGoUndrawn(edit, layers);
        }
        catch
        {
            if (before is { } mark)
            {
                RestoreChanges(mark);
            }

            throw;
        }
    }

    /// <summary>
    /// Forgets the marks put on the pages whose objects are <paramref name="removed"/>, which the document no longer lists, and lets go of what only they
    /// brought (<see cref="Unmark"/>).
    /// </summary>
    /// <remarks>The pages are gone already: where a limit keeps the others from being looked through, the layers stay listed, and that is reported.</remarks>
    /// <exception cref="PdfLimitExceededException">A limit was reached, and the document was opened to throw on one: the layers stay listed.</exception>
    internal void ForgetMarks(ReadOnlySpan<PdfObjectId> removed)
    {
        if (_changes is not { } edit || !edit.ForgetEdits(removed))
        {
            return;
        }

        try
        {
            LetGoUndrawn(edit, []);
        }
        catch (PdfLimitExceededException) when (!_reader.Guard.ThrowsOnLimit)
        {
            _reader.Guard.Reach(PdfLimit.ContentCheck, "The document's pages hold more than may be read to find the layers still used: those that the marks of pages removed brought stay listed.", 0);
        }
    }

    /// <summary>Lets go of what no mark of a page listed draws any longer, and takes its layers and <paramref name="layers"/> out of the document's, but for those still used.</summary>
    private void LetGoUndrawn(PdfChangeSet edit, HashSet<PdfObjectId> layers)
    {
        var brought = edit.LetGoCarried(ListedPages());
        var listed = Catalog?.GetRaw(OptionalContentMerge.OCProperties);
        LayerRemoval.Unlist(this, [.. layers, .. brought]);
        edit.ForgetForms(brought, brought.Count > 0 ? listed : null);
    }

    /// <summary>Records where the content of the page whose object <paramref name="page"/> numbers goes, and what of it was <paramref name="seen"/> (<see cref="PageEdit.Seen"/>).</summary>
    internal void Transform(int page, PageTransform transform, PdfRectangle? seen)
    {
        StartEdit().Transform(page, transform, seen);
        Changed();
    }

    /// <summary>Refuses a mark known as <paramref name="id"/> where one of the pages whose objects <paramref name="pages"/> numbers has one already.</summary>
    /// <exception cref="InvalidOperationException">One has.</exception>
    internal void ThrowIfMarkedAs(PdfMarkId id, ReadOnlySpan<int> pages)
    {
        if (_changes?.PageEdits is not { Count: > 0 } edits)
        {
            return;
        }

        // Pages that had the same marks share the record of them.
        PageEdit? checkedLast = null;

        foreach (var page in pages)
        {
            if (!edits.TryGetValue(page, out var edit) || ReferenceEquals(edit, checkedLast))
            {
                continue;
            }

            foreach (var done in edit.InOrder())
            {
                if (done is PageEdit.PlacedMark placed && placed.Mark.Id == id)
                {
                    throw new InvalidOperationException(
                        $"A page the mark goes on was given one known as \"{id.Value}\" already, and one would replace the other in the document saved: name one of the two (KnownAs).");
                }
            }

            checkedLast = edit;
        }
    }

    /// <summary>
    /// Refuses an operation that copies the document's pages once marks or annotations drawn by the save were put on them, or their content moved, which the copy would lack: a save writes them, and leaves the document as it was.
    /// </summary>
    /// <exception cref="InvalidOperationException">Marks were put on a page, or annotations the save draws, or its content moved.</exception>
    internal void ThrowIfMarked()
    {
        if (_changes is { HasAppearances: true })
        {
            throw new InvalidOperationException(
                "Annotations were put on the document's pages, whose text its save draws and a copy of the pages would lack: save the document, open the file saved, and copy its pages.");
        }

        if (_changes is { PageEdits.Count: > 0 })
        {
            throw new InvalidOperationException(
                "Marks were put on the document's pages, or their geometry changed, which its save writes and a copy of the pages would lack: save the document, open the file saved, and copy its pages.");
        }
    }

    /// <summary>The document's pages, made when first asked for.</summary>
    private PdfPageCollection? _pages;

    /// <inheritdoc cref="IPdfDocument.Pages"/>
    public PdfPageCollection Pages
    {
        get
        {
            ThrowIfDisposed();
            return _pages ??= new PdfPageCollection(this);
        }
    }

    IPdfPageCollection IPdfDocument.Pages => Pages;
}
