using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Cli;

/// <summary>What the tool does to text before a terminal shows it.</summary>
internal static class ToolText
{
    /// <summary>
    /// <paramref name="text"/> with every control character written as <c>\u</c> and its four hexadecimal digits: a string
    /// read from a file is hostile, and an escape sequence in a title must not drive the terminal that shows it.
    /// </summary>
    public static string Printable(string text)
    {
        var first = IndexOfControl(text);

        if (first < 0)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 16);
        builder.Append(text, 0, first);

        for (var index = first; index < text.Length; index++)
        {
            var character = text[index];

            if (char.IsControl(character))
            {
                builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}");
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>Writes an enumeration member as the JSON and the text name it: <c>RebuildIndex</c> as <c>rebuildIndex</c>.</summary>
    public static string Camel<T>(T value)
        where T : struct, Enum
    {
        var name = value.ToString();
        return name.Length > 0 && char.IsUpper(name[0]) ? string.Concat(name[..1].ToLowerInvariant(), name.AsSpan(1)) : name;
    }

    private static int IndexOfControl(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            if (char.IsControl(text[index]))
            {
                return index;
            }
        }

        return -1;
    }
}
