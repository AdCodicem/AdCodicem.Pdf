using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Writes names and texts as CSS, as the CSSOM serializes them (section 2.1).</summary>
internal static class CssWriter
{
    /// <summary>Writes a name.</summary>
    /// <param name="text">Where it is written.</param>
    /// <param name="name">The name.</param>
    internal static void WriteIdent(StringBuilder text, string name)
    {
        if (name.Length == 0)
        {
            // Only a string is a name without a character.
            text.Append("\"\"");
            return;
        }

        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            var isDigitFirst = char.IsAsciiDigit(character) && (index == 0 || (index == 1 && name[0] == '-'));

            if ((char.IsControl(character) && character < 0x80) || isDigitFirst)
            {
                text.Append(CultureInfo.InvariantCulture, $"\\{(int)character:x} ");
            }
            else if (!(CssCharacters.IsName(character) || char.IsSurrogate(character)) || (character == '-' && name.Length == 1))
            {
                text.Append('\\').Append(character);
            }
            else
            {
                text.Append(character);
            }
        }
    }

    /// <summary>Writes a text between quotes.</summary>
    /// <param name="text">Where it is written.</param>
    /// <param name="value">The text.</param>
    internal static void WriteString(StringBuilder text, string value)
    {
        text.Append('"');

        foreach (var character in value)
        {
            if (char.IsControl(character) && character < 0x80)
            {
                text.Append(CultureInfo.InvariantCulture, $"\\{(int)character:x} ");
            }
            else
            {
                (character is '"' or '\\' ? text.Append('\\') : text).Append(character);
            }
        }

        text.Append('"');
    }
}
