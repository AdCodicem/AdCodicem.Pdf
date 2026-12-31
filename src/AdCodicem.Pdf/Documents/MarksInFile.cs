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
    private readonly long _reloaded;
    private long _weighed;

    /// <summary>The lists of layers read, by number.</summary>
    private readonly HashSet<int> _lists = new(SeededComparer.Instance);

    /// <summary>Starts to read those of <paramref name="document"/>.</summary>
    public MarksInFile(PdfDocument document)
    {
        _document = document;
        _marks = new PageMarkReader(document.Reader, Weigh);
        _unmarked = new MarkedResources(Weigh);
        _counts = !document.Reader.CountsReloads;
        _reloaded = document.Reader.ReloadingCost;

        if (_counts)
        {
            document.Reader.CountReloads();
        }
    }

    /// <summary>Gives those of <paramref name="page"/>, what a caller drew included, which no name tells.</summary>
    /// <exception cref="PdfLimitExceededException">The pages name the same streams again and again.</exception>
    public IEnumerable<PageMarks.Mark> On(PdfPage page) =>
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

    /// <summary>Weighs what is read for the document's pages, which many may share.</summary>
    /// <exception cref="PdfLimitExceededException">It is more than may be read.</exception>
    public void Weigh(long size) => Weigh(size, "The marks of the document's pages, which name the same streams again and again, are more than may be read.");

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
