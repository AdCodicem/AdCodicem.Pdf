using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What kind of annotation one is, its <c>/Subtype</c> (ISO 32000-2, 12.5.6.1, table 171): the name, without its slash.</summary>
/// <remarks>
/// The named values are those the table lists. A file may write another name, which reads as itself. One longer than 127 bytes, the longest ISO 32000-1 has
/// a reader take, is read as none.
/// </remarks>
[ValueObject<string>(MaxLength = 127, ExplicitConversionFromValue = true, Description = "What kind of annotation one is, such as Highlight or Link.")]
public readonly partial struct PdfAnnotationSubtype : IValueObjectValidator<string>
{
    /// <summary>A note, shown as an icon that opens (<see cref="PdfNoteAnnotation"/>).</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Text = Known("Text");

    /// <summary>A link to a place of the document, another file or an address.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Link = Known("Link");

    /// <summary>Text written on the page.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype FreeText = Known("FreeText");

    /// <summary>A straight line.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Line = Known("Line");

    /// <summary>A rectangle.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Square = Known("Square");

    /// <summary>An ellipse.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Circle = Known("Circle");

    /// <summary>A closed line through several points.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Polygon = Known("Polygon");

    /// <summary>An open line through several points.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype PolyLine = Known("PolyLine");

    /// <summary>Text highlighted.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Highlight = Known("Highlight");

    /// <summary>Text underlined.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Underline = Known("Underline");

    /// <summary>Text underlined with a zigzag.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Squiggly = Known("Squiggly");

    /// <summary>Text struck out.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype StrikeOut = Known("StrikeOut");

    /// <summary>The mark of a text to insert.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Caret = Known("Caret");

    /// <summary>A rubber stamp.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Stamp = Known("Stamp");

    /// <summary>Freehand strokes.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Ink = Known("Ink");

    /// <summary>The window that shows another annotation's text.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Popup = Known("Popup");

    /// <summary>A file, shown as an icon.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype FileAttachment = Known("FileAttachment");

    /// <summary>A sound, shown as an icon.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Sound = Known("Sound");

    /// <summary>A film.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Movie = Known("Movie");

    /// <summary>The area a media clip plays in.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Screen = Known("Screen");

    /// <summary>The face of a form field.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Widget = Known("Widget");

    /// <summary>A printer's mark, such as a registration target.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype PrinterMark = Known("PrinterMark");

    /// <summary>A trap network, for a press.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype TrapNet = Known("TrapNet");

    /// <summary>What is printed at a fixed size and place, whatever the page.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Watermark = Known("Watermark");

    /// <summary>A three-dimensional model.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype ThreeD = Known("3D");

    /// <summary>What is to be taken out of the page.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Redact = Known("Redact");

    /// <summary>What is measured on a three-dimensional model.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype Projection = Known("Projection");

    /// <summary>A media clip with a player of its own.</summary>
    [KnownValue]
    public static readonly PdfAnnotationSubtype RichMedia = Known("RichMedia");

    /// <summary>Accepts a name of one character at least, each from U+0001 to U+00FF: a byte of the name, never the null one.</summary>
    /// <param name="value">The name, without its slash.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameRule.Validate(value, "A subtype");
}
