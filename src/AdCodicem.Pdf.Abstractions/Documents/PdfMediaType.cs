using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>The media type of a file, a type and a subtype separated by a slash, such as <c>text/xml</c> or <c>application/pdf</c>.</summary>
/// <remarks>
/// Written <c>(PdfMediaType)"text/xml"</c>. Each name is a letter or a digit followed by at most 126 letters, digits or <c>!#$&amp;-^_.+</c>, all ASCII
/// (RFC 6838, 4.2), and no parameter follows: <c>text/xml; charset=utf-8</c> is refused. Two media types are equal whatever the case they are written in, as
/// the RFC has it; the case is written as it was given, so that what a file states is what is read and what a caller gives is what is written.
/// </remarks>
[ValueObject<string>(
    MaxLength = 255,
    Comparison = StringComparison.OrdinalIgnoreCase,
    ExplicitConversionFromValue = true,
    Unicode = false,
    Description = "A media type, a type and a subtype separated by a slash, such as text/xml.")]
public readonly partial struct PdfMediaType : IValueObjectValidator<string>
{
    /// <summary>Accepts a type and a subtype separated by a slash, each named as RFC 6838 has it.</summary>
    /// <param name="value">The media type.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        var slash = value.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && IsRestrictedName(value.AsSpan(0, slash)) && IsRestrictedName(value.AsSpan(slash + 1))
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat(
                "A media type is a type and a subtype separated by a slash, each a letter or a digit followed by letters, digits or !#$&-^_.+ (RFC 6838), such as text/xml.");
    }

    private static bool IsRestrictedName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || name.Length > 127 || !char.IsAsciiLetterOrDigit(name[0]))
        {
            return false;
        }

        foreach (var character in name[1..])
        {
            if (!char.IsAsciiLetterOrDigit(character) && !"!#$&-^_.+".Contains(character, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }
}
