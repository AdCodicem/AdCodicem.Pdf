using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Cli;

/// <summary>What the tool does to text before a terminal shows it, and how it names an enumeration's member.</summary>
internal static class ToolTextExtensions
{
    extension(string text)
    {
        /// <summary>
        /// The text itself, or, of one longer than <paramref name="length"/>, its first characters and an ellipsis: a file may give a
        /// text of megabytes, and thousands of objects that share it.
        /// </summary>
        public string Shortened(int length)
        {
            if (text.Length <= length)
            {
                return text;
            }

            // A pair of surrogates is kept whole or left out.
            return string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[length - 1]) ? length - 1 : length), "…");
        }

        /// <summary>
        /// The text with every control character written as <c>\u</c> and its four hexadecimal digits: a string read from
        /// a file is hostile, and an escape sequence in a title must not drive the terminal that shows it.
        /// </summary>
        public string Printable()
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
    }

    extension<T>(T value)
        where T : struct, Enum
    {
        /// <summary>The member's name as the JSON and the text write it: <c>RebuildIndex</c> as <c>rebuildIndex</c>.</summary>
        public string ToCamelCase()
        {
            var name = value.ToString();
            return char.IsUpper(name[0]) ? string.Concat(name[..1].ToLowerInvariant(), name.AsSpan(1)) : name;
        }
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
