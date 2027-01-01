using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AdCodicem.Pdf.UnicodeTables;

/// <summary>Writes the tables of what a text is laid out by: where its lines and its characters end, and which way it runs.</summary>
internal static class TextTables
{
    private const int CodePoints = 0x110000;
    private const int BlockLength = 256;

    /// <summary>The bits of a line break property that hold its class; a trait has one of those above.</summary>
    private const int ClassBits = 6;

    private static readonly (string Name, string Summary)[] Traits =
    [
        ("EastAsian", "Its East_Asian_Width is Fullwidth, Wide or Halfwidth: what UAX #14 writes $EastAsian."),
        ("Broad", "Its East_Asian_Width is Ambiguous, Fullwidth or Wide: what CSS Text 3 asks of a prefix or a suffix."),
        ("Initial", "Its General_Category is Pi: a quotation mark that opens."),
        ("Final", "Its General_Category is Pf: a quotation mark that closes."),
        ("FuturePictograph", "It is kept for an emoji no version has assigned yet (Extended_Pictographic, and General_Category Cn)."),
        ("Letter", "Its General_Category is L: a letter."),
        ("Digit", "Its General_Category is Nd: a digit."),
        ("DottedCircle", "It is U+25CC, which stands for the letter a mark goes on."),
    ];

    private static readonly string[] BidiClasses =
        ["L", "R", "AL", "EN", "ES", "ET", "AN", "CS", "NSM", "BN", "B", "S", "WS", "ON", "LRE", "LRO", "RLE", "RLO", "PDF", "LRI", "RLI", "FSI", "PDI"];

    private static readonly string[] Conjuncts = ["None", "Consonant", "Extend", "Linker"];

