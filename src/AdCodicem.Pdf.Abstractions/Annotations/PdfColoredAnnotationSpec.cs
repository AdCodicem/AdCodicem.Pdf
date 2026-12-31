using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation someone makes about a page that is drawn in one color: every one but a free text, whose letters, frame and line have each their own.</summary>
public closed record PdfColoredAnnotationSpec : PdfMarkupAnnotationSpec
{
    private protected PdfColoredAnnotationSpec(PdfColor color) => Color = color;

    /// <summary>Gets the annotation's color: yellow for a highlight and a note, red for the others by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfColor Color
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Color));
            field = value;
        }
    }
}
