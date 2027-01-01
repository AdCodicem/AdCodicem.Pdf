using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AdCodicem.Pdf.UnicodeTables;

/// <summary>Writes the C# tables of the Unicode Character Database's files.</summary>
internal static class Generator
{
    /// <summary>The scripts no text is said to be in: the characters several share, the marks that take their base's, and none.</summary>
    private static readonly string[] Unwritten = ["Zinh", "Zyyy", "Zzzz", "Hrkt"];

    /// <summary>Finds the repository that holds <paramref name="start"/>.</summary>
    public static string FindRepository(string start)
    {
        for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "AdCodicem.Pdf.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException($"No folder above {start} holds AdCodicem.Pdf.slnx.");
    }

    /// <summary>Gives each generated file, with its text.</summary>
    public static List<(string Path, string Text)> Generate(string repository)
    {
        var source = Path.Combine(repository, "tools", "AdCodicem.Pdf.UnicodeTables", "source");
        var version = File.ReadLines(Path.Combine(source, "Scripts.txt")).First()["# Scripts-".Length..].Replace(".txt", string.Empty, StringComparison.Ordinal);
        var names = Rows(Path.Combine(source, "PropertyValueAliases.txt"))
            .Where(row => row[0] == "sc")
            .ToDictionary(row => row[2], row => row[1], StringComparer.Ordinal);
        var scripts = Rows(Path.Combine(source, "Scripts.txt"))
            .Select(row => (Range: Range(row[0]), Script: names[row[1]]))
            .OrderBy(row => row.Range.First)
            .ToList();
        var extensions = Rows(Path.Combine(source, "ScriptExtensions.txt"))
            .Select(row => (Range: Range(row[0]), Scripts: row[1].Split(' ')))
            .OrderBy(row => row.Range.First)
            .ToList();

        return
        [
            (Path.Combine(repository, "src", "AdCodicem.Pdf", "Unicode", "UnicodeScriptData.g.cs"), ScriptData(version, scripts, extensions)),
            (Path.Combine(repository, "src", "AdCodicem.Pdf.Abstractions", "Fonts", "PdfScript.g.cs"), ScriptNames(version, names)),
            (Path.Combine(repository, "src", "AdCodicem.Pdf", "Unicode", "UnicodeCompositionData.g.cs"), CompositionData(version, source)),
            .. TextTables.Generate(repository, version, source),
        ];
    }

    private static string ScriptData(string version, List<((int First, int Last) Range, string Script)> scripts, List<((int First, int Last) Range, string[] Scripts)> extensions)
    {
        // Unknown first, the script of a code point no file names.
        List<string> codes = ["Zzzz", .. scripts.Select(row => row.Script).Distinct().Order(StringComparer.Ordinal)];
        var starts = new List<int> { 0 };
        var values = new List<int> { 0 };
        var next = 0;

        foreach (var (range, script) in scripts)
        {
            if (range.First > next)
            {
                Add(next, 0);
            }

            Add(range.First, codes.IndexOf(script));
            next = range.Last + 1;
        }

        Add(next, 0);

        var ranges = new List<int>();
        var sets = new List<int>();
        var places = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var (range, set) in extensions)
        {
            var key = string.Join(' ', set.Order(StringComparer.Ordinal));

            if (!places.TryGetValue(key, out var place))
            {
                places.Add(key, place = sets.Count);
                sets.Add(set.Length);
                sets.AddRange(set.Order(StringComparer.Ordinal).Select(code => codes.IndexOf(code)));
            }

            if (ranges.Count > 0 && ranges[^1] == place && ranges[^2] == range.First - 1)
            {
                ranges[^2] = range.Last;
            }
            else
            {
                ranges.AddRange([range.First, range.Last, place]);
            }
        }

        var text = Header(version);
        text.Append("namespace AdCodicem.Pdf.Unicode;\n\n");
        text.Append("/// <summary>The scripts of Unicode's characters (UAX #24), as spans over the compiled file.</summary>\n");
        text.Append("internal static class UnicodeScriptData\n{\n");
        text.Append("    /// <summary>The ISO 15924 codes, four letters each, by the number the tables give a script; 0 is of the code points that are no character.</summary>\n");
        text.Append("    public const string Codes =\n");

        foreach (var chunk in codes.Chunk(24))
        {
            text.Append("        \"").AppendJoin(string.Empty, chunk).Append(chunk[^1] == codes[^1] ? "\";\n\n" : "\" +\n");
        }

        text.Append("    /// <summary>Where each run of code points of one script starts, in order; it ends where the next starts.</summary>\n");
        Numbers(text, "int", "Starts", starts, hexadecimal: true);
        text.Append("    /// <summary>The script of each run.</summary>\n");
        Numbers(text, "byte", "Scripts", values);
        text.Append("    /// <summary>The runs several scripts share, in order: the first and the last code point, and where their scripts are in <see cref=\"Sets\"/>.</summary>\n");
        Numbers(text, "int", "Shared", ranges, hexadecimal: true);
        text.Append("    /// <summary>Lists of scripts, each after how many it holds.</summary>\n");
        Numbers(text, "byte", "Sets", sets, last: true);
        return text.Append("}\n").ToString();

