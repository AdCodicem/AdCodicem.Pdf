using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Layers;

/// <summary>What a layer made for printing holds (<c>/Print</c>, ISO 32000-1, Table 102); a name, such as <c>Watermark</c>.</summary>
/// <remarks>
/// The kinds ISO 32000 gives as examples are the named values below; another name is a kind all the same. The value is the name's bytes, each a
/// character, as <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "What a layer made for printing holds: a name, such as Watermark.")]
public readonly partial struct PdfLayerPrintKind : IValueObjectValidator<string>
{
    /// <summary>The overlaps of inks that hide a misplaced plate.</summary>
    [KnownValue]
    public static readonly PdfLayerPrintKind Trapping = Known("Trapping");

    /// <summary>The marks a printer cuts and aligns by.</summary>
    [KnownValue]
    public static readonly PdfLayerPrintKind PrintersMarks = Known("PrintersMarks");

    /// <summary>A watermark.</summary>
    [KnownValue]
    public static readonly PdfLayerPrintKind Watermark = Known("Watermark");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
