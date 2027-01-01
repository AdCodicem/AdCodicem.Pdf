using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Makes a line of what is between its start and its end: what is on it is put side by side, then up and down (CSS 2.2, section 10.8), then given its boxes.</summary>
/// <param name="context">The text, and what is in it.</param>
internal sealed class LineBuilder(LaidOutLines context)
{
    /// <summary>What is on the line, each after the box it is in; the line itself first.</summary>
    private readonly List<LineNode> _nodes = [];

    private readonly List<InlineBox> _open = [];

    /// <summary>The lines drawn along all the text of the block.</summary>
    private readonly DecorationLevel? _around = DecorationsOf(context.Text.Content.Decorated, context.Fonts);

    /// <summary>The box what comes next is in, and where it is.</summary>
    private int _current;
    private double _across;

    /// <summary>The last run that an end of the line was in: several texts may share it.</summary>
    private (TextRun Whole, TextRun Part)? _cut;

    /// <summary>Makes a line.</summary>
    /// <param name="start">Where it starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="indent">Where its text starts, in CSS pixels.</param>
    /// <param name="ellipsis">What is written at its end, in place of what is not shown; empty for nothing.</param>
    /// <param name="next">Where the line after it starts, as the document has it.</param>
    /// <returns>The line, from the left of its text.</returns>
    public LineFragment Build(int start, LineEnd end, double indent, IReadOnlyList<TextRun> ellipsis, InlinePlace next)
    {
        var text = context.Text;
        text.StartAt(start);
        context.ShapeTo(Math.Max(end.Shown - 1, start));
        _nodes.Clear();
        (_current, _across, _cut) = (0, indent, null);
        Open(null, context.Style, default);
        var items = text.Content.Items;
        var item = text.ItemAt(start);
        Reopen(text.Around[item]);

        for (; item < items.Count; item++)
        {
            var at = text.Starts[item];

            // A box that ends where the line does ends on it.
            if (!end.IsLast && (at > end.Place || (at == end.Place && items[item] is not InlineEnd)))
            {
                break;
            }

            switch (items[item])
            {
                case InlineStart { Box: var box }:
                    var edges = context.EdgesOf(box);
                    Open(box, box.Style, LineContext.IsCloned(box) ? edges : WithoutRight(edges));
                    break;

                case InlineEnd { Box: var box }:
                    Close(context.EdgesOf(box));
                    break;

                case InlineAtomic { Box: var box } when at < end.Shown:
                    var atomic = context.AtomicAt(item);
                    Add(new AtomicNode(_current, atomic, box.Style), atomic.Width);
                    break;

                case InlineAtomic:
                    break;

                case InlineText { Source: var source, Style: var style }:
                    AddText(Math.Max(at, start), Math.Min(text.EndOf(item), end.Shown), start, end.Shown, style, source);

                    if (end.Kind == LineBreakKind.Hyphen && text.EndOf(item) >= end.Place)
                    {
                        Add(context.Fonts.HyphenOf(style, source.Language), source);
                    }

                    break;
            }
        }

        CloseAll();

        if (ellipsis.Count > 0)
        {
            Add(ellipsis, SourceAt(Math.Min(item, items.Count - 1)));
        }

        _nodes[0].Right = _across;

        return Finish(indent, next);
    }

    private static InlineEdges WithoutLeft(in InlineEdges edges) => new(edges.Border with { Left = LayoutUnit.Zero }, edges.Padding with { Left = LayoutUnit.Zero }, LayoutUnit.Zero, edges.MarginRight);

    private static InlineEdges WithoutRight(in InlineEdges edges) => new(edges.Border with { Right = LayoutUnit.Zero }, edges.Padding with { Right = LayoutUnit.Zero }, edges.MarginLeft, LayoutUnit.Zero);

    private static DecorationLevel? DecorationsOf(DecoratedStyle? style, LineFonts fonts)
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

    /// <summary>Gives what the item at a place is of.</summary>
    private BoxSource SourceAt(int item) => context.Text.Content.Items[item] switch
    {
        InlineStart { Box.Source: var source } => source,
        InlineEnd { Box.Source: var source } => source,
        InlineText { Source: var source } => source,
        InlineAtomic { Box.Source: var source } => source,
    };

