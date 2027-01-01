using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Layers;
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
    private static readonly PdfName BBox = PdfName.Get("BBox");
    private static readonly PdfName Form = PdfName.Get("Form");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
    private static readonly PdfName Matrix = PdfName.Get("Matrix");

    /// <summary>Flattens the annotations <paramref name="options"/> asks for.</summary>
    /// <returns>How many are drawn.</returns>
    public static int Flatten(PdfDocument document, PdfFlattenOptions options, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts)
    {
        AnnotationRemover.ThrowIfUnwritable(document, "The document is encrypted: no annotation of it is flattened, since the library cannot save it yet.");
        ThrowIfLinks(options);
        return AnnotationRemover.Reading(document, () =>
        {
            var left = new SortedDictionary<(int Page, int Position), bool>();
            using var weighed = new MarksInFile(document);
            var restatement = new AnnotationRestatement(document, weighed);
            var choice = new Choice(options, options.KeepsLayers ? null : new HiddenLayers(document, options.Mode), restatement);
            var pages = AnnotationRemover.Chosen(document, options.Filter, annotation => Draws(annotation, choice, left), annotation => GoesAlong(annotation, choice), nameof(options));

            return AnnotationRemover.AsOne(document, () =>
            {
                ReportLeft(document, left, pages);
                return pages.Count == 0 ? 0 : Flatten(document, pages, options, choice.Hidden, policy, fonts);
            });
        });
    }

    /// <summary>Tells whether <paramref name="annotation"/> is seen where <paramref name="mode"/> says (ISO 32000-1, 12.5.3).</summary>
    public static bool IsSeen(PdfAnnotation annotation, PdfFlattenMode mode)
    {
        var flags = annotation.Flags;

        return !flags.HasFlag(PdfAnnotationFlags.Hidden)
            && !(flags.HasFlag(PdfAnnotationFlags.Invisible) && !(annotation.Subtype is { } subtype && AnnotationRemover.Standard.Contains(subtype)))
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
    private static bool Draws(PdfAnnotation annotation, Choice choice, SortedDictionary<(int Page, int Position), bool> left)
    {
        // A popup is the viewer's, and goes with what it shows.
        if (annotation is PdfPopupAnnotation or PdfLinkAnnotation or PdfWidgetAnnotation || !choice.Options.Filter.Takes(annotation))
        {
            return false;
        }

        if (Settles(annotation, choice))
        {
            return true;
        }

        left[(annotation.Page.Value, annotation.Source!.Position)] = !IsSeen(annotation, choice.Options.Mode);
        return false;
    }

    /// <summary>What decides which annotations are taken out of the pages.</summary>
    /// <param name="Options">How the document is flattened.</param>
    /// <param name="Hidden">What its layers hide; null where they go on deciding.</param>
    /// <param name="Restatement">What draws those that have no appearance.</param>
    private sealed record Choice(PdfFlattenOptions Options, HiddenLayers? Hidden, AnnotationRestatement Restatement);

    /// <summary>Tells whether <paramref name="annotation"/> is drawn, or goes undrawn with a layer that is not shown.</summary>
    private static bool Settles(PdfAnnotation annotation, Choice choice) => IsSeen(annotation, choice.Options.Mode)
        && (annotation.HasAppearance || choice.Hidden?.Hide(choice.Restatement.SourceOf(annotation)) == true
            || (choice.Options.DrawsMissingAppearances && choice.Restatement.IsDrawn(annotation)));

    /// <summary>
    /// Tells whether <paramref name="annotation"/> goes with the one it is tied to: an answer does, which says nothing without it; another part of a group
    /// is a mark of its own, which stays where it is not drawn.
    /// </summary>
    private static bool GoesAlong(PdfAnnotation annotation, Choice choice) =>
        !AnnotationReader.IsGrouped(choice.Restatement.SourceOf(annotation)) || Settles(annotation, choice);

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

    private static int Flatten(PdfDocument document, List<PageAnnotations> pages, PdfFlattenOptions options, HiddenLayers? hidden, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts)
    {
        if (options.DrawsMissingAppearances)
        {
            _ = MissingAppearances.Draw(document, pages, policy, fonts, reports: false, isLeft: hidden is null ? null : hidden.Hide);
        }

        var count = 0;
        using var weighed = new MarksInFile(document);
        var marks = TakenMarks.Of(document, pages, weighed);
        marks.DrawInPages(keepsLayers: hidden is null);
        var listed = AnnotationRemover.ListedElsewhere(document, pages);
        HashSet<PdfObjectId> gone = [.. pages.SelectMany(static page => page.Removed).Where(id => !listed.Contains(id))];
        var placed = new List<(PdfObjectId Page, (PageEdit.PlacedAppearance Appearance, PdfObject Entry)[] Appearances)>(pages.Count);
        var pass = new AnnotationPass(document, weighed);
        var layers = new Dictionary<PdfObjectId, PdfReference>();
        var descriptions = new DefaultDescription(document, (_, size) => weighed.Weigh(size, "The forms the document's stamps share, gone through again for each, are more than may be read."));
        var tags = new FlattenedTags(document, gone, descriptions, size => weighed.Weigh(size, "The lists the elements of the document's structure share, gone through again for each, are more than may be read."));

        // Another page may list the same annotation, whose form is then not one page's; one written in a list was given its form in a list of its page's own.
        HashSet<PdfObjectId> met = [];
        HashSet<PdfObjectId> alone = [.. gone];
        alone.ExceptWith(pages.SelectMany(static page => page.Removed).Where(id => !met.Add(id)));
        var named = OrphanedAdditions.NamedOnce(document, document.Annotations.Made);

        var losses = new List<(PageAnnotations Page, Lost Lost, int Dropped)>(pages.Count);

        foreach (var page in pages)
        {
            var (appearances, lost, dropped) = AppearancesOf(document, page, options.Mode, pass, layers, hidden, tags, descriptions, alone, named);
            losses.Add((page, lost, dropped));
            count += appearances.Length;

            if (appearances.Length > 0)
            {
                placed.Add((page.Id, appearances));
            }
        }

        tags.Write();
        ReportLost(document, losses, tags);
        AnnotationRemover.TakeOut(document, pages, listed, drawn: placed.Count > 0
            ? new DrawnInstead(tags.Elements, [.. placed.SelectMany(static page => page.Appearances).Select(static one => one.Appearance.Form.Target())])
            : null);
        tags.WriteKeys();

        foreach (var (page, appearances) in placed)
        {
            var since = document.Changes!.PageEdits.GetValueOrDefault(page.Number, PageEdit.None).Transform;
            var drawn = Array.ConvertAll(appearances, one => one.Appearance with { Mark = tags.MarkOf(page, one.Entry) });
            document.Mark([page.Number], before => new PageEdit.PlacedAppearances(before, drawn, since));
        }

        // Once the pages draw them: a layer one brought is used still.
        marks.Settle();

        return count;
    }

    /// <summary>Gives what the annotations taken out of a page are drawn as, in their order, what of them no drawing shows, and how many are drawn nowhere.</summary>
    private static ((PageEdit.PlacedAppearance Appearance, PdfObject Entry)[] Appearances, Lost Lost, int Dropped) AppearancesOf(PdfDocument document, PageAnnotations taken, PdfFlattenMode mode, AnnotationPass pass, Dictionary<PdfObjectId, PdfReference> layers, HiddenLayers? hidden, FlattenedTags tags, DefaultDescription descriptions, HashSet<PdfObjectId> alone, HashSet<PdfObjectId> named)
    {
        // As the drawing of those that had none left it. The list of pages is not asked: each edit has it made again.
        var array = document.GetObject(taken.Id).AsDictionary().GetArray(AnnotationKeys.Annots)!;
        var appearances = new List<(PageEdit.PlacedAppearance Appearance, PdfObject Entry)>(taken.Count);
        var met = new HashSet<PdfObjectId>();
        var (lost, dropped) = (default(Lost), 0);

        for (var i = 0; i < array.Count; i++)
        {
            // One the page lists again is one.
            if (!taken.IsTaken(i) || (array[i] is PdfReference listed && !met.Add(listed.Target())) || array[i].AsDictionary() is not { } dictionary || pass.Read(taken.Index, taken.Id, array[i], i) is not { } annotation
                || annotation is PdfPopupAnnotation)
            {
                continue;
            }

            lost = lost.With(descriptions, annotation, dictionary);

            if (hidden?.Hide(dictionary) == true)
            {
                dropped++;
                continue;
            }

            if (IsSeen(annotation, mode) && Place(document, annotation, dictionary, taken.Rotation, hidden is null ? layers : null, hidden, annotation.Id is not { } id || alone.Contains(id) ? named : []) is { } appearance)
            {
                appearances.Add((appearance, array[i]));
                tags.Note(taken.Id, annotation, array[i], dictionary);
            }
        }

        return ([.. appearances], lost, dropped);
    }

    /// <summary>Reports what of the annotations taken out neither a drawing shows nor the structure says.</summary>
    private static void ReportLost(PdfDocument document, List<(PageAnnotations Page, Lost Lost, int Dropped)> losses, FlattenedTags tags)
    {
        foreach (var (page, lost, dropped) in losses)
        {
            foreach (var (code, message) in (lost with { Silenced = lost.Silenced - tags.SaidOn(page.Id) }).Entries())
            {
                Report(document, page.Index.Value, page.Id, code, message);
            }

            if (dropped > 0)
            {
                Report(document, page.Index.Value, page.Id, PdfOperationCode.FlattenHiddenLayerDropped, string.Create(
                    CultureInfo.InvariantCulture, $"{dropped} annotation(s) taken out of the page were in a layer that is not shown, and are drawn nowhere."));
            }
        }
    }

    /// <summary>What the layers of a document hide where it is flattened for good.</summary>
    private sealed class HiddenLayers(PdfDocument document, PdfFlattenMode mode)
    {
        private readonly LayerReader _reader = document.Layers.Reader;
        private readonly PdfLayerVisibility _shown = document.Layers.VisibilityFor(mode == PdfFlattenMode.AsPrinted ? PdfLayerEvent.Print : PdfLayerEvent.View);

        /// <summary>The forms written again in no layer, by the one each was.</summary>
        private readonly Dictionary<PdfObjectId, PdfReference> _settled = [];

        /// <summary>Tells whether <paramref name="annotation"/>, or what it looks like, is in a layer that is not shown.</summary>
        public bool Hide(PdfDictionary annotation) => IsHidden(annotation) || (FormOf(annotation)?.Resolve() is PdfStream form && IsHidden(form.Dictionary));

        /// <summary>Gives <paramref name="form"/>, which is shown, in no layer: one of its own, which an annotation that stays may look like too.</summary>
        public PdfReference Settled(PdfReference form)
        {
            if (form.Resolve() is not PdfStream stream || !stream.Dictionary.ContainsKey(AnnotationKeys.OC))
            {
                return form;
            }

            // The structure names the content of one it tags, which is drawn once in a valid file: a copy would be read by nobody. An annotation that stays and looks like it, which no
            // valid file has, is then in its own layer alone.
            if (stream.Dictionary.ContainsKey(StructParents))
            {
                document.SetObject(form.Target(), new PdfStream(stream.Dictionary.CloneWithout(AnnotationKeys.OC), stream.Data));
                return form;
            }

            if (!_settled.TryGetValue(form.Target(), out var settled))
            {
                _settled.Add(form.Target(), settled = document.AddObject(new PdfStream(stream.Dictionary.CloneWithout(AnnotationKeys.OC), stream.Data)));
            }

            return settled;
        }

        private bool IsHidden(PdfDictionary held) => held.GetRaw(AnnotationKeys.OC) is { } layer && _reader.ConditionOf(layer) is { } condition && !_shown.Shows(condition);
    }

    /// <summary>Gives where the appearance of <paramref name="annotation"/> goes on its page, in its layer unless <paramref name="layers"/> is null; null where nothing of it shows.</summary>
    private static PageEdit.PlacedAppearance? Place(PdfDocument document, PdfAnnotation annotation, PdfDictionary dictionary, PdfPageRotation rotation, Dictionary<PdfObjectId, PdfReference>? layers, HiddenLayers? hidden, HashSet<PdfObjectId> own)
    {
        // One the save draws has its box alone until then.
        PendingAppearance? pending = null;

        if (FormOf(dictionary) is not { } form)
        {
            return null;
        }

        _ = document.Changes?.TryGetAppearance(form.Target().Number, out pending);

        if (PlacementOf(annotation, dictionary, form, rotation, BoxOf(pending)) is not { } placement)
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

        if (hidden is not null)
        {
            form = hidden.Settled(form);
        }

        // Named by the page from now on, and by nothing the change set holds.
        var isMade = document.Annotations.Made.Remove(form.Target());
        return new PageEdit.PlacedAppearance(document.ReferenceTo(form.Target()), placement, layers is null ? null : LayerOf(document, annotation.Id, dictionary.GetRaw(AnnotationKeys.OC), layers), Mark: null, IsOwn: isMade && own.Contains(form.Target()));
    }

    /// <summary>Gives the box of an appearance the save draws; null for one that is written.</summary>
    private static PdfRectangle? BoxOf(PendingAppearance? pending) => pending switch
    {
        null => null,
        PendingAppearance.Drawing { Appearance.Box: var box } => box,
        PendingAppearance.OfMark { Box: var box } => box,
        PendingAppearance.OfPageMark { Page.CropBox: var box } => box,
    };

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
        var (box, matrix) = pending is not null ? (pending, PageMatrix.Identity) : (AnnotationReader.AreaOf(said.GetArray(BBox)), MatrixOf(said.GetArray(Matrix)));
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
