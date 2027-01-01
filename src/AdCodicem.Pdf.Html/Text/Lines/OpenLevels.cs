using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Where the boxes that go over the whole of a line are on it, up and down. They are worked out again when they are asked for: a line that kept them would take as much room as they are deep.</summary>
internal sealed class OpenLevels
{
    private Level[] _levels = [];

    /// <summary>Gets how high the highest of those at the top of the line is, and of those at its bottom; 0 for none.</summary>
    public (double Top, double Bottom) WithLine { get; private set; }

    /// <summary>Gets one of them.</summary>
    /// <param name="depth">How many it is in, and it.</param>
    /// <returns>It.</returns>
    public ref readonly Level this[int depth] => ref _levels[depth];

    /// <summary>Puts each where its style says from the letters of the one it is in.</summary>
    /// <param name="innermost">The innermost.</param>
    /// <param name="ascent">How far up that one goes, with all the line has.</param>
    /// <param name="descent">How far down.</param>
    /// <returns>How far up and down the line goes with them, but for those that are put at its top or its bottom.</returns>
    public (double Ascent, double Descent) Align(OpenBox innermost, double ascent, double descent)
    {
        if (_levels.Length <= innermost.Depth)
        {
            _levels = new Level[Math.Max(innermost.Depth + 1, 2 * _levels.Length)];
        }

        var (top, bottom, box) = (0d, 0d, innermost);

        for (; box.Outer is { } outer; box = outer)
        {
            ref var level = ref _levels[box.Depth];
            (level.Box, level.Ascent, level.Descent, level.Shift) = (box, ascent, descent, 0);

            if (box.IsWithLine)
            {
                (top, bottom) = VerticalAlignment.IsAtTop(box.Style) ? (Math.Max(top, ascent + descent), bottom) : (top, Math.Max(bottom, ascent + descent));
                (ascent, descent) = (outer.Ascent, outer.Descent);
                continue;
            }

            level.Shift = VerticalAlignment.ShiftOf(box.Style, ascent, descent, box.Font, outer.Style, outer.Font);
            (ascent, descent) = (Math.Max(outer.Ascent, ascent - level.Shift), Math.Max(outer.Descent, descent + level.Shift));
        }

        WithLine = (top, bottom);
        _levels[0] = new Level { Box = box };

        return (ascent, descent);
    }

    /// <summary>Puts each where it is on the line, whose height is known.</summary>
    /// <param name="depth">How many they are.</param>
    /// <param name="ascent">How far up the line goes.</param>
    /// <param name="descent">How far down.</param>
    public void Settle(int depth, double ascent, double descent)
    {
        for (var index = 1; index <= depth; index++)
        {
            ref var level = ref _levels[index];
            level.Shift = !level.Box.IsWithLine ? level.Shift + _levels[index - 1].Shift
                : VerticalAlignment.IsAtTop(level.Box.Style) ? level.Ascent - ascent
                : descent - level.Descent;
            level.Top = LayoutUnit.Of(ascent + level.Shift - level.Box.Font.Ascent) - level.Box.Edges.Border.Top - level.Box.Edges.Padding.Top;
        }
    }

    /// <summary>One of them.</summary>
    internal struct Level
    {
        /// <summary>The box.</summary>
        public OpenBox Box;

        /// <summary>How far up it goes from where its letters stand, with all that is in it.</summary>
        public double Ascent;

        /// <summary>How far down.</summary>
        public double Descent;

        /// <summary>Where its letters stand: from those of the one it is in, then from those of the line.</summary>
        public double Shift;

        /// <summary>Gets its height, its border in.</summary>
        public readonly LayoutUnit Height => LayoutUnit.Of(Box.Font.Ascent + Box.Font.Descent) + Box.Edges.Border.Down + Box.Edges.Padding.Down;

        /// <summary>Where the top of its border is, from that of the line.</summary>
        public LayoutUnit Top;
    }
}
