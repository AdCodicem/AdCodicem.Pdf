using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What a line is ended with, a name of its <c>/LE</c> (ISO 32000-2, 12.5.6.7, table 179), without its slash.</summary>
/// <remarks>
/// The named values are those the standard lists. A file may write another name, which reads as itself. One longer than 127 bytes, the longest ISO 32000-1
/// has a reader take, reads as <see cref="None"/>.
/// </remarks>
[ValueObject<string>(MaxLength = 127, ExplicitConversionFromValue = true, Description = "What a line is ended with, such as OpenArrow.")]
public readonly partial struct PdfLineEnding : IValueObjectValidator<string>
{
    /// <summary>Nothing, the default.</summary>
    [KnownValue]
    public static readonly PdfLineEnding None = Known("None");

    /// <summary>A square.</summary>
    [KnownValue]
    public static readonly PdfLineEnding Square = Known("Square");

    /// <summary>A circle.</summary>
    [KnownValue]
    public static readonly PdfLineEnding Circle = Known("Circle");

    /// <summary>A diamond.</summary>
    [KnownValue]
    public static readonly PdfLineEnding Diamond = Known("Diamond");

    /// <summary>Two strokes that meet at the end, as an arrow's.</summary>
    [KnownValue]
    public static readonly PdfLineEnding OpenArrow = Known("OpenArrow");

    /// <summary>A triangle that points out of the line.</summary>
    [KnownValue]
    public static readonly PdfLineEnding ClosedArrow = Known("ClosedArrow");

    /// <summary>A stroke across the line.</summary>
    [KnownValue]
    public static readonly PdfLineEnding Butt = Known("Butt");

    /// <summary>An open arrow that points into the line: the name <c>ROpenArrow</c>.</summary>
    [KnownValue]
    public static readonly PdfLineEnding OpenArrowReversed = Known("ROpenArrow");

    /// <summary>A closed arrow that points into the line: the name <c>RClosedArrow</c>.</summary>
    [KnownValue]
    public static readonly PdfLineEnding ClosedArrowReversed = Known("RClosedArrow");

    /// <summary>A stroke across the line, leaning.</summary>
    [KnownValue]
    public static readonly PdfLineEnding Slash = Known("Slash");

    /// <summary>Accepts a name of one character at least, each from U+0001 to U+00FF: a byte of the name, never the null one.</summary>
    /// <param name="value">The name, without its slash.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameRule.Validate(value, "A line's ending");
}
