using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// An outline item that runs an action none of the other targets says (ISO 32000-1, 12.6): JavaScript, <c>Launch</c>, a
/// <c>GoTo</c> that leads to no page, a type ISO 32000 does not define. Only a document read gives one.
/// </summary>
/// <remarks>Two are equal where their actions are the same object.</remarks>
public sealed record PdfOtherTarget : PdfOutlineTarget
{
    internal PdfOtherTarget(PdfDictionary action) => Action = action;

    /// <summary>
    /// Gets the action, as the document holds it, its type its <c>/S</c>. A reference it holds is resolved through the document
    /// when read, so it is read while the document is open.
    /// </summary>
    public PdfDictionary Action { get; }
}
