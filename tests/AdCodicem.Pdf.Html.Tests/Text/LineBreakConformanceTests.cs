using System.Globalization;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>Lines end where Unicode's own tests say (UAX #14), but where CSS says otherwise, each such place being of a kind listed here.</summary>
public class LineBreakConformanceTests
{
    /// <summary>What CSS Text 3 answers otherwise, and at how many places of the file.</summary>
    private static readonly Dictionary<string, int> Departures = new()
    {
        ["5.5: a line never ends within what a reader sees as one character"] = 1_163,
        ["5.5: a line may end on each side of a box"] = 40,
        ["5.5: the letters of a script only a dictionary finds the words of are parted"] = 2,
        ["5.2: none ends between a slash, a bar or an exclamation mark and a letter"] = 12,
        ["5.2: one may end after a hyphen between a letter or a digit and a digit"] = 1,
    };

    [Fact]
    public void Every_test_of_unicode_holds_but_where_css_says_otherwise()
    {
        var found = Departures.Keys.ToDictionary(kind => kind, _ => 0);
        var others = new List<string>();
        var count = 0;

        foreach (var line in UnicodeTestFiles.Read("LineBreakTest.txt.gz"))
        {
            var (codePoints, expected) = UnicodeTestFiles.ReadMarked(line);
            var breaks = Breaks.Find(UnicodeTestFiles.TextOf(codePoints), new LineBreakStyle(Strictness: LineStrictness.Strict));
            var boundaries = new GraphemeBoundaries();
            boundaries.StartsWith(codePoints[0]);
            var end = 0;
            count++;

            for (var i = 0; i < codePoints.Length; i++)
            {
                end += char.ConvertFromUtf32(codePoints[i]).Length;
                var mayEnd = breaks[end - 1] is not (LineBreakKind.None or LineBreakKind.Emergency);
                var isBoundary = i == codePoints.Length - 1 || boundaries.StartsWith(codePoints[i + 1]);

                if (mayEnd == expected[i])
                {
                    continue;
                }

                if (Explain(codePoints, i, mayEnd, isBoundary) is { } kind)
                {
                    found[kind]++;
                }
                else
                {
                    others.Add(string.Create(CultureInfo.InvariantCulture, $"{i}: {line}"));
                }
            }
        }

        others.Should().BeEmpty();
        count.Should().Be(16_672);
        found.Should().Equal(Departures);
    }

    /// <summary>Gives why CSS answers otherwise after a character, read from the characters alone; null where nothing says so.</summary>
    private static string? Explain(int[] codePoints, int index, bool mayEnd, bool isBoundary)
    {
        string[] kinds = [.. Departures.Keys];

        if (!isBoundary)
        {
            return mayEnd ? null : kinds[0];
        }

        var last = index;

        while (last > 0 && IsMark(codePoints[last]))
        {
            last--;
        }

        var (before, next) = (last > 0 ? codePoints[last - 1] : -1, codePoints[index + 1]);

        for (var i = last - 1; i > 0 && IsMark(codePoints[i]); i--)
        {
            before = codePoints[i - 1];
        }

        return (codePoints[last], next, mayEnd) switch
        {
            (0xFFFC, _, true) or (_, 0xFFFC, true) => kinds[1],
            ( >= 0xE00 and < 0x1000, >= 0xE00 and < 0x1000, true) => kinds[2],
            ('/' or '!' or '|', _, false) when IsAlphanumeric(next) => kinds[3],
            ('-', _, true) when char.IsDigit(char.ConvertFromUtf32(next), 0) && IsAlphanumeric(before) => kinds[4],
            _ => null,
        };
    }

    private static bool IsMark(int codePoint) => codePoint == 0x200D
        || CharUnicodeInfo.GetUnicodeCategory(codePoint) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static bool IsAlphanumeric(int codePoint) => codePoint >= 0 && char.IsLetterOrDigit(char.ConvertFromUtf32(codePoint), 0);
}
