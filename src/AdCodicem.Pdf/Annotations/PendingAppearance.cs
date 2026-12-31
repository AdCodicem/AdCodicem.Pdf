using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// An appearance with text, which the save draws as it comes to its object: its fonts are embedded once for the file, with the glyphs that all it
/// draws use.
/// </summary>
/// <param name="Appearance">The appearance.</param>
/// <param name="Fonts">The fonts it is drawn with.</param>
internal sealed record PendingAppearance(AnnotationAppearance.Saved Appearance, PdfFontRegistry Fonts)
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
