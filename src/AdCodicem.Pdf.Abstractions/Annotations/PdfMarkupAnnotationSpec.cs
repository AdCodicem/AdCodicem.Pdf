using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation someone makes about a page, which has an author and can be answered: every one we write but a link.</summary>
public closed record PdfMarkupAnnotationSpec : PdfAnnotationSpec
{
    private protected PdfMarkupAnnotationSpec(PdfColor color) => Color = color;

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

    /// <summary>Gets who made the annotation, its <c>/T</c>; null to say nothing of it.</summary>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Author
    {
        get;
        init => field = SpecText.Checked(value, nameof(Author));
    }

    /// <summary>Gets what the annotation is about, in a few words, its <c>/Subj</c>; null to say nothing of it.</summary>
    /// <exception cref="ArgumentException">The value has a lone surrogate, which no text of a file writes.</exception>
    public string? Subject
    {
        get;
        init => field = SpecText.Checked(value, nameof(Subject));
    }

    /// <summary>
    /// Gets how much the annotation hides of what is behind it, taken as one object. <see cref="PdfOpacity.Opaque"/> by default; any other needs
    /// PDF 1.4, which the save raises the document to.
    /// </summary>
    public PdfOpacity Opacity { get; init; } = PdfOpacity.Opaque;
}
