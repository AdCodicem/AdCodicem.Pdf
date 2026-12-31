using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Drafts the annotations shown as an icon or as a mark in the text, and the answers to an annotation.</summary>
internal static class NoteDrafts
{
    private static readonly PdfName RD = PdfName.Get("RD");
    private static readonly PdfRectangle Placeholder = new(0, 0, 1, 1);
    private static readonly PdfName P = PdfName.Get("P");

    /// <summary>Drafts a note: its icon, and the window of its text.</summary>
    public static AnnotationDraft Of(PdfNote note, ClaimJudge judge)
    {
        var area = IconAt(note.Position.X, note.Position.Y);
        var entries = new PdfDictionary(2);
        entries.Set(AnnotationKeys.Name, PdfName.Get(note.Icon.Value));
        entries.Set(AnnotationKeys.Open, PdfBoolean.Get(note.IsOpen));
        return new AnnotationDraft(PdfAnnotationSubtype.Text, area, Drawn(area, note, judge, content => AnnotationIcons.Draw(content, note.Icon, note.Color)))
        {
            Entries = entries,
            Flags = PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate,
            Window = new AnnotationWindow(note.IsOpen),
            Need = (14, "a note"),
        };
    }

    /// <summary>Drafts a caret, and the mark of a paragraph to its right where it asks for one, upright about its tip on a page shown turned by <paramref name="rotation"/>.</summary>
    public static AnnotationDraft Of(PdfCaret caret, ClaimJudge judge, PdfPageRotation rotation)
    {
        judge.Newer("a caret, a kind PDF 1.5 brought", "put a note there");
        double height = caret.Height;
        var symbol = caret.IsParagraph ? height * AnnotationIcons.PilcrowWidth : 0;
        var quarters = rotation.Value / 90;

        // What is under the tip and beside it is so as shown: turned back, it is where that is on the page.
        var area = PageMatrix.Turn((4 - quarters) % 4).Then(PageMatrix.Translation(caret.Position.X, caret.Position.Y))
            .Apply(new PdfRectangle(-height / 2, -height, (height / 2) + symbol, 0));
        var entries = new PdfDictionary(2);

        if (caret.IsParagraph)
        {
            // How far the caret itself lies inside the rectangle, in the order viewers read such sides in: on its left, under it, on its right and over it.
            // The mark is on its right as shown.
            PdfObject[] sides = [PdfInteger.Zero, PdfInteger.Zero, PdfInteger.Zero, PdfInteger.Zero];
            sides[(quarters + 2) % 4] = PdfPageCollection.Number(symbol);
            entries.Set(AnnotationKeys.Sy, P);
            entries.Set(RD, new PdfArray(sides));
        }

        return new AnnotationDraft(PdfAnnotationSubtype.Caret, area, Drawn(area, caret, judge, content =>
        {
            if (quarters != 0)
            {
                PageMatrix.FromDisplay(new PdfRectangle(0, 0, area.Width, area.Height), rotation, 1).ApplyTo(content);
            }

            _ = content.SetFillColor(caret.Color);
            AnnotationIcons.Caret(content, 0, 0, height);

            if (caret.IsParagraph)
            {
                AnnotationIcons.Pilcrow(content, height, 0, height);
            }

            _ = content.Fill();
        }))
        {
            Entries = entries,
            Need = (15, "a caret annotation"),
        };
    }

    /// <summary>
    /// Drafts an answer to an annotation over <paramref name="answered"/>, or the state it gives: at the upper left corner of what it answers, a point
    /// that draws nothing. pdf.js lays what it shows on the page one annotation over the other: an answer with an area would take the pointer from the
    /// note it answers, whose text no one could read again. The answer is read there from what lists the annotations, not from the page.
    /// </summary>
    /// <param name="answered">Where what it answers is; null where the file does not say.</param>
    /// <param name="page">What a viewer shows of the page.</param>
    /// <param name="state">The state; null for an answer in words, which has a window.</param>
    public static AnnotationDraft Answer(PdfRectangle? answered, PdfRectangle page, PdfReviewState? state)
    {
        // What a file says of where an annotation or a page is may be anywhere: what cannot be written is taken at the page's origin.
        var (left, top) = answered is { } over && IsNear(over.Left) && IsNear(over.Top) ? (over.Left, over.Top) : (page.Left, page.Top);
        var area = IsNear(left) && IsNear(top) ? new PdfRectangle(left, top, left, top) : default;
        var entries = new PdfDictionary(2);

        if (state is { } said)
        {
            entries.Set(AnnotationKeys.State, PdfString.FromText(said.Value));
            entries.Set(AnnotationKeys.StateModel, PdfString.FromText(said.Model!));
        }

        return new AnnotationDraft(PdfAnnotationSubtype.Text, area, new AnnotationAppearance.Drawn(new PdfFormWriter(Placeholder).Finish()))
        {
            Entries = entries,
            Flags = PdfAnnotationFlags.NoZoom | PdfAnnotationFlags.NoRotate,
            Description = state?.Value ?? PdfAnnotationSubtype.Text.Value,
            Window = state is null ? new AnnotationWindow(IsOpen: false) : null,
            Need = (15, "an answer to an annotation"),
        };
    }

    private static bool IsNear(double coordinate) => Math.Abs(coordinate) <= PdfLength.Longest;

    private static PdfRectangle IconAt(double left, double top) => new(left, top - PdfNote.IconSize, left + PdfNote.IconSize, top);

    /// <summary>
    /// Draws a form as large as <paramref name="area"/>, at the annotation's opacity. Its box is at the origin, not on the page: MuPDF turns an icon kept
    /// upright about where its own box is, and draws one whose box is elsewhere off a page shown turned.
    /// </summary>
    private static AnnotationAppearance.Drawn Drawn(PdfRectangle area, PdfMarkupAnnotationSpec annotation, ClaimJudge judge, Action<PdfContentWriter> draw)
    {
        var form = new PdfFormWriter(new PdfRectangle(0, 0, area.Width, area.Height)) { Judge = judge };

        if (annotation.Opacity != PdfOpacity.Opaque)
        {
            _ = form.AsTransparencyGroup();
        }

        draw(form.Content);
        return new AnnotationAppearance.Drawn(form.Finish()) { Opacity = annotation.Opacity };
    }
}
