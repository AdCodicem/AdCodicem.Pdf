using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Makes a line of what is between its start and its end: what is on it is put side by side, then up and down (CSS 2.2, section 10.8), then given its boxes.</summary>
/// <param name="context">The text, and what is in it.</param>
internal sealed class LineBuilder(LaidOutLines context) : IDisposable
{
    /// <summary>What is on the line, each after the box it is in; the line itself first.</summary>
    private readonly List<LineNode> _nodes = [];

    private readonly List<InlineBox> _opened = [];
    private readonly OpenLevels _levels = new();
    private readonly LineTurner? _turner = context.Text.IsTurned ? new LineTurner(context) : null;
    private readonly LineJustifier _justifier = new(context.Text);

    /// <summary>The box what comes next is in, and where it is.</summary>
    private int _current;
    private double _across;

    /// <summary>Where the boxes that go over the whole of the line start and end.</summary>
    private (double Left, double Right) _wholeAcross;

    /// <summary>The level of the paragraph, and where the white space at the end of the line starts, which has it too.</summary>
    private byte _level;
    private int _textEnd;

    /// <summary>Where the line may be spread from: after its last tab.</summary>
    private int _spreadFrom;

    /// <summary>The last run that an end of the line was in: several texts may share it.</summary>
    private (TextRun Whole, TextRun Part)? _cut;

    private readonly List<AsideNode> _asides = [];

    /// <summary>Gets the boxes of the last line made that are out of the flow and no floats, where they would be were they in it.</summary>
    public IReadOnlyList<AsideNode> Asides => _asides;

    /// <summary>Makes a line.</summary>
    /// <param name="from">Where it starts, and the first item on it.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="past">The first item after it.</param>
    /// <param name="indent">Where its text starts, in CSS pixels.</param>
    /// <param name="ellipsis">What is written at its end, in place of what is not shown; empty for nothing.</param>
    /// <param name="room">How far what is shown goes from the start of the line, the indent in, where the line is not shortened yet for what is written at its end; null otherwise.</param>
    /// <param name="fill">How far the line goes from the left where it is justified, the indent in; null where it is not.</param>
    /// <param name="next">Where the line after it starts, as the document has it.</param>
    /// <returns>The line, from the left of its text.</returns>
    public LineFragment Build((int Place, int Item) from, LineEnd end, int past, double indent, IReadOnlyList<TextRun> ellipsis, double? room, double? fill, InlinePlace next)
    {
        var (text, (start, item)) = (context.Text, from);
        _level = text.IsRightToLeftAt(start) ? (byte)1 : (byte)0;
        var shown = text.Text.AsSpan(start, end.Shown - start);
        _textEnd = start + BidiLine.EndOfText(shown);
        _spreadFrom = start + shown.LastIndexOf('\t') + 1;
        text.StartAt(start);
        context.ShapeTo(Math.Max(end.Shown - 1, start));
        _nodes.Clear();
        _asides.Clear();
        (_current, _across, _cut) = (0, indent, null);
        Open(context.Line, indent);
        var items = text.Content.Items;
        var whole = WholeOf(item, past);

        if (whole is not null)
        {
            Open(context.OpenOf(whole), indent);
        }

        var root = _current;
        Reopen(text.Around[item], whole);

        for (; item < past; item++)
        {
            var at = text.Starts[item];

            switch (items[item])
            {
                case InlineStart { Box: var box }:
                    var edges = context.EdgesOf(box);
                    _turner?.Separate(_nodes.Count, text.BoundAt(item));
                    Open(box, box.Style, LineContext.IsCloned(box) ? edges : box.Style.IsRightToLeft ? edges.WithoutLeft() : edges.WithoutRight());
                    break;

                case InlineEnd { Box: var box }:
                    Close(context.EdgesOf(box));
                    _turner?.Separate(_nodes.Count, text.BoundAt(item));
                    break;

                case InlineAtomic { Box: var box } when at < end.Shown:
                    var atomic = context.AtomicAt(item);
                    Add(new AtomicNode(_current, atomic, box.Style, at) { Level = text.LevelAt(at) }, atomic.Width);
                    break;

                case InlineAside { Box.Placing: not BoxPlacing.Float }:
                    var aside = new AsideNode(_current, item) { Level = at > start && at < _textEnd ? text.LevelAt(at - 1) : _level };
                    _asides.Add(aside);
                    Add(aside, 0);
                    break;

                case InlineAtomic or InlineAside or InlineClear:
                    break;

                case InlineText { Source: var source, Style: var style }:
                    AddText(Math.Max(at, start), Math.Min(text.EndOf(item), end.Shown), start, end.Shown, style, source);

                    if (end.Kind == LineBreakKind.Hyphen && text.EndOf(item) >= end.Place)
                    {
                        var level = text.LevelAt(end.Place - 1);
                        Add(context.Fonts.HyphenOf(style, source.Language, (level & 1) != 0), source, level);
                    }

                    break;
            }
        }

        while (_current != root)
        {
            Leave((BoxNode)_nodes[_current]);
        }

        // What is written at the end of the line is in none of its boxes.
        _across += whole is null ? 0 : context.OpenOf(whole).End;
        (_current, _wholeAcross) = (0, (indent, _across));

        if (ellipsis.Count > 0)
        {
            Add(ellipsis, SourceAt(Math.Min(item, items.Count - 1)), _level);
        }

        _nodes[0].Right = _across;

        return Finish(indent, room, ellipsis.Count, fill, next);
    }

