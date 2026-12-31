using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Builds a <see cref="PdfCaret"/> a call at a time (<see cref="PdfCaret.CreateBuilder"/>), or from an instance (<see cref="PdfCaret.ToBuilder"/>).</summary>
/// <inheritdoc cref="PdfAnnotationBuilder{TBuilder}" path="/remarks"/>
public sealed class PdfCaretBuilder : PdfColoredAnnotationBuilder<PdfCaretBuilder>
{
    internal PdfCaretBuilder(PdfCaret caret)
        : base(caret)
    {
    }

    private PdfCaret Caret => (PdfCaret)Spec;

    /// <summary>Sets <see cref="PdfCaret.Height"/>.</summary>
    /// <param name="points">How high the caret is, in default user space units.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjectException"><paramref name="points"/> is no length (<see cref="PdfLength"/>).</exception>
    public PdfCaretBuilder OfHeight(double points)
    {
        Spec = Caret with { Height = (PdfLength)points };
        return this;
    }

    /// <summary>Draws the caret alone, the default (<see cref="PdfCaret.IsParagraph"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfCaretBuilder WithoutSymbol()
    {
        Spec = Caret with { IsParagraph = false };
        return this;
    }

    /// <summary>Says that a new paragraph is to be inserted (<see cref="PdfCaret.IsParagraph"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfCaretBuilder NewParagraph()
    {
        Spec = Caret with { IsParagraph = true };
        return this;
    }

    /// <summary>Gives the caret as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfCaret Build() => Caret;
}
