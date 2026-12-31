using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// An appearance the save draws as it comes to its object: its fonts are embedded once for the file, with the glyphs that all it draws use, and
/// what marks show alike is written once.
/// </summary>
internal closed record PendingAppearance
{
    private PendingAppearance()
    {
    }

    /// <summary>One drawn on a canvas, which has text.</summary>
    /// <param name="Appearance">The appearance.</param>
    /// <param name="Fonts">The fonts it is drawn with.</param>
    internal sealed record Drawing(AnnotationAppearance.Saved Appearance, PdfFontRegistry Fonts) : PendingAppearance
    {
        /// <summary>Draws the appearance.</summary>
        /// <param name="fonts">The save's fonts, of <see cref="Fonts"/>.</param>
        /// <param name="judge">What judges what is drawn by what the document claims.</param>
        public PdfStream Draw(MarkFonts fonts, ClaimJudge judge)
        {
            var form = new PdfFormWriter(Appearance.Box) { Judge = judge };

            if (Appearance.Opacity != PdfOpacity.Opaque)
            {
                _ = form.AsTransparencyGroup();
            }

            MarkCanvas.Run(Appearance.Draw, fonts, form.Content, inherits: false, judge);
            return form.Finish();
        }
    }

    /// <summary>A mark, drawn as the stamper draws it on a page, where it goes on the page as that was when the annotation was put.</summary>
    /// <param name="Box">What of the page the form shows, in the page's coordinates, which are the form's.</param>
    /// <param name="Placed">The mark, with what its call brought.</param>
    /// <param name="Page">The page, as it was.</param>
    /// <param name="Fields">The mark's fields, filled already; null where the save fills them.</param>
    internal sealed record OfMark(PdfRectangle Box, PageEdit.PlacedMark Placed, PdfPage Page, IMarkFields? Fields) : PendingAppearance
    {
        /// <summary>Draws the mark.</summary>
        /// <param name="layout">The mark's layout, which the save shares between all that draw it.</param>
        /// <param name="fields">What fills the mark's fields.</param>
        /// <param name="judge">What judges what its drawings draw by what the document claims.</param>
        /// <returns>The appearance, and how much the mark was scaled down to stay on its page.</returns>
        public (PdfStream Form, double Scale) Draw(IMarkLayout layout, IMarkFields fields, ClaimJudge judge)
        {
            var form = new PdfFormWriter(Box);
            var scale = layout.Draw(Page, fields, MarkRole.Appearance, judge, form.Content.Nest(ClaimJudge.None));
            return (form.Finish(), scale);
        }
    }

    /// <summary>
    /// A mark that was an annotation of a page (<see cref="MarkAnnotations"/>), drawn into it for good: where it goes on the page as that was then, what moves the page since moving the
    /// drawing, and saying what the save finds.
    /// </summary>
    /// <param name="Placed">The mark, with what its call brought.</param>
    /// <param name="Page">The page, as it was.</param>
    internal sealed record OfPageMark(PageEdit.PlacedMark Placed, PdfPage Page) : PendingAppearance
    {
        /// <summary>Gives the mark as it is drawn on the page, now at <paramref name="index"/>.</summary>
        /// <param name="index">The index; the one it had for a page the document no longer lists.</param>
        public OfMark At(int index) => new(Page.CropBox, Placed, new PdfPage(index, Page.Dictionary, Page.Values, Page.Id), null);
    }
}
