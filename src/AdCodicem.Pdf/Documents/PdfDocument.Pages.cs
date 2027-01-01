using AdCodicem.Pdf.Annotations;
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

    /// <summary>
    /// Refuses an edit that gives pages copies of lists of annotations that weigh <paramref name="weight"/>, where they are too large with those edits before it gave pages: a
    /// list that thousands of pages name would be written for each.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">They are.</exception>
    internal void ThrowIfListsWeigh(long weight)
    {
        if (weight + (_changes?.CopiedLists ?? 0) > PageContentScan.Most(_reader.Guard))
        {
            throw _reader.Guard.Refusal(PdfLimit.ContentCheck, "The list of annotations that the document's pages share, each to be given a copy of its own to change, is more than may be written.");
        }
    }

    /// <summary>Notes that a page is given a copy of <paramref name="list"/>, a list of annotations in an object of its own (<see cref="ThrowIfListsWeigh"/>).</summary>
    internal void CopyList(PdfArray list) => StartEdit().CopyList(list);

    /// <summary>Records what came with a page or an image brought for a mark.</summary>
    internal void Carry(PageEdit.Carried carried) => StartEdit().Carry(carried);

    /// <summary>Makes <paramref name="edit"/>, which gives <paramref name="mark"/>, an annotation that a mark is, its place in the structure (<see cref="PdfChangeSet.PutInStructure"/>).</summary>
    internal void PutInStructure(PdfObjectId mark, Action edit)
    {
        var changes = StartEdit();
        changes.PutInStructure(mark, edit);
        changes.FollowStructure(StructureRoot);
    }

    /// <summary>Gets the number of the object the structure's root is; null where it is none.</summary>
    private int? StructureRoot => (Catalog.GetRaw(PdfName.StructTreeRoot) as PdfReference)?.Target().Number;

    /// <summary>Takes <paramref name="marks"/>, annotations that marks are, out of the structure (<see cref="PdfChangeSet.TakeOutOfStructure"/>).</summary>
    internal void TakeOutOfStructure(HashSet<PdfObjectId> marks, Action edit)
    {
        StartEdit().TakeOutOfStructure(marks, StructureRoot, edit);
        Changed();
    }

    /// <summary>Records a mark put on the pages whose objects <paramref name="pages"/> numbers, each once.</summary>
    internal void Mark(ReadOnlySpan<int> pages, Func<PageEdit.PlacedMarks, PageEdit.PlacedMarks> put)
    {
        StartEdit().Mark(pages, put);
        var before = ChangeState;
        Changed();

        // No page is another for it, nor what it lists.
        Annotations.Placed(before);
    }

    /// <summary>Removes the mark known as <paramref name="id"/> from pages.</summary>
    /// <param name="pages">The number of each page's object, and whether the file has the mark on it.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="layers">The layers the file says that mark brought.</param>
    /// <param name="annotations">The annotations of the file that mark is, and the page each is on.</param>
    internal void Unmark(Dictionary<int, bool> pages, PdfMarkId id, HashSet<PdfObjectId> layers, IReadOnlyCollection<(PdfObjectId Page, PdfObjectId Annotation)> annotations)
    {
        var put = AnnotationsOf(pages.Keys, id);
        ChangesMark? before = layers.Count + annotations.Count + put.Count > 0 || Changes?.Layers.Any() == true ? MarkChanges() : null;

        try
        {
            var edit = StartEdit();

            foreach (var (page, isInFile) in pages)
            {
                edit.Unmark(page, id, isInFile);
            }

            if (annotations.Count > 0)
            {
                edit.Note(PageChanges.Annotations);
            }

            edit.SettleMarks();
            Changed();
            MarkAnnotations.Remove(this, [.. annotations, .. put.Select(static pair => (pair.Page, pair.Annotation))]);
            Withdraw(put);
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

    /// <summary>Removes the mark the file has under <paramref name="id"/> on the pages whose objects <paramref name="pages"/> numbers, none of which was given one since.</summary>
    internal void UnmarkInFile(IEnumerable<int> pages, PdfMarkId id)
    {
        var edit = StartEdit();

        foreach (var page in pages)
        {
            edit.Unmark(page, id, isInFile: true);
        }

        var before = ChangeState;
        Changed();

        // No annotation is another for it.
        Annotations.Placed(before);
    }

    /// <summary>Takes the marks put on the pages whose objects are <paramref name="removed"/>, which the document no longer lists, out of its structure.</summary>
    /// <exception cref="PdfLimitExceededException">A limit was reached, and the document was opened to throw on one: their elements stay, empty.</exception>
    internal void TakeMarksOutOfStructure(ReadOnlySpan<PdfObjectId> removed)
    {
        var put = AnnotationsOf(removed.ToArray().Select(static page => page.Number), id: null);

        try
        {
            MarkAnnotations.TakeOutOfStructure(this, [.. put.Select(static pair => pair.Annotation)]);
        }
        catch (PdfLimitExceededException)
        {
            // Refused again where the caller asked for it.
            _reader.Guard.Reach(PdfLimit.ContentCheck, "The document's structure holds more than may be read to take the marks of pages removed out of it: their elements stay, empty.", 0);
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
        int[] numbers = [.. removed.ToArray().Select(static page => page.Number)];
        var put = AnnotationsOf(numbers, id: null);
        PageEdit.PlacedAppearance[] drawn = [.. numbers.SelectMany(page => _changes?.PageEdits.GetValueOrDefault(page)?.Drawn ?? [])];

        // A mark, or an annotation that is a stamp, drawn into a page for good may have brought something too.
        var brought = Array.Exists(drawn, one => _changes!.TryGetAppearance(one.Form.Id.Number, out var appearance)
            && appearance is PendingAppearance.OfPageMark { Placed.Forms.Carried.Length: > 0 } or PendingAppearance.OfMark { Placed.Forms.Carried.Length: > 0 });
        LetGo(drawn);

        if (_changes is not { } edit || !(edit.ForgetEdits(removed) | brought))
        {
            return;
        }

        Withdraw(put);

        try
        {
            LetGoUndrawn(edit, []);
        }
        catch (PdfLimitExceededException) when (!_reader.Guard.ThrowsOnLimit)
        {
            _reader.Guard.Reach(PdfLimit.ContentCheck, "The document's pages hold more than may be read to find the layers still used: those that the marks of pages removed brought stay listed.", 0);
        }
    }

    /// <summary>Has pages have no more the marks <paramref name="put"/> on them, whose annotations are gone from them, and lets go of what only they brought.</summary>
    /// <param name="put">What each mark is known by, and the annotation it was.</param>
    /// <param name="layers">The layers the file says that marks taken out with them brought.</param>
    /// <exception cref="PdfLimitExceededException">A limit was reached: the caller undoes the edit.</exception>
    internal void LetGoOfMarks(List<(PdfMarkId Id, MarkAnnotations.Pair Pair)> put, HashSet<PdfObjectId> layers)
    {
        var edit = StartEdit();

        foreach (var (id, pair) in put)
        {
            edit.Unmark(pair.Page.Number, id, isInFile: false);
        }

        Withdraw(put.ConvertAll(static mark => mark.Pair));
        LetGoUndrawn(edit, layers);
    }

    /// <summary>Takes back the forms only annotations <paramref name="drawn"/> into pages had, which no page draws any longer.</summary>
    internal void LetGo(IReadOnlyCollection<PageEdit.PlacedAppearance> drawn)
    {
        foreach (var one in drawn)
        {
            if (one.IsOwn)
            {
                RemoveObject(one.Form.Id);
            }
        }
    }

    /// <summary>Gives the annotations that the marks put on pages since the document was opened are.</summary>
    /// <param name="pages">The numbers of the pages' objects.</param>
    /// <param name="id">What the mark is known by; null for all of them.</param>
    private List<MarkAnnotations.Pair> AnnotationsOf(IEnumerable<int> pages, PdfMarkId? id)
    {
        var put = new List<MarkAnnotations.Pair>();

        foreach (var page in pages)
        {
            foreach (var placed in _changes?.PageEdits.GetValueOrDefault(page)?.InOrder().OfType<PageEdit.PlacedMark>() ?? [])
            {
                if ((id is null || placed.Mark.Id == id) && placed.Annotations.TryGet(page, out var pair))
                {
                    put.Add(pair);
                }
            }
        }

        return put;
    }

    /// <summary>Takes back the objects of annotations no page lists any longer.</summary>
    private void Withdraw(List<MarkAnnotations.Pair> put)
    {
        foreach (var pair in put)
        {
            // Added since the document was opened, and named by nothing: no save has to say they are free.
            _changes!.Forget(pair.Annotation.Number);
            _changes.Forget(pair.Appearance.Number);
            _changes.Unreport(pair.Annotation);
        }

        if (put.Count > 0)
        {
            Changed();
        }
    }

    /// <summary>Takes back the marks no save drew yet that are in a layer hidden for good, and has the others say no more that they are in one shown for good.</summary>
    /// <param name="hidden">The number of each page's object, what the mark is known by, and whether the file has one of that name on the page.</param>
    /// <param name="decided">Whether each layer is shown.</param>
    internal void TakeOffLayers(List<(int Page, PdfMarkId Mark, bool IsInFile)> hidden, Dictionary<PdfObjectId, bool> decided)
    {
        if (_changes is not { } edit)
        {
            return;
        }

        foreach (var (page, mark, isInFile) in hidden)
        {
            var put = AnnotationsOf([page], mark);
            edit.Unmark(page, mark, isInFile);

            // The layer's content is gone from the page already, those among it.
            Withdraw(put);
        }

        edit.Ungroup(decided);
        edit.SettleMarks();
        Changed();
    }

    /// <summary>Lets go of what no mark of a page listed draws any longer.</summary>
    internal void LetGoUndrawn()
    {
        if (_changes is { } edit)
        {
            LetGoUndrawn(edit, []);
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
