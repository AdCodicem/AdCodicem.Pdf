using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Takes annotations out of a document's pages, with their popups, what answers them and the files they pin, and what names them out of the
/// annotations that stay. What refuses it comes before the first edit.
/// </summary>
/// <remarks>
/// A page is given an <c>/Annots</c> of its own without them. An annotation of the file is no longer named rather than freed: another page may list
/// it too, and a full rewrite writes what is named alone. One the annotator put there is withdrawn with its appearance.
/// </remarks>
internal static class AnnotationRemover
{
    /// <summary>What an entry of an array of annotations weighs where another page shares it: what its number, its state and its place in the page's own take.</summary>
    private const int EntryCost = 128;

    private const string Encrypted = "The document is encrypted: no annotation is taken out of it, since the library cannot save it yet.";

    /// <summary>Takes out one annotation.</summary>
    /// <returns>How many are taken out.</returns>
    public static int Remove(PdfDocument document, PdfAnnotation annotation)
    {
        ThrowIfUnwritable(document, Encrypted);

        if (annotation is PdfWidgetAnnotation)
        {
            throw new ArgumentException("The annotation is the face of a form field, which would have none without it.", nameof(annotation));
        }

        return Reading(document, () =>
        {
            using var weighed = new MarksInFile(document);
            var place = document.Annotations.Locate(annotation);
            return Remove(document, [PageAnnotations.Of(document, new AnnotationPass(document, weighed), place.Page.Index.Value, read => read.Source!.Position == place.Position, takesPopups: true, static _ => true)!]);
        });
    }

    /// <summary>Takes out the annotations of a filter.</summary>
    /// <returns>How many are taken out.</returns>
    public static int Remove(PdfDocument document, PdfAnnotationFilter filter)
    {
        ThrowIfUnwritable(document, Encrypted);
        return Reading(document, () => Remove(document, Chosen(document, filter, filter.Takes, static _ => true)));
    }

    /// <summary>
    /// Has <paramref name="edit"/> read the document as one walk, whose object streams are decoded again within the reader's guard: one the guard cut
    /// read a page or an annotation as null, and is refused.
    /// </summary>
    public static int Reading(PdfDocument document, Func<int> edit)
    {
        document.Reader.BeginWalk("edit of the annotations");

        try
        {
            var count = edit();
            DocumentRewriter.ThrowIfCut(document.Reader, document.Reader.WalkCutsAtBegin);
            return count;
        }
        finally
        {
            document.Reader.EndWalk();
        }
    }

    /// <summary>Refuses a document no save writes, and settles its index, before what an edit is made of is read.</summary>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    public static void ThrowIfUnwritable(PdfDocument document, string encrypted)
    {
        if (document.IsEncrypted)
        {
            throw new PdfEncryptedException(encrypted);
        }

        document.SettleIndex();
    }

    /// <summary>Refuses a filter that names the faces of form fields.</summary>
    /// <exception cref="ArgumentException">It names them.</exception>
    private static void ThrowIfWidgets(PdfAnnotationFilter filter, string parameter)
    {
        if (filter.Subtypes.Contains(PdfAnnotationSubtype.Widget))
        {
            throw new ArgumentException("The filter names the faces of form fields (Widget), which a field cannot do without: name other subtypes.", parameter);
        }
    }

    /// <summary>
    /// Gives the pages of <paramref name="filter"/> with annotations <paramref name="choice"/> takes, and what of the
    /// others <paramref name="goesAlong"/> has go with those; nothing where it is null.
    /// </summary>
    /// <exception cref="InvalidOperationException">A page with some is no object of its own, or the filter's condition changed the document.</exception>
    /// <exception cref="PdfLimitExceededException">Pages share arrays of annotations, for more than may be gone through again.</exception>
    public static List<PageAnnotations> Chosen(PdfDocument document, PdfAnnotationFilter filter, Func<PdfAnnotation, bool> choice, Func<PdfAnnotation, bool>? goesAlong, string parameter = "filter")
    {
        ThrowIfWidgets(filter, parameter);
        var pages = new List<PageAnnotations>();
        var walked = new HashSet<PdfObjectId>();
        var arrays = new HashSet<PdfObjectId>();
        using var weighed = new MarksInFile(document);
        var pass = new AnnotationPass(document, weighed);
        var takesPopups = filter.Subtypes.Contains(PdfAnnotationSubtype.Popup);
        var state = document.ChangeState;

        foreach (var index in filter.Pages.Resolve(document, "The filter", parameter, out _))
        {
            // A page the tree lists twice holds its annotations once.
            if (document.Pages[(PdfPageIndex)index].Id is { } id && !walked.Add(id))
            {
                continue;
            }

            // Each page is given an array of its own, however many share one.
            if (document.Pages[(PdfPageIndex)index].Dictionary.GetRaw(AnnotationKeys.Annots) is PdfReference shared && !arrays.Add(shared.Target()))
            {
                weighed.Weigh(
                    shared.AsArray() is { } array ? (array.Count * (long)EntryCost) + PageResources.WeightOf(array) : 0,
                    "The arrays of annotations the document's pages share, each written again for each page, are more than may be read.");
            }

            if (PageAnnotations.Of(document, pass, index, choice, takesPopups, goesAlong) is { } taken)
            {
                pages.Add(taken);
            }
        }

        return document.ChangeState == state
            ? pages
            : throw new InvalidOperationException("The filter's condition changed the document while its annotations were chosen: change it once the call has returned.");
    }

