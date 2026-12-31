using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Puts an annotation among a document's edits: the annotation and its appearance as objects added, and the page with an <c>/Annots</c> of its own
/// that names it, with its place in the structure of a tagged one (<see cref="AnnotationTag"/>). What refuses it comes before the first edit.
/// </summary>
internal static class AnnotationWriter
{
    private static readonly PdfName BBox = PdfName.Get("BBox");
    private static readonly PdfRectangle Placeholder = new(0, 0, 1, 1);

    /// <summary>Puts <paramref name="annotation"/> on a page.</summary>
    /// <param name="document">The document.</param>
    /// <param name="index">The page.</param>
    /// <param name="annotation">The annotation.</param>
    /// <param name="policy">What is done with one that breaks a claim.</param>
    /// <param name="fonts">The fonts its text is drawn with.</param>
    /// <returns>The annotation, as the document now reads it.</returns>
    public static PdfAnnotation Add(PdfDocument document, PdfPageIndex index, PdfAnnotationSpec annotation, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts)
    {
        var (held, pageId, page) = Settled(document, index);
        var judge = document.Claims.JudgeOf(policy, ClaimSubject.Annotation);
        var says = AnnotationSaying.Of(annotation);
        judge.Judge(says, AnnotationTag.Places(document));
        return Put(document, held, pageId, page, says, AnnotationDraft.Of(annotation, judge, document, held, fonts, held.Rotate), judge, null, fonts);
    }

    /// <summary>Puts an answer to <paramref name="answered"/> on the page that one is on, and in its layer.</summary>
    /// <param name="document">The document.</param>
    /// <param name="answered">The annotation answered, as the document gave it.</param>
    /// <param name="reply">What the answer says.</param>
    /// <param name="state">The state it gives; null for an answer in words.</param>
    /// <param name="policy">What is done with one that breaks a claim.</param>
    /// <param name="fonts">The fonts, which an answer draws nothing with.</param>
    /// <returns>The answer, as the document now reads it.</returns>
    public static PdfAnnotation Answer(
        PdfDocument document, PdfAnnotation answered, PdfReply reply, PdfReviewState? state, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts)
    {
        var place = document.Annotations.Locate(answered, "annotation");
        var (held, pageId, page) = Settled(document, place.Page.Index);
        var draft = NoteDrafts.Answer(answered.Area, held.CropBox, state);
        var says = AnnotationSaying.Of(reply);
        var judge = document.Claims.JudgeOf(policy, ClaimSubject.Annotation);
        judge.Judge(says, AnnotationTag.Places(document));
        return Put(document, held, pageId, page, says, draft, judge, place, fonts);
    }

    /// <summary>Gives the page an annotation is put on, whose object the document has.</summary>
    private static (PdfPage Held, PdfObjectId Id, PdfDictionary Page) Settled(PdfDocument document, PdfPageIndex index)
    {
        if (document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: no annotation is put on it, since the library cannot save it yet.");
        }

        document.SettleIndex();
        return PageAt(document, index);
    }

