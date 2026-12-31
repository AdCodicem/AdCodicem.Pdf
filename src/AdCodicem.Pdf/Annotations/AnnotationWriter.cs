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
        if (document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: no annotation is put on it, since the library cannot save it yet.");
        }

        document.SettleIndex();
        var (held, pageId, page) = PageAt(document, index);
        var says = AnnotationSaying.Of(annotation);
        var judge = document.Claims.JudgeOf(policy, ClaimSubject.Annotation);
        judge.Judge(says, AnnotationTag.Places(document));
        return Put(document, held, pageId, page, says, AnnotationDraft.Of(annotation, judge, document, held, fonts), judge, fonts);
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

        var says = AnnotationSaying.Of(options, stamp.Opacity);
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
                (PdfStampAnnotation)Put(document, put.Held, put.Id, (PdfDictionary)document.GetObject(put.Id), says, put.Draft, judge: ClaimJudge.None, fonts));
            drafts.Report();
            return added;
        }
        catch when (mark is not null)
        {
            document.RestoreChanges(mark.Value);
            throw;
        }
    }

    /// <summary>Gives the page an annotation is put on, whose object the document has.</summary>
    private static (PdfPage Held, PdfObjectId Id, PdfDictionary Page) PageAt(PdfDocument document, PdfPageIndex index)
    {
        var held = document.Pages[index];

        return held.Id is { } pageId && document.GetObject(pageId) is PdfDictionary page
            ? (held, pageId, page)
            : throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"Page {index} is no page object of its own, and is given no annotation: repair the document's page tree first."));
    }

    private static PdfAnnotation Put(
        PdfDocument document, PdfPage held, PdfObjectId pageId, PdfDictionary page, AnnotationSaying annotation, AnnotationDraft draft, ClaimJudge judge, Lazy<PdfFontRegistry> fonts)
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

        // The change set is copied to undo several edits only where there are several that change what the document has.
        PdfDocument.ChangesMark? mark = judge.HasBroken || annotation.Layer is not null ? document.MarkChanges() : null;

        try
        {
            document.Claims.Settle(judge, draws: false);

            if (annotation.Layer is { } layer)
            {
                written.Set(AnnotationKeys.OC, AnnotationLayers.Named(document, layer));
                document.Require(15, "an annotation in a layer");
            }

            if (AppearanceOf(document, draft.Appearance, fonts) is { } appearance)
            {
                var appearances = new PdfDictionary(1);
                appearances.Set(AnnotationKeys.N, appearance);
                written.Set(AnnotationKeys.AP, appearances);
            }

            var added = document.AddObject(written);

            // The page as the edits so far leave it, with an array written in it: one another page shares would put the annotation on that page too.
            var changed = ((PdfDictionary)document.GetObject(pageId)).Clone();
            var annotations = changed.GetArray(AnnotationKeys.Annots)?.Clone() ?? new PdfArray(1);
            annotations.Add(added);
            changed.Set(AnnotationKeys.Annots, annotations);
            tag?.Order(changed);
            document.SetObject(pageId, changed);

            tag?.Put(index, added, isLink: annotation.Markup is null);
            document.Require(draft.Need.Version, draft.Need.Cause);

            if (annotation is { Markup: not null, Date: not null })
            {
                document.Require(15, "an annotation's date of creation");
            }

            document.Changes!.Note(PageChanges.Annotations);
            document.Annotations.Named(pageId, name, before);

            foreach (var entry in draft.Reports)
            {
                document.Report(entry);
            }

            return document.Annotations.Read(index, pageId, added, annotations.Count - 1, new AnnotationValues(), isAdded: true)!;
        }
        catch when (mark is not null)
        {
            document.RestoreChanges(mark.Value);
            throw;
        }
    }

    private static PdfReference? AppearanceOf(PdfDocument document, AnnotationAppearance appearance, Lazy<PdfFontRegistry> fonts) => appearance switch
    {
        AnnotationAppearance.None => null,
        AnnotationAppearance.Drawn drawn => Faded(document, document.AddObject(drawn.Form), PdfPage.Box(drawn.Form.Dictionary.Get(BBox))!.Value, drawn.Opacity),
        AnnotationAppearance.Saved saved => Faded(document, Reserved(document, new PendingAppearance.Drawing(saved, fonts.Value)), saved.Box, saved.Opacity),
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
        entries.Set(AnnotationKeys.Rect, new PdfArray([
            PdfPageCollection.Number(draft.Area.Left), PdfPageCollection.Number(draft.Area.Bottom), PdfPageCollection.Number(draft.Area.Right), PdfPageCollection.Number(draft.Area.Top)]));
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

    private static PdfAnnotationFlags FlagsOf(AnnotationSaying annotation) =>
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
