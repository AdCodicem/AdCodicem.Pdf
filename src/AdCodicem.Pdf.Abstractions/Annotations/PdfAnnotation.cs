using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// An annotation of a page, as the file has it, its faults included (ADR 76). What a file leaves out or writes as something else is null, empty, or
/// what ISO 32000 gives in its place, as each property says.
/// </summary>
public closed record PdfAnnotation
{
    private protected PdfAnnotation()
    {
    }

    /// <summary>Gets the page the annotation is on.</summary>
    public PdfPageIndex Page { get; internal init; }

    /// <summary>Gets the object the annotation is; null for one written inside its page.</summary>
    public PdfObjectId? Id { get; internal init; }

    /// <summary>Gets what kind of annotation it is; null where the file does not say.</summary>
    public PdfAnnotationSubtype? Subtype { get; internal init; }

    /// <summary>Gets where the annotation is, its <c>/Rect</c>, in default user space units; null where the file gives no rectangle. It may cover no area.</summary>
    public PdfRectangle? Area { get; internal init; }

    /// <summary>Gets what the annotation is known by among those of its page, its <c>/NM</c>; null for none, or for one that is no name.</summary>
    public PdfAnnotationName? Name { get; internal init; }

    /// <summary>Gets what the annotation says, its <c>/Contents</c>; null for nothing.</summary>
    public string? Contents { get; internal init; }

    /// <summary>Gets when the annotation was last changed, its <c>/M</c>; null for no date, or for one that is text only.</summary>
    public DateTimeOffset? Modified { get; internal init; }

    /// <summary>Gets the annotation's color, its <c>/C</c>, each amount brought within 0 and 1; null for none.</summary>
    public PdfColor? Color { get; internal init; }

    /// <summary>Gets what the file asks of viewers for the annotation.</summary>
    public PdfAnnotationFlags Flags { get; internal init; }

    /// <summary>
    /// Gets the name of the layer the annotation is in, its <c>/OC</c>; null for none, or where a condition on several layers decides.
    /// </summary>
    public string? Layer { get; internal init; }

    /// <summary>
    /// Gets a value indicating whether the file draws the annotation (<c>/AP</c>, its normal appearance, in the state <c>/AS</c> names where it has
    /// several). Each viewer draws one it does not in its own way, or not at all.
    /// </summary>
    public bool HasAppearance { get; internal init; }

    /// <summary>The place of the annotation in the document that gave it, for the services that change it.</summary>
    internal AnnotationSource? Source { get; init; }
}
