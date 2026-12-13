using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A version of PDF as a file declares it, one digit, a period and one digit, such as <c>1.7</c> (ISO 32000-1, 7.5.2).
/// </summary>
/// <remarks>
/// Versions compare in the order they were published, <see cref="Pdf20"/> after <see cref="Pdf17"/>. A version so written
/// that ISO 32000 does not define, such as <c>1.8</c>, is a version all the same, as a file may name one; anything else is
/// refused.
/// </remarks>
[ValueObject<string>(MinLength = 3, MaxLength = 3, Unicode = false, Description = "A version of PDF: a digit, a period and a digit.")]
public readonly partial struct PdfVersion : IValueObjectValidator<string>
{
    /// <summary>PDF 1.0.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf10 = Known("1.0");

    /// <summary>PDF 1.1.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf11 = Known("1.1");

    /// <summary>PDF 1.2.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf12 = Known("1.2");

    /// <summary>PDF 1.3.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf13 = Known("1.3");

    /// <summary>PDF 1.4.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf14 = Known("1.4");

    /// <summary>PDF 1.5: the first with cross-reference and object streams.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf15 = Known("1.5");

    /// <summary>PDF 1.6.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf16 = Known("1.6");

    /// <summary>PDF 1.7, ISO 32000-1.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf17 = Known("1.7");

    /// <summary>PDF 2.0, ISO 32000-2.</summary>
    [KnownValue]
    public static readonly PdfVersion Pdf20 = Known("2.0");

    /// <summary>Accepts a digit, a period and a digit; the length is checked first.</summary>
    /// <param name="value">The version as written.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        char.IsAsciiDigit(value[0]) && value[1] == '.' && char.IsAsciiDigit(value[2])
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("A version of PDF is a digit, a period and a digit, such as 1.7.");
}