    /// <inheritdoc/>
    public void Dispose() => _turner?.Dispose();

    /// <summary>Gives the innermost box that goes over the whole of the line: it is open where the line starts, and not ended on it. Null for none.</summary>
    private InlineLevel? WholeOf(int item, int past)
    {
        var (items, around) = (context.Text.Content.Items, context.Text.Around);
        var level = around[item];

        for (; level is not null && item < past; item++)
        {
            if (items[item] is InlineEnd && ReferenceEquals(around[item], level))
            {
                level = level.Outer;
            }
        }

        return level;
    }

    /// <summary>Gives what the item at a place is of.</summary>
    private BoxSource SourceAt(int item) => context.Text.Content.Items[item] switch
    {
        InlineStart { Box.Source: var source } => source,
        InlineEnd { Box.Source: var source } => source,
        InlineText { Source: var source } => source,
        InlineAtomic { Box.Source: var source } => source,
        InlineAside { Box.Source: var source } => source,

        // The one before it is the line break that asks for it.
        InlineClear => SourceAt(item - 1),
    };

    /// <summary>Opens the boxes that go on from the line before and end on this one, the outermost first.</summary>
    private void Reopen(InlineLevel? level, InlineLevel? whole)
    {
        _opened.Clear();

        for (; !ReferenceEquals(level, whole); level = level!.Outer)
        {
            _opened.Add(level!.Box);
        }

        for (var index = _opened.Count - 1; index >= 0; index--)
        {
            var box = _opened[index];
            var edges = context.EdgesOf(box);
            Open(box, box.Style, LineContext.IsCloned(box) ? edges : edges.WithoutLeft().WithoutRight());
        }
    }

    /// <summary>Opens the line, or the innermost box that goes over the whole of it.</summary>
    private void Open(OpenBox open, double indent)
    {
        _current = _nodes.Count;
        _nodes.Add(new BoxNode(0, open.Box, open.Style, open.Font, open.Edges, open.Decorations)
        {
            Left = indent + open.Left - open.Edges.Left + open.Edges.MarginLeft.Pixels,
            Ascent = open.Ascent,
            Descent = open.Descent,
            Open = open,
        });
        _across = indent + open.Start;
    }

    private void Open(InlineBox box, ComputedStyle style, in InlineEdges edges)
    {
        var outer = ((BoxNode)_nodes[_current]).Decorations;
        var font = context.Fonts.Of(style);
        var own = TextDecoration.Of(style, font);
        var node = new BoxNode(_current, box, style, font, edges, own.Count == 0 ? outer : new DecorationLevel(own, outer)) { Left = _across + edges.MarginLeft.Pixels };
        (node.Ascent, node.Descent) = VerticalAlignment.HeightsOf(style, font);
        _current = _nodes.Count;
        _nodes.Add(node);
        _across += edges.StartOf(style.IsRightToLeft);
    }

