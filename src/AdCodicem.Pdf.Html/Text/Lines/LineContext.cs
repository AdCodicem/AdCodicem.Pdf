using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What the lines of a text are made with: the text, the fonts, and the boxes among its words.</summary>
/// <param name="text">The text.</param>
/// <param name="width">The width of the block it is in, which shares are of; null where it is not known.</param>
/// <param name="fonts">The fonts.</param>
/// <param name="shaper">What makes the glyphs.</param>
/// <param name="hyphens">What cuts words.</param>
/// <param name="cancellationToken">What stops it.</param>
internal closed class LineContext(LineText text, LayoutUnit? width, LineFonts fonts, TextShaper shaper, WordHyphens hyphens, CancellationToken cancellationToken)
{
    private readonly Dictionary<InlineLevel, OpenBox> _open = new(ReferenceEqualityComparer.Instance);
    private readonly List<InlineLevel> _asked = [];

    /// <summary>Gets the line, as what all that is on it is in.</summary>
    public OpenBox Line => field ??= OpenIn(null, null, text.Content.Style, default, DecorationsOf(text.Content.Decorated));

    /// <summary>Gets the text.</summary>
    public LineText Text => text;

    /// <summary>Gets the fonts.</summary>
    public LineFonts Fonts => fonts;

    /// <summary>Gets what cuts words.</summary>
    public WordHyphens Hyphens => hyphens;

    /// <summary>Gets the style of the block.</summary>
    public ComputedStyle Style => text.Content.Style;

    /// <summary>Gives what is around the content of an inline box.</summary>
    /// <param name="box">The box.</param>
    /// <returns>It.</returns>
    public InlineEdges EdgesOf(InlineBox box) => InlineEdges.Of(box.Style, width);

    /// <summary>Gives a box as the lines that go on in it have it. Each is made once, whatever the lines.</summary>
    /// <param name="level">The box; null for the line itself.</param>
    /// <returns>It.</returns>
    public OpenBox OpenOf(InlineLevel? level)
    {
        var open = default(OpenBox);

        for (; level is not null && !_open.TryGetValue(level, out open); level = level.Outer)
        {
            _asked.Add(level);
        }

        open ??= Line;

        for (var index = _asked.Count - 1; index >= 0; index--)
        {
            var box = _asked[index].Box;
            var edges = EdgesOf(box);
            open = OpenIn(open, box, box.Style, IsCloned(box) ? edges : edges.WithoutLeft().WithoutRight(), open.Decorations);
            _open.Add(_asked[index], open);
        }

        _asked.Clear();

        return open;
    }

    /// <summary>Opens a box.</summary>
    /// <param name="outer">What it is in; null for the line.</param>
    /// <param name="box">The box; null for the line.</param>
    /// <param name="style">Its style.</param>
    /// <param name="edges">What is around it.</param>
    /// <param name="decorations">The lines drawn along the text of what it is in.</param>
    /// <returns>The box.</returns>
    private OpenBox OpenIn(OpenBox? outer, InlineBox? box, ComputedStyle style, in InlineEdges edges, DecorationLevel? decorations)
    {
        var font = fonts.Of(style);
        var own = box is null ? [] : TextDecoration.Of(style, font);
        var (ascent, descent) = VerticalAlignment.HeightsOf(style, font);

        return new OpenBox(outer, box, style, font, edges, ascent, descent, own.Count == 0 ? decorations : new DecorationLevel(own, decorations) { Depth = (outer?.Depth ?? 0) + 1 }) { Moved = box is null ? default : ShiftOf(style) };
    }

    private DecorationLevel? DecorationsOf(DecoratedStyle? style)
    {
        List<DecorationLevel> levels = [];

        for (; style is not null; style = style.Outer)
        {
            levels.Add(new DecorationLevel(TextDecoration.Of(style.Style, fonts.Of(style.Style)), null));
        }

        var outer = default(DecorationLevel?);

        for (var index = levels.Count - 1; index >= 0; index--)
        {
            outer = levels[index] with { Outer = outer };
        }

        return outer;
    }

    /// <summary>Gives whether an inline box has its border and its padding on each line.</summary>
    /// <param name="box">The box.</param>
    /// <returns>Whether it has.</returns>
    public static bool IsCloned(InlineBox box) => box.Style.Border.BoxDecorationBreak == Keyword.Clone;

    /// <summary>Gives the width a box among the words takes, its margins in.</summary>
    /// <param name="item">It, by its place among the items.</param>
    /// <returns>The width, in CSS pixels.</returns>
    public abstract double WidthOf(int item);

    /// <summary>Gives how far from its place in the line an inline box is painted, with all that is in it (CSS 2.2, section 9.4.3).</summary>
    /// <param name="style">Its style.</param>
    /// <returns>How far to the right, and down: the line is as if it were not.</returns>
    public abstract (LayoutUnit Left, LayoutUnit Top) ShiftOf(ComputedStyle style);

    /// <summary>Has the glyphs made up to a character.</summary>
    /// <param name="place">Its place.</param>
    public void ShapeTo(int place) => text.ShapeTo(place, shaper, cancellationToken);

    /// <summary>Gives a part of a run as a line that starts or ends within it has it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="start">Where the part starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <returns>The part.</returns>
    public TextRun Cut(TextRun run, int start, int end) => shaper.Cut(text.Text, run, start, end);

    /// <summary>Gives how wide a tab is: as far as the next of the places that are all as far apart, from the start of the block (CSS Text 3, section 4.2).</summary>
    /// <param name="across">Where it starts.</param>
    /// <param name="style">Its style.</param>
    /// <returns>Its width, in CSS pixels.</returns>
    public double TabFrom(double across, ComputedStyle style)
    {
        var space = LineFonts.WidthOf(fonts.Write(" ", " ", Style, string.Empty));
        var size = style.Text.TabSize switch
        {
            LengthValue length => length.Pixels,
            NumberValue times => times.Number * space,
            _ => 0,
        };

        if (size <= 0)
        {
            return 0;
        }

        // One too near to be seen is passed over.
        var next = (Math.Floor(across / size) + 1) * size;

        return next - across < space / 2 ? next + size - across : next - across;
    }

    /// <summary>Gives the style of what is at a place, and its language.</summary>
    /// <param name="item">The item, by its place among the others: a text.</param>
    /// <returns>Them.</returns>
    public (ComputedStyle Style, string Language) TextAt(int item) => text.Content.Items[item] is InlineText { Style: var style, Source.Language: var language } ? (style, language) : (Style, string.Empty);
}