        void Add(int start, int script)
        {
            if (starts[^1] == start)
            {
                values[^1] = script;
            }
            else if (values[^1] != script)
            {
                starts.Add(start);
                values.Add(script);
            }
        }
    }

    private static string CompositionData(string version, string source)
    {
        var decompositions = new SortedDictionary<int, (int First, int Second)>();
        var classes = new Dictionary<int, int>();

        // UnicodeData.txt, compressed since it is over what the repository takes of a file: the third field is the class, the fifth what
        // the character is made of, after a tag in brackets where it is no more than alike.
        using (var file = new StreamReader(new GZipStream(File.OpenRead(Path.Combine(source, "UnicodeData.txt.gz")), CompressionMode.Decompress), Encoding.UTF8))
        {
            while (file.ReadLine() is { } line)
            {
                var fields = line.Split(';');
                var codePoint = Range(fields[0]).First;

                if (fields[3] != "0")
                {
                    classes.Add(codePoint, int.Parse(fields[3], CultureInfo.InvariantCulture));
                }

                if (fields[5].Length > 0 && fields[5][0] != '<')
                {
                    var parts = fields[5].Split(' ');
                    decompositions.Add(codePoint, (Range(parts[0]).First, parts.Length > 1 ? Range(parts[1]).First : 0));
                }
            }
        }

        if (decompositions.Values.Any(made => decompositions.ContainsKey(made.Second)))
        {
            throw new InvalidOperationException("A second part is made of others, which the library does not look for.");
        }

        // What is not made again (UAX #15, 5.1): the characters listed, those equal to one other, and those a mark starts.
        var excluded = Rows(Path.Combine(source, "CompositionExclusions.txt")).Select(row => Range(row[0]).First).ToHashSet();
        var compositions = decompositions
            .Where(row => row.Value.Second != 0 && !excluded.Contains(row.Key) && !classes.ContainsKey(row.Key) && !classes.ContainsKey(row.Value.First))
            .OrderBy(row => row.Value);
        var starts = new List<int> { 0 };
        var values = new List<int> { 0 };

        foreach (var codePoint in classes.Keys.Concat(classes.Keys.Select(mark => mark + 1)).Distinct().Order())
        {
            var mark = classes.GetValueOrDefault(codePoint);

            if (mark != values[^1])
            {
                starts.Add(codePoint);
                values.Add(mark);
            }
        }

        var text = Header(version);
        text.Append("namespace AdCodicem.Pdf.Unicode;\n\n");
        text.Append("/// <summary>What Unicode's characters are made of (UAX #15), as spans over the compiled file.</summary>\n");
        text.Append("internal static class UnicodeCompositionData\n{\n");
        text.Append("    /// <summary>The characters made of others, in order: each, then the one or two it is made of, 0 for no second.</summary>\n");
        Numbers(text, "int", "Decompositions", [.. decompositions.SelectMany(row => new[] { row.Key, row.Value.First, row.Value.Second })], hexadecimal: true);
        text.Append("    /// <summary>The pairs that make one character, in order: the two, then the one.</summary>\n");
        Numbers(text, "int", "Compositions", [.. compositions.SelectMany(row => new[] { row.Value.First, row.Value.Second, row.Key })], hexadecimal: true);
        text.Append("    /// <summary>Where each run of code points of one class starts, in order; it ends where the next starts.</summary>\n");
        Numbers(text, "int", "ClassStarts", starts, hexadecimal: true);
        text.Append("    /// <summary>The class of each run, 0 for what is no mark that others are ordered with.</summary>\n");
        Numbers(text, "byte", "Classes", values, last: true);
        return text.Append("}\n").ToString();
    }

    private static string ScriptNames(string version, Dictionary<string, string> names)
    {
        var text = Header(version);
        text.Append("using AdCodicem.ValueObjects.Annotations;\n\nnamespace AdCodicem.Pdf.Fonts;\n\npublic readonly partial struct PdfScript\n{\n");
        text.AppendJoin("\n", names.Where(name => !Unwritten.Contains(name.Value)).OrderBy(name => name.Key, StringComparer.Ordinal).Select(name =>
            $"""
                /// <summary>{name.Key.Replace('_', ' ')}.</summary>
                [KnownValue]
                public static readonly PdfScript {string.Concat(name.Key.Split('_').Select(word => char.ToUpperInvariant(word[0]) + word[1..]))} = Known("{name.Value}");

            """.ReplaceLineEndings("\n")));
        return text.Append("}\n").ToString();
    }

    internal static StringBuilder Header(string version) => new StringBuilder("// <auto-generated/>\n")
        .Append(CultureInfo.InvariantCulture, $"// Generated by tools/AdCodicem.Pdf.UnicodeTables from the Unicode Character Database {version}. Do not edit.\n")
        .Append("// Copyright © 1991-2026 Unicode, Inc., under the Unicode License V3 (NOTICE).\n#nullable enable\n\n");

    internal static IEnumerable<string[]> Rows(string path) => Rows(File.ReadLines(path));

    internal static IEnumerable<string[]> Rows(IEnumerable<string> lines) => lines
        .Select(line => line.Split('#')[0])
        .Where(line => !string.IsNullOrWhiteSpace(line))
        .Select(line => line.Split(';', StringSplitOptions.TrimEntries));

    internal static (int First, int Last) Range(string text)
    {
        var ends = text.Split("..");
        return (int.Parse(ends[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture), int.Parse(ends[^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    internal static void Numbers(StringBuilder text, string type, string property, IReadOnlyList<int> numbers, bool hexadecimal = false, bool last = false)
    {
        text.Append(CultureInfo.InvariantCulture, $"    public static ReadOnlySpan<{type}> {property} =>\n    [\n");

        foreach (var row in numbers.Chunk(hexadecimal ? 15 : 24))
        {
            text.Append("        ").AppendJoin(", ", row.Select(number => type == "char" ? $"'\\u{number:X4}'" : hexadecimal ? (number < 0 ? $"-0x{-number:X}" : $"0x{number:X}") : number.ToString(CultureInfo.InvariantCulture))).Append(",\n");
        }

        text.Append(last ? "    ];\n" : "    ];\n\n");
    }
}