    /// <summary>Ends the innermost box open.</summary>
    /// <param name="edges">What is around it where it ends here.</param>
    private void Close(in InlineEdges edges)
    {
        var node = (BoxNode)_nodes[_current];
        node.Edges = node.Style.IsRightToLeft ? node.Edges.WithLeftOf(edges) : node.Edges.WithRightOf(edges);
        Leave(node);
    }

    private void Leave(BoxNode node)
    {
        _across += node.Edges.EndOf(node.Style.IsRightToLeft);
        node.Right = _across - node.Edges.MarginRight.Pixels;
        _current = node.Parent;
    }

    private void Add(LineNode node, double width)
    {
        (node.Left, node.Right) = (_across, _across + width);
        _nodes.Add(node);
        _across += width;
    }

    /// <summary>Adds a text that the lines write, which is not parted by the order of what is beside it.</summary>
    private void Add(IReadOnlyList<TextRun> runs, BoxSource source, byte level)
    {
        for (var index = 0; index < runs.Count; index++)
        {
            var run = runs[(level & 1) == 0 ? index : runs.Count - 1 - index];
            Add(new TextNode(_current, run, source) { Level = level }, run.Width);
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

            // The white space at the end is at the level of the paragraph, and on its own where that is another.
            if (first < _textEnd && _textEnd < last && run.Level != _level)
            {
                last = run.Start + run.Shaped.NextCluster(_textEnd - run.Start);
            }

            if (last > first)
            {
                var part = first == run.Start && last == run.End ? run : run with { Start = first, Length = last - first, Shaped = run.Shaped.Slice(first - run.Start, last - first) };
                Add(new TextNode(_current, part, source) { Level = first >= _textEnd ? _level : run.Level, IsOfText = true }, part.Width);
            }

            from = last;
        }
    }