    private static int Remove(PdfDocument document, List<PageAnnotations> pages)
    {
        if (pages.Count > 0)
        {
            TakeOut(document, pages, ListedElsewhere(document, pages));
        }

        return pages.Sum(static page => page.Count);
    }

    /// <summary>Takes out the annotations taken on some pages, with the files they pin: one edit, undone whole where it throws.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">The pages.</param>
    /// <param name="listed">What <see cref="ListedElsewhere"/> gives of them.</param>
    public static void TakeOut(PdfDocument document, List<PageAnnotations> pages, HashSet<PdfObjectId> listed)
    {
        var pins = PinsOf(pages, listed);

        _ = AsOne(document, () =>
        {
            if (pins.Count > 0)
            {
                document.Attachments.Unpin(pins, () => Edit(document, pages, listed));
            }
            else
            {
                Edit(document, pages, listed);
            }

            // Once nothing reads them any more: what still names one, from another page or from the catalog, names nothing, and no full rewrite writes it.
            foreach (var id in pages.SelectMany(static page => page.Removed).Where(id => !listed.Contains(id) && IsAnnotation(document.GetObject(id))))
            {
                document.RemoveObject(id);
            }

            return true;
        });
    }

    /// <summary>Tells whether an object a page lists is an annotation: a damaged file may list its catalog, which the rest of it needs.</summary>
    private static bool IsAnnotation(PdfObject listed) => listed.AsDictionary() is { } held
        && (held.GetName(PdfName.Type) == AnnotationKeys.Annot
            || (held.GetName(PdfName.Subtype) is { } said && PdfAnnotationSubtype.TryCreate(said.Value, out var subtype) && AnnotationFlattener.Standard.Contains(subtype))
            || (!held.ContainsKey(PdfName.Type) && (held.ContainsKey(PdfName.Subtype) || held.ContainsKey(AnnotationKeys.Rect))));

    /// <summary>Gives the annotations taken that a page they are not taken out of lists as well, which stay there.</summary>
    public static HashSet<PdfObjectId> ListedElsewhere(PdfDocument document, List<PageAnnotations> pages)
    {
        HashSet<PdfObjectId> removed = [.. pages.SelectMany(static page => page.Removed)];
        HashSet<PdfObjectId> walked = [.. pages.Select(static page => page.Id)];
        var arrays = new HashSet<PdfObjectId>();
        var listed = new HashSet<PdfObjectId>();

        if (removed.Count == 0)
        {
            return listed;
        }

        foreach (var page in document.Pages)
        {
            if ((page.Id is { } id && !walked.Add(id)) || (page.Dictionary.GetRaw(AnnotationKeys.Annots) is PdfReference shared && !arrays.Add(shared.Target())))
            {
                continue;
            }

            foreach (var entry in page.Dictionary.GetArray(AnnotationKeys.Annots) ?? [])
            {
                if (entry is PdfReference reference && removed.Contains(reference.Target()))
                {
                    _ = listed.Add(reference.Target());
                }
            }
        }

        return listed;
    }

    /// <summary>Makes an edit of several objects one: undone whole where any part of it throws.</summary>
    public static T AsOne<T>(PdfDocument document, Func<T> edit)
    {
        var mark = document.MarkChanges();
        PdfObjectId[] before = [.. document.Annotations.Made];

        try
        {
            var made = edit();

            // Within a walk alone, which the callers that write what they read begin.
            DocumentRewriter.ThrowIfCut(document.Reader, document.Reader.WalkCutsAtBegin);
            return made;
        }
        catch
        {
            document.RestoreChanges(mark);
            document.Annotations.Made.UnionWith(before);
            throw;
        }
    }

