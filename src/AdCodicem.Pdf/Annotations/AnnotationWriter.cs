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
        var held = document.Pages[index];

        if (held.Id is not { } pageId || document.GetObject(pageId) is not PdfDictionary page)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"Page {index} is no page object of its own, and is given no annotation: repair the document's page tree first."));
        }

        var judge = document.Claims.JudgeOf(policy, ClaimSubject.Annotation);
        judge.Judge(annotation, AnnotationTag.Places(document));
        var draft = AnnotationDraft.Of(annotation, judge, document, new AnnotationFonts(fonts));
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

            tag?.Put(index, added, isLink: annotation is PdfLink);
            document.Require(draft.Need.Version, draft.Need.Cause);

            if (annotation is PdfMarkupAnnotationSpec { Date: not null })
            {
                document.Require(15, "an annotation's date of creation");
            }

            document.Changes!.Note(PageChanges.Annotations);
            document.Annotations.Named(pageId, name, before);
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
        AnnotationAppearance.Saved saved => Faded(document, Reserved(document, new PendingAppearance(saved, fonts.Value)), saved.Box, saved.Opacity),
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
    private static PdfDictionary Entries(PdfAnnotationSpec annotation, AnnotationDraft draft)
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

        if (annotation is PdfMarkupAnnotationSpec markup)
        {
            entries.Set(AnnotationKeys.C, ComponentsOf(markup.Color));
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
