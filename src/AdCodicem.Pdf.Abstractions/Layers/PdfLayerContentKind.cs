using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Layers;

/// <summary>What the application that made a layer says it holds (<c>/CreatorInfo</c>, ISO 32000-1, Table 102); a name, such as <c>Artwork</c>.</summary>
/// <remarks>
/// The kinds ISO 32000 suggests are the named values below; another name is a kind all the same. The value is the name's bytes, each a character, as
/// <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "What a layer holds, as its application says: a name, such as Artwork.")]
public readonly partial struct PdfLayerContentKind : IValueObjectValidator<string>
{
    /// <summary>The work of a graphic design or a publishing application.</summary>
    [KnownValue]
    public static readonly PdfLayerContentKind Artwork = Known("Artwork");

    /// <summary>A technical design, such as a building plan or a schematic.</summary>
    [KnownValue]
    public static readonly PdfLayerContentKind Technical = Known("Technical");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
