using System.Text;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Writes the counters of a page in a running element, which has other values on each page it is on.</summary>
/// <param name="textOf">Gives the text of a counter of the page.</param>
/// <param name="reserve">Keeps room for how many pages there are, which is not known yet.</param>
internal sealed class PageCounters(Func<FunctionValue, string> textOf, Func<PageCounterBox, PageTotalBox> reserve)
{
    /// <summary>Gives a box as it is on the page.</summary>
    /// <param name="box">The box, which stays as it is.</param>
    /// <returns>Another, whose texts have the counters: they are shaped with what is around them, and lines may end beside them.</returns>
    internal Box In(Box box) => box switch
    {
        // By the depth of boxes, as the layout of them is.
        BlockBox block when OwnStack.IsNeeded => OwnStack.Call(() => In(block)),
        BlockBox block => In(block),
        PageCounterBox total => reserve(total),
        ReplacedBox or PageTotalBox => box,
    };

    private BlockBox In(BlockBox block) =>
        new(block.Style, block.Source, block.Kind, In(block.Content), block.IsClipped, block.Marker is { } marker ? In(marker) : null) { IsHeightGiven = block.IsHeightGiven, Placing = block.Placing, Order = block.Order };

    private BlockContent In(BlockContent content) => content switch
    {
        BlockChildren children => new BlockChildren([.. children.Select(In)]),
        InlineContent lines => In(lines),
        TableGrid grid => grid.With(In),
        TableBand => content,
        null => content,
    };

    private InlineContent In(InlineContent lines)
    {
        var text = new StringBuilder(lines.Text.Length);
        List<InlineItem> items = new(lines.Items.Count);
        List<int> wraps = new(lines.Wraps.Count);

        // How much of the text is read, and how much longer what is written of it is.
        var (read, longer) = (0, 0);

        foreach (var item in lines.Items)
        {
            switch (item)
            {
                case InlineAtomic { Start: var start, Box: PageCounterBox { Counter: var counter } box } when !GeneratedContent.IsOfAllPages(counter):
                    ReadTo(start);
                    var value = textOf(counter);

                    if (value.Length > 0)
                    {
                        items.Add(new InlineText(text.Length, value.Length, box.Style, box.Source));
                    }

                    text.Append(value);
                    (read, longer) = (start + 1, longer + value.Length - 1);
                    break;

                case InlineAtomic { Box: PageCounterBox number } atomic:
                    var room = reserve(number);
                    ReadTo(atomic.Start);
                    text.Append(room.Total.Letter);
                    read = atomic.Start + 1;
                    items.Add(new InlineAtomic(atomic.Start + longer, room));
                    break;

                case InlineAtomic atomic:
                    items.Add(new InlineAtomic(atomic.Start + longer, In(atomic.Box)));
                    break;

                case InlineAside aside:
                    items.Add(new InlineAside(aside.Start + longer, In(aside.Box)));
                    break;

                case InlineClear clear:
                    items.Add(clear with { Start = clear.Start + longer });
                    break;

                case InlineText part:
                    items.Add(part with { Start = part.Start + longer });
                    break;

                case InlineStart or InlineEnd:
                    items.Add(item);
                    break;
            }
        }

        ReadTo(lines.Text.Length);

        return new InlineContent(lines.Style, text.ToString(), items, lines.Around) { Wraps = wraps, Decorated = lines.Decorated, IsFirst = lines.IsFirst };

        void ReadTo(int end)
        {
            text.Append(lines.Text, read, end - read);

            while (wraps.Count < lines.Wraps.Count && lines.Wraps[wraps.Count] <= end)
            {
                wraps.Add(lines.Wraps[wraps.Count] + longer);
            }
        }
    }
}
