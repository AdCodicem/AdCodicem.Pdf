using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>What holds of any document on pages, whatever it asks.</summary>
public sealed class PagePropertyTests
{
    private const int MostPages = 3000;

    private static readonly string[] Sizes = ["height: 37px", "height: 130px", "height: 260px; overflow: hidden", "height: 15px; overflow: hidden", "height: 0", "min-height: 110px", "max-height: 30px", "max-height: 90px; overflow: hidden", "height: calc(50% + 3px); overflow: hidden", "width: 60px; aspect-ratio: 1; overflow: hidden", "width: 60px; aspect-ratio: 1; overflow: clip", "height: 50%"];
    private static readonly string[] Edges = ["margin: 13px 0", "margin-top: 140px", "margin-bottom: 120px", "padding: 7px 0", "padding-top: 140px", "border: 3px solid", "padding: 45px 0 60px", "margin: 30px 0 5px; padding-bottom: 1px"];
    private static readonly string[] Rules = ["break-inside: avoid", "break-before: avoid", "break-after: avoid", "orphans: 3", "widows: 3", "orphans: 9; widows: 9", "box-decoration-break: clone", "display: flow-root", "widows: 1000000"];
    private static readonly string[] Turns = ["break-before: page", "break-after: page", "break-before: left", "break-after: right", "page: a", "page: b", "page: a; break-before: page"];
    private static readonly string[] Floats = ["float: left", "float: right; width: 60px", "float: left; width: 30%; margin: 5px", "float: right; clear: right; padding-bottom: 90px", "float: left; clear: both; break-inside: avoid", "float: left; height: 230px; overflow: hidden", "float: right; height: 0", "clear: left", "clear: both", "display: flow-root; clear: right", "display: flow-root; width: 50px", "float: left; margin-bottom: 110px", "float: right; margin-top: 150px"];
    private static readonly string[] Places = ["position: absolute", "position: absolute; top: 0; right: 5px", "position: absolute; bottom: 0; width: 20px", "position: relative; left: 4px; top: 30px", "position: absolute; top: 90%; margin: 20px"];
    private static readonly string[] Pulls = ["margin-top: -20px", "margin-bottom: -150px", "margin: -7px 0", "margin-top: -1e9px", "margin-bottom: 1e4px", "height: 400px; margin-bottom: -390px"];

    private static readonly int[] ImageHeights = [30, 100, 190, 200, 260];

    /// <summary>Each line is there once, in the order of the document, and so is each marker; what is cut is there from its top to its end.</summary>
    [Fact]
    public void Nothing_is_lost_nor_doubled_where_a_page_ends() => Check((html, steps) =>
    {
        var root = BoxOf(html);
        var lines = new PlainLines();
        List<string> expected = [], beside = [];
        Gather(new BlockLayout(lines, TestContext.Current.CancellationToken).LayOut(root, new ContainingBlock(LayoutUnit.Of(100), LayoutUnit.Of(100))).Fragment, expected, beside, []);
        List<string> found = [], foundBeside = [];
        Dictionary<string, (LayoutUnit Shown, LayoutUnit Height)> cuts = [];
        double[] heights = steps.Length % 2 == 0 ? [100] : [100, 33, 7, 250, 41];
        var pages = new PageBench { HeightOf = page => heights[page.Number % heights.Length] }.Paginate(root).Take(MostPages + 1).ToList();

        if (pages.Count > MostPages)
        {
            // Half the height of what a margin has start a billion pixels above is as many pages as that, which a limit of the render ends.
            html.Should().ContainAll("margin-top: -1e9px", "position: absolute", "50%");

            return;
        }

        foreach (var page in pages)
        {
            if (page.Root is { Fragment: var part })
            {
                Gather(part, found, foundBeside, cuts);
            }
        }

        // A marker is where the line it stands on is, which may be in the middle of what is cut.
        found.Where(IsLine).Should().Equal(expected.Where(IsLine));
        found.Count.Should().Be(expected.Count);

        // What is out of the flow goes on from page to page beside other things, and goes no further than the end of a block that cuts it.
        foundBeside.Where(IsShown).Order(StringComparer.Ordinal).Should().Equal(beside.Where(IsShown).Order(StringComparer.Ordinal));
        foundBeside.Where(static name => !IsShown(name)).CountBy(static name => name, StringComparer.Ordinal).Should().AllSatisfy(
            one => one.Value.Should().BeLessThanOrEqualTo(beside.Count(name => name == one.Key)));
        cuts.Where(static cut => IsShown(cut.Key)).Select(static cut => cut.Value).Should().AllSatisfy(cut => cut.Shown.Should().Be(cut.Height));
        pages.Select(page => page.Traits.Number).Should().Equal(Enumerable.Range(1, pages.Count));
    }, [Sizes, Edges, Rules, Turns, Pulls, Floats, Places]);

