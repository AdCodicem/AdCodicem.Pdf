using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Gives the annotations of a file that have no appearance the one <see cref="AnnotationDraft"/> draws for theirs.</summary>
internal static class MissingAppearances
{
    /// <summary>What a coordinate drawn again weighs: about what drawing it takes.</summary>
    private const int CoordinateCost = 128;

    /// <summary>Draws those of a filter.</summary>
    /// <returns>How many are drawn.</returns>
    public static int Draw(PdfDocument document, PdfAnnotationFilter filter, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts)
    {
        AnnotationRemover.ThrowIfUnwritable(document, "The document is encrypted: no annotation of it is drawn, since the library cannot save it yet.");
        return AnnotationRemover.Reading(document, () =>
        {
            var pages = AnnotationRemover.Chosen(document, filter, annotation => Lacks(annotation) && filter.Takes(annotation), goesAlong: null);
            return pages.Count == 0 ? 0 : AnnotationRemover.AsOne(document, () => Draw(document, pages, policy, fonts, reports: true));
        });
    }

    /// <summary>Tells whether <paramref name="annotation"/> has no appearance, and is of a kind that has one to have.</summary>
    public static bool Lacks(PdfAnnotation annotation) => !annotation.HasAppearance && annotation is not (PdfPopupAnnotation or PdfLinkAnnotation or PdfWidgetAnnotation);

    /// <summary>Draws those taken on some pages, one edit the caller undoes where it throws, and, where it <paramref name="reports"/>, reports those left without.</summary>
    public static int Draw(PdfDocument document, List<PageAnnotations> pages, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts, bool reports)
    {
        var judge = document.Claims.JudgeOf(policy, ClaimSubject.Annotation);
        var need = (Version: 0, Cause: string.Empty);
        var count = 0;
        var draws = false;
        using var weighed = new MarksInFile(document);
        var pass = new AnnotationPass(document, weighed);
        var known = new Dictionary<ValueList<PdfQuad>, bool>(ReferenceEqualityComparer.Instance);
        var shapes = new HashSet<PdfObjectId>();

        foreach (var page in pages)
        {
            PdfArray? written = null;
            var left = new SortedDictionary<string, int>(StringComparer.Ordinal);

            for (var i = 0; i < page.Array.Count; i++)
            {
                if (!page.IsTaken(i) || pass.Read(page.Index, page.Id, page.Array[i], i) is not { } annotation || !Lacks(annotation))
                {
                    continue;
                }

                if (!AnnotationRestatement.IsDrawn(annotation, known) || page.Array[i].AsDictionary() is not { } held)
                {
                    var kind = annotation is PdfOtherAnnotation ? "of another kind" : $"{annotation.Subtype}";
                    left[kind] = left.GetValueOrDefault(kind) + 1;
                    continue;
                }

                // Any number of annotations may name one list of points as long as the file: each draws all of it.
                if (held.GetRaw(AnnotationKeys.QuadPoints) is PdfReference shape && !shapes.Add(shape.Target()))
                {
                    weighed.Weigh(shape.AsArray()!.Count * (long)CoordinateCost, "The shapes the document's annotations share, each drawn again for each, are more than may be drawn.");
                }

                var draft = AnnotationDraft.Of(AnnotationRestatement.Of(annotation)!, judge);
                var drawn = held.Clone();
                draws |= draft.Appearance is AnnotationAppearance.Saved;
                drawn.Set(AnnotationKeys.Rect, AnnotationWriter.CornersOf(draft.Area));
                _ = drawn.Remove(AnnotationKeys.AS);
                AnnotationWriter.Dress(document, drawn, draft, fonts);
                need = draft.Need.Version > need.Version ? draft.Need : need;
                count++;

                if (page.Array[i] is PdfReference reference)
                {
                    AnnotationRemover.Write(document, reference, drawn);
                }
                else
                {
                    (written ??= page.Array.Clone()).Set(i, drawn);
                }
            }

            if (written is not null)
            {
                var changed = page.Page.Clone();
                changed.Set(AnnotationKeys.Annots, written);
                document.SetObject(page.Id, changed);
            }

            foreach (var (kind, number) in reports ? left : [])
            {
                document.Report(new PdfOperationEntry(
                    PdfOperationCode.AnnotationNotDrawn,
                    string.Create(CultureInfo.InvariantCulture, $"{number} annotation(s) ({kind}) of the page have no appearance, and were given none."),
                    page.Index,
                    page.Id));
            }
        }

        if (count > 0)
        {
            document.Claims.Settle(judge, draws);
            document.Require(need.Version, need.Cause);
            document.Changes!.Note(PageChanges.Annotations);
        }

        return count;
    }
}
