namespace AdCodicem.Pdf.Annotations;

/// <summary>A note shown as an icon, as the file has it: what ISO 32000 calls a text annotation.</summary>
public sealed record PdfNoteAnnotation : PdfMarkupAnnotation
{
    internal PdfNoteAnnotation()
    {
    }

    /// <summary>Gets the icon the note is shown as; <see cref="PdfNoteIcon.Note"/> where the file does not say.</summary>
    public PdfNoteIcon Icon { get; internal init; } = PdfNoteIcon.Note;

    /// <summary>Gets a value indicating whether the note is shown open.</summary>
    public bool IsOpen { get; internal init; }
}
