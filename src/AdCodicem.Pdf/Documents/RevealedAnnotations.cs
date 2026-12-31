using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reports the annotations that a crop box left out and that the pages a save writes show (<see cref="PdfOperationCode.AnnotationRevealed"/>).
/// </summary>
/// <remarks>
/// A list and an annotation that references lead to are each looked at once, for the first page that names them: what a save reads for this
/// is no more than the file holds, whatever number of pages name it.
/// </remarks>
/// <param name="entries">Receives the entries.</param>
/// <param name="isMark">Whether an object is a mark the save is to place on the page, which no crop box left out.</param>
internal sealed class RevealedAnnotations(List<PdfOperationEntry> entries, Func<int, bool> isMark)
{
    /// <summary>The most annotations that have an entry each, in a save.</summary>
    internal const int Most = 10_000;

    private const string Message = "An annotation the page's crop box left out shows, now that the page is fitted to a size: only the page's own content stays hidden.";

    private readonly List<PdfOperationEntry> _entries = entries;
    private readonly ChainEnds _ends = new();
    private readonly HashSet<PdfObjectId> _met = [];
    private long _count;

    /// <summary>Reports those of <paramref name="page"/>, as the save writes it, that <paramref name="reveal"/> shows.</summary>
    public void Look(PdfDictionary page, PdfPageIndex index, PageReveal reveal)
    {
        var list = page.GetRaw(PdfName.Annots);

        if (!IsNew(list, out _) || list.AsArray() is not { } annotations)
        {
            return;
        }

        foreach (var raw in annotations)
        {
            if (IsNew(raw, out var id) && !(id is { Number: var number } && isMark(number)) && raw.AsDictionary() is { } annotation && reveal.Shows(annotation) && ++_count <= Most)
            {
                _entries.Add(new PdfOperationEntry(PdfOperationCode.AnnotationRevealed, Message, index, id));
            }
        }
    }

    /// <summary>Says how many were found past <see cref="Most"/>, once the last page is looked at.</summary>
    public void Finish()
    {
        if (_count > Most)
        {
            _entries.Add(new PdfOperationEntry(
                PdfOperationCode.AnnotationRevealed,
                $"{CountText.Of(_count - Most, "more annotation", "more annotations")} that crop boxes left out show, now that the pages are fitted to a size."));
        }
    }

    private bool IsNew(PdfObject? raw, out PdfObjectId? id)
    {
        id = raw is PdfReference reference ? _ends.Of(reference) : null;
        return id is not { } met || _met.Add(met);
    }
}
