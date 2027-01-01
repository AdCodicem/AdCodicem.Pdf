using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>What a reader sees as one character ends where Unicode says (UAX #29).</summary>
public class GraphemeBoundariesTests
{
    [Fact]
    public void Every_test_of_unicode_holds()
    {
        var count = 0;
        var others = new List<string>();

        foreach (var line in UnicodeTestFiles.Read("GraphemeBreakTest.txt"))
        {
            var (codePoints, breaks) = UnicodeTestFiles.ReadMarked(line);
            var boundaries = new GraphemeBoundaries();
            var found = codePoints.Select(codePoint => boundaries.StartsWith(codePoint)).ToArray();
            count++;

            if (!found.Skip(1).Append(true).SequenceEqual(breaks) || !found[0])
            {
                others.Add(line);
            }
        }

        others.Should().BeEmpty();
        count.Should().Be(1093);
    }

    [Theory]
    [InlineData("क्‍ष", "0")]
    [InlineData("क्कष", "0 3")]
    [InlineData("क़्ष", "0")]
    [InlineData("्क", "0 1")]
    [InlineData("👩‍👩‍👧x", "0 5")]
    [InlineData("🇫🇷🇧🇪🇨", "0 2 4")]
    [InlineData("a‍👩", "0 2")]
    public void A_sequence_is_one_as_far_as_it_goes(string text, string starts)
    {
        var boundaries = new GraphemeBoundaries();

        string.Join(' ', text.EnumerateRunes().Select((rune, i) => boundaries.StartsWith(rune.Value) ? i : -1).Where(i => i >= 0)).Should().Be(starts);
    }
}
