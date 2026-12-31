using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Layers;

/// <summary>What a layer is meant for (<c>/Intent</c>, ISO 32000-1, 8.11.2.3); a name, such as <c>View</c>.</summary>
/// <remarks>
/// ISO 32000 defines <see cref="View"/> and <see cref="Design"/>, and <see cref="All"/> for a configuration. Another name, which a file may write, is
/// an intent all the same. The value is the name's bytes, each a character, as <see cref="Objects.PdfName.Value"/> holds them.
/// </remarks>
[ValueObject<string>(MinLength = 1, MaxLength = PdfNameValue.MaxLength, Description = "What a layer is meant for: a name, such as View.")]
public readonly partial struct PdfLayerIntent : IValueObjectValidator<string>
{
    /// <summary>What a reader of the document shows and hides: the default.</summary>
    [KnownValue]
    public static readonly PdfLayerIntent View = Known("View");

    /// <summary>What a designer arranges the content with.</summary>
    [KnownValue]
    public static readonly PdfLayerIntent Design = Known("Design");

    /// <summary>Every intent, in a configuration.</summary>
    [KnownValue]
    public static readonly PdfLayerIntent All = Known("All");

    /// <summary>Accepts a name's bytes, each a character other than U+0000 and up to U+00FF.</summary>
    /// <param name="value">The name, without its solidus.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => PdfNameValue.Validate(value);
}
