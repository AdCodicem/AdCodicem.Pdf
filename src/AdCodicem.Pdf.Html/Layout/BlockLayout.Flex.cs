using System.Runtime.InteropServices;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <content>Lays out the items of flexible boxes (CSS Flexible Box Layout 1).</content>
internal sealed partial class BlockLayout
{
    /// <summary>What was made of the items of the flexible boxes under way, one in the other.</summary>
    private readonly Dictionary<Box, ItemLayouts> _items = new(ReferenceEqualityComparer.Instance);

    /// <summary>How many flexible boxes are under way.</summary>
    private int _flexible;

    /// <summary>Lays out an item, as large as what it is in says.</summary>
    /// <param name="box">The item.</param>
    /// <param name="around">What it is in.</param>
    /// <param name="size">Its size.</param>
    /// <returns>The item, its margins aside.</returns>
    internal BlockResult LayOutItem(Box box, in ContainingBlock around, ItemSize size)
    {
        // One whose style asks for no share of it is the same whatever that height is.
        var seen = around.Height is null || ItemHeights.IsShare(box.Style) ? around : around with { Height = null };
        ref var kept = ref CollectionsMarshal.GetValueRefOrAddDefault(_items, box, out _);
        var layouts = kept ??= new ItemLayouts();

        if (layouts.Find(seen, size) is { } known)
        {
            return known;
        }

        if (size.Height is GivenHeight { Height: var height } && layouts.FindOwn(seen, size.Width) is { } own && ItemHeights.TryStretch(own.Fragment, height) is { } stretched)
        {
            return own with { Fragment = stretched };
        }

        var result = LayOut(BlockFrame.OfItem(box, size), around, fits: false);
        layouts.Keep(seen, size, result);

        return result;
    }

    /// <summary>Puts the items of a flexible box in it, all on one page.</summary>
    private void AddItems(BlockFrame frame, BlockBox box, BlockChildren children, in ContainingBlock inside, ref BlockFlow flow)
    {
        var flex = new FlexLayout(this, box, inside, frame.InnerHeightWith) { MostHeight = frame.MostInnerHeight };
        _flexible++;
        flex.LayOut(children);

        if (--_flexible == 0)
        {
            _items.Clear();
        }

        var edges = frame.Edges;
        var (left, top) = (frame.ContentLeft, frame.TopOf(flow.Before) + edges.Top);

        foreach (var item in flex.Items)
        {
            var result = item.Result;
            var (x, y) = (item.Left + result.Shift.Left, item.Top + result.Shift.Top);
            flow.AddItem(new PlacedFragment(edges.Left + x, edges.Top + y, result.Fragment));

            if (result.Fragment is BoxFragment { Unplaced: { Count: > 0 } unplaced })
            {
                foreach (var absolute in unplaced)
                {
                    frame.Contain(absolute.Moved(left + x, top + y), frame.Meet(line: -1));
                }
            }
        }

        foreach (var child in children)
        {
            if (child.Placing == BoxPlacing.Absolute)
            {
                var (across, down) = flex.SidesOf(child);
                frame.Contain(new AbsoluteBox(child, left, left + inside.Width, across) { Top = top, Height = flex.Height, Down = down }, frame.Meet(line: -1));
            }
        }

        flow.EndItems(flex.Height, flex.FirstLine?.Down(edges.Top), flex.LastBaseline + edges.Top);
    }
}
