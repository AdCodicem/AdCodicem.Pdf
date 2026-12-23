namespace AdCodicem.Pdf.Documents;

/// <summary>Where an outline item leads (<see cref="PdfOutlineTarget.Kind"/>).</summary>
public enum PdfOutlineTargetKind
{
    /// <summary>A page of the item's document, shown as <see cref="PdfOutlineTarget.Destination"/> says.</summary>
    Page,

    /// <summary>The place the item's document gives the name <see cref="PdfOutlineTarget.DestinationName"/>.</summary>
    NamedDestination,

    /// <summary>Another PDF file, <see cref="PdfOutlineTarget.File"/> (a <c>GoToR</c> action, ISO 32000-1, 12.6.4.3).</summary>
    Remote,

    /// <summary>
    /// A PDF embedded in a document, <see cref="PdfOutlineTarget.Attachment"/> where it is one of the item's own document's
    /// embedded files (a <c>GoToE</c> action, ISO 32000-1, 12.6.4.4).
    /// </summary>
    Embedded,

    /// <summary>A URI, <see cref="PdfOutlineTarget.Uri"/> (a <c>URI</c> action, ISO 32000-1, 12.6.4.7).</summary>
    Uri,

    /// <summary>
    /// Any other action, or one that names nothing its type needs, which <see cref="PdfOutlineTarget.Action"/> gives as the
    /// document holds it: a <c>JavaScript</c>, a <c>Launch</c>, a <c>GoTo</c> that lands on no page.
    /// </summary>
    Action,
}
