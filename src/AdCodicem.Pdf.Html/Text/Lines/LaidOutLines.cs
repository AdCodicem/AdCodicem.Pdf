using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What lines that are laid out are made with: each box among their words is laid out once, however many lines are tried.</summary>
/// <param name="text">The text.</param>
/// <param name="around">The block it is in.</param>
/// <param name="boxes">What lays out the boxes.</param>
/// <param name="fonts">The fonts.</param>
/// <param name="shaper">What makes the glyphs.</param>
/// <param name="cancellationToken">What stops it.</param>
internal sealed class LaidOutLines(LineText text, ContainingBlock around, BlockLayout boxes, LineFonts fonts, TextShaper shaper, CancellationToken cancellationToken)
    : LineContext(text, around.Width, fonts, shaper, cancellationToken)
{
    private readonly Dictionary<int, LineAtomic> _atomics = [];

    /// <inheritdoc/>
    public override double WidthOf(int item) => AtomicAt(item).Width;

    /// <summary>Lays out a box among the words; once, however many lines are tried.</summary>
    /// <param name="item">It, by its place among the items.</param>
    /// <returns>The box.</returns>
    public LineAtomic AtomicAt(int item)
    {
        if (_atomics.TryGetValue(item, out var known))
        {
            return known;
        }

        var box = ((InlineAtomic)Text.Content.Items[item]).Box;
        var (fragment, width, height) = boxes.LayOutInLine(box, around);

        // It stands on its last line; on the bottom of its margins where it has none, or what goes out of it is hidden (CSS 2.2, section 10.8.1).
        var ascent = box.Style.Box.OverflowY == Keyword.Visible && LastBaselineOf(fragment.Fragment) is { } baseline ? fragment.Top + baseline : height;
        var atomic = new LineAtomic(fragment, width.Pixels, ascent.Pixels, (height - ascent).Pixels);
        _atomics.Add(item, atomic);

        return atomic;
    }

    /// <summary>Forgets a box that is on a line now.</summary>
    /// <param name="item">It, by its place among the items.</param>
    public void Forget(int item) => _atomics.Remove(item);

    /// <summary>Gives where the letters of the last line of a box stand, from its top; null where it has no line.</summary>
    private static LayoutUnit? LastBaselineOf(Fragment fragment)
    {
        var top = LayoutUnit.Zero;

        while (fragment.FirstLine is not null)
        {
            if (fragment is LineFragment { FirstLine: { } line })
            {
                return top + line.Baseline;
            }

            var index = fragment.Children.Count - 1;

            while (index >= 0 && fragment.Children[index].Fragment.FirstLine is null)
            {
                index--;
            }

            if (index < 0)
            {
                break;
            }

            (top, fragment) = (top + fragment.Children[index].Top, fragment.Children[index].Fragment);
        }

        return null;
    }
}
