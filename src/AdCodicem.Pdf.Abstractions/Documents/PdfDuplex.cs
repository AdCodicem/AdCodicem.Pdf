using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The paper handling a viewer's print dialog starts with (<c>/Duplex</c> of <c>/ViewerPreferences</c>, ISO 32000-1, 12.2,
/// PDF 1.7); a name, such as <c>DuplexFlipLongEdge</c>.
/// </summary>
/// <remarks>
/// The handlings ISO 32000 defines are the named values below. Another name, which a file may write, is read and written
/// as it is. The value is the name's bytes, each a character, as <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "A duplex mode: the name of the paper handling a print dialog starts with, such as Simplex.")]
public readonly partial struct PdfDuplex : IValueObjectValidator<string>
{
    /// <summary>One side of the paper.</summary>
    [KnownValue]
    public static readonly PdfDuplex Simplex = Known("Simplex");

    /// <summary>Both sides, the paper flipped on its short edge.</summary>
    [KnownValue]
    public static readonly PdfDuplex DuplexFlipShortEdge = Known("DuplexFlipShortEdge");

    /// <summary>Both sides, the paper flipped on its long edge.</summary>
    [KnownValue]
    public static readonly PdfDuplex DuplexFlipLongEdge = Known("DuplexFlipLongEdge");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
