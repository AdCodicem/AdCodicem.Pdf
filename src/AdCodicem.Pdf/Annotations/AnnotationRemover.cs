using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Takes annotations out of a document's pages, with their popups, what answers them and the files they pin, and what names them out of the
/// annotations that stay. What refuses it comes before the first edit.
/// </summary>
/// <remarks>
/// A page is given an <c>/Annots</c> of its own without them. An annotation is an object no more, unless another page lists it too: what still names
/// it, from another page or from the catalog, names nothing, and no save writes it, nor what an edit of the session gave it.
/// </remarks>
internal static class AnnotationRemover
{
    /// <summary>What an entry of an array of annotations weighs where another page shares it: what its number, its state and its place in the page's own take.</summary>
    private const int EntryCost = 128;

    /// <summary>The subtypes PDF names: one of another is hidden by <see cref="PdfAnnotationFlags.Invisible"/>, which says nothing of these.</summary>
    internal static readonly HashSet<PdfAnnotationSubtype> Standard = [.. PdfAnnotationSubtype.KnownValues];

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

    /// <summary>Takes out the annotation at <paramref name="position"/> of a page, which pins a file the caller asked to remove.</summary>
    public static void RemovePin(PdfDocument document, PdfPageIndex page, int position) => _ = Reading(document, () =>
    {
        using var weighed = new MarksInFile(document);
        List<PageAnnotations> pages =
            [PageAnnotations.Of(document, new AnnotationPass(document, weighed), page.Value, read => read.Source!.Position == position, takesPopups: false, static _ => true)!];
        TakeOut(document, pages, ListedElsewhere(document, pages), pages[0].Array[position]);
        return pages[0].Count;
    });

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
            using var weighed = new MarksInFile(document);
            var marks = TakenMarks.Of(document, pages, weighed);