    /// <summary>Gives each generated file, with its text.</summary>
    public static IEnumerable<(string Path, string Text)> Generate(string repository, string version, string source)
    {
        foreach (var name in (string[])["LineBreak.txt", "EastAsianWidth.txt", "GraphemeBreakProperty.txt", "DerivedBidiClass.txt", "BidiBrackets.txt", "BidiMirroring.txt", "DerivedCoreProperties.txt.gz", "PropertyValueAliases.txt"])
        {
            var first = (name.EndsWith(".gz", StringComparison.Ordinal) ? Unpacked(source, name) : File.ReadLines(Path.Combine(source, name))).First();

            if (!first.EndsWith($"-{version}.txt", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{name} is not of Unicode {version}: {first}");
            }
        }

        // This one writes its version in its text, without the last number.
        if (!File.ReadLines(Path.Combine(source, "emoji-data.txt")).Any(line => line.StartsWith($"# Used with Emoji Version {version[..version.LastIndexOf('.')]} ", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"emoji-data.txt is not of Unicode {version}.");
        }

        var html = Path.Combine(repository, "src", "AdCodicem.Pdf.Html", "Text");

        yield return (Path.Combine(repository, "src", "AdCodicem.Pdf", "Unicode", "UnicodeBidiData.g.cs"), BidiClassData(version, source));
        yield return (Path.Combine(html, "LineBreakData.g.cs"), LineBreakData(version, source));
        yield return (Path.Combine(html, "GraphemeData.g.cs"), GraphemeData(version, source));
        yield return (Path.Combine(html, "BidiPairData.g.cs"), BidiPairData(version, source));
        yield return (Path.Combine(html, "CapitalData.g.cs"), CapitalData(version, source));
    }

    private static string BidiClassData(string version, string source)
    {
        var path = Path.Combine(source, "DerivedBidiClass.txt");
        var names = Generator.Rows(Path.Combine(source, "PropertyValueAliases.txt")).Where(row => row[0] == "bc").ToDictionary(row => row[2], row => row[1], StringComparer.Ordinal);
        var classes = new int[CodePoints];

        // The code points no row names have the class of the last of these lines that holds them: those of a block of a script written from
        // right to left are of its direction before any character is given to them.
        const string missing = "# @missing: ";

        foreach (var row in File.ReadLines(path).Where(line => line.StartsWith(missing, StringComparison.Ordinal)).Select(line => line[missing.Length..].Split("; ")))
        {
            Fill(classes, row[0], Array.IndexOf(BidiClasses, names[row[1]]));
        }

        foreach (var row in Generator.Rows(path))
        {
            Fill(classes, row[0], Array.IndexOf(BidiClasses, row[1]));
        }

        var text = Start(version, "AdCodicem.Pdf.Unicode");
        Enumeration(text, "BidiClass", "The Bidi_Class of a character, by its short name (UAX #9, table 4).", BidiClasses);
        text.Append("\n/// <summary>The Bidi_Class of Unicode's characters, as spans over the compiled file.</summary>\ninternal static class UnicodeBidiData\n{\n");
        Blocks(text, classes);
        return text.Append("}\n").ToString();
    }

    private static string LineBreakData(string version, string source)
    {
        var categories = Categories(source);
        var names = Read(Path.Combine(source, "LineBreak.txt"), "XX");
        var widths = Read(Path.Combine(source, "EastAsianWidth.txt"), "N");
        var pictographs = Pictographs(source);

        // What UAX #14's LB1 resolves whatever the text is: the rest is for what CSS asks of the text.
        for (var i = 0; i < CodePoints; i++)
        {
            names[i] = names[i] switch
            {
                "AI" or "SG" or "XX" => "AL",
                "SA" when categories[i] is "Mn" or "Mc" => "CM",
                var name => name,
            };
        }

        string[] classes = [.. names.Distinct().Order(StringComparer.Ordinal)];
        var numbers = classes.Index().ToDictionary(row => row.Item, row => row.Index, StringComparer.Ordinal);

        if (classes.Length > 1 << ClassBits)
        {
            throw new InvalidOperationException($"{classes.Length} line break classes do not fit in {ClassBits} bits.");
        }

        var properties = new List<int>();
        var places = new Dictionary<int, int>();
        var values = new int[CodePoints];

        for (var i = 0; i < CodePoints; i++)
        {
            bool[] traits =
            [
                widths[i] is "F" or "W" or "H", widths[i] is "A" or "F" or "W", categories[i] == "Pi", categories[i] == "Pf", pictographs[i] && categories[i] == "Cn",
                categories[i][0] == 'L', categories[i] == "Nd", i == 0x25CC,
            ];
            var property = numbers[names[i]];

            for (var trait = 0; trait < Traits.Length; trait++)
            {
                property |= traits[trait] ? 1 << (ClassBits + trait) : 0;
            }

            if (!places.TryGetValue(property, out var place))
            {
                places.Add(property, place = properties.Count);
                properties.Add(property);
            }

            values[i] = place;
        }

        var text = Start(version, "AdCodicem.Pdf.Html.Text");
        Enumeration(text, "LineBreakClass", "The Line_Break class of a character, by its short name (UAX #14, table 1), AI, SG, XX and the marks of SA resolved as LB1 says.", classes);
        text.Append("\n/// <summary>What else the rules ask of a character, each the bit a property has it in.</summary>\n[Flags]\ninternal enum LineBreakTraits : ushort\n{\n    None = 0,\n");

        foreach (var (index, (name, summary)) in Traits.Index())
        {
            text.Append(CultureInfo.InvariantCulture, $"\n    /// <summary>{summary}</summary>\n    {name} = 1 << {ClassBits + index},\n");
        }

        text.Append("}\n\n/// <summary>How the lines of a text break around Unicode's characters (UAX #14), as spans over the compiled file.</summary>\ninternal static class LineBreakData\n{\n");
        text.Append(CultureInfo.InvariantCulture, $"    /// <summary>The bits of a property that hold its class.</summary>\n    public const int ClassMask = 0x{(1 << ClassBits) - 1:X};\n\n");
        text.Append("    /// <summary>The properties characters have: a class, and the traits beside it.</summary>\n");
        Generator.Numbers(text, "ushort", "Properties", properties, hexadecimal: true);
        Blocks(text, values);
        return text.Append("}\n").ToString();
    }

    private static string GraphemeData(string version, string source)
    {
        var names = Read(Path.Combine(source, "GraphemeBreakProperty.txt"), "Other");
        var pictographs = Pictographs(source);
        var conjuncts = new int[CodePoints];

        foreach (var row in Generator.Rows(Unpacked(source, "DerivedCoreProperties.txt.gz")).Where(row => row[1] == "InCB"))
        {
            Fill(conjuncts, row[0], Array.IndexOf(Conjuncts, row[2]));
        }

        string[] classes = ["Other", .. names.Distinct().Where(name => name != "Other").Order(StringComparer.Ordinal)];
        var numbers = classes.Index().ToDictionary(row => row.Item, row => row.Index, StringComparer.Ordinal);

        if (classes.Length > 16)
        {
            throw new InvalidOperationException($"{classes.Length} grapheme cluster break classes do not fit in four bits.");
        }

        var values = names.Select((name, i) => numbers[name] | (conjuncts[i] << 4) | (pictographs[i] ? 1 << 6 : 0)).ToArray();
        var text = Start(version, "AdCodicem.Pdf.Html.Text");
        Enumeration(text, "GraphemeClass", "The Grapheme_Cluster_Break of a character (UAX #29, table 2).", [.. classes.Select(name => name.Replace("_", string.Empty, StringComparison.Ordinal))]);
        text.Append('\n');
        Enumeration(text, "ConjunctBreak", "The Indic_Conjunct_Break of a character: what it is in a conjunct of consonants (UAX #44).", Conjuncts);
        text.Append("\n/// <summary>What Unicode's characters are in a grapheme cluster (UAX #29), as spans over the compiled file.</summary>\ninternal static class GraphemeData\n{\n");
        text.Append("    /// <summary>The bits of a value that hold its <see cref=\"GraphemeClass\"/>.</summary>\n    public const int ClassMask = 0xF;\n\n");
        text.Append("    /// <summary>How far to the right a value's <see cref=\"ConjunctBreak\"/> is brought, and the bits it then has.</summary>\n    public const int ConjunctShift = 4;\n\n");
        text.Append("    /// <inheritdoc cref=\"ConjunctShift\"/>\n    public const int ConjunctMask = 0x3;\n\n");
        text.Append("    /// <summary>The bit of a value that says the character is a pictograph, as an emoji is (Extended_Pictographic).</summary>\n    public const int Pictograph = 0x40;\n\n");
        Blocks(text, values);
        return text.Append("}\n").ToString();
    }

    private static string BidiPairData(string version, string source)
    {
        // Two brackets that Unicode holds equal pair with each other's (UAX #9, BD16): each pair goes by the opening one it is made of.
        var equals = UnicodeData(source).Where(fields => fields[5].Length > 0 && !fields[5].Contains(' ', StringComparison.Ordinal))
            .ToDictionary(fields => Generator.Range(fields[0]).First, fields => Generator.Range(fields[5]).First);
        var brackets = Generator.Rows(Path.Combine(source, "BidiBrackets.txt"))
            .Select(row => (Character: Generator.Range(row[0]).First, Other: Generator.Range(row[1]).First, IsOpening: row[2] == "o"))
            .OrderBy(row => row.Character)
            .SelectMany(row =>
            {
                var opening = row.IsOpening ? row.Character : row.Other;
                opening = equals.GetValueOrDefault(opening, opening);
                return new[] { row.Character, row.IsOpening ? opening : -opening };
            });
        var mirrors = Generator.Rows(Path.Combine(source, "BidiMirroring.txt"))
            .OrderBy(row => Generator.Range(row[0]).First)
            .SelectMany(row => new[] { Generator.Range(row[0]).First, Generator.Range(row[1]).First });

        var text = Start(version, "AdCodicem.Pdf.Html.Text");
        text.Append("/// <summary>The characters that go in pairs in a text of two directions (UAX #9), as spans over the compiled file.</summary>\ninternal static class BidiPairData\n{\n");
        text.Append("    /// <summary>The brackets, in order: each, then the opening one of its pair, negative for one that closes. Those Unicode holds equal have one pair.</summary>\n");
        Generator.Numbers(text, "int", "Brackets", [.. brackets], hexadecimal: true);
        text.Append("    /// <summary>The characters drawn as another where the text runs from right to left, in order: each, then the other.</summary>\n");
        Generator.Numbers(text, "int", "Mirrors", [.. mirrors], hexadecimal: true, last: true);
        return text.Append("}\n").ToString();
    }

    private static string CapitalData(string version, string source)
    {
        // A mapping some language or some place in a word alone has says so in a fifth field.
        var letters = Generator.Rows(Path.Combine(source, "SpecialCasing.txt"))
            .Where(row => row[4].Length == 0)
            .Select(row => (Letter: Generator.Range(row[0]).First, Capitals: row[3].Split(' ')))
            .Where(row => row.Capitals.Length > 1)
            .OrderBy(row => row.Letter)
            .ToList();
        var longest = letters.Max(row => row.Capitals.Length);

        var text = Start(version, "AdCodicem.Pdf.Html.Text");
        text.Append("/// <summary>The letters that have several capitals, whatever the language (SpecialCasing.txt), as spans over the compiled file.</summary>\ninternal static class CapitalData\n{\n");
        text.Append(CultureInfo.InvariantCulture, $"    /// <summary>How many capitals a letter has at most.</summary>\n    public const int Longest = {longest};\n\n");
        text.Append("    /// <summary>The letters, in order.</summary>\n");
        Generator.Numbers(text, "char", "Letters", [.. letters.Select(row => row.Letter)], hexadecimal: true);
        text.Append("    /// <summary>The capitals of each, <see cref=\"Longest\"/> a letter: zeros after the last.</summary>\n");
        Generator.Numbers(text, "char", "Capitals", [.. letters.SelectMany(row => row.Capitals.Select(capital => Generator.Range(capital).First).Concat(Enumerable.Repeat(0, longest - row.Capitals.Length)))], hexadecimal: true, last: true);
        return text.Append("}\n").ToString();
    }

    private static StringBuilder Start(string version, string space) => Generator.Header(version).Append("namespace ").Append(space).Append(";\n\n");

    private static void Enumeration(StringBuilder text, string name, string summary, string[] values)
    {
        text.Append(CultureInfo.InvariantCulture, $"/// <summary>{summary}</summary>\ninternal enum {name} : byte\n{{\n");

        foreach (var value in values)
        {
            text.Append("    ").Append(value).Append(",\n");
        }

        text.Append("}\n");
    }

    /// <summary>Writes the value of each code point, in two steps that take no search: the block its code point is in, then its place in the block.</summary>
    private static void Blocks(StringBuilder text, int[] values)
    {
        var blocks = new Dictionary<string, int>(StringComparer.Ordinal);
        var index = new List<int>();
        var all = new List<int>();

        foreach (var block in values.Chunk(BlockLength))
        {
            var key = string.Join(' ', block);

            if (!blocks.TryGetValue(key, out var place))
            {
                blocks.Add(key, place = blocks.Count);
                all.AddRange(block);
            }

            index.Add(place);
        }

        if (blocks.Count > BlockLength || all.Max() > byte.MaxValue)
        {
            throw new InvalidOperationException("The blocks or their values do not fit in a byte each.");
        }

        text.Append("    /// <summary>The block of values each 256 code points have.</summary>\n");
        Generator.Numbers(text, "byte", "Blocks", index);
        text.Append("    /// <summary>The blocks, 256 values each.</summary>\n");
        Generator.Numbers(text, "byte", "Values", all, last: true);
    }

    private static string[] Read(string path, string missing)
    {
        var values = new string[CodePoints];
        Array.Fill(values, missing);

        foreach (var row in Generator.Rows(path))
        {
            Fill(values, row[0], row[1]);
        }

        return values;
    }

    private static bool[] Pictographs(string source)
    {
        var values = new bool[CodePoints];

        foreach (var row in Generator.Rows(Path.Combine(source, "emoji-data.txt")).Where(row => row[1] == "Extended_Pictographic"))
        {
            Fill(values, row[0], true);
        }

        return values;
    }

    private static string[] Categories(string source)
    {
        var values = new string[CodePoints];
        Array.Fill(values, "Cn");
        var first = 0;

        // Two rows, whose names end in "First>" and "Last>", stand for the characters between.
        foreach (var fields in UnicodeData(source))
        {
            var codePoint = Generator.Range(fields[0]).First;
            first = fields[1].EndsWith("Last>", StringComparison.Ordinal) ? first : codePoint;
            values.AsSpan(first..(codePoint + 1)).Fill(fields[2]);
        }

        return values;
    }

    private static IEnumerable<string[]> UnicodeData(string source) => Unpacked(source, "UnicodeData.txt.gz").Select(line => line.Split(';'));

    private static IEnumerable<string> Unpacked(string source, string name)
    {
        using var file = new StreamReader(new GZipStream(File.OpenRead(Path.Combine(source, name)), CompressionMode.Decompress), Encoding.UTF8);

        while (file.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    private static void Fill<T>(T[] values, string range, T value)
    {
        var (first, last) = Generator.Range(range);
        values.AsSpan(first..(last + 1)).Fill(value);
    }
}