    /// <summary>Where no margin pulls, nothing of a page is past its end, but what has a given height may let out.</summary>
    [Fact]
    public void Nothing_goes_past_the_end_of_a_page() => Check((html, _) =>
    {
        foreach (var page in new PageBench().Paginate(BoxOf(html)).Take(MostPages))
        {
            if (page.Root is { } root)
            {
                Hold(root, 0);
            }
        }

        static void Hold(PlacedFragment placed, double top)
        {
            top += placed.Top.Pixels;

            // What has no height may be where its margins put it: it does not show. A marker may be higher than the line it stands on.
            if (placed.Fragment.Height > LayoutUnit.Zero && !IsMarker(placed.Fragment))
            {
                // A page that has nothing but edges above what is cut shows a pixel of it, for it to go on, and may have less than that left.
                (top + placed.Fragment.Height.Pixels).Should().BeLessThan(101);
            }

            if (placed.Fragment is not CutFragment and not BoxFragment { Box: BlockBox { IsClipped: true } } && !IsMarker(placed.Fragment))
            {
                foreach (var child in placed.Fragment.Children.Concat(((placed.Fragment as BoxFragment)?.Asides ?? []).Where(aside => aside.IsFloat).Select(aside => aside.Placed).OfType<PlacedFragment>()))
                {
                    Hold(child, top);
                }
            }
        }
    }, [["height: 37px; overflow: hidden", "height: 260px; overflow: hidden", "min-height: 110px"], Edges, Rules, Turns, Floats]);

