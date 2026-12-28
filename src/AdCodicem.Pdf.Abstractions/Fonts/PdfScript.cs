using System.Text;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Fonts;

/// <summary>A script a text is written in, such as Latin or Arabic, by its ISO 15924 code: four letters, <c>Latn</c> or <c>Arab</c>.</summary>
/// <remarks>
/// The named values are the scripts Unicode gives characters (UAX #24). ISO 15924 has codes for others, <c>Jpan</c> among them, which
/// are ways to write a language in several of them: Japanese is written in <see cref="Han"/>, <see cref="Hiragana"/> and
/// <see cref="Katakana"/>. The case the code is given in does not count.
/// </remarks>
[ValueObject<string>(ExplicitConversionFromValue = true, Unicode = false, Description = "The ISO 15924 code of a script, such as Latn.")]
public readonly partial struct PdfScript : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>Writes the code as ISO 15924 does: a capital, then three small letters.</summary>
    /// <param name="value">The code as written.</param>
    /// <returns>The code.</returns>
    public static string NormalizeValue(string value) => value.Length != 4 || !Ascii.IsValid(value)
        ? value
        : string.Create(value.Length, value, static (code, value) =>
        {
            Ascii.ToLower(value, code, out _);
            code[0] = char.ToUpperInvariant(code[0]);
        });

    /// <summary>Accepts four letters.</summary>
    /// <param name="value">The code, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        var letters = 0;

        foreach (var character in value)
        {
            letters = char.IsAsciiLetter(character) ? letters + 1 : int.MinValue;
        }

        return letters == 4 ? ValidationResult.Success : ValidationResult.InvalidFormat("A script's ISO 15924 code is four letters, such as Latn.");
    }
}
