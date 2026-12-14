using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The reading order of a document's text, which a viewer lays pages side by side in (<c>/Direction</c> of
/// <c>/ViewerPreferences</c>, ISO 32000-1, 12.2, PDF 1.3); a name, such as <c>L2R</c>.
/// </summary>
/// <remarks>
/// The directions ISO 32000 defines are the named values below. Another name, which a file may write, is read and written
/// as it is. The value is the name's bytes, each a character, as <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "A reading order: the name of the direction a document's text reads in, such as L2R.")]
public readonly partial struct PdfReadingDirection : IValueObjectValidator<string>
{
    /// <summary>Left to right (<c>L2R</c>): the default.</summary>
    [KnownValue]
    public static readonly PdfReadingDirection LeftToRight = Known("L2R");

    /// <summary>Right to left (<c>R2L</c>), as Arabic and Hebrew read; vertical writing too.</summary>
    [KnownValue]
    public static readonly PdfReadingDirection RightToLeft = Known("R2L");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
