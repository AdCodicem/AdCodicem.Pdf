using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The annotations one call put a mark on its pages as (<see cref="MarkForm.Annotation"/>), one on each: <c>Watermark</c> annotations over the whole page, that no
/// reader moves nor opens.
/// </summary>
/// <remarks>
/// They are the document's from the call, in its structure where it has one. What depends on the page — where it is, what the mark's fields say, what it draws — is
/// written by the save (<see cref="PageEditWriter"/>), from the page as it is then, and so is what names the mark in the file (<see cref="PageMarks"/>).
/// </remarks>
internal sealed class MarkAnnotations
{
    private static readonly PdfRectangle Placeholder = new(0, 0, 1, 1);

    private readonly Dictionary<int, Pair> _byPage = new(SeededComparer.Instance);

    private MarkAnnotations()
    {
    }

    /// <summary>Gets what a mark drawn in the content of its pages has.</summary>
    public static MarkAnnotations None { get; } = new();

    /// <summary>Gives the annotation the mark is on the page whose object <paramref name="page"/> numbers; false where it is in the page's content.</summary>
    public bool TryGet(int page, out Pair pair) => _byPage.TryGetValue(page, out pair);

    /// <summary>Puts <paramref name="mark"/> on pages in the form <paramref name="form"/> says: nothing is put, and <see cref="None"/> given, where that is no annotation.</summary>
    /// <param name="document">The document, whose claims let it through.</param>
    /// <param name="mark">The mark.</param>
    /// <param name="form">Its form.</param>
    /// <param name="layers">The layers it is in: one at most.</param>
    /// <param name="pages">The numbers of the pages' objects, each once.</param>
    /// <exception cref="InvalidOperationException">The document's structure takes no element more: the caller undoes what was put.</exception>
    public static MarkAnnotations Put(PdfDocument document, PdfMark mark, MarkForm form, PdfObjectId[] layers, ReadOnlySpan<int> pages)
    {
        if (form != MarkForm.Annotation)
        {
            return None;
        }

        var put = new MarkAnnotations();

        foreach (var (id, index) in Located(document, pages))
        {
            var before = document.ChangeState;
            var page = (PdfDictionary)document.GetObject(id);
            var tag = AnnotationTag.For(document, id, page);
            var annotation = new PdfDictionary(10);
            annotation.Set(PdfName.Type, AnnotationKeys.Annot);
            annotation.Set(PdfName.Subtype, PdfName.Get(PdfAnnotationSubtype.Watermark.Value));
            annotation.Set(AnnotationKeys.Rect, ToArray(Placeholder));
            annotation.Set(AnnotationKeys.F, PdfInteger.Create((int)FlagsOf(mark.Visibility)));
            annotation.Set(AnnotationKeys.P, document.ReferenceTo(id));

            if (layers is [var layer])
            {
                annotation.Set(AnnotationKeys.OC, document.ReferenceTo(layer));
            }

            tag?.Mark(annotation);
            var appearance = document.AddObject(new PdfFormWriter(Placeholder).Finish());
            annotation.Set(AnnotationKeys.AP, AppearanceOf(appearance));
            var added = document.AddObject(annotation);
            _ = AnnotationWriter.List(document, id, added, tag);

            if (tag is not null)
            {
                document.PutInStructure(added.Id, () => tag.Put(index, added, isLink: false));
            }

            document.Annotations.Placed(before);
            put._byPage.Add(id.Number, new Pair(id, added.Id, appearance.Id));
        }

        return put;
    }

    /// <summary>Takes annotations that marks are off their pages, and out of the document's structure.</summary>
    /// <param name="document">The document.</param>
    /// <param name="annotations">Each annotation, and the page it is on.</param>
    public static void Remove(PdfDocument document, IReadOnlyCollection<(PdfObjectId Page, PdfObjectId Annotation)> annotations)
    {
        if (annotations.Count == 0)
        {
            return;
        }

        HashSet<PdfObjectId> removed = [.. annotations.Select(static taken => taken.Annotation)];
        TakeOutOfStructure(document, removed);
        HashSet<PdfObjectId> pages = [.. annotations.Select(static taken => taken.Page)];

        foreach (var id in pages)
        {
            var page = ((PdfDictionary)document.GetObject(id)).Clone();
            var isListed = page.GetRaw(AnnotationKeys.Annots) is PdfReference;
            var kept = new PdfArray((page.GetArray(AnnotationKeys.Annots) ?? []).Where(entry => entry is not PdfReference reference || !removed.Contains(reference.Target())));

            if (kept.Count > 0)
            {
                page.Set(AnnotationKeys.Annots, kept);
            }
            else
            {
                _ = page.Remove(AnnotationKeys.Annots);
            }

            if (!kept.Any(static entry => entry.AsDictionary() is { } left && PageMarks.IsAnnotation(left)))
            {
                _ = page.Remove(PageMarks.Key);

                // One put since the document was opened says so once it is saved; those removed are not of these any more.
                var isMarked = document.Changes?.PageEdits.GetValueOrDefault(id.Number)?.InOrder().OfType<PageEdit.PlacedMark>()
                    .Any(placed => placed.Annotations.TryGet(id.Number, out _)) == true;

                if (!isMarked && document.Changes!.TakeOrderByMark(id.Number, out var order))
                {
                    AnnotationTag.GiveBackOrder(page, order);
                }
            }

            if (document.Reader.GetObject(id) is PdfDictionary file && (file.GetArray(AnnotationKeys.Annots) ?? []) is var had
                && PdfObjectComparer.Compare(had, kept) == PdfObjectComparison.Identical)
            {
                if (file.GetRaw(AnnotationKeys.Annots) is PdfReference list)
                {
                    // The list other pages may share, which adding to it had written in the page.
                    if (!isListed)
                    {
                        document.Changes!.GiveBackList(had);
                    }

                    page.Set(AnnotationKeys.Annots, list);
                }
            }

            document.SetObject(id, page);

            if (PdfObjectComparer.Compare(document.Reader.GetObject(id), page) == PdfObjectComparison.Identical)
            {
                document.Changes!.Forget(id.Number);
            }
        }
    }

