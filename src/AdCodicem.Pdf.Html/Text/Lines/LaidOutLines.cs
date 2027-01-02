using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What lines that are laid out are made with: each box among their words is laid out once, however many lines are tried.</summary>
/// <param name="text">The text.</param>
/// <param name="around">The block it is in.</param>
/// <param name="boxes">What lays out the boxes.</param>
/// <param name="fonts">The fonts.</param>
/// <param name="shaper">What makes the glyphs.</param>
/// <param name="hyphens">What cuts words.</param>
/// <param name="cancellationToken">What stops it.</param>
internal sealed class LaidOutLines(LineText text, ContainingBlock around, BlockLayout boxes, LineFonts fonts, TextShaper shaper, WordHyphens hyphens, CancellationToken cancellationToken)
    : LineContext(text, around.Width, fonts, shaper, hyphens, cancellationToken)
{
    private readonly Dictionary<int, LineAtomic> _atomics = new(SeededComparer.Instance);

    /// <summary>Gets the last item that has a line be there: a text, a box, or what is around one; -1 for none.</summary>
    public int LastShown { get; } = text.LastShownIn(around.Width);

    /// <inheritdoc/>
    public override (LayoutUnit Left, LayoutUnit Top) ShiftOf(ComputedStyle style) => BoxSizing.ShiftOf(style, around);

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

        // Where it is moved from its place, the line is as if it were not.
        var moved = ShiftOf(box.Style).Top;

        // It stands on its last line; on the bottom of its margins where it has none, or what goes out of it is hidden (CSS 2.2, section 10.8.1).
        var ascent = box.Style.Box.OverflowY == Keyword.Visible && LastBaselineOf(fragment.Fragment) is { } baseline ? fragment.Top - moved + baseline : height;
        var atomic = new LineAtomic(fragment, width.Pixels, ascent.Pixels, (height - ascent).Pixels);
        _atomics.Add(item, atomic);

        return atomic;
    }

    /// <summary>Gives where the letters of the last line of a box stand, from its top; null where it has no line.</summary>
    private static LayoutUnit? LastBaselineOf(Fragment fragment)
    {
        if (IsTable(fragment))
        {
            // A table stands on its first row.
            return fragment.FirstLine?.Baseline;
        }

        var top = LayoutUnit.Zero;

        while (HasLine(fragment))
        {
            if (fragment is LineFragment { FirstLine: { } line })
            {
                return top + line.Baseline;
            }

            var index = fragment.Children.Count - 1;

            while (index >= 0 && !HasLine(fragment.Children[index].Fragment))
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

    /// <summary>Gives whether a box may have a last line for what it is in. A table has none, as in browsers.</summary>
    private static bool HasLine(Fragment fragment) => fragment.FirstLine is not null && !IsTable(fragment);

    private static bool IsTable(Fragment fragment) => fragment is BoxFragment { Box: BlockBox { Kind: BlockKind.Table } };
}
