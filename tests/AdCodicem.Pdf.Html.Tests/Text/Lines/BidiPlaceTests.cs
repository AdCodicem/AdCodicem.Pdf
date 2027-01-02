using System.Globalization;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>Where each letter of a line is, and each part of a box, when the text is not all read one way, and when it is spread to fill the line.</summary>
public sealed class BidiPlaceTests
{
    private static readonly string[] Files = ["chromium-bidi-lines.txt", "chromium-justified-lines.txt"];

    public static TheoryData<string, string> Bodies => [.. Files.SelectMany(static file => ChromiumLines.Read(file).Select(one => (file, one.Asked)))];

    /// <summary>To a third of a pixel across: Chromium rounds the width of each text up. A letter is on the line it is on there, whose tops are 20 pixels apart; the top of one is that of the
    /// first font there, not of its own.</summary>
    [Theory]
    [MemberData(nameof(Bodies))]
    public void The_letters_of_a_line_are_where_chromium_has_them(string file, string body)
    {
        using var bench = new LineBench();
        var ours = new List<(string Name, double Left, double Other)>();
        Gather(new PlacedFragment(default, default, bench.Boxes.LayOut(BidiPages.Build(body), LayoutBench.Page).Fragment), 0, 0, ours);
        var theirs = ChromiumLines.Read(file).Single(one => one.Asked == body).Answer.Select(static line => line.Split(' '))
            .Select(static words => (words[0], double.Parse(words[1], CultureInfo.InvariantCulture), double.Parse(words[2], CultureInfo.InvariantCulture)));

        var (mine, other) = (Sorted(Joined(ours)), Sorted(Joined(theirs)));

        mine.Should().HaveSameCount(other);
        mine.Zip(other).Where(static pair => !IsSame(pair.First, pair.Second)).Should().BeEmpty();
    }

    private static bool IsSame((string Name, double Left, double Other) one, (string Name, double Left, double Other) other) =>
        one.Name == other.Name && Math.Abs(one.Left - other.Left) < 0.35 && Math.Abs(one.Other - other.Other) < (one.Name.Length > 1 ? 0.35 : 9);

    private static List<(string Name, double Left, double Other)> Sorted(IEnumerable<(string Name, double Left, double Other)> all) =>
        [.. all.OrderBy(static one => one.Name, StringComparer.Ordinal).ThenBy(static one => Math.Round(one.Left)).ThenBy(static one => one.Other)];

    /// <summary>Gives the parts of a box that touch each other as one: Chromium has one for each way the text in it is read.</summary>
    private static List<(string Name, double Left, double Other)> Joined(IEnumerable<(string Name, double Left, double Other)> all)
    {
        List<(string Name, double Left, double Other)> joined = [];

        foreach (var one in all)
        {
            if (joined is [.., var last] && one.Name[0] == '#' && one.Name.Length > 1 && last.Name == one.Name && (Math.Abs(last.Left + last.Other - one.Left) < 0.05 || Math.Abs(one.Left + one.Other - last.Left) < 0.05))
            {
                joined[^1] = last with { Left = Math.Min(last.Left, one.Left), Other = last.Other + one.Other };
            }
            else
            {
                joined.Add(one);
            }
        }

        return joined;
    }

    private static void Gather(PlacedFragment placed, double left, double top, List<(string Name, double Left, double Other)> said)
    {
        (left, top) = (left + placed.Left.Pixels, top + placed.Top.Pixels);

        BoxSource? source = placed.Fragment switch
        {
            InlineBoxFragment { Box.Source: var of } => of,
            BoxFragment { Box: not BlockBox { Kind: BlockKind.Anonymous } and { Source: var of } } => of,
            _ => null,
        };

        if (source is { Part: CssPseudoElement.None, Element.Id: { Length: > 0 } id })
        {
            said.Add(($"#{id}", left, placed.Fragment.Width.Pixels));
        }
        else if (placed.Fragment is TextFragment { Source.Part: CssPseudoElement.None, Run: var run })
        {
            foreach (var (letter, at) in BidiPages.LettersOf(run))
            {
                said.Add((letter.ToString(), left + at, top));
            }
        }

        foreach (var child in placed.Fragment.Children)
        {
            Gather(child, left, top, said);
        }
    }
}
