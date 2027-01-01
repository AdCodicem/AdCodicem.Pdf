using System.Globalization;
using AdCodicem.Pdf.Html.Text;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>A text of two directions is read and drawn as Unicode's own tests say (UAX #9).</summary>
public class BidiConformanceTests
{
    /// <summary>A character of each class, and another beyond U+FFFF where the class has one.</summary>
    private static readonly Dictionary<string, string[]> Characters = new()
    {
        ["L"] = ["a", "\U00010400"],
        ["R"] = ["\u05D0", "\U00010800"],
        ["AL"] = ["\u0627", "\U0001EE00"],
        ["EN"] = ["1", "\U0001D7CE"],
        ["ES"] = ["+"],
        ["ET"] = ["%"],
        ["AN"] = ["\u0661", "\U00010E60"],
        ["CS"] = [","],
        ["NSM"] = ["\u0301", "\U000E0100"],
        ["BN"] = ["\u200D", "\U000E0001"],
        ["B"] = ["\u2029"],
        ["S"] = ["\t"],
        ["WS"] = [" "],
        ["ON"] = ["!", "\U0001F600"],
        ["LRE"] = ["\u202A"],
        ["LRO"] = ["\u202D"],
        ["RLE"] = ["\u202B"],
        ["RLO"] = ["\u202E"],
        ["PDF"] = ["\u202C"],
        ["LRI"] = ["\u2066"],
        ["RLI"] = ["\u2067"],
        ["FSI"] = ["\u2068"],
        ["PDI"] = ["\u2069"],
    };

    [Fact]
    public void Each_class_has_its_characters()
    {
        Characters.Keys.Should().BeEquivalentTo(Enum.GetNames<BidiClass>());
        Characters.Should().OnlyContain(row => row.Value.All(text => UnicodeBidi.ClassOf(char.ConvertToUtf32(text, 0)).ToString() == row.Key));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_test_of_unicode_by_class_holds(bool usesSurrogates)
    {
        string[] levels = [];
        string[] order = [];
        var others = new List<string>();
        var count = 0;

        foreach (var line in UnicodeTestFiles.Read("BidiTest.txt.gz"))
        {
            if (line.StartsWith("@Levels:", StringComparison.Ordinal))
            {
                levels = line["@Levels:".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }
            else if (line.StartsWith("@Reorder:", StringComparison.Ordinal))
            {
                order = line["@Reorder:".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }
            else
            {
                var fields = line.Split(';', StringSplitOptions.TrimEntries);
                string[] characters = [.. fields[0].Split(' ').Select(name => Characters[name][usesSurrogates ? ^1 : 0])];
                var directions = int.Parse(fields[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);

                foreach (var (bit, direction) in ((int, BidiDirection)[])[(1, BidiDirection.FromText), (2, BidiDirection.LeftToRight), (4, BidiDirection.RightToLeft)])
                {
                    if ((directions & bit) != 0)
                    {
                        count++;
                        var (_, found, drawn) = Read(characters, direction, levels);

                        if (!found.SequenceEqual(levels) || !drawn.SequenceEqual(order))
                        {
                            others.Add($"{direction}: {line}");
                        }
                    }
                }
            }
        }

        others.Should().BeEmpty();
        count.Should().Be(770_241);
    }

    [Fact]
    public void Every_test_of_unicode_by_character_holds()
    {
        var others = new List<string>();
        var count = 0;

        foreach (var line in UnicodeTestFiles.Read("BidiCharacterTest.txt.gz"))
        {
            var fields = line.Split(';');
            string[] characters = [.. fields[0].Split(' ').Select(code => char.ConvertFromUtf32(UnicodeTestFiles.ParseCodePoint(code)))];
            var levels = fields[3].Split(' ');
            var direction = fields[1] switch { "0" => BidiDirection.LeftToRight, "1" => BidiDirection.RightToLeft, _ => BidiDirection.FromText };
            var (paragraph, found, drawn) = Read(characters, direction, levels);
            count++;

            if (paragraph.ToString(CultureInfo.InvariantCulture) != fields[2] || !found.SequenceEqual(levels) || !drawn.SequenceEqual(fields[4].Split(' ', StringSplitOptions.RemoveEmptyEntries)))
            {
                others.Add(line);
            }
        }

        others.Should().BeEmpty();
        count.Should().Be(91_707);
    }

    /// <summary>Reads a text by character: the levels, "x" where none is expected, and the order of those that have one.</summary>
    private static (byte Paragraph, string[] Levels, string[] Order) Read(string[] characters, BidiDirection direction, string[] expected)
    {
        var (paragraph, levels, order) = BidiTexts.Read(string.Concat(characters), direction);
        var starts = new int[levels.Length];
        var found = new string[characters.Length];

        for (var (i, at) = (0, 0); i < characters.Length; at += characters[i++].Length)
        {
            starts.AsSpan(at, characters[i].Length).Fill(i);
            found[i] = expected[i] == "x" ? "x" : levels[at].ToString(CultureInfo.InvariantCulture);
        }

        return (paragraph, found, [.. order.Select(at => starts[at]).Distinct().Where(i => expected[i] != "x").Select(i => i.ToString(CultureInfo.InvariantCulture))]);
    }
}
