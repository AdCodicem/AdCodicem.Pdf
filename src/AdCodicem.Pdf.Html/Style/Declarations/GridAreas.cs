using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Says whether rows of names make a grid (CSS Grid Layout 1, section 7.3).</summary>
internal static class GridAreas
{
    private const string WhiteSpace = " \t\n\r\f";

    /// <summary>Says whether rows have as many cells each, one at least, and the cells of each name fill a rectangle.</summary>
    /// <param name="rows">The rows, each a text.</param>
    /// <returns>Whether they do.</returns>
    internal static bool AreValid(ReadOnlySpan<StyleValue> rows)
    {
        var areas = new Dictionary<string, Area>(StringComparer.Ordinal);
        var width = -1;

        for (var row = 0; row < rows.Length; row++)
        {
            ReadOnlySpan<char> text = ((StringValue)rows[row]).Text;
            var column = 0;

            while (!(text = text.TrimStart(WhiteSpace)).IsEmpty)
            {
                // Dots together are one cell without a name.
                var length = text[0] == '.' ? LengthOf(text, static character => character == '.') : LengthOf(text, IsOfName);

                if (length == 0)
                {
                    return false;
                }

                if (text[0] != '.')
                {
                    ref var area = ref CollectionsMarshal.GetValueRefOrAddDefault(areas, text[..length].ToString(), out var isThere);
                    area = isThere ? area.With(row, column) : new Area(row, row, column, column, 1);
                }

                text = text[length..];
                column++;
            }

            if (column == 0 || (width >= 0 && column != width))
            {
                return false;
            }

            width = column;
        }

        foreach (var area in areas.Values)
        {
            if (!area.IsFull)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsOfName(char character) => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or >= '\u0080';

    private static int LengthOf(ReadOnlySpan<char> text, Func<char, bool> isOf)
    {
        var length = 0;

        while (length < text.Length && isOf(text[length]))
        {
            length++;
        }

        return length;
    }

    /// <summary>The cells of a name: how far they go, and how many they are.</summary>
    private readonly record struct Area(int Top, int Bottom, int Left, int Right, int Count)
    {
        internal bool IsFull => (Bottom - Top + 1L) * (Right - Left + 1L) == Count;

        internal Area With(int row, int column) => new(Top, row, Math.Min(Left, column), Math.Max(Right, column), Count + 1);
    }
}