    /// <summary>On a page that has room for all there is, blocks are where they are on one with no end.</summary>
    [Fact]
    public void A_page_with_room_for_all_is_as_one_with_no_end() => Check((html, _) =>
    {
        var root = BoxOf(html);
        var endless = new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken).LayOut(root, new ContainingBlock(LayoutUnit.Of(100), LayoutUnit.Of(1e7)));

        if (endless.Top + endless.Fragment.Reach.Bottom > LayoutUnit.Of(1e7))
        {
            // Its style puts something at the bottom of the page, or under it.
            html.Should().ContainAny("bottom: 0", "top: 90%");

            return;
        }

        var page = new PageBench { HeightOf = _ => 1e7 }.Paginate(root).Should().ContainSingle().Subject;

        Draw(page.Root!.Value).Should().Be(Draw(endless));

        static string Draw(PlacedFragment placed) =>
            $"{placed.Left.Pixels} {placed.Top.Pixels} {placed.Fragment.Width.Pixels} {placed.Fragment.Height.Pixels} {placed.Fragment.FirstLine} ({string.Join("; ", placed.Fragment.Children.Select(Draw))}) ({string.Join("; ", ((placed.Fragment as BoxFragment)?.Asides ?? []).Select(aside => aside.Placed is { } there ? Draw(there) : "-"))})";
    }, [Sizes, Edges, Rules, ["margin-top: -20px", "margin: -7px 0", "margin-bottom: -15px"], Floats, Places]);

    /// <summary>A document built from bytes, so that one that fails is made smaller.</summary>
    private static void Check(Action<string, byte[]> holds, string[][] styles) =>
        Prop.ForAll<byte[]>(steps =>
        {
            var html = Document(steps, styles);

            try
            {
                holds(html, steps);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"{html}\n{exception}", exception);
            }
        }).Check(Config.QuickThrowOnFailure.WithMaxTest(Runs).WithEndSize(60));

    private static int Runs => int.TryParse(Environment.GetEnvironmentVariable("PAGE_RUNS"), out var runs) ? runs : 300;

    private static string Document(byte[] steps, string[][] styles)
    {
        var html = new StringBuilder("<!doctype html><html><body style='margin: 0; line-height: 20px; font-size: 10px; orphans: 1; widows: 1; white-space: pre'>");
        var open = 0;
        var line = 0;

        foreach (var step in steps)
        {
            switch (step % 8)
            {
                case 0:
                    html.Append(string.Concat(Enumerable.Range(0, 1 + (step / 8 % 9)).Select(_ => $"l{line++}\n")));
                    break;
                case 3:
                    html.Append("<img style='width: 9px; height: ").Append(ImageHeights[step / 8 % ImageHeights.Length]).Append("px'>").Append(string.Concat("l", line++.ToString(CultureInfo.InvariantCulture), "\n"));
                    break;
                case 1 when open > 0:
                    html.Append("</div>");
                    open--;
                    break;
                default:
                    var (group, second) = (styles[step / 8 % styles.Length], styles[step % styles.Length]);
                    var tag = (step % 8, step / 8 % 5) switch
                    {
                        (2, 0) when styles.Contains(Pulls) => "<div data-marker='line-height: 80px' style='display: list-item; list-style-type: decimal; line-height: 3px; ",
                        (2, 1) when styles.Contains(Pulls) => "<div data-marker='line-height: 260px' style='display: list-item; list-style-type: decimal; ",
                        (2, 2) when styles.Contains(Pulls) => "<div data-marker='line-height: 600px' style='display: list-item; list-style-type: decimal; line-height: 80px; ",
                        (2, _) => "<div data-marker='line-height: 30px' style='display: list-item; list-style-type: decimal; ",
                        _ => "<div style='",
                    };
                    html.Append(tag).Append(group[step / 3 % group.Length]).Append("; ").Append(second[step / 5 % second.Length]).Append("'>");
                    open++;
                    break;
            }
        }

        return html.ToString();
    }

    private static bool IsMarker(Fragment fragment) => fragment is BoxFragment { Box: BlockBox { Kind: BlockKind.Root, Source.Part: CssPseudoElement.Marker } };

    private static bool IsLine(string name) => name != "marker";

    /// <summary>Whether nothing that it is in may cut it away.</summary>
    private static bool IsShown(string name) => !name.StartsWith('~');

    private static Box BoxOf(string html) => new LayoutBench().Build(LayoutBench.Parse(html))!;

    /// <summary>Names the lines by the text before them, and those of a block that is cut once for all its parts.</summary>
    private static void Gather(Fragment fragment, List<string> lines, List<string> beside, Dictionary<string, (LayoutUnit Shown, LayoutUnit Height)> cuts, string mark = "", string markBeside = "")
    {
        switch (fragment)
        {
            case CutFragment { Children: [var whole] } cut:
                List<string> inside = [];
                List<string> insideBeside = [];
                Gather(whole.Fragment, inside, insideBeside, cuts, mark, markBeside);
                var name = mark + string.Join(',', inside) + "/" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(whole.Fragment);
                var shown = cuts.GetValueOrDefault(name);
                shown.Shown.Should().Be(LayoutUnit.Zero - whole.Top);

                if (whole.Top == LayoutUnit.Zero)
                {
                    lines.AddRange(inside);
                    beside.AddRange(insideBeside);
                }

                cuts[name] = (shown.Shown + cut.Height, whole.Fragment.Height);
                break;

            case LineFragment line:
                lines.Add($"{mark}{line.Next.Lines}@{line.Next.Text}");
                break;

            case BoxFragment box:
                if (IsMarker(box))
                {
                    lines.Add(mark + "marker");
                    break;
                }

                markBeside = Holder.CutsDown(box.Box) ? "~" : markBeside;

                foreach (var child in box.Children)
                {
                    Gather(child.Fragment, lines, beside, cuts, mark, markBeside);
                }

                foreach (var aside in box.Asides)
                {
                    if (aside.Placed is { Fragment: var there })
                    {
                        Gather(there, beside, beside, cuts, markBeside, markBeside);
                    }
                }

                break;
        }
    }
}
