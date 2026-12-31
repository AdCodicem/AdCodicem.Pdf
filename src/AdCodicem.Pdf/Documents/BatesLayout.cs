using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>A Bates numbering as one save draws it: on each page its number, a line of its own, under its drawing where it has one, in an artifact.</summary>
/// <param name="numbering">The numbering.</param>
/// <param name="numbers">The number of each page.</param>
/// <param name="fonts">What the numbers are drawn with.</param>
/// <param name="forms">What begins the artifact.</param>
internal sealed class BatesLayout(PdfBatesNumbering numbering, PageNumbers numbers, MarkFonts fonts, MarkForms forms) : IMarkLayout
{
    private readonly PdfBatesNumbering _numbering = numbering;
    private readonly PageNumbers _numbers = numbers;
    private readonly MarkFonts _fonts = fonts;
    private readonly MarkForms _forms = forms;
    private readonly PdfDictionary _artifact = MarkArtifact.Of(numbering, forms.Version);

    /// <inheritdoc/>
    public double Draw(PdfPage page, IMarkFields fields, MarkRole role, ClaimJudge judge, PdfContentWriter content)
    {
        // A page marked is an object of its own.
        var text = _numbers.TextOf(page.Id!.Value.Number);
        var line = _numbering.Style.Size * PdfTextBlockOptions.Default.LineSpacing;
        var drawing = _numbering.Drawing;
        var width = Math.Max(_fonts.WidthOf(text, _numbering.Style), drawing?.Width ?? 0);
        var height = line + (drawing?.Height ?? 0);
        var (place, scale) = StampLayout.MatrixOn(page, _numbering.Place, PdfMarkAngle.None, width, height);

        // Taken as one object where there is more than the number: drawn apart, what overlaps would show through.
        var whole = drawing is not null && _numbering.Opacity != PdfOpacity.Opaque ? Whole() : null;
        _forms.Begin(content, role, _artifact, _numbering.Opacity);
        place.ApplyTo(content);

        if (whole is not null)
        {
            _ = content.DrawForm(whole);
        }
        else
        {
            DrawOn(content, inherits: false);
        }

        MarkForms.End(content, role);
        _ = content.Finish();
        return drawing is null ? 1 : scale;

        PdfFormReference Whole()
        {
            // Letters may reach past their line: what is past the form's box is not shown.
            var (across, up) = ((width / 2) + line + 1, (height / 2) + line + 1);
            var form = new PdfFormWriter(new PdfRectangle(-across, -up, across, up)).AsTransparencyGroup();
            DrawOn(form.Content, inherits: true);
            return _forms.Write(form);
        }

        void DrawOn(PdfContentWriter on, bool inherits)
        {
            new MarkCanvas(_fonts, on, inherits, ClaimJudge.None).DrawCentered(text, 0, -height / 2, line, _numbering.Style);

            if (drawing is not null)
            {
                var given = fields.PageOf(page.Index);
                var numbered = new PdfBatesPage(given.Number, given.Count, given.Label, text);
                MarkCanvas.DrawIn(
                    on, -drawing.Width / 2, line - (height / 2), drawing.Width, drawing.Height, canvas => drawing.Draw(canvas, numbered), _fonts, inherits, judge);
            }
        }
    }
}