            if (marks.IsEmpty)
            {
                TakeOut(document, pages, ListedElsewhere(document, pages));
            }
            else
            {
                _ = AsOne(document, () =>
                {
                    TakeOut(document, pages, ListedElsewhere(document, pages));
                    marks.Settle();
                    return true;
                });
            }
        }

        return pages.Sum(static page => page.Count);
    }

    /// <summary>Takes out the annotations taken on some pages, with the files they hold: one edit, undone whole where it throws.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">The pages.</param>
    /// <param name="listed">What <see cref="ListedElsewhere"/> gives of them.</param>
    /// <param name="asked">The one that pins a file the caller asked to remove, as its page lists it; null for none.</param>
    /// <param name="drawn">Where the pages now show what they did, which no certification allows, so that the structure follows, certified or not. Null where they do not.</param>
    public static void TakeOut(PdfDocument document, List<PageAnnotations> pages, HashSet<PdfObjectId> listed, PdfObject? asked = null, DrawnInstead? drawn = null)
    {
        var pins = PinsOf(document, pages, listed);

        _ = AsOne(document, () =>
        {
            if (pins.Count > 0)
            {
                document.Attachments.Unpin(pins, () => Edit(document, pages, listed, drawn), asked);
            }
            else
            {
                Edit(document, pages, listed, drawn);
            }

            return true;
        });
    }

    /// <summary>Tells whether an object a page lists is an annotation: a damaged file may list its catalog, which the rest of it needs.</summary>
    private static bool IsAnnotation(PdfObject listed) => listed.AsDictionary() is { } held
        && (held.GetName(PdfName.Type) == AnnotationKeys.Annot
            || (held.GetName(PdfName.Subtype) is { } said && PdfAnnotationSubtype.TryCreate(said.Value, out var subtype) && Standard.Contains(subtype))
            || (!held.ContainsKey(PdfName.Type) && (held.ContainsKey(PdfName.Subtype) || held.ContainsKey(AnnotationKeys.Rect))));

    /// <summary>Gives the annotations taken that a page they are not taken out of lists as well, which stay there, with the popups they name.</summary>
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

                    if (reference.AsDictionary()?.GetRaw(AnnotationKeys.Popup) is PdfReference popup && popup.AsDictionary().GetName(PdfName.Subtype) == AnnotationKeys.Popup)
                    {
                        _ = listed.Add(popup.Target());
                    }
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
    private static void Edit(PdfDocument document, List<PageAnnotations> pages, HashSet<PdfObjectId> listed, DrawnInstead? drawn)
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

        removed.ExceptWith(listed);

        if (drawn is null && AnnotationTag.Holds(document))
        {
            AnnotationStructure.Keep(document, removed);
        }
        else
        {
            AnnotationStructure.Remove(document, removed, drawn);
        }

        // Before what the session gave them is let go: a change of theirs would hold it.
        foreach (var id in removed)
        {
            if (document.GetObject(id) is var held && IsAnnotation(held))
            {
                letGo.Add(held);
                document.RemoveObject(id);
            }
        }

        OrphanedAdditions.Withdraw(document, letGo, [], document.Annotations.Made, static () => [], static (_, _) => { });
        document.Changes!.Note(PageChanges.Annotations);
    }

    /// <summary>Writes a page without the annotations taken out of it, and those that stay without what names one: each once, by <paramref name="read"/>, however many pages list it.</summary>
    /// <param name="document">The document.</param>
    /// <param name="page">The page.</param>
    /// <param name="references">Takes what names those taken out of the others.</param>
    /// <param name="read">The annotations looked at already.</param>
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

        var changed = references.WithoutInPage(page.Page.Dictionary);
        dropped += changed is null ? 0 : 1;
        dropped += references.DropFromActions();
        changed ??= page.Page.Dictionary.Clone();

        if (kept.Count == 0)
        {
            _ = changed.Remove(AnnotationKeys.Annots);
        }
        else
        {
            changed.Set(AnnotationKeys.Annots, kept);
        }

        if (PageMarks.HasAnnotations(changed) && !kept.Any(static entry => entry.AsDictionary() is { } left && PageMarks.IsAnnotation(left)))
        {
            _ = changed.Remove(PageMarks.Key);
        }

        document.SetObject(page.Id, changed);

        if (page.Replies > 0)
        {
            Report(document, page, PdfOperationCode.AnnotateRepliesRemoved, string.Create(
                CultureInfo.InvariantCulture, $"{page.Replies} annotation(s) that answered one taken out of the page went with it, whoever wrote them."));
        }

        if (dropped > 0)
        {
            Report(document, page, PdfOperationCode.AnnotateReferenceDropped, string.Create(
                CultureInfo.InvariantCulture, $"{dropped} annotation(s) or action(s) that stay named one taken out of the page, and name it no more."));
        }
    }

    /// <summary>Writes an annotation that is an object of its own, which stays the stream a file may have made of it.</summary>
    public static void Write(PdfDocument document, PdfReference annotation, PdfDictionary written) =>
        document.SetObject(annotation.Target(), annotation.Resolve() is PdfStream stream ? new PdfStream(written, stream.Data) : written);

    private static void Report(PdfDocument document, PageAnnotations page, PdfOperationCode code, string message) =>
        document.Report(new PdfOperationEntry(code, message, page.Index, page.Id));

    /// <summary>Gives the annotations taken that pin a file, or have associated ones, but those another page still lists, each once, as their pages list them: one written in an array is known by its place there, whatever number of pages name the array.</summary>
    private static List<PdfAttachmentCollection.Pin> PinsOf(PdfDocument document, List<PageAnnotations> pages, HashSet<PdfObjectId> listed)
    {
        var pins = new List<(PdfAttachmentCollection.Pin Pin, (long Array, int Position)? Place)>();
        var met = new HashSet<PdfObjectId>();
        var written = new Dictionary<(long Array, int Position), int>(SeededComparer.Instance);

        foreach (var page in pages)
        {
            for (var i = 0; i < page.Array.Count; i++)
            {
                if (!page.IsTaken(i) || page.Array[i].AsDictionary() is not { } annotation || !PdfAttachmentCollection.HoldsFiles(annotation))
                {
                    continue;
                }

                (long Array, int Position)? place = null;

                if (page.Array[i] is PdfReference pin)
                {
                    if (listed.Contains(pin.Target()) || !met.Add(pin.Target()))
                    {
                        continue;
                    }
                }
                else if (ArrayOf(page.Page) is { } array)
                {
                    place = (array, i);
                    var taken = written.GetValueOrDefault(place.Value);
                    written[place.Value] = taken + 1;

                    if (taken > 0)
                    {
                        continue;
                    }
                }

                pins.Add((new PdfAttachmentCollection.Pin(page.Index, page.Array[i], annotation), place));
            }
        }

        if (written.Count > 0)
        {
            // One stays where any of the pages that name its array keeps it.
            var pagesOf = new Dictionary<long, int>(SeededComparer.Instance);
            HashSet<PdfObjectId> changed = [.. pages.Select(static page => page.Id)];

            foreach (var page in pages.Select(static page => page.Page).Concat(document.Pages.Where(page => page.Id is not { } id || changed.Add(id))))
            {
                if (ArrayOf(page) is { } array)
                {
                    pagesOf[array] = pagesOf.GetValueOrDefault(array) + 1;
                }
            }

            _ = pins.RemoveAll(pin => pin.Place is { } place && written[place] < pagesOf[place.Array]);
        }

        return pins.ConvertAll(static pin => pin.Pin);

        static long? ArrayOf(PdfPage page) => (page.Dictionary.GetRaw(AnnotationKeys.Annots) as PdfReference)?.Target().Number;
    }
}
