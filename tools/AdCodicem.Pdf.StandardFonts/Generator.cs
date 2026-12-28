using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.StandardFonts;

/// <summary>Generates the tables, in memory.</summary>
internal static class Generator
{
    /// <summary>The fonts, in the order the tables give them, each family's together.</summary>
    private static readonly string[] Fonts =
    [
        "Helvetica", "Helvetica-Bold", "Helvetica-Oblique", "Helvetica-BoldOblique", "Times-Roman", "Times-Bold", "Times-Italic", "Times-BoldItalic",
        "Courier", "Courier-Bold", "Courier-Oblique", "Courier-BoldOblique", "Symbol", "ZapfDingbats",
    ];

    /// <summary>Finds the repository that holds <paramref name="start"/>.</summary>
    public static string FindRepository(string start)
    {
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AdCodicem.Pdf.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidDataException($"No AdCodicem.Pdf.slnx above {start}: run the generator from a checkout of the repository.");
    }

    /// <summary>Generates each file, given with its path.</summary>
    public static List<(string Path, string Text)> Generate(string repository)
    {
        var tool = Path.Combine(repository, "tools", "AdCodicem.Pdf.StandardFonts");
        var target = Path.Combine(repository, "src", "AdCodicem.Pdf", "Fonts", "Standard");
        var glyphList = ReadGlyphList(Path.Combine(tool, "source", "glyphlist.txt"));

        return
        [
            (Path.Combine(target, "StandardFontData.g.cs"), FontData(tool, glyphList)),
            (Path.Combine(target, "AdobeGlyphList.g.cs"), GlyphList(glyphList)),
        ];
    }

