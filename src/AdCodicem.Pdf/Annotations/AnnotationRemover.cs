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
            var (page, position) = Locate(document, annotation);
            return Remove(document, [PageAnnotations.Of(document, page, read => read.Source!.Position == position, takesPopups: true, cascades: true)!]);
        });
    }

    /// <summary>Takes out the annotations of a filter.</summary>
    /// <returns>How many are taken out.</returns>
    public static int Remove(PdfDocument document, PdfAnnotationFilter filter)
    {
        ThrowIfUnwritable(document, Encrypted);
        return Reading(document, () => Remove(document, Chosen(document, filter, filter.Takes, cascades: true)));
    }

    /// <summary>Has <paramref name="edit"/> read the document as one walk, whose object streams are decoded again within the reader's guard.</summary>
    public static int Reading(PdfDocument document, Func<int> edit)
    {
        document.Reader.BeginWalk("edit of the annotations");

        try
        {
            return edit();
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
    public static void ThrowIfWidgets(PdfAnnotationFilter filter)
    {
        if (filter.Subtypes.Contains(PdfAnnotationSubtype.Widget))
        {
            throw new ArgumentException("The filter names the faces of form fields (Widget), which a field cannot do without: name other subtypes.", nameof(filter));
        }
    }

    /// <summary>
    /// Gives the pages of <paramref name="filter"/> with annotations <paramref name="choice"/> takes, and, where it <paramref name="cascades"/>, what goes
    /// with those.
    /// </summary>
    /// <exception cref="InvalidOperationException">A page with some is no object of its own, or the filter's condition changed the document.</exception>
    public static List<PageAnnotations> Chosen(PdfDocument document, PdfAnnotationFilter filter, Func<PdfAnnotation, bool> choice, bool cascades)
    {
        ThrowIfWidgets(filter);
        var pages = new List<PageAnnotations>();
        var walked = new HashSet<PdfObjectId>();
        var takesPopups = filter.Subtypes.Contains(PdfAnnotationSubtype.Popup);
        var state = document.ChangeState;

        foreach (var index in filter.Pages.Resolve(document, "The filter", nameof(filter), out _))
        {
            // A page the tree lists twice holds its annotations once.
            if (document.Pages[(PdfPageIndex)index].Id is { } id && !walked.Add(id))
            {
                continue;
            }

            if (PageAnnotations.Of(document, index, choice, takesPopups, cascades) is { } taken)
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
        if (pages.Count == 0)
        {
            return 0;
        }

        var pins = PinsOf(pages);

        if (pins.Count > 0)
        {
            document.Attachments.Unpin(pins, () => Edit(document, pages));
        }
        else
        {
            _ = AsOne(document, () =>
            {
                Edit(document, pages);
                return true;
            });
        }

        return pages.Sum(static page => page.Count);
    }

    /// <summary>Makes an edit of several objects one: undone whole where any part of it throws.</summary>
    public static T AsOne<T>(PdfDocument document, Func<T> edit)
    {
        var mark = document.MarkChanges();

        try
        {
            return edit();
        }
        catch
        {
            document.RestoreChanges(mark);
            document.Annotations.ForgetUnmade();
            throw;
        }
    }

    /// <summary>Takes the annotations out: the edits of <see cref="Remove(PdfDocument, PdfAnnotationFilter)"/> but for the files pinned, undone by the caller where one throws.</summary>
    private static void Edit(PdfDocument document, List<PageAnnotations> pages)
    {
        var removed = new HashSet<PdfObjectId>();

        foreach (var page in pages)
        {
            removed.UnionWith(page.Removed);
        }

        var references = new AnnotationReferences(document, removed);
        var letGo = new List<PdfObject>(removed.Count);

        foreach (var page in pages)
        {
            Unlist(document, page, references);
        }

        AnnotationStructure.Remove(document, removed);

        foreach (var id in removed)
        {
            letGo.Add(new PdfReference(id));
        }

        OrphanedAdditions.Withdraw(document, letGo, [], document.Annotations.Made, static () => [], static (_, _) => { });
        document.Changes!.Note(PageChanges.Annotations);
    }

    /// <summary>Writes a page without the annotations taken out of it, and those that stay without what names one.</summary>
    private static void Unlist(PdfDocument document, PageAnnotations page, AnnotationReferences references)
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

            if (entry.Resolve() is PdfDictionary annotation && references.Without(annotation) is { } without)
            {
                dropped++;

                if (entry is PdfReference reference)
                {
                    document.SetObject(reference.Target(), without);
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

    private static void Report(PdfDocument document, PageAnnotations page, PdfOperationCode code, string message) =>
        document.Report(new PdfOperationEntry(code, message, page.Index, page.Id));

    /// <summary>Gives the annotations taken that pin a file, as their pages list them.</summary>
    private static List<PdfAttachmentCollection.Pin> PinsOf(List<PageAnnotations> pages)
    {
        var pins = new List<PdfAttachmentCollection.Pin>();

        foreach (var page in pages)
        {
            for (var i = 0; i < page.Array.Count; i++)
            {
                if (page.IsTaken(i) && page.Array[i].AsDictionary() is { } annotation && PdfAttachmentCollection.IsPin(annotation))
                {
                    pins.Add(new PdfAttachmentCollection.Pin(page.Index, page.Array[i]));
                }
            }
        }

        return pins;
    }

    /// <summary>Finds an annotation the caller was given: its page, and its place there now, which an edit since may have moved.</summary>
    /// <exception cref="ArgumentException">It is another document's, or its page no longer lists it.</exception>
    /// <exception cref="InvalidOperationException">Its page is no object of its own.</exception>
    private static (int Page, int Position) Locate(PdfDocument document, PdfAnnotation annotation)
    {
        if (annotation.Source is not { } source || !ReferenceEquals(source.Collection, document.Annotations))
        {
            throw new ArgumentException("The annotation belongs to another document.", nameof(annotation));
        }

        if (source.Holder is not { } holder)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"Page {annotation.Page} is no page object of its own, and its annotations stay: repair the document's page tree first."));
        }

        if (PageOf(document, holder, annotation.Page.Value) is { } page && document.Pages[(PdfPageIndex)page].Dictionary.GetArray(AnnotationKeys.Annots) is { } array)
        {
            // Where it was first: two written in the page may be alike.
            for (var i = -1; i < array.Count; i++)
            {
                var position = i < 0 ? source.Position : i;

                if (position < array.Count && IsThere(array[position], position))
                {
                    return (page, position);
                }
            }
        }

        throw new ArgumentException("The document no longer has the annotation where it was read: it was taken out, or changed since. Read it again.", nameof(annotation));

        bool IsThere(PdfObject entry, int position) => annotation.Id is { } id
            ? entry is PdfReference reference && reference.Target() == id
            : entry is not PdfReference && document.Annotations.Read(annotation.Page, holder, entry, position) is { } read && read with { Source = source } == annotation;
    }

    /// <summary>Gives the index of page <paramref name="id"/>, looked for at <paramref name="first"/> first; null for a page the document no longer has.</summary>
    private static int? PageOf(PdfDocument document, PdfObjectId id, int first)
    {
        if (first < document.Pages.Count && document.Pages[(PdfPageIndex)first].Id == id)
        {
            return first;
        }

        for (var i = 0; i < document.Pages.Count; i++)
        {
            if (document.Pages[(PdfPageIndex)i].Id == id)
            {
                return i;
            }
        }

        return null;
    }
}