    /// <summary>
    /// Puts a stamp on the pages it names, an annotation on each: what refuses it comes before the first edit, or has them all undone.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="stamp">The stamp, over the pages.</param>
    /// <param name="options">What the annotations say beside.</param>
    /// <param name="policy">What is done with a stamp that breaks a claim.</param>
    /// <param name="fonts">The fonts its texts are drawn with.</param>
    /// <returns>The annotations, as the document now reads them.</returns>
    public static PdfStampAnnotation[] Stamp(PdfDocument document, PdfStamp stamp, PdfStampAnnotationOptions options, PdfConformancePolicy policy, Lazy<PdfFontRegistry> fonts)
    {
        StampForms.Check(document, stamp);
        var pages = document.Pages.Named(stamp.Pages);

        if (pages.Length == 0)
        {
            return [];
        }

        var says = AnnotationSaying.Of(options, stamp);
        var judge = document.Claims.JudgeOf(policy, ClaimSubject.Annotation);
        judge.Judge(says, AnnotationTag.Places(document));
        judge.Judge(stamp);

        // One stamp that brings nothing, on one page of a document that claims nothing, is one edit, which undoes itself: a caller may put thousands.
        PdfDocument.ChangesMark? mark = pages.Length > 1 || judge.HasBroken || stamp.Elements.Any(static element => element is PdfStampPage or PdfStampImage)
            ? document.MarkChanges()
            : null;

        try
        {
            var drafts = new StampDrafts(document, stamp, options, StampForms.Bring(document, stamp, judge), fonts.Value, policy);
            document.Claims.Settle(judge, draws: judge.Removes && PageEdit.Draws(stamp));

            // All drafted before the first is put: an edit has the pages and their labels read again.
            var drafted = Array.ConvertAll(pages, index =>
            {
                var (held, pageId, page) = PageAt(document, index);
                drafts.Weigh(pageId, page);
                return (Held: held, Id: pageId, Draft: drafts.On(held));
            });
            var added = Array.ConvertAll(drafted, put =>
                (PdfStampAnnotation)Put(document, put.Held, put.Id, (PdfDictionary)document.GetObject(put.Id), says, put.Draft, ClaimJudge.None, null, fonts));
            drafts.Report();
            return added;
        }
        catch when (mark is not null)
        {
            document.RestoreChanges(mark.Value);
            document.Annotations.ForgetUnmade();
            throw;
        }
    }

    /// <summary>Lists <paramref name="added"/>, which a mark is, last of the annotations of a page, and gives its place there.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pageId">The page.</param>
    /// <param name="added">The annotation.</param>
    /// <param name="tag">Its place in the document's structure; null where it has none.</param>
    internal static int List(PdfDocument document, PdfObjectId pageId, PdfReference added, AnnotationTag? tag)
    {
        // The page as the edits so far leave it, with an array written in it: one another page shares would put the annotation on that page too.
        var standing = (PdfDictionary)document.GetObject(pageId);
        var changed = standing.CloneWithout(AnnotationKeys.Annots);
        var annotations = ListOf(document, standing);
        annotations.Add(added);
        changed.Set(AnnotationKeys.Annots, annotations);
        tag?.OrderForMark(changed);
        document.SetObject(pageId, changed);
        return annotations.Count - 1;
    }

    /// <summary>Gives a list of its own of the annotations of <paramref name="page"/>, and notes where that is a copy of one others may name.</summary>
    private static PdfArray ListOf(PdfDocument document, PdfDictionary page)
    {
        if (page.GetArray(AnnotationKeys.Annots) is not { } list)
        {
            return new PdfArray(1);
        }

        if (page.GetRaw(AnnotationKeys.Annots) is PdfReference)
        {
            document.CopyList(list);
        }

        return list.CloneToExtend();
    }