    /// <summary>Takes annotations that marks are out of the document's structure; nothing where that fails.</summary>
    public static void TakeOutOfStructure(PdfDocument document, HashSet<PdfObjectId> removed)
    {
        if (removed.Count > 0)
        {
            document.TakeOutOfStructure(removed, () => PruneStructure(document, removed));
        }
    }

    private static void PruneStructure(PdfDocument document, HashSet<PdfObjectId> removed)
    {
        if (AnnotationTag.Holds(document))
        {
            AnnotationStructure.Keep(document, removed);
            return;
        }

        // The whole structure is gone through for several: a caller that replaces the mark of each page by a call of its own would have it gone through at each.
        if (!AnnotationTag.IsTagged(document) || (removed.Count == 1 && AnnotationTag.Take(document, removed.Single())))
        {
            return;
        }

        var before = document.MarkChanges();

        try
        {
            AnnotationStructure.Remove(document, removed, new(SeededComparer.Instance));
        }
        catch
        {
            document.RestoreChanges(before);
            throw;
        }
    }

    /// <summary>Gives <paramref name="annotation"/>, put by <see cref="Put"/> and maybe changed since with its page, as the save writes it.</summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="appearance">The object its appearance is.</param>
    /// <param name="area">What it covers.</param>
    /// <param name="record">What names the mark.</param>
    public static PdfDictionary Written(PdfDictionary annotation, PdfReference appearance, PdfRectangle area, PdfDictionary record)
    {
        var written = Placed(annotation, appearance, area);
        written.Set(PageMarks.Key, record);
        return written;
    }

    /// <summary>Gives <paramref name="annotation"/> with what draws it, and what it covers.</summary>
    public static PdfDictionary Placed(PdfDictionary annotation, PdfReference appearance, PdfRectangle area)
    {
        var placed = annotation.Clone();
        placed.Set(AnnotationKeys.Rect, ToArray(area));
        placed.Set(AnnotationKeys.AP, AppearanceOf(appearance));
        return placed;
    }

    /// <summary>Gives the flags of a mark seen where <paramref name="visibility"/> says, on paper or on the screen: one seen everywhere is no annotation.</summary>
    private static PdfAnnotationFlags FlagsOf(PdfVisibility visibility) =>
        PdfAnnotationFlags.ReadOnly | PdfAnnotationFlags.Locked | (visibility == PdfVisibility.OnlyWhenPrinted ? PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView : PdfAnnotationFlags.None);

    private static PdfDictionary AppearanceOf(PdfReference form)
    {
        var appearances = new PdfDictionary(1);
        appearances.Set(AnnotationKeys.N, form);
        return appearances;
    }

    private static PdfArray ToArray(PdfRectangle area) =>
        new([PdfPageCollection.Number(area.Left), PdfPageCollection.Number(area.Bottom), PdfPageCollection.Number(area.Right), PdfPageCollection.Number(area.Top)]);

    /// <summary>Gives the pages <paramref name="pages"/> numbers, in the document's order, each where it is listed first.</summary>
    private static List<(PdfObjectId Id, PdfPageIndex Index)> Located(PdfDocument document, ReadOnlySpan<int> pages)
    {
        var sought = new HashSet<int>(pages.Length, SeededComparer.Instance);

        foreach (var page in pages)
        {
            _ = sought.Add(page);
        }

        var list = document.Pages.Listed();
        var located = new List<(PdfObjectId, PdfPageIndex)>(pages.Length);

        for (var index = 0; index < list.Count && sought.Count > 0; index++)
        {
            if (sought.Remove(list[index].Id.Number))
            {
                located.Add((list[index].Id, (PdfPageIndex)index));
            }
        }

        return located;
    }

    /// <summary>An annotation a mark is on a page.</summary>
    /// <param name="Page">The page's object.</param>
    /// <param name="Annotation">The annotation's object.</param>
    /// <param name="Appearance">The object the save draws the mark in place of.</param>
    internal readonly record struct Pair(PdfObjectId Page, PdfObjectId Annotation, PdfObjectId Appearance);
}
