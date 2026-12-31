using System.Diagnostics.CodeAnalysis;
using System.Text.Unicode;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the texts of an annotation we write are asked.</summary>
internal static class SpecText
{
    /// <summary>Gives <paramref name="text"/> back, which has no lone surrogate.</summary>
    /// <param name="text">The text; null for none.</param>
    /// <param name="name">What the caller names it.</param>
    /// <exception cref="ArgumentException"><paramref name="text"/> has a lone surrogate.</exception>
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Checked(string? text, string name) =>
        text is null || Utf16.IsValid(text)
            ? text
            : throw new ArgumentException("The text has a lone surrogate, which no text of a file writes.", name);
}
