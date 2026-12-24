using System.Buffers;
using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The pattern a split names its parts by (<see cref="PdfSplitOptions.FileNames"/>): text, and the placeholders
/// <c>{index}</c>, <c>{title}</c> and <c>{label}</c>, a brace written twice standing for itself.
/// </summary>
internal static class FileNamePattern
{
    /// <summary>The longest pattern taken.</summary>
    public const int MaxLength = 100;

    /// <summary>The characters no file name holds on Windows, the path separators among them.</summary>
    public static readonly SearchValues<char> Reserved = SearchValues.Create("<>:\"/\\|?*");

    /// <summary>Refuses <paramref name="pattern"/> where it is empty, too long, no pattern, or holds what no file name may.</summary>
    public static string Checked(string pattern, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern, name);

        if (pattern.Length > MaxLength)
        {
            throw new ArgumentException($"The pattern is {pattern.Length} characters long, and {MaxLength} is the most: a file name has little more.", name);
        }

        if (pattern.AsSpan().ContainsAny(Reserved) || pattern.EnumerateRunes().Any(Hidden))
        {
            throw new ArgumentException($"The pattern '{pattern}' holds a character no file name may: <, >, :, \", /, \\, |, ?, *, a control character, one that turns the direction of text or shows nothing, or half of a surrogate pair.", name);
        }

        _ = Expand(pattern, string.Empty, string.Empty, string.Empty, name);
        return pattern;
    }

    /// <summary>Tells whether a name would not show <paramref name="rune"/>; half of a surrogate pair reads as U+FFFD.</summary>
    private static bool Hidden(Rune rune) =>
        rune == Rune.ReplacementChar || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format;

    /// <summary>Gives <paramref name="pattern"/> with its placeholders replaced.</summary>
    public static string Expand(string pattern, string index, string title, string label, string name)
    {
        var text = new StringBuilder(pattern.Length + title.Length);

        for (var i = 0; i < pattern.Length; i++)
        {
            var character = pattern[i];

            if (character is not ('{' or '}'))
            {
                _ = text.Append(character);
                continue;
            }

            if (i + 1 < pattern.Length && pattern[i + 1] == character)
            {
                _ = text.Append(character);
                i++;
                continue;
            }

            var end = character == '{' ? pattern.IndexOf('}', i) : -1;

            _ = text.Append((end < 0 ? null : pattern[(i + 1)..end]) switch
            {
                "index" => index,
                "title" => title,
                "label" => label,
                _ => throw new ArgumentException($"The pattern '{pattern}' has at character {i + 1} a brace that is none of {{index}}, {{title}} and {{label}}: write a brace twice to have it in the name.", name),
            });

            i = end;
        }

        return text.ToString();
    }
}
