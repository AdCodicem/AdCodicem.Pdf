namespace AdCodicem.Pdf.Annotations;

/// <summary>The mark of a text to insert, as the file has it.</summary>
public sealed record PdfCaretAnnotation : PdfMarkupAnnotation
{
    internal PdfCaretAnnotation()
    {
    }

    /// <summary>Gets a value indicating whether a new paragraph is to be inserted (<c>/Sy</c>).</summary>
    public bool IsParagraph { get; internal init; }
}
