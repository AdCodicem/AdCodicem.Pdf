using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Draws annotations into the pages they are on, each where a viewer shows it, and takes them out as <see cref="AnnotationRemover"/> does: what is seen
/// stays seen, and can no longer be moved, opened or taken out.
/// </summary>
/// <remarks>
/// An appearance is drawn as the form it is: named by the page, neither copied nor read. The save draws it over the page's content, in the order the page
/// listed the annotations, after the marks put before and under those put since (<see cref="PageEdit.PlacedAppearances"/>).
/// </remarks>
internal static class AnnotationFlattener
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AA = PdfName.Get("AA");
    private static readonly PdfName BBox = PdfName.Get("BBox");
    private static readonly PdfName Form = PdfName.Get("Form");
    private static readonly PdfName Matrix = PdfName.Get("Matrix");

    /// <summary>The subtypes PDF names: one of another is hidden by <see cref="PdfAnnotationFlags.Invisible"/>, which says nothing of these.</summary>
    internal static readonly HashSet<PdfAnnotationSubtype> Standard = [.. PdfAnnotationSubtype.KnownValues];

    /// <summary>The kinds that play something, of which a drawing shows a still picture.</summary>
    private static readonly HashSet<PdfAnnotationSubtype> s_played =
        [PdfAnnotationSubtype.Sound, PdfAnnotationSubtype.Movie, PdfAnnotationSubtype.Screen, PdfAnnotationSubtype.ThreeD, PdfAnnotationSubtype.RichMedia];

    /// <summary>Flattens the annotations <paramref name="options"/> asks for.</summary>
    /// <returns>How many are drawn.</returns>
    public static int Flatten(PdfDocument document, PdfFlattenOptions options, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts)
    {
        AnnotationRemover.ThrowIfUnwritable(document, "The document is encrypted: no annotation of it is flattened, since the library cannot save it yet.");
        ThrowIfLinks(options);
        return AnnotationRemover.Reading(document, () =>
        {
            var left = new SortedDictionary<(int Page, int Position), bool>();
            var known = new Dictionary<ValueList<PdfQuad>, bool>(ReferenceEqualityComparer.Instance);
            var pages = AnnotationRemover.Chosen(document, options.Filter, annotation => Draws(annotation, options, left, known), annotation => GoesAlong(annotation, options, known), nameof(options));

            return AnnotationRemover.AsOne(document, () =>
            {
                ReportLeft(document, left, pages);
                return pages.Count == 0 ? 0 : Flatten(document, pages, options, policy, fonts);
            });
        });
    }

    /// <summary>Tells whether <paramref name="annotation"/> is seen where <paramref name="mode"/> says (ISO 32000-1, 12.5.3).</summary>
    public static bool IsSeen(PdfAnnotation annotation, PdfFlattenMode mode)
    {
        var flags = annotation.Flags;

        return !flags.HasFlag(PdfAnnotationFlags.Hidden)
            && !(flags.HasFlag(PdfAnnotationFlags.Invisible) && !(annotation.Subtype is { } subtype && Standard.Contains(subtype)))
            && mode switch
            {
                PdfFlattenMode.AsPrinted => flags.HasFlag(PdfAnnotationFlags.Print),
                PdfFlattenMode.AsShown => !flags.HasFlag(PdfAnnotationFlags.NoView),
                _ => flags.HasFlag(PdfAnnotationFlags.Print) || !flags.HasFlag(PdfAnnotationFlags.NoView),
            };
    }

    /// <summary>Refuses a filter that names links, which have nothing to draw and stay as they are.</summary>
    /// <exception cref="ArgumentException">It names them.</exception>
    private static void ThrowIfLinks(PdfFlattenOptions options)
    {
        if (options.Filter.Subtypes.Contains(PdfAnnotationSubtype.Link))
        {
            throw new ArgumentException("The filter names links, which have no drawing to leave on the page: take them out with Remove, or name other subtypes.", nameof(options));
        }
    }

    /// <summary>Tells whether <paramref name="annotation"/> is drawn, and notes in <paramref name="left"/> one the filter takes that is not: true for one not seen, false for one without an appearance.</summary>
    private static bool Draws(PdfAnnotation annotation, PdfFlattenOptions options, SortedDictionary<(int Page, int Position), bool> left, Dictionary<ValueList<PdfQuad>, bool> known)
    {
        // A popup is the viewer's, and goes with what it shows.
        if (annotation is PdfPopupAnnotation or PdfLinkAnnotation or PdfWidgetAnnotation || !options.Filter.Takes(annotation))
        {
            return false;
        }

        if (CanDraw(annotation, options, known))
        {
            return true;
        }

        left[(annotation.Page.Value, annotation.Source!.Position)] = !IsSeen(annotation, options.Mode);
        return false;
    }

    private static bool CanDraw(PdfAnnotation annotation, PdfFlattenOptions options, Dictionary<ValueList<PdfQuad>, bool> known) => IsSeen(annotation, options.Mode)
        && (annotation.HasAppearance || (options.DrawsMissingAppearances && AnnotationRestatement.IsDrawn(annotation, known)));

    /// <summary>
    /// Tells whether <paramref name="annotation"/> goes with the one it is tied to: an answer does, which says nothing without it; another part of a group
    /// is a mark of its own, which stays where it is not drawn.
    /// </summary>
    private static bool GoesAlong(PdfAnnotation annotation, PdfFlattenOptions options, Dictionary<ValueList<PdfQuad>, bool> known) =>
        annotation is not PdfMarkupAnnotation { Parent.Relation: PdfAnnotationRelation.Group } || CanDraw(annotation, options, known);

    /// <summary>Reports the annotations the filter takes that stay, but for those that go with another.</summary>
    private static void ReportLeft(PdfDocument document, SortedDictionary<(int Page, int Position), bool> left, List<PageAnnotations> pages)
    {
        if (left.Count == 0)
        {
            return;
        }

        var changed = pages.ToDictionary(static page => page.Index.Value, SeededComparer.Instance);

        foreach (var page in left.GroupBy(static entry => entry.Key.Page, SeededComparer.Instance))
        {
            var stay = page.Where(entry => !(changed.TryGetValue(page.Key, out var taken) && taken.IsTaken(entry.Key.Position))).Select(static entry => entry.Value).ToArray();
            var id = document.Pages[(PdfPageIndex)page.Key].Id;
            var unseen = stay.Count(static isUnseen => isUnseen);
            var undrawn = stay.Length - unseen;

            if (unseen > 0)
            {
                Report(document, page.Key, id, PdfOperationCode.FlattenHiddenSkipped, string.Create(CultureInfo.InvariantCulture, $"{unseen} annotation(s) of the page are hidden, or not seen where it was asked to be drawn as: they stay annotations."));
            }

            if (undrawn > 0)
            {
                Report(document, page.Key, id, PdfOperationCode.FlattenNoAppearance, string.Create(CultureInfo.InvariantCulture, $"{undrawn} annotation(s) of the page have no appearance, and stay annotations."));
            }
        }
    }

    private static int Flatten(PdfDocument document, List<PageAnnotations> pages, PdfFlattenOptions options, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts)
    {
        if (options.DrawsMissingAppearances)
        {
            _ = MissingAppearances.Draw(document, pages, policy, fonts, reports: false);
        }

        var count = 0;
        var listed = AnnotationRemover.ListedElsewhere(document, pages);
        HashSet<PdfObjectId> gone = [.. pages.SelectMany(static page => page.Removed).Where(id => !listed.Contains(id))];
        var placed = new List<(PdfObjectId Page, (PageEdit.PlacedAppearance Appearance, PdfObject Entry)[] Appearances)>(pages.Count);
        using var weighed = new MarksInFile(document);
        var pass = new AnnotationPass(document, weighed);
        var layers = new Dictionary<PdfObjectId, PdfReference>();
        var tags = new FlattenedTags(document, gone, size => weighed.Weigh(size, "The lists the elements of the document's structure share, gone through again for each, are more than may be read."));

        foreach (var page in pages)
        {
            var appearances = AppearancesOf(document, page, options.Mode, pass, layers, tags);
            count += appearances.Length;

            if (appearances.Length > 0)
            {
                placed.Add((page.Id, appearances));
            }
        }

        tags.Write();
        AnnotationRemover.TakeOut(document, pages, listed);
        tags.WriteKeys();

        foreach (var (page, appearances) in placed)
        {
            var since = document.Changes!.PageEdits.GetValueOrDefault(page.Number, PageEdit.None).Transform;
            var drawn = Array.ConvertAll(appearances, one => one.Appearance with { Mark = tags.MarkOf(page, one.Entry) });
            document.Mark([page.Number], before => new PageEdit.PlacedAppearances(before, drawn, since));
        }

        return count;
    }

    /// <summary>Gives what the annotations taken out of a page are drawn as, in their order, and reports what of them no drawing shows.</summary>
    private static (PageEdit.PlacedAppearance Appearance, PdfObject Entry)[] AppearancesOf(PdfDocument document, PageAnnotations taken, PdfFlattenMode mode, AnnotationPass pass, Dictionary<PdfObjectId, PdfReference> layers, FlattenedTags tags)
    {
        // As the drawing of those that had none left it. The list of pages is not asked: each edit has it made again.
        var array = document.GetObject(taken.Id).AsDictionary().GetArray(AnnotationKeys.Annots)!;
        var appearances = new List<(PageEdit.PlacedAppearance Appearance, PdfObject Entry)>(taken.Count);
        var met = new HashSet<PdfObjectId>();
        var (silenced, stilled) = (0, 0);

        for (var i = 0; i < array.Count; i++)
        {
            // One the page lists again is one.
            if (!taken.IsTaken(i) || (array[i] is PdfReference listed && !met.Add(listed.Target())) || array[i].AsDictionary() is not { } dictionary || pass.Read(taken.Index, taken.Id, array[i], i) is not { } annotation
                || annotation is PdfPopupAnnotation)
            {
                continue;
            }

            silenced += Says(annotation) ? 1 : 0;
            stilled += Plays(annotation, dictionary) ? 1 : 0;

            if (IsSeen(annotation, mode) && Place(document, annotation, dictionary, taken.Rotation, layers) is { } appearance)
            {
                appearances.Add((appearance, array[i]));
                tags.Note(taken.Id, annotation, array[i], dictionary);
            }
        }

        foreach (var (code, message) in Losses(silenced, stilled))
        {
            Report(document, taken.Index.Value, taken.Id, code, message);
        }

        return [.. appearances];
    }

    /// <summary>Tells whether <paramref name="annotation"/> plays something, or acts when it is used.</summary>
    public static bool Plays(PdfAnnotation annotation, PdfDictionary dictionary) =>
        dictionary.ContainsKey(A) || dictionary.ContainsKey(AA) || (annotation.Subtype is { } subtype && s_played.Contains(subtype));

    /// <summary>The words a report says of what a drawing does not show of the annotations of a page: how many had a text, and how many played something.</summary>
    public static IEnumerable<(PdfOperationCode Code, string Message)> Losses(int silenced, int stilled)
    {
        if (silenced > 0)
        {
            yield return (PdfOperationCode.FlattenContentsLost, string.Create(CultureInfo.InvariantCulture, $"{silenced} annotation(s) taken out of the page held a text, or an answer, that their drawing does not show."));
        }

        if (stilled > 0)
        {
            yield return (PdfOperationCode.FlattenActiveContentRemoved, string.Create(CultureInfo.InvariantCulture, $"{stilled} annotation(s) taken out of the page played something, or acted when used: what they looked like alone stays."));
        }
    }

    /// <summary>Tells whether <paramref name="annotation"/> says what it does not show: free text shows what it says.</summary>
    public static bool Says(PdfAnnotation annotation) => annotation is not PdfFreeTextAnnotation
        && (!string.IsNullOrEmpty(annotation.Contents) || annotation is PdfMarkupAnnotation { RichText: not null } or PdfMarkupAnnotation { State: not null });

    /// <summary>Gives where the appearance of <paramref name="annotation"/> goes on its page; null where nothing of it shows.</summary>
    private static PageEdit.PlacedAppearance? Place(PdfDocument document, PdfAnnotation annotation, PdfDictionary dictionary, PdfPageRotation rotation, Dictionary<PdfObjectId, PdfReference> layers)
    {
        // One the save draws has its box alone until then.
        PendingAppearance? pending = null;

        if (FormOf(dictionary) is not { } form)
        {
            return null;
        }

        _ = document.Changes?.TryGetAppearance(form.Target().Number, out pending);

        if (PlacementOf(annotation, dictionary, form, rotation, pending?.Appearance.Box) is not { } placement)
        {
            return null;
        }

        if (pending is null && form.Resolve() is PdfStream stream && !IsForm(stream.Dictionary))
        {
            // An annotation's is one whatever it says; what a page draws is not.
            var said = stream.Dictionary.Clone();
            said.Set(PdfName.Subtype, Form);
            document.SetObject(form.Target(), new PdfStream(said, stream.Data));
        }

        // Named by the page from now on, and by nothing the change set holds.
        _ = document.Annotations.Made.Remove(form.Target());
        return new PageEdit.PlacedAppearance(document.ReferenceTo(form.Target()), placement, LayerOf(document, annotation.Id, dictionary.GetRaw(AnnotationKeys.OC), layers), Mark: null);
    }

    /// <summary>Gives the form an annotation is drawn as, in the state it is in; null for none.</summary>
    public static PdfReference? FormOf(PdfDictionary annotation)
    {
        var normal = annotation.GetDictionary(AnnotationKeys.AP).GetRaw(AnnotationKeys.N);
        var named = normal?.Resolve() is PdfDictionary states && annotation.GetName(AnnotationKeys.AS) is { } state ? states.GetRaw(state) : normal;
        return named is PdfReference form && form.Resolve() is PdfStream ? form : null;
    }

    /// <summary>Tells whether a stream says it is a form XObject.</summary>
    public static bool IsForm(PdfDictionary stream) => stream.GetName(PdfName.Subtype) == Form;

    /// <summary>Gives what is applied before <paramref name="form"/> is drawn, on a page turned by <paramref name="rotation"/>; null where nothing of it shows.</summary>
    /// <param name="annotation">The annotation as it is read.</param>
    /// <param name="dictionary">Its dictionary.</param>
    /// <param name="form">What it is drawn as (<see cref="FormOf"/>).</param>
    /// <param name="rotation">The rotation of its page.</param>
    /// <param name="pending">The box of a form the save draws, which says nothing yet; null for one that is written.</param>
    public static PageMatrix? PlacementOf(PdfAnnotation annotation, PdfDictionary dictionary, PdfReference form, PdfPageRotation rotation, PdfRectangle? pending = null)
    {
        var said = ((PdfStream)form.Resolve()).Dictionary;
        var (box, matrix) = pending is not null ? (pending, PageMatrix.Identity) : (said.GetArray(BBox) is { Count: 4 } sides ? AnnotationReader.AreaOf(sides) : null, MatrixOf(said.GetArray(Matrix)));
        return box is { } drawn && annotation.Area is { } area
            ? AnnotationPlacement.Of(drawn, matrix, area, UprightAnnotation.Is(dictionary) ? rotation : PdfPageRotation.None)
            : null;
    }

    /// <summary>Gives the layer an annotation names, or the membership of layers, which content names as an object of its own; null for none.</summary>
    /// <param name="document">The document.</param>
    /// <param name="annotation">The annotation; null for one written in its page.</param>
    /// <param name="layer">What it names.</param>
    /// <param name="written">The objects made of what annotations hold, by annotation: several pages may list one.</param>
    private static PdfReference? LayerOf(PdfDocument document, PdfObjectId? annotation, PdfObject? layer, Dictionary<PdfObjectId, PdfReference> written)
    {
        if (layer.AsDictionary() is not { } held)
        {
            return null;
        }

        if (layer is PdfReference reference)
        {
            return document.ReferenceTo(reference.Target());
        }

        if (annotation is not { } id)
        {
            return document.AddObject(held.Clone());
        }

        if (!written.TryGetValue(id, out var added))
        {
            written.Add(id, added = document.AddObject(held.Clone()));
        }

        return added;
    }

    /// <summary>Gives the matrix six numbers write; the one that changes nothing for anything else, as viewers take it.</summary>
    private static PageMatrix MatrixOf(PdfArray? numbers) =>
        numbers is { Count: 6 } && numbers[0].AsNumber() is { } a && numbers[1].AsNumber() is { } b && numbers[2].AsNumber() is { } c
        && numbers[3].AsNumber() is { } d && numbers[4].AsNumber() is { } e && numbers[5].AsNumber() is { } f
            ? new PageMatrix(a, b, c, d, e, f)
            : PageMatrix.Identity;

    private static void Report(PdfDocument document, int page, PdfObjectId? id, PdfOperationCode code, string message) =>
        document.Report(new PdfOperationEntry(code, message, (PdfPageIndex)page, id));
}
