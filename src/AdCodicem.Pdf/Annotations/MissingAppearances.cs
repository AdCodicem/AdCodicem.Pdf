using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Gives the annotations of a file that have no appearance the one <see cref="AnnotationDraft"/> draws for theirs.</summary>
internal static class MissingAppearances
{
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
    public static bool Lacks(PdfAnnotation annotation) => !annotation.HasAppearance && annotation is not (PdfPopupAnnotation or PdfLinkAnnotation or PdfWidgetAnnotation) && !AnnotationRestatement.IsAnswer(annotation);

    /// <summary>Draws those taken on some pages, one edit the caller undoes where it throws, and reports those drawn otherwise than the file asks and, where it <paramref name="reports"/>, those left without; none is drawn that <paramref name="isLeft"/> says goes undrawn.</summary>
    public static int Draw(PdfDocument document, List<PageAnnotations> pages, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts, bool reports, Predicate<PdfDictionary>? isLeft = null)
    {
        var judge = document.Claims.JudgeOf(policy, ClaimSubject.Annotation);
        var need = (Version: 0, Cause: string.Empty);
        var count = 0;
        var draws = false;
        using var weighed = new MarksInFile(document);
        var pass = new AnnotationPass(document, weighed);
        var restatement = new AnnotationRestatement(document, weighed);

        foreach (var page in pages)
        {
            PdfArray? written = null;
            var left = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var (approximated, missed, cut) = (0, TextLook.None, 0);

            for (var i = 0; i < page.Array.Count; i++)
            {
                if (!page.IsTaken(i) || pass.Read(page.Index, page.Id, page.Array[i], i) is not { } annotation || !Lacks(annotation)
                    || isLeft?.Invoke(restatement.SourceOf(annotation)) == true)
                {
                    continue;
                }

                if (!restatement.IsDrawn(annotation) || page.Array[i].AsDictionary() is not { } held)
                {
                    var kind = annotation is PdfOtherAnnotation ? "of another kind" : $"{annotation.Subtype}";
                    left[kind] = left.GetValueOrDefault(kind) + 1;
                    continue;
                }

                var redrawn = restatement.Of(annotation, page.Page, judge, fonts);
                var draft = redrawn.Draft;
                var drawn = held.Clone();
                draws |= draft.Appearance is AnnotationAppearance.Saved;
                approximated += redrawn.IsApproximated ? 1 : 0;
                missed |= redrawn.Missed;
                cut += draft.Reports.Count;

                if (redrawn.Rect is { } area)
                {
                    drawn.Set(AnnotationKeys.Rect, AnnotationWriter.CornersOf(area));
                }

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
                var changed = page.Page.Dictionary.Clone();
                changed.Set(AnnotationKeys.Annots, written);
                document.SetObject(page.Id, changed);
            }

            foreach (var (kind, number) in reports ? left : [])
            {
                Report(page, PdfOperationCode.AnnotateAppearanceNotDrawn, $"{number} annotation(s) ({kind}) of the page have no appearance, and were given none.");
            }

            if (approximated > 0)
            {
                Report(page, PdfOperationCode.AnnotateAppearanceApproximated, $"{approximated} annotation(s) of the page ask for a border, a caption, a line or a style of text the library does not draw, and were drawn as near to it as it does.{NamesOf(missed)}");
            }

            if (cut > 0)
            {
                Report(page, PdfOperationCode.AnnotateTextCut, $"{cut} free text(s) of the page do not fit in their area, and are drawn as far as whole lines do.");
            }
        }

        if (count > 0)
        {
            document.Claims.Settle(judge, draws);
            document.Require(need.Version, need.Cause);
            document.Changes!.Note(PageChanges.Annotations);
        }

        return count;

        // In the order of the kinds, whatever that of the annotations.
        static string NamesOf(TextLook missed) => missed == TextLook.None
            ? string.Empty
            : $" Of how their texts are to look, not honored: {string.Join(", ", Enum.GetValues<TextLook>().Where(look => look != TextLook.None && missed.HasFlag(look)).Select(NameOf))}.";

        static string NameOf(TextLook look) => look switch
        {
            TextLook.Other => "a property the library does not draw",
            TextLook.Height => "the line height",
            _ => $"the {look.ToString().ToLowerInvariant()}",
        };

        void Report(PageAnnotations page, PdfOperationCode code, FormattableString message) =>
            document.Report(new PdfOperationEntry(code, FormattableString.Invariant(message), page.Index, page.Id));
    }
}
