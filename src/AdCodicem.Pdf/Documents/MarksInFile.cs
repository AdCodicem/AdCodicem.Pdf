using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Reads the marks pages have in the file, but for those removed since.</summary>
internal sealed class MarksInFile : IDisposable
{
    /// <summary>What a layer in a list weighs.</summary>
    private const int LayerCost = 16;

    private readonly PdfDocument _document;
    private readonly PageMarkReader _marks;
    private readonly MarkedResources _unmarked;
    private readonly bool _counts;
    private readonly bool _isSigned;
    private readonly long _reloaded;
    private long _weighed;

    /// <summary>What the lists of annotations that pages are to be given copies of weigh.</summary>
    private long _toCopy;

    /// <summary>The lists of layers read, by number.</summary>
    private readonly HashSet<int> _lists = new(SeededComparer.Instance);

    /// <summary>What the annotations met are, by number: a list may name one many times.</summary>
    private readonly Dictionary<int, PageMarks.Mark?> _read = new(SeededComparer.Instance);

    /// <summary>The marks in the lists of annotations met, by the number of the list itself, whatever leads to it; null for one that no page met says has some.</summary>
    private readonly Dictionary<int, (PdfObjectId Annotation, PageMarks.Mark Mark)[]?> _annotations = new(SeededComparer.Instance);

    /// <summary>Starts to read those of <paramref name="document"/>.</summary>
    public MarksInFile(PdfDocument document)
    {
        _document = document;
        _marks = new PageMarkReader(document.Reader, Weigh);
        _unmarked = new MarkedResources(Weigh);
        _isSigned = PageMarks.IsSigned(document);
        _counts = !document.Reader.CountsReloads;
        _reloaded = document.Reader.ReloadingCost;

        if (_counts)
        {
            document.Reader.CountReloads();
        }
    }

    /// <summary>Gives those of <paramref name="page"/>, what a caller drew included, which no name tells, and those that are annotations after the others.</summary>
    /// <exception cref="PdfLimitExceededException">The pages name the same streams again and again.</exception>
    public IEnumerable<PageMarks.Mark> On(PdfPage page) => InContentOf(page).Concat(AnnotationsOn(page).Select(static annotation => annotation.Mark));

    /// <summary>Gives those of <paramref name="page"/> that are annotations, with the object each is.</summary>
    /// <remarks>
    /// None is read of a page that does not say it has some, but in a signed document. A list several pages name is gone through once, and one written in its page is as long as the file has it: what weighs is what is loaded again, as any, and
    /// a list met again whose marks may go, since an edit then gives each page a list of its own. One that is to have one more weighs with those edits made before gave pages (<see cref="PdfChangeSet.CopiedLists"/>).
    /// </remarks>
    /// <param name="page">The page.</param>
    /// <param name="isAddedTo">Whether the page is to be given an annotation.</param>
    /// <exception cref="PdfLimitExceededException">The pages name the same lists again and again.</exception>
    public (PdfObjectId Annotation, PageMarks.Mark Mark)[] AnnotationsOn(PdfPage page, bool isAddedTo = false)
    {
        var listed = page.Dictionary.GetRaw(PdfName.Annots);
        var isMarked = _isSigned || PageMarks.HasAnnotations(page.Dictionary);

        if (listed is not PdfReference reference || !(isMarked || isAddedTo))
        {
            return isMarked ? AnnotationsIn(listed as PdfArray) : [];
        }

        var number = reference.Target().Number;

        var isMet = _annotations.TryGetValue(number, out var known);
        var list = listed.Resolve() as PdfArray;

        if (!isMet || (isMarked && known is null))
        {
            _annotations[number] = known = isMarked ? AnnotationsIn(list) : null;
        }

        var marks = isMarked ? known! : [];

        var weight = PdfChangeSet.WeightOfList(list);

        if (isMet && marks.Length > 0)
        {
            // What they are known by is compared for each page.
            Weigh(weight + marks.Sum(static mark => (long)mark.Mark.Id!.Value.Value.Length));
        }

        if (isAddedTo)
        {
            _toCopy += weight;
            _document.ThrowIfListsWeigh(_toCopy);
        }

        return marks;
    }

