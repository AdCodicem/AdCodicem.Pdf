using System.Buffers.Binary;
using System.Text;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The names an sfnt's <c>name</c> table gives a face: its family, its style and its PostScript name.</summary>
internal sealed class FontNames
{
    /// <summary>
    /// The most bytes of names decoded: twice what the 16-bit offsets and lengths of a table reach. A text many records share is decoded
    /// once for them all, so that a table whose names lie side by side, or one at the end of another, as in every font, never reaches it;
    /// one that made names of ever other stretches of the same text would.
    /// </summary>
    internal const int MaxNameBytes = 256 * 1024;

    private const int Header = 6;
    private const int Record = 12;
    private const int Unicode = 0;
    private const int Macintosh = 1;
    private const int Windows = 3;

    private const int LegacyFamily = 1;
    private const int LegacyStyle = 2;
    private const int PostScript = 6;
    private const int TypographicFamily = 16;
    private const int TypographicStyle = 17;

    private FontNames(IReadOnlyList<PdfFontFamily> families, IReadOnlyList<string> styles, string? postScriptName, bool isTruncated)
    {
        Families = families;
        Styles = styles;
        PostScriptName = postScriptName;
        IsTruncated = isTruncated;
    }

    /// <summary>Gets the family's names, the one to show first, each once.</summary>
    public IReadOnlyList<PdfFontFamily> Families { get; }

    /// <summary>Gets the style's names, the one to show first, each once.</summary>
    public IReadOnlyList<string> Styles { get; }

    /// <summary>Gets the face's PostScript name; null where it has none.</summary>
    public string? PostScriptName { get; }

    /// <summary>Gets whether the table ends before what it lists does.</summary>
    public bool IsTruncated { get; }

    /// <summary>Reads the names <paramref name="table"/>, a whole <c>name</c> table, holds.</summary>
    public static FontNames Read(ReadOnlySpan<byte> table)
    {
        var stated = table.UInt16At(2);
        var count = Math.Min(stated, Math.Max(0, table.Length - Header) / Record);
        var storage = table.UInt16At(4);
        var truncated = stated > count;
        var found = new List<(int Rank, int Kind, string Text)>();
        var decoded = new HashSet<(long, int)>(SeededComparer.Instance);
        var texts = new Dictionary<(long, bool), string>(SeededComparer.Instance);
        var left = MaxNameBytes;

        for (var i = 0; i < count; i++)
        {
            var record = Header + (i * Record);
            var (platform, encoding, language, name) = (table.UInt16At(record), table.UInt16At(record + 2), table.UInt16At(record + 4), table.UInt16At(record + 6));
            var (length, start) = (table.UInt16At(record + 8), storage + table.UInt16At(record + 10));

            // The other encodings of a Macintosh are those of its other scripts, which every font names itself in for Windows too.
            if (name is not (LegacyFamily or LegacyStyle or PostScript or TypographicFamily or TypographicStyle)
                || !(platform is Unicode or Windows || (platform == Macintosh && encoding == 0)))
            {
                continue;
            }

            if (!table.Holds(start, length))
            {
                truncated = true;
                continue;
            }

            var rank = Rank(platform, language) + (name is LegacyFamily or LegacyStyle ? 8 : 0);
            var kind = name is TypographicFamily or LegacyFamily ? LegacyFamily : name == PostScript ? PostScript : LegacyStyle;

            var place = ((long)start << 32) | (uint)length;

            if (!decoded.Add((place, (platform == Macintosh ? 1 << 16 : 0) | (rank << 8) | kind)))
            {
                continue;
            }

            if (!texts.TryGetValue((place, platform == Macintosh), out var text))
            {
                if (length > left)
                {
                    truncated = true;
                    continue;
                }

                left -= length;
                var bytes = table.Slice(start, length);
                text = (platform == Macintosh ? MacRoman.TextOf(bytes) : Encoding.BigEndianUnicode.GetString(bytes)).Trim();
                texts.Add((place, platform == Macintosh), text);
            }

            if (text.Length > 0)
            {
                found.Add((rank, kind, text));
            }
        }

        var ranked = found.OrderBy(item => item.Rank).ToList();
        return new FontNames(
            Array.AsReadOnly(ranked.Where(item => item.Kind == LegacyFamily)
                .Select(item => PdfFontFamily.TryCreate(item.Text, out var family) ? family : (PdfFontFamily?)null)
                .OfType<PdfFontFamily>()
                .DistinctBy(family => family.Value, StringComparer.OrdinalIgnoreCase)
                .ToArray()),
            Array.AsReadOnly(ranked.Where(item => item.Kind == LegacyStyle).Select(item => item.Text).Distinct(StringComparer.Ordinal).ToArray()),
            ranked.FirstOrDefault(item => item.Kind == PostScript).Text,
            truncated);
    }

    /// <summary>
    /// Writes a <c>name</c> table of the names a subset keeps, those <paramref name="table"/> gives in American English for Windows: its
    /// copyright, its family, its style, what tells it apart, its full name, its version and its PostScript name, each where it is there.
    /// </summary>
    public static byte[] Reduce(ReadOnlySpan<byte> table)
    {
        const int AmericanEnglish = 0x0409;
        var count = Math.Min(table.UInt16At(2), Math.Max(0, table.Length - Header) / Record);
        var storage = table.UInt16At(4);
        Span<int> places = stackalloc int[PostScript + 1];
        places.Fill(-1);
        var (kept, length) = (0, 0);

        for (var i = 0; i < count; i++)
        {
            var record = Header + (i * Record);
            var name = table.UInt16At(record + 6);

            if (name < places.Length && places[name] < 0
                && (table.UInt16At(record), table.UInt16At(record + 2), table.UInt16At(record + 4)) == (Windows, 1, AmericanEnglish)
                && table.Holds(storage + table.UInt16At(record + 10), table.UInt16At(record + 8))
                && length + table.UInt16At(record + 8) <= ushort.MaxValue)
            {
                places[name] = record;
                length += table.UInt16At(record + 8);
                kept++;
            }
        }

        var reduced = new byte[Header + (kept * Record) + length];
        BinaryPrimitives.WriteUInt16BigEndian(reduced.AsSpan(2), (ushort)kept);
        BinaryPrimitives.WriteUInt16BigEndian(reduced.AsSpan(4), (ushort)(Header + (kept * Record)));
        var (at, text) = (Header, 0);

        foreach (var record in places)
        {
            if (record < 0)
            {
                continue;
            }

            var size = table.UInt16At(record + 8);
            table.Slice(record, Record).CopyTo(reduced.AsSpan(at));
            BinaryPrimitives.WriteUInt16BigEndian(reduced.AsSpan(at + 10), (ushort)text);
            table.Slice(storage + table.UInt16At(record + 10), size).CopyTo(reduced.AsSpan(Header + (kept * Record) + text));
            at += Record;
            text += size;
        }

        return reduced;
    }

    /// <summary>Gives how soon a name is shown: American English, any other English, a name in no language, then the others.</summary>
    private static int Rank(int platform, int language) => (platform, language) switch
    {
        (Windows, 0x0409) => 0,
        (Windows, _) when (language & 0x3FF) == 0x09 => 1,
        (Unicode, _) => 2,
        (Macintosh, 0) => 3,
        _ => 4,
    };
}
