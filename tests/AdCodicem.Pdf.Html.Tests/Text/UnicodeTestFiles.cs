using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>The tests Unicode gives of its algorithms, vendored beside the files the tables are generated from.</summary>
internal static class UnicodeTestFiles
{
    /// <summary>Gives the lines of a file, without its comments.</summary>
    public static IEnumerable<string> Read(string name)
    {
        var path = Path.Combine(Corpus.Root, "..", "..", "tools", "AdCodicem.Pdf.UnicodeTables", "source", name);
        using var file = File.OpenRead(path);
        using var reader = new StreamReader(name.EndsWith(".gz", StringComparison.Ordinal) ? new GZipStream(file, CompressionMode.Decompress) : file, Encoding.UTF8);

        while (reader.ReadLine() is { } line)
        {
            var end = line.IndexOf('#', StringComparison.Ordinal);
            line = (end < 0 ? line : line[..end]).Trim();

            if (line.Length > 0)
            {
                yield return line;
            }
        }
    }

    /// <summary>Reads a text whose ends are marked: what is between each two of its code points, and after the last.</summary>
    public static (int[] CodePoints, bool[] Breaks) ReadMarked(string line)
    {
        var parts = line.Split(' ');
        return ([.. parts.Where((_, i) => i % 2 == 1).Select(ParseCodePoint)], [.. parts.Where((_, i) => i % 2 == 0).Skip(1).Select(mark => mark == "÷")]);
    }

    public static int ParseCodePoint(string text) => int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    public static string TextOf(IEnumerable<int> codePoints) => string.Concat(codePoints.Select(char.ConvertFromUtf32));
}