    /// <summary>Opens the boxes that go on from the line before, the outermost first.</summary>
    private void Reopen(InlineLevel? level)
    {
        _open.Clear();

        for (; level is not null; level = level.Outer)
        {
            _open.Add(level.Box);
        }

        for (var index = _open.Count - 1; index >= 0; index--)
        {
            var box = _open[index];
            var edges = context.EdgesOf(box);
            Open(box, box.Style, LineContext.IsCloned(box) ? edges : WithoutRight(WithoutLeft(edges)));
        }
    }

    private void Open(InlineBox? box, ComputedStyle style, in InlineEdges edges)
    {
        var outer = box is null ? _around : ((BoxNode)_nodes[_current]).Decorations;
        var font = context.Fonts.Of(style);
        var own = box is null ? [] : TextDecoration.Of(style, font);
        var node = new BoxNode(_current, box, style, font, edges, own.Count == 0 ? outer : new DecorationLevel(own, outer)) { Left = _across + edges.MarginLeft.Pixels };
        (node.Ascent, node.Descent) = HeightsOf(style, font);
        _current = _nodes.Count;
        _nodes.Add(node);
        _across += edges.Before;
    }

    /// <summary>Ends the innermost box open.</summary>
    /// <param name="edges">What is around it where it ends here.</param>
    private void Close(in InlineEdges edges)
    {
        var node = (BoxNode)_nodes[_current];
        node.Edges = node.Edges with
        {
            Border = node.Edges.Border with { Right = edges.Border.Right },
            Padding = node.Edges.Padding with { Right = edges.Padding.Right },
            MarginRight = edges.MarginRight,
        };
        Leave(node);
    }

    private void CloseAll()
    {
        while (_current != 0)
        {
            Leave((BoxNode)_nodes[_current]);
        }
    }

    private void Leave(BoxNode node)
    {
        _across += node.Edges.After;
        node.Right = _across - node.Edges.MarginRight.Pixels;
        _current = node.Parent;
    }

    private void Add(LineNode node, double width)
    {
        (node.Left, node.Right) = (_across, _across + width);
        _nodes.Add(node);
        _across += width;
    }

    private void Add(IReadOnlyList<TextRun> runs, BoxSource source)
    {
        for (var index = 0; index < runs.Count; index++)
        {
            Add(new TextNode(_current, runs[index], source), runs[index].Width);
        }
    }

    /// <summary>Adds a part of a text.</summary>
    /// <param name="from">Where it starts.</param>
    /// <param name="to">Where it ends.</param>
    /// <param name="start">Where the line starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="style">The style of the text.</param>
    /// <param name="source">What it is of.</param>
    private void AddText(int from, int to, int start, int end, ComputedStyle style, BoxSource source)
    {
        var text = context.Text;

        while (from < to)
        {
            var index = text.RunAt(from);

            if (index == text.Runs.Count || text.Runs[index].Start > from)
            {
                if (text.Text[from] == '\t')
                {
                    AddTab(from, style, source);
                }

                from++;
                continue;
            }

            var run = CutOf(text.Runs[index], start, end);

            // What one glyph draws is of the text it starts in, whole.
            var (first, last) = (run.Start + run.Shaped.NextCluster(from - run.Start), run.Start + run.Shaped.NextCluster(Math.Min(to, run.End) - run.Start));

            if (last > first)
            {
                var part = first == run.Start && last == run.End ? run : run with { Start = first, Length = last - first, Shaped = run.Shaped.Slice(first - run.Start, last - first) };
                Add(new TextNode(_current, part, source), part.Width);
            }

            from = run.End;
        }
    }

    private void AddTab(int place, ComputedStyle style, BoxSource source)
    {
        var width = context.TabFrom(_across, style);

        if (context.Fonts.Write(" ", " ", style, string.Empty) is [var space, ..])
        {
            Add(new TextNode(_current, space with { Start = place }, source), width);
        }
    }

    private TextRun CutOf(TextRun run, int start, int end)
    {
        if (run.Start >= start && run.End <= end)
        {
            return run;
        }

        if (_cut is not { } cut || !ReferenceEquals(cut.Whole, run))
        {
            _cut = cut = (run, context.Cut(run, Math.Max(run.Start, start), Math.Min(run.End, end)));
        }

        return cut.Part;
    }

