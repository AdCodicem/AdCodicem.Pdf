using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the value objects that are names of a file ask of one.</summary>
internal static class PdfNameRule
{
    /// <summary>
    /// Accepts a name of one character at least, each a byte of the name: from U+0001, since a PDF name cannot hold a null character, to U+00FF, past which none is written.
    /// </summary>
    /// <param name="value">The name, without its slash.</param>
    /// <param name="noun">What the name is, with its article.</param>
    public static ValidationResult Validate(string value, string noun) =>
        value.Length > 0 && !value.AsSpan().ContainsAnyExceptInRange('\u0001', '\u00FF')
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat($"{noun} is a name of one character at least, each from U+0001 to U+00FF.");
}