    /// <summary>Gives those the content of <paramref name="page"/> has, what a caller drew included.</summary>
    /// <exception cref="PdfLimitExceededException">The pages name the same streams again and again.</exception>
    public IEnumerable<PageMarks.Mark> InContentOf(PdfPage page) =>
        _marks.Of(page.Dictionary.GetRaw(PdfName.Contents)) is PageMarkReader.Ours { Marks.Marks: var marks } ? Left(page, marks) : [];

    /// <summary>Gives what those of <paramref name="page"/> are known by.</summary>
    /// <exception cref="PdfLimitExceededException">The pages name the same streams again and again.</exception>
    public IEnumerable<PdfMarkId> IdsOn(PdfPage page) => On(page).Select(static mark => mark.Id).OfType<PdfMarkId>();

    /// <summary>Gives the resources <paramref name="page"/> has without the library's marks, those marks that no edit removes or replaces, and none of the others.</summary>
    /// <exception cref="PdfLimitExceededException">The pages name the same streams again and again.</exception>
    public (PdfObject? Resources, IEnumerable<PageMarks.Mark> Kept) Of(PdfPage page) =>
        _marks.Of(page.Dictionary.GetRaw(PdfName.Contents)) is not PageMarkReader.Ours { Marks: var record } ? (page.Values.Resources, [])
        : (_unmarked.Of(page.Dictionary.GetRaw(PdfName.Resources), record).Resources, Left(page, record.Marks, unlessReplaced: true));

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_counts)
        {
            _document.Reader.CountReloads(counting: false);
        }
    }

    private IEnumerable<PageMarks.Mark> Left(PdfPage page, PageMarks.Mark[] marks, bool unlessReplaced = false)
    {
        var gone = page.Id is { } id && _document.Changes?.PageEdits.GetValueOrDefault(id.Number) is { } edit
            ? Array.ConvertAll(
                edit.InOrder(),
                PdfMarkId? (done) => done is PageEdit.RemovedMark removed ? removed.Id : unlessReplaced && done is PageEdit.PlacedMark placed ? placed.Mark.Id : null)
            : [];
        return marks.Where(mark => mark.Id is null || !gone.Contains(mark.Id));
    }

    /// <summary>Adds to <paramref name="layers"/> those <paramref name="mark"/> brought: marks put at once name one list.</summary>
    /// <exception cref="PdfLimitExceededException">The marks are more than may be read.</exception>
    public void AddLayers(PageMarks.Mark mark, HashSet<PdfObjectId> layers)
    {
        if ((mark.Layers is PdfReference reference && !_lists.Add(reference.Id.Number)) || mark.Layers.Resolve() is not PdfArray list)
        {
            return;
        }

        Weigh(list.Count * (long)LayerCost);
        layers.UnionWith(list.OfType<PdfReference>().Select(static layer => layer.Id));
    }

    private (PdfObjectId Annotation, PageMarks.Mark Mark)[] AnnotationsIn(PdfArray? listed)
    {
        Dictionary<int, (PdfObjectId Annotation, PageMarks.Mark Mark)>? marks = null;

        for (var index = 0; index < (listed?.Count ?? 0); index++)
        {
            if (listed![index] is PdfReference reference)
            {
                var id = reference.Target();

                if (!_read.TryGetValue(id.Number, out var mark))
                {
                    _read[id.Number] = mark = _document.GetObject(id) is PdfDictionary annotation ? PageMarks.ReadAnnotation(annotation) : null;
                }

                if (mark is not null)
                {
                    // Once, however many times the list names it.
                    _ = (marks ??= new(SeededComparer.Instance)).TryAdd(id.Number, (id, mark));
                }
            }

            // What reading them loaded again.
            Weigh(0);
        }

        return marks?.Values.ToArray() ?? [];
    }

    /// <summary>Weighs what is read for the document's pages, which many may share.</summary>
    /// <exception cref="PdfLimitExceededException">It is more than may be read.</exception>
    public void Weigh(long size) => Weigh(size, "What the document's pages name, the same streams again and again, is more than may be read.");

    /// <summary>Weighs what is read, as the other overload does, for a refusal that says <paramref name="refusal"/>.</summary>
    /// <exception cref="PdfLimitExceededException">It is more than may be read.</exception>
    public void Weigh(long size, string refusal)
    {
        _weighed += size;

        if (_weighed + _document.Reader.ReloadingCost - _reloaded > PageContentScan.Most(_document.Reader.Guard))
        {
            throw _document.Reader.Guard.Refusal(PdfLimit.ContentCheck, refusal);
        }
    }
}