    /// <summary>Gives how far up and down a text of a style goes: what its line height adds to its font is shared between above and below.</summary>
    private static (double Ascent, double Descent) HeightsOf(ComputedStyle style, LineFont font)
    {
        var height = LineFonts.LineHeightOf(style, font);

        // Browsers have the half above whole.
        var ascent = font.Ascent + Math.Floor((height - font.Ascent - font.Descent) / 2);

        return (ascent, height - ascent);
    }

    /// <summary>Puts what is on the line up and down, and makes its boxes.</summary>
    private LineFragment Finish(double indent, InlinePlace next)
    {
        var line = (BoxNode)_nodes[0];

        for (var index = _nodes.Count - 1; index > 0; index--)
        {
            Align(_nodes[index], (BoxNode)_nodes[_nodes[index].Parent]);
        }

        AlignWithLine(line);

        var children = new List<PlacedFragment>?[_nodes.Count];

        for (var index = 1; index < _nodes.Count; index++)
        {
            var node = _nodes[index];
            node.Shift = IsWithLine(node) ? ShiftWithLine(node, line) : node.Shift + _nodes[node.Parent].Shift;

            if (node is BoxNode { Decorations: { } decorations } box && !ReferenceEquals(decorations, ((BoxNode)_nodes[node.Parent]).Decorations))
            {
                decorations.Baseline = box.Shift;
            }
        }

        for (var index = _nodes.Count - 1; index > 0; index--)
        {
            var parent = (BoxNode)_nodes[_nodes[index].Parent];
            (children[_nodes[index].Parent] ??= []).Add(Place(_nodes[index], parent, children[index], line, indent));
        }

        return new LineFragment(Wide(indent, line.Right), LayoutUnit.Of(line.Ascent + line.Descent), InOrder(children[0]), LayoutUnit.Of(line.Ascent), next);
    }

    private static List<PlacedFragment> InOrder(List<PlacedFragment>? reversed)
    {
        reversed?.Reverse();

        return reversed ?? [];
    }

    private static LayoutUnit Wide(double left, double right) => LayoutUnit.Of(right) - LayoutUnit.Of(left);

    /// <summary>Gives the style that says where something stands.</summary>
    private static ComputedStyle? StyleOf(LineNode node) => node switch
    {
        BoxNode box => box.Style,
        AtomicNode atomic => atomic.Style,
        TextNode => null,
    };

    private static bool IsWithLine(LineNode node) => StyleOf(node)?.Box.VerticalAlign is KeywordValue { Keyword: Keyword.Top or Keyword.Bottom };

    private static (double Ascent, double Descent) ReachOf(LineNode node, BoxNode parent) => node switch
    {
        BoxNode box => (box.Ascent, box.Descent),
        AtomicNode atomic => (atomic.Atomic.Ascent, atomic.Atomic.Descent),

        // A text in another font than that of its style has the line as high as both, where the style leaves that to the font.
        TextNode { Run: var run } when run.Shaped.Run.Face != parent.Font.Face && parent.Style.Font.LineHeight is KeywordValue => HeightsOf(parent.Style, LineFont.Of(run.Shaped.Run.Face, parent.Font.Size)),
        TextNode => (parent.Ascent, parent.Descent),
    };

    /// <summary>Puts something where its style says from the letters around it, which then go as far up and down as it does.</summary>
    private void Align(LineNode node, BoxNode parent)
    {
        if (IsWithLine(node))
        {
            return;
        }

        var (ascent, descent) = ReachOf(node, parent);

        if (StyleOf(node) is { } style)
        {
            var (font, size) = (parent.Font, parent.Style.Font.FontSize);

            // A box is put by its height with all that is in it, as browsers have it.
            node.Shift = style.Box.VerticalAlign switch
            {
                KeywordValue { Keyword: Keyword.Sub } => (size / 5) + 1,
                KeywordValue { Keyword: Keyword.Super } => -(size / 3) - 1,
                KeywordValue { Keyword: Keyword.Middle } => ((ascent - descent) / 2) - (font.XHeight / 2),
                KeywordValue { Keyword: Keyword.TextTop } => ascent - font.Ascent,
                KeywordValue { Keyword: Keyword.TextBottom } => font.Descent - descent,
                LengthValue length => -length.Pixels,
                PercentageValue share => -share.Percent * HeightOf(node, style) / 100,
                MathValue math => -math.PixelsOf(HeightOf(node, style)),
                _ => 0,
            };
        }

        (parent.Ascent, parent.Descent) = (Math.Max(parent.Ascent, ascent - node.Shift), Math.Max(parent.Descent, descent + node.Shift));
    }