    /// <summary>Takes the annotations out: the edits of <see cref="Remove(PdfDocument, PdfAnnotationFilter)"/> but for the files pinned, undone by the caller where one throws.</summary>
    private static void Edit(PdfDocument document, List<PageAnnotations> pages, HashSet<PdfObjectId> listed)
    {
        var removed = new HashSet<PdfObjectId>();

        foreach (var page in pages)
        {
            removed.UnionWith(page.Removed);
        }

        var references = new AnnotationReferences(document, removed);
        var letGo = new List<PdfObject>(removed.Count);
        var read = new HashSet<PdfObjectId>();

        foreach (var page in pages)
        {
            Unlist(document, page, references, read);
        }

        foreach (var id in removed)
        {
            letGo.Add(new PdfReference(id));
        }

        removed.ExceptWith(listed);
        AnnotationStructure.Remove(document, removed);

        OrphanedAdditions.Withdraw(document, letGo, [], document.Annotations.Made, static () => [], static (_, _) => { });
        document.Changes!.Note(PageChanges.Annotations);
    }

    /// <summary>Writes a page without the annotations taken out of it, and those that stay without what names one: each once, by <paramref name="read"/>, however many pages list it.</summary>
    private static void Unlist(PdfDocument document, PageAnnotations page, AnnotationReferences references, HashSet<PdfObjectId> read)
    {
        var kept = new PdfArray(page.Array.Count - page.Count);
        var dropped = 0;

        for (var i = 0; i < page.Array.Count; i++)
        {
            if (page.IsTaken(i))
            {
                continue;
            }

            var entry = page.Array[i];

            if ((entry is not PdfReference listed || read.Add(listed.Target())) && entry.AsDictionary() is { } annotation && references.Without(annotation) is { } without)
            {
                dropped++;

                if (entry is PdfReference reference)
                {
                    Write(document, reference, without);
                }
                else
                {
                    entry = without;
                }
            }

            kept.Add(entry);
        }

        dropped += references.DropFromActions();
        var changed = page.Page.Clone();

        if (kept.Count == 0)
        {
            _ = changed.Remove(AnnotationKeys.Annots);
        }
        else
        {
            changed.Set(AnnotationKeys.Annots, kept);
        }

        document.SetObject(page.Id, changed);

        if (page.Replies > 0)
        {
            Report(document, page, PdfOperationCode.AnnotationRepliesRemoved, string.Create(
                CultureInfo.InvariantCulture, $"{page.Replies} annotation(s) that answered one taken out of the page went with it, whoever wrote them."));
        }

        if (dropped > 0)
        {
            Report(document, page, PdfOperationCode.AnnotationReferenceDropped, string.Create(
                CultureInfo.InvariantCulture, $"{dropped} annotation(s) or action(s) that stay named one taken out of the page, and name it no more."));
        }
    }

    /// <summary>Writes an annotation that is an object of its own, which stays the stream a file may have made of it.</summary>
    public static void Write(PdfDocument document, PdfReference annotation, PdfDictionary written) =>
        document.SetObject(annotation.Target(), annotation.Resolve() is PdfStream stream ? new PdfStream(written, stream.Data) : written);

    private static void Report(PdfDocument document, PageAnnotations page, PdfOperationCode code, string message) =>
        document.Report(new PdfOperationEntry(code, message, page.Index, page.Id));

    /// <summary>Gives the annotations taken that pin a file, but those another page still lists, each once, as their pages list them.</summary>
    private static List<PdfAttachmentCollection.Pin> PinsOf(List<PageAnnotations> pages, HashSet<PdfObjectId> listed)
    {
        var pins = new List<PdfAttachmentCollection.Pin>();
        var met = new HashSet<PdfObjectId>();

        foreach (var page in pages)
        {
            for (var i = 0; i < page.Array.Count; i++)
            {
                if (page.IsTaken(i) && page.Array[i].AsDictionary() is { } annotation && PdfAttachmentCollection.IsPin(annotation)
                    && (page.Array[i] is not PdfReference pin || (!listed.Contains(pin.Target()) && met.Add(pin.Target()))))
                {
                    pins.Add(new PdfAttachmentCollection.Pin(page.Index, page.Array[i]));
                }
            }
        }

        return pins;
    }
}
