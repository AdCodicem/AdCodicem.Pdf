using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>A Bates numbering as one save draws it: on each page its number, a line of its own, in an artifact.</summary>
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
    public void Draw(PdfPage page, MarkFields fields, PdfContentWriter content)
    {
        // A page marked is an object of its own.
        var text = _numbers.TextOf(page.Id!.Value.Number);
        var height = _numbering.Style.Size * PdfTextBlockOptions.Default.LineSpacing;
        _forms.Begin(content, _artifact, _numbering.Opacity);
        StampLayout.MatrixOn(page, _numbering.Place, PdfMarkAngle.None, _fonts.WidthOf(text, _numbering.Style), height).ApplyTo(content);
        new MarkCanvas(_fonts, content, inherits: false, ClaimJudge.None).DrawCentered(text, 0, -height / 2, height, _numbering.Style);
        _ = content.Restore().EndMarkedContent();
        _ = content.Finish();
    }
}
