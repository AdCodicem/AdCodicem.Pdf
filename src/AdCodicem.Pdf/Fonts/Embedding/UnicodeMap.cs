using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Fonts.Embedding;

/// <summary>Writes the CMap that says which text each code of a font stands for (ISO 32000-1, 9.10.3).</summary>
internal static class UnicodeMap
{
    /// <summary>The most characters a code stands for here: a destination has 512 bytes at most.</summary>
    public const int MaxLength = 256;

    /// <summary>The most entries of a block, the CMap format's own limit.</summary>
    private const int MaxBlock = 100;

    /// <summary>Writes the CMap of codes of two bytes.</summary>
    /// <param name="texts">What each code stands for, by code from 0; empty for one no content shows.</param>
    public static byte[] Write(IReadOnlyList<string> texts)
    {
        var (characters, ranges) = (new List<string>(), new List<string>());

        for (var code = 0; code < texts.Count;)
        {
            if (texts[code].Length == 0)
            {
                code++;
                continue;
            }

            var last = code;

            while (last + 1 < texts.Count && Follows(texts[last], texts[last + 1], last + 1))
            {
                last++;
            }

            if (last > code)
            {
                ranges.Add(string.Create(CultureInfo.InvariantCulture, $"<{code:X4}> <{last:X4}> <{Hexadecimal(texts[code])}>\n"));
            }
            else
            {
                characters.Add(string.Create(CultureInfo.InvariantCulture, $"<{code:X4}> <{Hexadecimal(texts[code])}>\n"));
            }

            code = last + 1;
        }

        var map = new StringBuilder("""
            /CIDInit /ProcSet findresource begin
            12 dict begin
            begincmap
            /CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def
            /CMapName /Adobe-Identity-UCS def
            /CMapType 2 def
            1 begincodespacerange
            <0000> <FFFF>
            endcodespacerange

            """.ReplaceLineEndings("\n"));
        Append(map, characters, "bfchar");
        Append(map, ranges, "bfrange");
        map.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return Encoding.ASCII.GetBytes(map.ToString());
    }

    /// <summary>
    /// Tells whether <paramref name="next"/>, what <paramref name="code"/> stands for, goes on a range: one character that follows the one
    /// before, whose last byte and the code's both count up without a carry, as a range is held to.
    /// </summary>
    private static bool Follows(string text, string next, int code) =>
        text.Length == 1 && next.Length == 1 && next[0] == text[0] + 1 && (next[0] & 0xFF) != 0 && (code & 0xFF) != 0 && !IsReplaced(text[0]) && !IsReplaced(next[0]);

    private static bool IsReplaced(char character) => char.IsSurrogate(character) || character is '\0' or '\uFFFE' or '\uFEFF';

    /// <summary>Writes a text in UTF-16BE; half of a pair, alone, is no text, and is the replacement character.</summary>
    /// <remarks>
    /// PDF/A-2u and PDF/UA-1 have no code stand for U+0000, U+FFFE or U+FEFF. The first two are no text either; the last, where it is no
    /// byte order mark, is what U+2060 replaced.
    /// </remarks>
    private static string Hexadecimal(string text) =>
        Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text.Replace('\0', '\uFFFD').Replace('\uFFFE', '\uFFFD').Replace('\uFEFF', '\u2060')));

    private static void Append(StringBuilder map, List<string> entries, string kind)
    {
        foreach (var block in entries.Chunk(MaxBlock))
        {
            map.Append(CultureInfo.InvariantCulture, $"{block.Length} begin{kind}\n").AppendJoin("", block).Append(CultureInfo.InvariantCulture, $"end{kind}\n");
        }
    }
}
