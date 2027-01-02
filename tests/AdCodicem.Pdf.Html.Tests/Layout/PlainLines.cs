using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>
/// Lines until there are some: they end where the text says and nowhere else, and are as high as <c>line-height</c> says, or as the highest box in them,
/// each at its top. Letters are as wide as the font is large, and stand where those of Liberation Serif do.
/// </summary>
internal sealed class PlainLines : IInlineLayout
{
    /// <summary>Gets how many contents were measured.</summary>
    public int Measured { get; private set; }

    /// <summary>Gets whether <see cref="Letters"/> is filled.</summary>
    public bool KeepsLetters { get; init; }

    /// <summary>Gets the letters of each line made, with where each is from the left of the line.</summary>
    public Dictionary<LineFragment, List<(char Letter, LayoutUnit Left)>> Letters { get; } = [];

    /// <summary>Gets how many lines were made.</summary>
    public int LaidOut { get; private set; }

    public IntrinsicSizes Measure(InlineContent content, LayoutUnit? height, BlockLayout boxes)
    {
        Measured++;
        var (least, most) = (LayoutUnit.Zero, LayoutUnit.Zero);
        var wraps = content.Style.Text.TextWrapMode != Keyword.Nowrap;

        foreach (var line in LinesOf(content))
        {
            var (width, word) = (LayoutUnit.Zero, LayoutUnit.Zero);

            foreach (var (letter, size, box, aside) in line)
            {
                if (aside is not null)
                {
                    var own = aside is InlineAside { Box: { Placing: BoxPlacing.Float } side } ? boxes.ContributionOf(side, height) : default;
                    (least, width) = (LayoutUnit.Longer(least, own.Least), width + own.Most);
                    continue;
                }

                var sizes = box is null ? new IntrinsicSizes(size, size) : boxes.ContributionOf(box, height);
                width += sizes.Most;

                // A space, and either side of a box, is where a line may end.
                if (wraps && (letter == ' ' || box is not null))
                {
                    least = LayoutUnit.Longer(LayoutUnit.Longer(least, word), box is null ? LayoutUnit.Zero : sizes.Least);
                    word = LayoutUnit.Zero;
                }
                else
                {
                    word += sizes.Least;
                }
            }

            least = LayoutUnit.Longer(least, word);
            most = LayoutUnit.Longer(most, width);
        }

        return new IntrinsicSizes(least, most);
    }

    public IEnumerable<PlacedLine> LayOut(InlineContent content, InlinePlace from, ContainingBlock around, ILineSpace space, BlockLayout boxes)
    {
        var top = LayoutUnit.Zero;

        foreach (var line in LinesOf(content).Skip(from.Lines))
        {
            foreach (var one in line)
            {
                top = one.Aside is InlineClear { Sides: var sides } ? space.Clear(sides, top) : top;
            }

            if (line.All(one => one.Aside is not null))
            {
                // No line is made of it.
                foreach (var one in line)
                {
                    if (one.Aside is InlineAside aside)
                    {
                        space.Place(aside, top, LayoutUnit.Zero);
                    }
                }

                continue;
            }

            List<PlacedFragment> inside = [];
            List<(char, LayoutUnit)> letters = [];
            List<(InlineAside Aside, LayoutUnit Left)> under = [];
            var (left, beside) = (LayoutUnit.Zero, LayoutUnit.Zero);
            var height = LayoutUnit.Of(content.Style.Font.LineHeight switch
            {
                LengthValue given => given.Pixels,
                NumberValue times => times.Number * content.Style.Font.FontSize,
                _ => content.Style.Font.FontSize * 1.25,
            });

            var baseline = LayoutUnit.Of((height.Pixels / 2) + (content.Style.Font.FontSize * 0.3375));
            var room = space.Find(top, LayoutUnit.Zero);

            foreach (var (letter, size, box, item) in line)
            {
                var width = size;

                if (item is InlineAside aside)
                {
                    var taken = space.WidthOf(aside);

                    if (aside.Box.Placing != BoxPlacing.Float && !aside.Box.Style.WouldBeInLine && left > LayoutUnit.Zero)
                    {
                        under.Add((aside, LayoutUnit.Zero));
                    }
                    else if (under.Exists(static one => one.Aside.Box.Placing == BoxPlacing.Float) || (aside.Box.Placing == BoxPlacing.Float && room.IsNarrowed | beside + left > LayoutUnit.Zero && left + beside + taken > room.Width))
                    {
                        under.Add((aside, left));
                    }
                    else
                    {
                        beside += taken;
                        space.Place(aside, top, left);
                    }
                }
                else if (box is not null)
                {
                    (var fragment, width, var high) = boxes.LayOutInLine(box, around);
                    inside.Add(fragment with { Left = fragment.Left + left });
                    height = LayoutUnit.Longer(height, high);
                }
                else if (letter != '\n')
                {
                    letters.Add((letter, left));
                }

                left += item is null ? width : LayoutUnit.Zero;
            }

            room = space.Find(top, height);

            while (!room.Has(left) && room.Until is { } next)
            {
                (top, room) = (next, space.Find(next, height));
            }

            LaidOut++;
            from = new InlinePlace(from.Text + line.Count(one => one.Aside is null && one.Letter != '\n') + 1, from.Lines + 1, Hyphens: 0, ItemAfter(content, from.Lines + 1));

            var made = new LineFragment(room.IsNarrowed ? room.Width : around.Width, height, inside, baseline, from);

            if (KeepsLetters)
            {
                Letters.Add(made, letters);
            }

            foreach (var (aside, at) in under)
            {
                space.Place(aside, top + height, at);
            }

            yield return new PlacedLine(room.Left, top, made);

            top += height;
        }
    }

