using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Puts an annotation among a document's edits: the annotation and its appearance as objects added, and the page with an <c>/Annots</c> of its own
/// that names it. What refuses it comes before the first edit.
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
        judge.Judge(annotation);
        return Put(document, held, pageId, page, annotation, AnnotationDraft.Of(annotation, judge), judge, null, fonts);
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
        var note = PdfNote.At(0, 0) with { Name = reply.Name, Contents = reply.Contents, Author = reply.Author, Subject = reply.Subject, Date = reply.Date };
        var judge = document.Claims.JudgeOf(policy, ClaimSubject.Annotation);
        judge.Judge(note, isColored: false);
        return Put(document, held, pageId, page, note, draft, judge, place, fonts);
    }

    /// <summary>Gives the page an annotation is put on, whose object the document has.</summary>
    private static (PdfPage Held, PdfObjectId Id, PdfDictionary Page) Settled(PdfDocument document, PdfPageIndex index)
    {
        if (document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: no annotation is put on it, since the library cannot save it yet.");
        }

        document.SettleIndex();
        var held = document.Pages[index];

        return held.Id is { } pageId && document.GetObject(pageId) is PdfDictionary page
            ? (held, pageId, page)
            : throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"Page {index} is no page object of its own, and is given no annotation: repair the document's page tree first."));
    }

    private static PdfAnnotation Put(
        PdfDocument document,
        PdfPage held,
        PdfObjectId pageId,
        PdfDictionary page,
        PdfAnnotationSpec annotation,
        AnnotationDraft draft,
        ClaimJudge judge,
        AnnotationPlace? answered,
        Lazy<PdfFontRegistry> fonts)
    {
        var written = Entries(annotation, draft);
        var name = document.Annotations.NameOf(held.Index, pageId, page, annotation.Name, written);
        written.Set(AnnotationKeys.NM, PdfString.FromText(name.Value));
        written.Set(AnnotationKeys.P, document.ReferenceTo(pageId));

        // The change set is copied to undo several edits only where there are several that change what the document has.
        PdfDocument.ChangesMark? mark = judge.HasBroken || annotation.Layer is not null || answered is { Id: null } ? document.MarkChanges() : null;

        try
        {
            document.Claims.Settle(judge, draws: false);

            if (annotation.Layer is { } layer)
            {
                written.Set(AnnotationKeys.OC, AnnotationLayers.Named(document, layer));
                document.Require(15, "an annotation in a layer");
            }

            // The page as the edits so far leave it, with an array written in it: one another page shares would put the annotation on that page too.
            var changed = ((PdfDictionary)document.GetObject(pageId)).Clone();
            var annotations = changed.GetArray(AnnotationKeys.Annots)?.Clone() ?? new PdfArray(1);

            if (answered is not null)
            {
                Tie(document, written, answered, annotations);
            }

            if (AppearanceOf(document, draft.Appearance, fonts) is { } appearance)
            {
                var appearances = new PdfDictionary(1);
                appearances.Set(AnnotationKeys.N, appearance);
                written.Set(AnnotationKeys.AP, appearances);
            }

            var added = document.AddObject(written);
            annotations.Add(added);

            if (draft.Window is { } window)
            {
                var opened = document.AddObject(WindowOf(window, added, written, AnnotationWindow.Beside(draft.Area, held.CropBox)));
                written.Set(AnnotationKeys.Popup, opened);
                document.SetObject(added.Id, written);
                annotations.Add(opened);
            }

            changed.Set(AnnotationKeys.Annots, annotations);
            document.SetObject(pageId, changed);

            document.Require(draft.Need.Version, draft.Need.Cause);

            if (annotation is PdfMarkupAnnotationSpec { Date: not null })
            {
                document.Require(15, "an annotation's date of creation");
            }

            document.Changes!.Note(PageChanges.Annotations);
            document.Annotations.Named(pageId, name);
            return document.Annotations.Read(held.Index, pageId, added, annotations.Count - (draft.Window is null ? 1 : 2))!;
        }
        catch when (mark is not null)
        {
            document.RestoreChanges(mark.Value);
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

    private static PdfReference? AppearanceOf(PdfDocument document, AnnotationAppearance appearance, Lazy<PdfFontRegistry> fonts) => appearance switch
    {
        AnnotationAppearance.None => null,
        AnnotationAppearance.Drawn drawn when drawn.Opacity == PdfOpacity.Opaque => document.AddObject(drawn.Form),
        AnnotationAppearance.Drawn drawn => document.AddObject(Faded(document, drawn)),
        AnnotationAppearance.Saved saved => Reserved(document, new PendingAppearance(saved, fonts.Value)),
    };

    /// <summary>Gives a form that draws the one drawn, a transparency group, at its opacity: a viewer does not apply <c>/CA</c> to an appearance it is given.</summary>
    private static PdfStream Faded(PdfDocument document, AnnotationAppearance.Drawn drawn)
    {
        var group = document.AddObject(drawn.Form);
        var form = new PdfFormWriter(PdfPage.Box(drawn.Form.Dictionary.Get(BBox))!.Value);
        _ = form.Content.UseGraphicsState(new PdfGraphicsState { FillOpacity = drawn.Opacity }).DrawForm(new PdfFormReference(group));
        return form.Finish();
    }

    /// <summary>Gives an object the save draws <paramref name="appearance"/> in place of.</summary>
    private static PdfReference Reserved(PdfDocument document, PendingAppearance appearance)
    {
        var reserved = document.AddObject(new PdfFormWriter(Placeholder).Finish());
        document.Changes!.Draw(reserved.Id.Number, appearance);
        return reserved;
    }

    /// <summary>Gives the entries of <paramref name="annotation"/>, but for those that name another object, and its name.</summary>
    private static PdfDictionary Entries(PdfAnnotationSpec annotation, AnnotationDraft draft)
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

        if (annotation is PdfMarkupAnnotationSpec markup)
        {
            if (draft.IsColored)
            {
                entries.Set(AnnotationKeys.C, ComponentsOf(markup.Color));
            }

            Text(AnnotationKeys.T, markup.Author);
            Text(AnnotationKeys.Subj, markup.Subject);

            if (markup.Date is { } created)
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

    private static PdfArray CornersOf(PdfRectangle area) => new([
        PdfPageCollection.Number(area.Left), PdfPageCollection.Number(area.Bottom), PdfPageCollection.Number(area.Right), PdfPageCollection.Number(area.Top)]);

    private static PdfAnnotationFlags FlagsOf(PdfAnnotationSpec annotation) =>
        (annotation.IsLocked ? PdfAnnotationFlags.Locked : PdfAnnotationFlags.None) | annotation.Visibility switch
        {
            PdfAnnotationVisibility.OnlyWhenPrinted => PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView,
            PdfAnnotationVisibility.OnlyOnScreen => PdfAnnotationFlags.None,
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
