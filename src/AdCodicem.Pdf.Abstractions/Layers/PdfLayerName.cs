using System.Text.Unicode;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Layers;

/// <summary>What a layer we write is named, as a viewer's panel shows it (ISO 32000-1, 8.11.2.1).</summary>
/// <remarks>
/// Written <c>(PdfLayerName)"Office use"</c>. It is not empty and holds no lone surrogate, which no text of a file writes; its case and its spaces count. A layer a file
/// has may be named anything, or nothing: <see cref="PdfLayer.Name"/> is a text.
/// </remarks>
[ValueObject<string>(ExplicitConversionFromValue = true, Description = "What a layer is named, such as Office use.")]
public readonly partial struct PdfLayerName : IValueObjectValidator<string>
{
    /// <summary>Gives this name back, which <c>default</c>, made without <see cref="Create"/>, is not.</summary>
    /// <exception cref="ArgumentException">It is <c>default</c>.</exception>
    internal PdfLayerName Made(string name) => string.IsNullOrEmpty(Value) ? throw new ArgumentException("The value names no layer.", name) : this;

    /// <summary>Accepts a name of one character at least that holds no lone surrogate.</summary>
    /// <param name="value">The name.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) => Utf16.IsValid(value)
        ? ValidationResult.Success
        : ValidationResult.InvalidFormat("A layer's name holds no lone surrogate, which UTF-16 does not encode.");
}