    /// <summary>Gives the page an annotation is put on, whose object the document has.</summary>
    private static (PdfPage Held, PdfObjectId Id, PdfDictionary Page) PageAt(PdfDocument document, PdfPageIndex index)
    {
        var held = document.Pages[index];

        if (held.Id is not { } pageId || document.GetObject(pageId) is not PdfDictionary page)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"Page {index} is no page object of its own, and is given no annotation: repair the document's page tree first."));
        }

        if (document.Reader.IsLeftByGuard(pageId.Number) || (page.GetRaw(AnnotationKeys.Annots) is PdfReference listed && document.Reader.LeftByGuard(listed)))
        {
            throw document.Reader.Guard.Refusal(PdfLimit.Object, string.Create(
                CultureInfo.InvariantCulture, $"Page {index} lists its annotations in more than was read: one added to those read would take the place of the others."));
        }

        if (page.GetRaw(AnnotationKeys.Annots) is PdfReference shared)
        {
            document.ThrowIfListsWeigh(PdfChangeSet.WeightOfList(shared.Resolve() as PdfArray));
        }

        return (held, pageId, page);
    }

    private static PdfAnnotation Put(
        PdfDocument document,
        PdfPage held,
        PdfObjectId pageId,
        PdfDictionary page,
        AnnotationSaying annotation,
        AnnotationDraft draft,
        ClaimJudge judge,
        AnnotationPlace? answered,
        Lazy<PdfFontRegistry> fonts)
    {
        var index = held.Index;
        var tag = AnnotationTag.For(document, pageId, page);
        var written = Entries(annotation, draft);

        if (tag is not null)
        {
            tag.Mark(written);

            if (string.IsNullOrEmpty(annotation.Contents))
            {
                written.Set(AnnotationKeys.Contents, PdfString.FromText(draft.Description));
            }
        }

        var name = document.Annotations.NameOf(index, pageId, page, annotation.Name, written);
        written.Set(AnnotationKeys.NM, PdfString.FromText(name.Value));
        written.Set(AnnotationKeys.P, document.ReferenceTo(pageId));

        var before = document.ChangeState;
        var group = annotation.Layer is { } named ? document.Annotations.LayerKnownAs(named) : null;

        // The change set is copied to undo several edits only where there are several that change what the document has.
        PdfDocument.ChangesMark? mark = judge.HasBroken || (annotation.Layer is not null && group is null) || answered is { Id: null } ? document.MarkChanges() : null;

        try
        {
            document.Claims.Settle(judge, draws: false);

            if (annotation.Layer is { } layer)
            {
                group ??= MarkLayers.Named(document, layer);
                written.Set(AnnotationKeys.OC, group);
                document.Require(15, "an annotation in a layer");
            }

            // The page as the edits so far leave it, with an array written in it: one another page shares would put the annotation on that page too.
            var standing = (PdfDictionary)document.GetObject(pageId);
            var changed = standing.CloneWithout(AnnotationKeys.Annots);
            var annotations = ListOf(document, standing);

            if (answered is not null)
            {
                Tie(document, written, answered, annotations);
            }

            Dress(document, written, draft, fonts);
            var added = document.AddObject(written);
            annotations.Add(added);

            PdfReference? opened = null;

            if (draft.Window is { } window)
            {
                var popup = WindowOf(window, added, written, AnnotationWindow.Beside(draft.Area, held.CropBox));
                tag?.MarkWindow(popup, written);
                opened = document.AddObject(popup);
                written.Set(AnnotationKeys.Popup, opened);
                document.SetObject(added.Id, written);
                annotations.Add(opened);
                _ = document.Annotations.Made.Add(opened.Id);
            }

            changed.Set(AnnotationKeys.Annots, annotations);
            tag?.Order(changed);
            document.SetObject(pageId, changed);

            tag?.Put(index, added, isLink: annotation.Markup is null, opened);
            document.Require(draft.Need.Version, draft.Need.Cause);
            document.Require(14, "the name of an annotation");

            if (annotation is { Markup: not null, Date: not null })
            {
                document.Require(15, "an annotation's date of creation");
            }

            if (annotation.Markup?.Subject is not null)
            {
                document.Require(15, "the subject of an annotation");
            }

            document.Changes!.Note(PageChanges.Annotations);
            document.Annotations.Named(pageId, name, annotation.Layer is { } known ? (known, group!) : null, before);
            _ = document.Annotations.Made.Add(added.Id);

            foreach (var entry in draft.Reports)
            {
                document.Report(entry);
            }

            return document.Annotations.Read(index, pageId, added, annotations.Count - (draft.Window is null ? 1 : 2), new AnnotationValues(document, AnnotationUse.Edited), isAdded: true)!;
        }
        catch when (mark is not null)
        {
            document.RestoreChanges(mark.Value);
            document.Annotations.ForgetUnmade();
            throw;
        }
    }

    /// <summary>
    /// Has <paramref name="written"/> name the annotation it answers, which is made an object where the page holds it, and be in its layer: an answer
    /// shown where what it answers is not would be read alone.
    /// </summary>
    private static void Tie(PdfDocument document, PdfDictionary written, AnnotationPlace answered, PdfArray annotations)
    {
        var parent = answered.Id is { } id ? document.ReferenceTo(id) : null;

        if (parent is null)
        {
            parent = document.AddObject(annotations[answered.Position]);
            annotations.Set(answered.Position, parent);
            _ = document.Annotations.Made.Add(parent.Id);
        }

        written.Set(AnnotationKeys.IRT, parent);
        written.Set(AnnotationKeys.RT, AnnotationKeys.R);

        if (parent.AsDictionary().GetRaw(AnnotationKeys.OC) is { } layer)
        {
            written.Set(AnnotationKeys.OC, layer);
        }

        document.Require(16, "an answer to an annotation");
    }

    /// <summary>Gives the popup <paramref name="annotation"/>, written as <paramref name="written"/>, is given: seen where it is, and drawn by the viewer.</summary>
    private static PdfDictionary WindowOf(AnnotationWindow window, PdfReference annotation, PdfDictionary written, PdfRectangle area)
    {
        const PdfAnnotationFlags Seen = PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView;
        var flags = ((PdfAnnotationFlags)written.GetInteger(AnnotationKeys.F, 0) & Seen) | PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate;
        var popup = new PdfDictionary(8);
        popup.Set(PdfName.Type, AnnotationKeys.Annot);
        popup.Set(PdfName.Subtype, AnnotationKeys.Popup);
        popup.Set(AnnotationKeys.Rect, CornersOf(area));
        popup.Set(AnnotationKeys.F, PdfInteger.Create((int)flags));
        popup.Set(PdfName.Parent, annotation);
        popup.Set(AnnotationKeys.Open, PdfBoolean.Get(window.IsOpen));
        popup.Set(AnnotationKeys.P, written.GetRaw(AnnotationKeys.P)!);

        if (written.GetRaw(AnnotationKeys.OC) is { } layer)
        {
            popup.Set(AnnotationKeys.OC, layer);
        }

        return popup;
    }

    /// <summary>Gives an annotation the appearance its draft has, in place of any it had.</summary>
    /// <param name="document">The document.</param>
    /// <param name="annotation">The annotation.</param>
    /// <param name="draft">Its draft.</param>
    /// <param name="fonts">The fonts its text is drawn with.</param>
    internal static void Dress(PdfDocument document, PdfDictionary annotation, AnnotationDraft draft, Lazy<PdfFontRegistry> fonts)
    {
        if (AppearanceOf(document, draft.Appearance, fonts) is { } appearance)
        {
            var appearances = new PdfDictionary(1);
            appearances.Set(AnnotationKeys.N, appearance);
            annotation.Set(AnnotationKeys.AP, appearances);
            _ = document.Annotations.Made.Add(appearance.Id);
        }
    }

    private static PdfReference? AppearanceOf(PdfDocument document, AnnotationAppearance appearance, Lazy<PdfFontRegistry> fonts) => appearance switch
    {
        AnnotationAppearance.None => null,
        AnnotationAppearance.Drawn drawn => Faded(document, document.AddObject(drawn.Form), PdfPage.Box(drawn.Form.Dictionary.Get(BBox))!.Value, drawn.Opacity),
        AnnotationAppearance.Saved saved => Faded(document, saved, fonts.Value),
        AnnotationAppearance.OfMark mark => Reserved(document, new PendingAppearance.OfMark(mark.Box, mark.Placed, mark.Page, mark.Fields)),
    };

    /// <summary>
    /// Gives <paramref name="group"/> where it is opaque, and otherwise a form that draws it, a transparency group, at its opacity: a viewer does not
    /// apply <c>/CA</c> to an appearance it is given.
    /// </summary>
    private static PdfReference Faded(PdfDocument document, PdfReference group, PdfRectangle box, PdfOpacity opacity)
    {
        if (opacity == PdfOpacity.Opaque)
        {
            return group;
        }

        var form = new PdfFormWriter(box);
        _ = form.Content.UseGraphicsState(new PdfGraphicsState { FillOpacity = opacity }).DrawForm(new PdfFormReference(group));
        return document.AddObject(form.Finish());
    }

    /// <summary>Does the same for what the save draws, by a form it draws as well where that sets something beside.</summary>
    private static PdfReference Faded(PdfDocument document, AnnotationAppearance.Saved saved, PdfFontRegistry fonts)
    {
        var group = Reserved(document, new PendingAppearance.Drawing(saved, fonts));
        return saved is { Settings: { } set } && saved.Opacity != PdfOpacity.Opaque
            ? Reserved(document, new PendingAppearance.Drawing(new AnnotationAppearance.Saved(saved.Box, Around), fonts))
            : Faded(document, group, saved.Box, saved.Opacity);

        void Around(IPdfCanvas canvas)
        {
            // Set last: a form starts with what is set where it is drawn.
            _ = canvas.Content.UseGraphicsState(new PdfGraphicsState { FillOpacity = saved.Opacity }).DrawForm(new PdfFormReference(group));
            set((GeneratedCanvas)canvas);
        }
    }

    /// <summary>Gives an object the save draws <paramref name="appearance"/> in place of.</summary>
    private static PdfReference Reserved(PdfDocument document, PendingAppearance appearance)
    {
        var reserved = document.AddObject(new PdfFormWriter(Placeholder).Finish());
        document.Changes!.Draw(reserved.Id.Number, appearance);
        return reserved;
    }

    /// <summary>Gives the entries of <paramref name="annotation"/>, but for those that name another object, and its name.</summary>
    private static PdfDictionary Entries(AnnotationSaying annotation, AnnotationDraft draft)
    {
        var entries = new PdfDictionary(16);
        entries.Set(PdfName.Type, AnnotationKeys.Annot);
        entries.Set(PdfName.Subtype, PdfName.Get(draft.Subtype.Value));
        entries.Set(AnnotationKeys.Rect, CornersOf(draft.Area));
        entries.Set(AnnotationKeys.F, PdfInteger.Create((int)(draft.Flags | FlagsOf(annotation))));
        Text(AnnotationKeys.Contents, annotation.Contents);

        if (annotation.Date is { } date)
        {
            entries.Set(AnnotationKeys.M, Date(date));
        }

        if (annotation.Markup is { } markup)
        {
            if (markup.Color is { } color)
            {
                entries.Set(AnnotationKeys.C, ComponentsOf(color));
            }

            Text(AnnotationKeys.T, markup.Author);
            Text(AnnotationKeys.Subj, markup.Subject);

            if (annotation.Date is { } created)
            {
                entries.Set(AnnotationKeys.CreationDate, Date(created));
            }

            if (markup.Opacity != PdfOpacity.Opaque)
            {
                entries.Set(AnnotationKeys.CA, PdfPageCollection.Number(markup.Opacity));
            }
        }

        foreach (var (key, value) in draft.Entries)
        {
            entries.Set(key, value);
        }

        return entries;

        void Text(PdfName key, string? text)
        {
            if (text is not null)
            {
                entries.Set(key, PdfString.FromText(text));
            }
        }
    }

    /// <summary>Gives <paramref name="area"/> as a <c>/Rect</c> writes it.</summary>
    internal static PdfArray CornersOf(PdfRectangle area) => new([
        PdfPageCollection.Number(area.Left), PdfPageCollection.Number(area.Bottom), PdfPageCollection.Number(area.Right), PdfPageCollection.Number(area.Top)]);

    private static PdfAnnotationFlags FlagsOf(AnnotationSaying annotation) =>
        (annotation.IsLocked ? PdfAnnotationFlags.Locked : PdfAnnotationFlags.None) | annotation.Visibility switch
        {
            PdfVisibility.OnlyWhenPrinted => PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView,
            PdfVisibility.OnlyOnScreen => PdfAnnotationFlags.None,
            _ => PdfAnnotationFlags.Print,
        };

    /// <summary>Gives the components of <paramref name="color"/>, whose number says what space they are of.</summary>
    internal static PdfArray ComponentsOf(PdfColor color) => color switch
    {
        PdfGrayColor gray => new([PdfPageCollection.Number(gray.Level)]),
        PdfRgbColor rgb => new([PdfPageCollection.Number(rgb.Red), PdfPageCollection.Number(rgb.Green), PdfPageCollection.Number(rgb.Blue)]),
        PdfCmykColor cmyk => new([
            PdfPageCollection.Number(cmyk.Cyan), PdfPageCollection.Number(cmyk.Magenta), PdfPageCollection.Number(cmyk.Yellow), PdfPageCollection.Number(cmyk.Black)]),
    };

    private static PdfString Date(DateTimeOffset date) => new(Encoding.ASCII.GetBytes(MetadataDate.Of(date).ToPdf()));
}
