using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the value objects that are names of a file ask of one.</summary>
internal static class PdfNameRule
{
    /// <summary>Accepts a name of one character at least, without a null character, which a PDF name cannot hold.</summary>
    /// <param name="value">The name, without its slash.</param>
    /// <param name="noun">What the name is, with its article.</param>
    public static ValidationResult Validate(string value, string noun) =>
        value.Length > 0 && !value.Contains('\0', StringComparison.Ordinal)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat($"{noun} is a name of one character at least, without a null character.");
}
