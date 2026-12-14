using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The rule the value objects that stand for a PDF name share — a page mode, a page layout, a viewer's preferences: a name
/// is bytes, each a character from U+0001 to U+00FF, as <see cref="Objects.PdfName.Value"/> holds them.
/// </summary>
internal static class PdfNameValue
{
    /// <summary>The longest name ISO 32000-1 has a reader take (Annex C, Table C.1), in bytes.</summary>
    internal const int MaxLength = 127;

    /// <summary>The message a value that is no name's bytes is refused with.</summary>
    private const string Format = "A name is bytes, each a character from U+0001 to U+00FF, as PdfName.Value holds them.";

    /// <summary>Accepts text whose every character stands for a byte other than 0, which a name cannot hold.</summary>
    /// <param name="value">The name's text, its length checked first.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    internal static ValidationResult Validate(string value) =>
        value.AsSpan().ContainsAnyExceptInRange('\u0001', '\u00FF')
            ? ValidationResult.InvalidFormat(Format)
            : ValidationResult.Success;
}