    /// <summary>Gives the first item that is not on so many lines, or not all of it.</summary>
    private static int ItemAfter(InlineContent content, int lines)
    {
        for (var index = 0; index < content.Items.Count; index++)
        {
            if (content.Items[index] is not InlineText text)
            {
                continue;
            }

            var letters = content.Text.AsSpan(text.Start, text.Length);

            for (var at = 0; at < letters.Length; at++)
            {
                if (letters[at] == '\n' && --lines == 0)
                {
                    return at == letters.Length - 1 ? index + 1 : index;
                }
            }
        }

        return content.Items.Count;
    }

    /// <summary>Gives what each line has: letters and boxes, and what is out of the flow among them. A content with neither letters nor boxes has no line.</summary>
    private static List<List<(char Letter, LayoutUnit Width, Box? Box, InlineItem? Aside)>> LinesOf(InlineContent content)
    {
        List<List<(char, LayoutUnit, Box?, InlineItem?)>> lines = [];
        List<(char, LayoutUnit, Box?, InlineItem?)>? line = null;

        foreach (var item in content.Items)
        {
            if (item is InlineAtomic atomic)
            {
                Current().Add((InlineContent.Object, LayoutUnit.Zero, atomic.Box, null));
            }
            else if (item is InlineAside or InlineClear)
            {
                Current().Add((InlineContent.Object, LayoutUnit.Zero, null, item));
            }
            else if (item is InlineText text)
            {
                foreach (var letter in content.Text.AsSpan(text.Start, text.Length))
                {
                    var current = Current();

                    if (letter == '\n')
                    {
                        // One that the text ends is a line, be there nothing in it.
                        current.Add((letter, LayoutUnit.Zero, null, null));
                        line = null;
                    }
                    else
                    {
                        current.Add((letter, LayoutUnit.Of(text.Style.Font.FontSize), null, null));
                    }
                }
            }
        }

        foreach (var one in lines)
        {
            // The space a line ends with takes no room (CSS Text 3, section 4.1.2).
            var last = one.FindLastIndex(static letter => letter is not ('\n', _, _, _) && letter.Item4 is null);

            if (last >= 0 && one[last] is (' ', _, null, _) && content.Style.Text.WhiteSpaceCollapse == Keyword.Collapse)
            {
                one[last] = (' ', LayoutUnit.Zero, null, null);
            }
        }

        return lines;

        List<(char, LayoutUnit, Box?, InlineItem?)> Current()
        {
            if (line is null)
            {
                lines.Add(line = []);
            }

            return line;
        }
    }
}