    /// <summary>Gives the line height of something: what a share of it is of.</summary>
    private double HeightOf(LineNode node, ComputedStyle style) => LineFonts.LineHeightOf(style, node is BoxNode { Font: var font } ? font : context.Fonts.Of(style));

    /// <summary>
    /// Puts what is at the top or the bottom of the line there, with all that is aligned with it. Where the rest of the line is not as high, it grows away from the side the highest of those is at, as
    /// browsers have it: CSS 2.2 leaves it open (section 10.8.1).
    /// </summary>
    private void AlignWithLine(BoxNode line)
    {
        var (top, bottom) = (0d, 0d);

        for (var index = 1; index < _nodes.Count; index++)
        {
            if (IsWithLine(_nodes[index]))
            {
                var (ascent, descent) = ReachOf(_nodes[index], line);
                (top, bottom) = IsAtTop(_nodes[index]) ? (Math.Max(top, ascent + descent), bottom) : (top, Math.Max(bottom, ascent + descent));
            }
        }

        if (top >= bottom)
        {
            line.Descent = Math.Max(line.Descent, top - line.Ascent);
        }
        else
        {
            line.Ascent = Math.Max(line.Ascent, bottom - line.Descent);
        }
    }

    private static bool IsAtTop(LineNode node) => StyleOf(node)!.Box.VerticalAlign is KeywordValue { Keyword: Keyword.Top };

    private static double ShiftWithLine(LineNode node, BoxNode line)
    {
        var (ascent, descent) = ReachOf(node, line);

        return IsAtTop(node) ? ascent - line.Ascent : line.Descent - descent;
    }

    /// <summary>Gives the fragment of something that is on the line, which the line itself is not.</summary>
    private static PlacedFragment Place(LineNode node, BoxNode parent, List<PlacedFragment>? children, BoxNode line, double indent)
    {
        // Each is where it is on the line, to the nearest the layout counts: what is lost of each does not add up.
        var (left, top) = parent == line ? (LayoutUnit.Of(indent), LayoutUnit.Zero) : (LayoutUnit.Of(parent.Left), TopOf(parent, line));
        var baseline = line.Ascent + node.Shift;

        return node switch
        {
            BoxNode { Font: var font, Edges: var edges } inline => new PlacedFragment(
                LayoutUnit.Of(inline.Left) - left,
                TopOf(inline, line) - top,
                new InlineBoxFragment(
                    inline.Box!,
                    Wide(inline.Left, inline.Right),
                    LayoutUnit.Of(font.Ascent + font.Descent) + edges.Border.Down + edges.Padding.Down,
                    edges.Border,
                    edges.Padding,
                    InOrder(children))),
            AtomicNode { Atomic: var atomic } => atomic.Fragment with
            {
                Left = atomic.Fragment.Left + LayoutUnit.Of(node.Left) - left,
                Top = atomic.Fragment.Top + LayoutUnit.Of(baseline - atomic.Ascent) - top,
            },
            TextNode text => PlaceText(text, LineFont.Of(text.Run.Shaped.Run.Face, parent.Font.Size)),
        };

        // It is as high as its font, and as the one its letters are in where that is another.
        PlacedFragment PlaceText(TextNode text, LineFont face)
        {
            var (ascent, descent) = (Math.Max(parent.Font.Ascent, face.Ascent), Math.Max(parent.Font.Descent, face.Descent));

            return new PlacedFragment(
                LayoutUnit.Of(text.Left) - left,
                LayoutUnit.Of(baseline - ascent) - top,
                new TextFragment(text.Run, parent.Style, text.Source, Wide(text.Left, text.Right), LayoutUnit.Of(ascent + descent), LayoutUnit.Of(ascent), parent.Decorations, text.Shift));
        }
    }

    /// <summary>Gives where the border of an inline box is, from the top of the line.</summary>
    private static LayoutUnit TopOf(BoxNode node, BoxNode line) => LayoutUnit.Of(line.Ascent + node.Shift - node.Font.Ascent) - node.Edges.Border.Top - node.Edges.Padding.Top;
}
