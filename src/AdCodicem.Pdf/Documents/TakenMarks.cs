using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The marks among annotations an edit takes out of their pages, other than by what the marks are known by: once it is made, the pages have them no more, nor the document the
/// layers they brought.
/// </summary>
internal sealed class TakenMarks
{
    private readonly PdfDocument _document;

    /// <summary>Those put on the pages since the document was opened, each with its page as it was when the edit began.</summary>
    private readonly List<(PdfPage Page, PageEdit.PlacedMark Placed, MarkAnnotations.Pair Pair)> _put = [];

    /// <summary>The layers those of the file brought.</summary>
    private readonly HashSet<PdfObjectId> _layers = [];

    private TakenMarks(PdfDocument document) => _document = document;

    /// <summary>Gets a value indicating whether nothing is to be settled.</summary>
    public bool IsEmpty => _put.Count + _layers.Count == 0;

    /// <summary>Finds those among the annotations taken out of <paramref name="pages"/>, before they are.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">The pages.</param>
    /// <param name="weighed">What weighs the lists of layers read.</param>
    /// <exception cref="PdfLimitExceededException">The lists are more than may be read.</exception>
    public static TakenMarks Of(PdfDocument document, List<PageAnnotations> pages, MarksInFile weighed)
    {
        var taken = new TakenMarks(document);
        var isSigned = PageMarks.IsSigned(document);

        foreach (var page in pages)
        {
            foreach (var placed in document.Changes?.PageEdits.GetValueOrDefault(page.Id.Number)?.InOrder().OfType<PageEdit.PlacedMark>() ?? [])
            {
                if (placed.Annotations.TryGet(page.Id.Number, out var pair) && page.Removed.Contains(pair.Annotation))
                {
                    taken._put.Add((page.Page, placed, pair));
                }
            }

            if (isSigned || PageMarks.HasAnnotations(page.Page.Dictionary))
            {
                foreach (var id in page.Removed)
                {
                    if (document.GetObject(id) is PdfDictionary annotation && PageMarks.ReadAnnotation(annotation) is { } mark)
                    {
                        weighed.AddLayers(mark, taken._layers);
                    }
                }
            }
        }

        return taken;
    }

    /// <summary>
    /// Gives those put since the document was opened the appearance their pages are to draw, in place of the one the save draws for as long as they are marks: what draws it
    /// is no mark, and stays whatever is done to those of its name.
    /// </summary>
    /// <param name="keepsLayers">Whether each is drawn in its layer, which it goes on bringing.</param>
    public void DrawInPages(bool keepsLayers)
    {
        // What one call brought stays one, by which a save knows it.
        var brought = new Dictionary<PageEdit.BroughtForms, PageEdit.BroughtForms>();

        foreach (var (page, placed, pair) in _put)
        {
            var forms = placed.Forms;

            if (!keepsLayers && forms.Groups.Length > 0 && !brought.TryGetValue(placed.Forms, out forms!))
            {
                var own = placed.Forms.Groups;
                brought[placed.Forms] = forms = new PageEdit.BroughtForms(
                    placed.Forms.Forms, Array.FindAll(placed.Forms.Carried, carried => carried.Layers.Length == 0 || !Array.TrueForAll(carried.Layers, own.Contains)), []);
            }

            var appearance = _document.AddObject(new PdfFormWriter(page.CropBox).Finish());
            _document.Changes!.Draw(appearance.Id.Number, new PendingAppearance.OfPageMark(placed with { Forms = forms }, page));
            _ = _document.Annotations.Made.Add(appearance.Id);
            _document.SetObject(pair.Annotation, MarkAnnotations.Placed((PdfDictionary)_document.GetObject(pair.Annotation), appearance, page.CropBox));
        }
    }

    /// <summary>Has the pages say no more that they have them, once they are taken out.</summary>
    /// <exception cref="PdfLimitExceededException">The look for the layers still used reached a limit: the caller undoes the edit.</exception>
    public void Settle()
    {
        if (!IsEmpty)
        {
            // One another page lists too is there still.
            _document.LetGoOfMarks([.. _put.Where(taken => _document.GetObject(taken.Pair.Annotation) is not PdfDictionary).Select(static taken => (taken.Placed.Mark.Id, taken.Pair))], _layers);
        }
    }
}
