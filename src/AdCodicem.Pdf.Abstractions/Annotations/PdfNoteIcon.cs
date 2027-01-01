using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The icon a note is shown as, its <c>/Name</c> (ISO 32000-2, 12.5.6.4, table 175): the name, without its slash.</summary>
/// <remarks>
/// The named values are those the standard lists. A file may write another name, which reads as itself. One longer than 127 bytes, the longest ISO 32000-1
/// has a reader take, reads as <see cref="Note"/>.
/// </remarks>
[ValueObject<string>(MaxLength = 127, ExplicitConversionFromValue = true, Description = "The icon a note is shown as, such as Comment.")]
public readonly partial struct PdfNoteIcon : IValueObjectValidator<string>
{
    /// <summary>A sheet with lines, the default.</summary>
    [KnownValue]
    public static readonly PdfNoteIcon Note = Known("Note");

    /// <summary>A speech bubble.</summary>
    [KnownValue]
    public static readonly PdfNoteIcon Comment = Known("Comment");

    /// <summary>A key.</summary>
    [KnownValue]
    public static readonly PdfNoteIcon Key = Known("Key");

    /// <summary>A question mark.</summary>
    [KnownValue]
    public static readonly PdfNoteIcon Help = Known("Help");

    /// <summary>The mark of a paragraph to begin.</summary>
    [KnownValue]
    public static readonly PdfNoteIcon NewParagraph = Known("NewParagraph");

    /// <summary>The mark of a paragraph.</summary>
    [KnownValue]
    public static readonly PdfNoteIcon Paragraph = Known("Paragraph");

    /// <summary>The mark of a text to insert.</summary>
    [KnownValue]
    public static readonly PdfNoteIcon Insert = Known("Insert");

    /// <summary>Accepts a name of one character at least, each from U+0001 to U+00FF: a byte of the name, never the null one.</summary>
    /// <param name="value">The name, without its slash.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameRule.Validate(value, "An icon");
}
