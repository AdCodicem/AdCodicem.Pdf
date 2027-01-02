using System.Globalization;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>Where what is on a line is, up and down and across.</summary>
public sealed class LineBoxTests
{
    private static readonly string[] Files = ["chromium-line-boxes.txt", "chromium-line-floats.txt"];

    public static TheoryData<string, string> Bodies => [.. Files.SelectMany(static file => ChromiumLines.Read(file).Select(one => (file, one.Asked)))];

    /// <summary>To a third of a pixel: Chromium rounds the width of each text up.</summary>
    [Theory]
    [MemberData(nameof(Bodies))]
    public void The_boxes_of_a_line_are_where_chromium_has_them(string file, string body)
    {
        using var bench = new LineBench();
        var root = new LayoutBench().Build(LayoutBench.Parse("<!doctype html><html><body style=\"margin: 0\">" + body.Replace("\\n", "\n", StringComparison.Ordinal)))!;
        var ours = new List<(string Name, double[] Box)>();
        Gather(new PlacedFragment(default, default, bench.Boxes.LayOut(root, LayoutBench.Page).Fragment), default, default, ours);
        var theirs = ChromiumLines.Read(file).Single(one => one.Asked == body).Answer.Select(static line => line.Split(' '))
            .Select(static words => (words[0], words[1..].Select(static word => double.Parse(word, CultureInfo.InvariantCulture)).ToArray()));

        ours.OrderBy(static one => one.Name, StringComparer.Ordinal).Should().Equal(
            theirs.OrderBy(static one => one.Item1, StringComparer.Ordinal),
            static (one, other) => one.Name == other.Item1 && one.Box.Zip(other.Item2).All(static pair => Math.Abs(pair.First - pair.Second) < 1d / 3));
    }

    private static void Gather(PlacedFragment placed, LayoutUnit left, LayoutUnit top, List<(string Name, double[] Box)> boxes)
    {
        (left, top) = (left + placed.Left, top + placed.Top);
        var element = placed.Fragment switch
        {
            InlineBoxFragment { Box.Source.Element: var of } => of,
            BoxFragment { Box: not BlockBox { Kind: BlockKind.Anonymous } and { Source.Element: var of } } => of,
            _ => null,
        };

        if (element?.Id is { Length: > 0 } id)
        {
            boxes.Add((id, [left.Pixels, top.Pixels, placed.Fragment.Width.Pixels, placed.Fragment.Height.Pixels]));
        }

        foreach (var child in placed.Fragment.Children)
        {
            Gather(child, left, top, boxes);
        }

        foreach (var aside in placed.Fragment is BoxFragment { Asides: var asides } ? asides : [])
        {
            Gather(aside.Placed!.Value, left, top, boxes);
        }
    }
}
