namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfNote"/> a call at a time (<see cref="PdfNote.CreateBuilder"/>), or from an instance (<see cref="PdfNote.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfNoteBuilder : PdfColoredAnnotationBuilder<PdfNoteBuilder>
{
    internal PdfNoteBuilder(PdfNote note)
        : base(note)
    {
    }

    private PdfNote Note => (PdfNote)Spec;

    /// <summary>Sets <see cref="PdfNote.Icon"/>.</summary>
    /// <param name="icon">The icon the note is shown as.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="icon"/> is its type's default, which names no icon.</exception>
    public PdfNoteBuilder Showing(PdfNoteIcon icon)
    {
        Spec = Note with { Icon = icon };
        return this;
    }

    /// <summary>Leaves the note's window closed until someone opens it, the default (<see cref="PdfNote.IsOpen"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfNoteBuilder Closed()
    {
        Spec = Note with { IsOpen = false };
        return this;
    }

    /// <summary>Has the note's window shown before anyone asks (<see cref="PdfNote.IsOpen"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfNoteBuilder Open()
    {
        Spec = Note with { IsOpen = true };
        return this;
    }

    /// <summary>Gives the note as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfNote Build() => Note;
}