    private static string FontData(string tool, SortedDictionary<string, int[]> glyphList)
    {
        var fonts = Fonts.Select(name => FontMetrics.Read(Path.Combine(tool, "source", name + ".afm"))).ToList();
        var text = Header("Adobe's metrics of the standard 14 fonts",
            "Copyright (c) 1985, 1987, 1988, 1989, 1990, 1991, 1992, 1993, 1997 Adobe Systems Incorporated. All rights reserved.",
            "Changed: reduced to lookup tables; the files themselves are in tools/AdCodicem.Pdf.StandardFonts/source.");
        text.Append("internal static partial class StandardFontData\n{\n");

        // The twelve Latin fonts have the same glyphs, so that a glyph has one number in all of them.
        var latin = GlyphSet(text, "Latin", fonts[0], name => Character(glyphList, name));
        var symbol = GlyphSet(text, "Symbol", fonts[12], name => Character(glyphList, name));
        var dingbats = Rows(Path.Combine(tool, "zapfdingbats.tsv")).ToDictionary(row => row[0], row => int.Parse(row[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture), StringComparer.Ordinal);
        dingbats.Add("space", ' ');
        var zapf = GlyphSet(text, "Dingbats", fonts[13], name => dingbats[name]);

        var encodings = Rows(Path.Combine(tool, "encodings.tsv"));
        Encoding(text, "Standard", "the encoding of the twelve Latin fonts' own programs", latin, fonts[0].Glyphs.Where(glyph => glyph.Code >= 0).Select(glyph => (glyph.Code, glyph.Name)));
        Encoding(text, "WinAnsi", "<c>WinAnsiEncoding</c>", latin, Named(encodings, 1));
        Encoding(text, "MacRoman", "<c>MacRomanEncoding</c>", latin, Named(encodings, 2));
        Encoding(text, "Symbol", "the Symbol font's own encoding", symbol, fonts[12].Glyphs.Where(glyph => glyph.Code >= 0).Select(glyph => (glyph.Code, glyph.Name)));
        Encoding(text, "Dingbats", "the ZapfDingbats font's own encoding", zapf, fonts[13].Glyphs.Where(glyph => glyph.Code >= 0).Select(glyph => (glyph.Code, glyph.Name)));

        for (var i = 0; i < fonts.Count; i++)
        {
            var font = fonts[i];
            var glyphs = i < 12 ? latin : i == 12 ? symbol : zapf;
            var widths = new int[glyphs.Count];

            if (font.Name != Fonts[i] || font.Glyphs.Count != glyphs.Count)
            {
                throw new InvalidDataException($"{Fonts[i]}'s file holds {font.Name}, with {font.Glyphs.Count} glyphs.");
            }

            foreach (var (name, _, width) in font.Glyphs)
            {
                widths[glyphs[name]] = width;
            }

            var box = font.Box;
            var property = Fonts[i].Replace("-", "", StringComparison.Ordinal);
            text.Append(CultureInfo.InvariantCulture, $"    /// <summary>The widths of {font.Name}'s glyphs, in thousandths of the size.</summary>\n");
            Numbers(text, "ushort", property + "Widths", widths);
            text.Append(CultureInfo.InvariantCulture, $"    /// <summary>{font.Name}'s own measures, in thousandths of the size.</summary>\n");
            text.Append(CultureInfo.InvariantCulture, $"    public static readonly StandardFontShape {property}Shape = new({box[0]}, {box[1]}, {box[2]}, {box[3]}, ascender: {font.Value("Ascender")}, descender: {font.Value("Descender")}, capHeight: {font.Value("CapHeight")}, xHeight: {font.Value("XHeight")}, italicAngle: {font.Value("ItalicAngle")}, stem: {font.Value("StdVW")}, underlinePosition: {font.Value("UnderlinePosition")}, underlineThickness: {font.Value("UnderlineThickness")});\n\n");
        }

        text.Length--;
        return text.Append("}\n").ToString();
    }

    private static string GlyphList(SortedDictionary<string, int[]> glyphs)
    {
        var text = Header("the Adobe Glyph List 2.0 (https://github.com/adobe-type-tools/agl-aglfn)",
            "Copyright 2002-2019 Adobe (http://www.adobe.com/), licensed under the BSD 3-Clause License, which NOTICE carries.",
            "Changed: reduced to lookup tables; the file itself is tools/AdCodicem.Pdf.StandardFonts/source/glyphlist.txt.");
        text.Append("internal static partial class AdobeGlyphList\n{\n");
        text.Append("    /// <summary>The names of the list, in ordinal order, one after another.</summary>\n");
        Names(text, "Names", [.. glyphs.Keys]);
        text.Append("    /// <summary>Where each name starts in <see cref=\"Names\"/>, and where the last ends.</summary>\n");
        Numbers(text, "ushort", "NameStarts", Starts(glyphs.Keys));

        // A name that stands for several characters gives where they start among them, past the last character a value holds.
        var several = new List<int>();
        var values = new List<int>();

        foreach (var characters in glyphs.Values)
        {
            if (characters.Length == 1)
            {
                values.Add(characters[0]);
                continue;
            }

            values.Add(0xD800 + several.Count);
            several.Add(characters.Length);
            several.AddRange(characters);
        }

        if (several.Count >= 0x800 || glyphs.Values.Any(characters => characters.Any(character => character is > 0xFFFF or (>= 0xD800 and < 0xE000))))
        {
            throw new InvalidDataException("The glyph list no longer fits its table.");
        }

        text.Append("    /// <summary>The character of each name, or, from U+D800, where in <see cref=\"Sequences\"/> its characters are.</summary>\n");
        Numbers(text, "ushort", "Values", values);
        text.Append("    /// <summary>The characters of the names that stand for several, each run after its length.</summary>\n");
        Numbers(text, "ushort", "Sequences", several);
        text.Length--;
        return text.Append("}\n").ToString();
    }

    /// <summary>Writes a set of glyphs, numbered in the ordinal order of their names, and gives the numbers.</summary>
    private static Dictionary<string, int> GlyphSet(StringBuilder text, string set, FontMetrics font, Func<string, int> character)
    {
        var names = font.Glyphs.Select(glyph => glyph.Name).Order(StringComparer.Ordinal).ToList();
        text.Append(CultureInfo.InvariantCulture, $"    /// <summary>The names of the {set} glyphs, in ordinal order, one after another.</summary>\n");
        Names(text, set + "Names", names);
        text.Append(CultureInfo.InvariantCulture, $"    /// <summary>Where each name starts in <see cref=\"{set}Names\"/>, and where the last ends.</summary>\n");
        Numbers(text, "ushort", set + "NameStarts", Starts(names));
        text.Append(CultureInfo.InvariantCulture, $"    /// <summary>The character of each {set} glyph.</summary>\n");
        Numbers(text, "ushort", set + "Characters", [.. names.Select(character)]);
        return names.Index().ToDictionary(entry => entry.Item, entry => entry.Index, StringComparer.Ordinal);
    }

    private static void Encoding(StringBuilder text, string name, string what, Dictionary<string, int> glyphs, IEnumerable<(int Code, string Name)> codes)
    {
        var table = new int[256];

        foreach (var (code, glyph) in codes)
        {
            table[code] = glyphs[glyph] + 1;
        }

        text.Append(CultureInfo.InvariantCulture, $"    /// <summary>The glyph each code has in {what}, counted from 1; 0 where it has none.</summary>\n");
        Numbers(text, "ushort", name + "Codes", table);
    }

    private static IEnumerable<(int Code, string Name)> Named(List<string[]> rows, int column) =>
        rows.Where(row => row[column] != ".notdef").Select(row => (int.Parse(row[0], CultureInfo.InvariantCulture), row[column]));

    /// <summary>Reads a table of the repository's, past its comments and its header.</summary>
    private static List<string[]> Rows(string path) =>
        [.. File.ReadLines(path).Where(line => line.Length > 0 && line[0] != '#').Skip(1).Select(line => line.Split('\t'))];

    private static SortedDictionary<string, int[]> ReadGlyphList(string path)
    {
        var glyphs = new SortedDictionary<string, int[]>(StringComparer.Ordinal);

        foreach (var line in File.ReadLines(path).Where(line => line.Length > 0 && line[0] != '#'))
        {
            var fields = line.Split(';');
            glyphs.Add(fields[0], [.. fields[1].Split(' ').Select(code => int.Parse(code, NumberStyles.HexNumber, CultureInfo.InvariantCulture))]);
        }

        return glyphs;
    }

    private static int Character(SortedDictionary<string, int[]> glyphs, string name) =>
        glyphs[name] is [var character] ? character : throw new InvalidDataException($"{name} stands for several characters.");

    private static List<int> Starts(IEnumerable<string> names)
    {
        var starts = new List<int> { 0 };

        foreach (var name in names)
        {
            starts.Add(starts[^1] + name.Length);
        }

        return starts[^1] <= ushort.MaxValue ? starts : throw new InvalidDataException("The names no longer fit their table.");
    }

    private static StringBuilder Header(string source, string copyright, string change) => new StringBuilder("// <auto-generated/>\n")
        .Append("// Generated by tools/AdCodicem.Pdf.StandardFonts from ").Append(source).Append(".\n// ").Append(copyright).Append("\n// ").Append(change)
        .Append("\n// Do not edit by hand. To regenerate: dotnet run --project tools/AdCodicem.Pdf.StandardFonts -- generate\n\nnamespace AdCodicem.Pdf.Fonts.Standard;\n\n");

    private static void Names(StringBuilder text, string property, List<string> names)
    {
        text.Append("    public static ReadOnlySpan<byte> ").Append(property).Append(" =>\n");
        var line = new StringBuilder();
        var all = string.Concat(names);

        if (all.Any(character => !char.IsAsciiLetterOrDigit(character)))
        {
            throw new InvalidDataException("A name holds more than letters and digits.");
        }

        for (var at = 0; at < all.Length; at += 160)
        {
            line.Clear().Append("        ").Append(at == 0 ? "" : "+ ").Append('"').Append(all, at, Math.Min(160, all.Length - at)).Append("\"u8");
            text.Append(line).Append(at + 160 >= all.Length ? ";\n\n" : "\n");
        }
    }

    private static void Numbers(StringBuilder text, string type, string property, IReadOnlyList<int> numbers)
    {
        text.Append(CultureInfo.InvariantCulture, $"    public static ReadOnlySpan<{type}> {property} =>\n    [\n");

        for (var i = 0; i < numbers.Count; i++)
        {
            text.Append(i % 24 == 0 ? "        " : " ").Append(numbers[i].ToString(CultureInfo.InvariantCulture)).Append(i % 24 == 23 || i == numbers.Count - 1 ? ",\n" : ",");
        }

        text.Append("    ];\n\n");
    }
}
