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

    public IntrinsicSizes Measure(InlineContent content, LayoutUnit? height, BlockLayout boxes)
    {
        Measured++;
        var (least, most) = (LayoutUnit.Zero, LayoutUnit.Zero);
        var wraps = content.Style.Text.TextWrapMode != Keyword.Nowrap;

        foreach (var line in LinesOf(content))
        {
            var (width, word) = (LayoutUnit.Zero, LayoutUnit.Zero);

            foreach (var (letter, size, box) in line)
            {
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

    public IReadOnlyList<PlacedFragment> LayOut(InlineContent content, in ContainingBlock around, BlockLayout boxes)
    {
        List<PlacedFragment> lines = [];
        var top = LayoutUnit.Zero;

        foreach (var line in LinesOf(content))
        {
            List<PlacedFragment> inside = [];
            var left = LayoutUnit.Zero;
            var height = LayoutUnit.Of(content.Style.Font.LineHeight switch
            {
                LengthValue given => given.Pixels,
                NumberValue times => times.Number * content.Style.Font.FontSize,
                _ => content.Style.Font.FontSize * 1.25,
            });

            var baseline = LayoutUnit.Of((height.Pixels / 2) + (content.Style.Font.FontSize * 0.3375));

            foreach (var (_, size, box) in line)
            {
                var width = size;

                if (box is not null)
                {
                    (var fragment, width, var high) = boxes.LayOutInLine(box, around);
                    inside.Add(fragment with { Left = fragment.Left + left });
                    height = LayoutUnit.Longer(height, high);
                }

                left += width;
            }

            lines.Add(new PlacedFragment(LayoutUnit.Zero, top, new LineFragment(around.Width, height, inside, baseline)));
            top += height;
        }

        return lines;
    }

    /// <summary>Gives what each line has: letters and boxes. A content with neither has no line.</summary>
    private static List<List<(char Letter, LayoutUnit Width, Box? Box)>> LinesOf(InlineContent content)
    {
        List<List<(char, LayoutUnit, Box?)>> lines = [];
        List<(char, LayoutUnit, Box?)>? line = null;

        foreach (var item in content.Items)
        {
            if (item is InlineAtomic atomic)
            {
                Current().Add((InlineContent.Object, LayoutUnit.Zero, atomic.Box));
            }
            else if (item is InlineText text)
            {
                foreach (var letter in content.Text.AsSpan(text.Start, text.Length))
                {
                    var current = Current();

                    if (letter == '\n')
                    {
                        line = null;
                    }
                    else
                    {
                        current.Add((letter, LayoutUnit.Of(text.Style.Font.FontSize), null));
                    }
                }
            }
        }

        return lines;

        List<(char, LayoutUnit, Box?)> Current()
        {
            if (line is null)
            {
                lines.Add(line = []);
            }

            return line;
        }
    }
}
