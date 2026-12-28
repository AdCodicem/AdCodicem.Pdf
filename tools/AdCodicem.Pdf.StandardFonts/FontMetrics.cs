using System.Globalization;

namespace AdCodicem.Pdf.StandardFonts;

/// <summary>A font's metrics, read from Adobe's file (Adobe Technical Note 5004): what the tables keep of it.</summary>
internal sealed class FontMetrics
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    /// <summary>Gets the glyphs in the order of the file, each with its code in the font's own encoding, -1 where it has none, and its width.</summary>
    public List<(string Name, int Code, int Width)> Glyphs { get; } = [];

    /// <summary>Gets the font's PostScript name.</summary>
    public string Name => _values["FontName"];

    /// <summary>Gets the font's bounding box.</summary>
    public int[] Box => [.. _values["FontBBox"].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Integer)];

    /// <summary>Reads a file.</summary>
    public static FontMetrics Read(string path)
    {
        var metrics = new FontMetrics();

        foreach (var line in File.ReadLines(path))
        {
            if (line.StartsWith("C ", StringComparison.Ordinal))
            {
                var fields = line.Split(';', StringSplitOptions.TrimEntries);
                metrics.Glyphs.Add((After(fields[2], "N "), Integer(After(fields[0], "C ")), Integer(After(fields[1], "WX "))));
            }
            else if (line.IndexOf(' ', StringComparison.Ordinal) is > 0 and var space)
            {
                metrics._values.TryAdd(line[..space], line[(space + 1)..].Trim());
            }
        }

        return metrics;
    }

    /// <summary>Gives a number of the file's header; zero where Adobe gives none, as for the two fonts of symbols.</summary>
    public decimal Value(string key) => _values.TryGetValue(key, out var value) ? decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture) : 0;

    private static string After(string field, string prefix) => field.StartsWith(prefix, StringComparison.Ordinal)
        ? field[prefix.Length..]
        : throw new InvalidDataException($"'{field}' does not start with '{prefix}'.");

    private static int Integer(string text) => int.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
}
