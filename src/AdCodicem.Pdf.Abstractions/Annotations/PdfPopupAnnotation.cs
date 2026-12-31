using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The window that shows what another annotation says, as the file has it.</summary>
public sealed record PdfPopupAnnotation : PdfAnnotation
{
    internal PdfPopupAnnotation()
    {
    }

    /// <summary>Gets the annotation whose text the window shows, its <c>/Parent</c>, named and not followed; null where the file does not say.</summary>
    public PdfObjectId? Parent { get; internal init; }

    /// <summary>Gets a value indicating whether the window is shown open.</summary>
    public bool IsOpen { get; internal init; }
}