    private void AddTab(int place, ComputedStyle style, BoxSource source)
    {
        var width = context.TabFrom(_across, style);

        if (context.Fonts.Write(" ", " ", style, string.Empty) is [var space, ..])
        {
            Add(new TextNode(_current, space with { Start = place }, source) { Level = _level }, width);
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

    /// <summary>Puts what is on the line up and down, and makes its boxes.</summary>
    private LineFragment Finish(double indent, double? room, int marks, double? fill, InlinePlace next)
    {
        var line = (BoxNode)_nodes[0];
        var whole = _nodes.Count > 1 && _nodes[1] is BoxNode { Open: { } open } ? open : null;

        for (var index = _nodes.Count - 1; index > 0; index--)
        {
            if (index == 1 && whole is not null)
            {
                var (ascent, descent) = _levels.Align(whole, ((BoxNode)_nodes[1]).Ascent, ((BoxNode)_nodes[1]).Descent);
                (line.Ascent, line.Descent) = (Math.Max(line.Ascent, ascent), Math.Max(line.Descent, descent));
            }
            else
            {
                Align(_nodes[index], (BoxNode)_nodes[_nodes[index].Parent]);
            }
        }

        AlignWithLine(line, whole);
        var heights = default(OpenHeights?);

        if (whole is not null)
        {
            _levels.Settle(whole.Depth, line.Ascent, line.Descent);
            _nodes[1].Shift = _levels[whole.Depth].Shift;
            heights = new OpenHeights(whole, ((BoxNode)_nodes[1]).Ascent, ((BoxNode)_nodes[1]).Descent, line.Ascent, line.Descent);
        }

        for (var index = whole is null ? 1 : 2; index < _nodes.Count; index++)
        {
            var node = _nodes[index];
            node.Shift = IsWithLine(node) ? ShiftWithLine(node, line) : node.Shift + _nodes[node.Parent].Shift;

            if (node is BoxNode { Decorations: { } decorations } box && !ReferenceEquals(decorations, ((BoxNode)_nodes[node.Parent]).Decorations))
            {
                decorations.Baseline = box.Shift;
            }
        }

        var around = whole is null ? 0 : 1;

        if (_turner is not null)
        {
            _turner.Turn(_nodes, indent, _level == 1, room, marks);

            // What is written at the end is before them all where the line ends on the left.
            around = whole is null ? 0 : _nodes.FindIndex(static node => node is BoxNode { Open: not null, Box: not null });
            _wholeAcross = around > 0 && _nodes[around] is BoxNode { Open: { } inner } box ? (box.Left + box.Edges.Left - box.Edges.MarginLeft.Pixels - inner.Left, box.Right - box.Edges.Right + box.Edges.MarginRight.Pixels + inner.Right) : default;
        }

        if (fill is { } far && far > line.Right)
        {
            var (left, right) = around > 0 ? (_nodes[around].Left, _nodes[around].Right) : default;
            _justifier.Spread(_nodes, _spreadFrom, _textEnd, far - line.Right);
            _wholeAcross = around > 0 ? (_wholeAcross.Left + _nodes[around].Left - left, _wholeAcross.Right + _nodes[around].Right - right) : _wholeAcross;
        }

        var children = new List<PlacedFragment>?[_nodes.Count];

        for (var index = _nodes.Count - 1; index > 0; index--)
        {
            if (_nodes[index] is AsideNode aside)
            {
                aside.Moved = MovedAround(aside);
            }
            else if (index != around)
            {
                var parent = (BoxNode)_nodes[_nodes[index].Parent];
                (children[_nodes[index].Parent] ??= []).Add(Place(_nodes[index], parent, children[index], line, indent, heights));
            }
        }

        var (width, height) = (Wide(indent, line.Right), LayoutUnit.Of(line.Ascent + line.Descent));
        var after = InOrder(children[0]);

        if (heights is null)
        {
            return new LineFragment(width, height, after, LayoutUnit.Of(line.Ascent), next);
        }

        var inside = InOrder(children[around]);

        return new LineFragment(width, height, new OpenFragments(heights, indent, _wholeAcross.Left, _wholeAcross.Right, inside, after), LayoutUnit.Of(line.Ascent), next, ReachOf(whole!.Depth, height, inside, after));
    }

    /// <summary>Gives how far up and down a line goes with all that is on it, those of the boxes over the whole of it that are not made in.</summary>
    private (LayoutUnit Top, LayoutUnit Bottom) ReachOf(int depth, LayoutUnit height, IReadOnlyList<PlacedFragment> inside, IReadOnlyList<PlacedFragment> after)
    {
        var (top, bottom) = Fragment.ReachOf(height, after);
        var moved = LayoutUnit.Zero;

        for (var index = depth; index > 0; index--)
        {
            moved += _levels[index].Box.Moved.Top;
        }

        for (; depth > 0; depth--)
        {
            ref readonly var level = ref _levels[depth];
            var reach = Fragment.ReachOf(level.Height, inside);
            (top, bottom, inside) = (LayoutUnit.Shorter(top, level.Top + moved + reach.Top), LayoutUnit.Longer(bottom, level.Top + moved + reach.Bottom), []);
            moved -= level.Box.Moved.Top;
        }

        return (top, bottom);
    }

    /// <summary>Gives how far from their place the boxes around something on the line are painted, all together.</summary>
    private (LayoutUnit Left, LayoutUnit Top) MovedAround(LineNode node)
    {
        var (left, top) = (LayoutUnit.Zero, LayoutUnit.Zero);

        for (var index = node.Parent; index > 0; index = _nodes[index].Parent)
        {
            var box = (BoxNode)_nodes[index];

            if (box.Open is { } open)
            {
                for (var outer = open; outer is not null; outer = outer.Outer)
                {
                    (left, top) = (left + outer.Moved.Left, top + outer.Moved.Top);
                }
            }
            else
            {
                var (right, down) = context.ShiftOf(box.Style);
                (left, top) = (left + right, top + down);
            }
        }

        return (left, top);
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
        TextNode or AsideNode => null,
    };

    private static bool IsWithLine(LineNode node) => StyleOf(node) is { } style && VerticalAlignment.IsWithLine(style);

    private static (double Ascent, double Descent) ReachOf(LineNode node, BoxNode parent) => node switch
    {
        BoxNode box => (box.Ascent, box.Descent),
        AtomicNode atomic => (atomic.Atomic.Ascent, atomic.Atomic.Descent),

        // A text in another font than that of its style has the line as high as both, where the style leaves that to the font.
        TextNode { Run: var run } when run.Shaped.Run.Face != parent.Font.Face && parent.Style.Font.LineHeight is KeywordValue => VerticalAlignment.HeightsOf(parent.Style, LineFont.Of(run.Shaped.Run.Face, parent.Font.Size)),
        TextNode or AsideNode => (parent.Ascent, parent.Descent),
    };

    /// <summary>Puts something where its style says from the letters around it, which then go as far up and down as it does.</summary>
    private void Align(LineNode node, BoxNode parent)
    {
        if (IsWithLine(node) || node is AsideNode)
        {
            return;
        }

        var (ascent, descent) = ReachOf(node, parent);

        if (StyleOf(node) is { } style)
        {
            var own = node is BoxNode { Font: var font } ? font : context.Fonts.Of(style);
            node.Shift = VerticalAlignment.ShiftOf(style, ascent, descent, own, parent.Style, parent.Font);
        }

        (parent.Ascent, parent.Descent) = (Math.Max(parent.Ascent, ascent - node.Shift), Math.Max(parent.Descent, descent + node.Shift));
    }

    /// <summary>
    /// Puts what is at the top or the bottom of the line there, with all that is aligned with it. Where the rest of the line is not as high, it grows away from the side the highest of those is at, as
    /// browsers have it: CSS 2.2 leaves it open (section 10.8.1).
    /// </summary>
    private void AlignWithLine(BoxNode line, OpenBox? whole)
    {
        var (top, bottom) = whole is null ? (0d, 0d) : _levels.WithLine;

        for (var index = whole is null ? 1 : 2; index < _nodes.Count; index++)
        {
            if (IsWithLine(_nodes[index]))
            {
                var (ascent, descent) = ReachOf(_nodes[index], line);
                (top, bottom) = VerticalAlignment.IsAtTop(StyleOf(_nodes[index])!) ? (Math.Max(top, ascent + descent), bottom) : (top, Math.Max(bottom, ascent + descent));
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

    private static double ShiftWithLine(LineNode node, BoxNode line)
    {
        var (ascent, descent) = ReachOf(node, line);

        return VerticalAlignment.IsAtTop(StyleOf(node)!) ? ascent - line.Ascent : line.Descent - descent;
    }

    /// <summary>Gives the fragment of something that is on the line, which the line itself is not.</summary>
    private PlacedFragment Place(LineNode node, BoxNode parent, List<PlacedFragment>? children, BoxNode line, double indent, OpenHeights? heights)
    {
        // Each is where it is on the line, to the nearest the layout counts: what is lost of each does not add up.
        var (left, top) = parent == line ? (LayoutUnit.Of(indent), LayoutUnit.Zero) : (LayoutUnit.Of(parent.Left), TopOf(parent, line));
        var baseline = line.Ascent + node.Shift;

        return node switch
        {
            BoxNode { Font: var font, Edges: var edges } inline => new PlacedFragment(
                LayoutUnit.Of(inline.Left) - left + context.ShiftOf(inline.Style).Left,
                TopOf(inline, line) - top + context.ShiftOf(inline.Style).Top,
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
            AsideNode => throw new System.Diagnostics.UnreachableException(),
        };

        // It is as high as its font, and as the one its letters are in where that is another.
        PlacedFragment PlaceText(TextNode text, LineFont face)
        {
            var (ascent, descent) = (Math.Max(parent.Font.Ascent, face.Ascent), Math.Max(parent.Font.Descent, face.Descent));

            return new PlacedFragment(
                LayoutUnit.Of(text.Left) - left,
                LayoutUnit.Of(baseline - ascent) - top,
                new TextFragment(text.Run, parent.Style, text.Source, Wide(text.Left, text.Right), LayoutUnit.Of(ascent + descent), LayoutUnit.Of(ascent), parent.Decorations, text.Shift, heights));
        }
    }

    /// <summary>Gives where the border of an inline box is, from the top of the line.</summary>
    private static LayoutUnit TopOf(BoxNode node, BoxNode line) => LayoutUnit.Of(line.Ascent + node.Shift - node.Font.Ascent) - node.Edges.Border.Top - node.Edges.Padding.Top;
}
