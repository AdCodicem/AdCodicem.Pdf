using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The page scaling a viewer's print dialog starts with (<c>/PrintScaling</c> of <c>/ViewerPreferences</c>, ISO 32000-1,
/// 12.2, PDF 1.6); a name, such as <c>None</c>.
/// </summary>
/// <remarks>
/// The scalings ISO 32000 defines are the named values below. Another name, which a file may write, is read and written as
/// it is. The value is the name's bytes, each a character, as <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "A print scaling: the name of the scaling a print dialog starts with, such as None.")]
public readonly partial struct PdfPrintScaling : IValueObjectValidator<string>
{
    /// <summary>No scaling: pages print at their size.</summary>
    [KnownValue]
    public static readonly PdfPrintScaling None = Known("None");

    /// <summary>The viewer's own default scaling: the default.</summary>
    [KnownValue]
    public static readonly PdfPrintScaling AppDefault = Known("AppDefault");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
