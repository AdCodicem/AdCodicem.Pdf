using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Makes the boxes of a document from its elements and their styles (CSS Display 3, section 2; CSS 2.2, section 9.2).</summary>
/// <remarks>
/// Its stack is its own, not the thread's. A node makes a few boxes at most: its own, those before and after what it holds, and a block of no element
/// around what is in lines beside each. That block is a level more, so boxes are at most twice as deep as elements, and one more. <see cref="PdfRenderLimits.MaxBoxDepth"/> is held where these are
/// read, and those too deep are side by side when they come here. What floats, what is positioned, tables, flexible boxes and grids are blocks for now.
/// </remarks>
/// <param name="styles">The styles.</param>
/// <param name="generated">The text of what no element holds.</param>
/// <param name="cancellationToken">Checked as the document is walked.</param>
internal sealed class BoxBuilder(IBoxStyles styles, GeneratedContent generated, CancellationToken cancellationToken)
{
    private readonly Stack<Level> _levels = [];

    /// <summary>What gathers lines, used again once the block it was for has ended.</summary>
    private readonly Stack<InlineContentBuilder> _spare = [];

    private readonly List<Box> _fixed = [];

    private Box? _root;

    /// <summary>
    /// Gets the boxes that stay at one place of each page (<c>position: fixed</c>), in the order of the document. They are in no flow: a page before the element
    /// shows them as one after it does (CSS 2.2, section 9.6.1), so they are known before any page is laid out.
    /// </summary>
    internal IReadOnlyList<Box> Fixed => _fixed;

    /// <summary>Makes the box of an element, and of all that is in it.</summary>
    /// <param name="root">The element, the root of a document.</param>
    /// <returns>The box, or null where the element is not displayed.</returns>
    internal Box? Build(IElement root)
    {
        _root = null;
        _fixed.Clear();
        Open(root);

        while (_levels.TryPeek(out var level))
        {
            // At each, for a stylesheet can have the style of one take long.
            cancellationToken.ThrowIfCancellationRequested();

            if (level.Next == level.Nodes.Length)
            {
                AddPart(level, CssPseudoElement.After);
                Close(_levels.Pop());
                generated.Leave(level.Outer?.Inside ?? 0);
                continue;
            }

            switch (level.Nodes[level.Next++])
            {
                case IText text:
                    level.Block.Lines.Add(text.Data, level.Style, level.Source);
                    break;
                case IElement element:
                    Open(element);
                    break;
            }
        }

        return _root;
    }

    private void Open(IElement element)
    {
        _levels.TryPeek(out var around);
        var source = new BoxSource(element, styles.LanguageOf(element));
        var style = styles.StyleOf(element, around?.Style);

        if (style.Box.Display == Keyword.None)
        {
            return;
        }

        // One with no box of its own changes no counter (CSS Lists 3, section 4.5).
        if (style.Box.Display != Keyword.Contents)
        {
            generated.Count(style, element, around?.Inside ?? 0);
        }

        if (around is not null && element.NamespaceUri == NamespaceNames.HtmlUri && element.LocalName is "br" or "wbr")
        {
            AddBreak(around.Block.Lines, style, source);
            return;
        }

        if (IsReplaced(element))
        {
            // One that is asked to have no box of its own has nothing else to show (CSS Display 3, section 2.5).
            if (style.Box.Display != Keyword.Contents)
            {
                Place(new ReplacedBox(style, source) { Placing = PlacingOf(style, around?.Block) }, around?.Block, isInLine: IsInLine(style.Box.Display), _fixed.Count);
            }

            return;
        }

        var isClipped = IsClipped(element, style, around);
        Level level = style.Box.Display switch
        {
            Keyword.Contents => new ContentsLevel(source, style, around!),
            Keyword.Inline => new InlineBoxLevel(source, style, around!),
            _ => new BlockLevel(source, style, KindOf(style, around?.Style, isClipped), isClipped, IsInLine(style.Box.Display), around, _spare.TryPop(out var lines) ? lines : new InlineContentBuilder())
            {
                FixedBefore = _fixed.Count,
                IsHeightKnown = BoxSizing.HasHeight(style, around?.Block.IsHeightKnown ?? true),
            },
        };

        if (level is InlineBoxLevel)
        {
            level.Block.Lines.Start(new InlineBox(style, source));
        }

        _levels.Push(level);

        if (level is BlockLevel block)
        {
            block.Marker = MarkerOf(style, source, CssPseudoElement.Marker, level.Inside, block.Lines);
        }

        AddPart(level, CssPseudoElement.Before);
    }

    private void Close(Level level)
    {
        switch (level)
        {
            case ContentsLevel:
                break;
            case InlineBoxLevel:
                level.Block.Lines.End();
                break;
            case BlockLevel block:
                var content = Finish(block);
                _spare.Push(block.Lines);
                Place(new BlockBox(block.Style, block.Source, block.Kind, content, block.IsClipped, block.Marker) { IsHeightGiven = BoxSizing.GivesHeight(block.Style, block.Outer?.Block.IsHeightKnown ?? true), Placing = PlacingOf(block.Style, block.Outer?.Block) }, block.Outer?.Block, block.IsInLine, block.FixedBefore);
                break;
        }
    }

    /// <summary>Gives how a box is placed: the root is in the flow of the page, and nothing floats in what has no flow (CSS Flexible Box Layout, section 3).</summary>
    private static BoxPlacing PlacingOf(ComputedStyle style, BlockLevel? around) =>
        around is null ? BoxPlacing.InFlow
        : style.Box.Position is KeywordValue { Keyword: Keyword.Absolute or Keyword.Fixed } ? BoxPlacing.Absolute
        : style.Box.Float is Keyword.Left or Keyword.Right or Keyword.InlineStart or Keyword.InlineEnd && !around.Style.HasBlockChildren ? BoxPlacing.Float
        : BoxPlacing.InFlow;

    /// <summary>Puts a box in the block it is in, in its lines or after what comes before. One that is fixed goes in none, and before those within it.</summary>
    private void Place(Box box, BlockLevel? around, bool isInLine, int fixedBefore)
    {
        if (around is null)
        {
            _root = box;
        }
        else if (box.Style.Box.Position is KeywordValue { Keyword: Keyword.Fixed })
        {
            _fixed.Insert(fixedBefore, box);
        }
        else if (box.Placing != BoxPlacing.InFlow)
        {
            around.Lines.AddAside(box);
        }
        else if (isInLine)
        {
            around.Lines.Add(box);
        }
        else
        {
            EndLines(around);
            around.Boxes.Add(box);
            around.HasFlow = true;
        }
    }

    /// <summary>Puts the lines before a block, or after the last, in a block of their own. Boxes out of the flow that no line is with are among the blocks.</summary>
    private void EndLines(BlockLevel block)
    {
        if (block.Lines.IsAside)
        {
            block.Boxes.AddRange(block.Lines.TakeAsides());
        }
        else if (!block.Lines.IsEmpty)
        {
            block.AnonymousStyle ??= styles.AnonymousIn(block.Style);
            block.Boxes.Add(new BlockBox(block.AnonymousStyle, block.Source, BlockKind.Anonymous, block.Lines.Finish(block.AnonymousStyle, block.Decorated, isFirst: !block.HasFlow)));
            block.HasFlow = true;
        }
    }

    private BlockContent Finish(BlockLevel block)
    {
        if (block.Boxes.Count == 0 && !block.Lines.IsAside)
        {
            return ContentOf(block.Lines, block.Style, block.Decorated);
        }

        EndLines(block);

        return new BlockChildren(block.Boxes);
    }

    private static BlockContent ContentOf(InlineContentBuilder lines, ComputedStyle style, DecoratedStyle? decorated) => lines.IsEmpty ? new BlockChildren([]) : lines.Finish(style, decorated, isFirst: true);

    private void AddPart(Level level, CssPseudoElement part)
    {
        var element = level.Source.Element;

        if (styles.StyleOf(element, part, level.Style) is not { } style || style.Box.Display == Keyword.None || !GeneratedContent.IsAsked(style))
        {
            return;
        }

        var source = level.Source with { Part = part };
        var language = (level.Outer ?? level).Source.Language;
        var lines = level.Block.Lines;
        var depth = level.Inside;

        if (style.Box.Display != Keyword.Contents)
        {
            generated.Count(style, element, depth);
        }

        switch (style.Box.Display)
        {
            case Keyword.Contents:
                generated.Write(style, source, language, depth, lines);
                break;

            case Keyword.Inline:
                lines.Start(new InlineBox(style, source));
                generated.Write(style, source, language, depth, lines);
                lines.End();
                break;

            default:
                var own = _spare.TryPop(out var spare) ? spare : new InlineContentBuilder();
                var marker = MarkerOf(style, source, part == CssPseudoElement.Before ? CssPseudoElement.BeforeMarker : CssPseudoElement.AfterMarker, depth + 1, own);

                // What the part says is said before what is in it, where the marker is.
                generated.Leave(depth);
                generated.Write(style, source, language, depth, own);
                var content = ContentOf(own, style, DecoratedStyle.In(style, level.Decorated));
                _spare.Push(own);
                var isClipped = Overflows(style);
                Place(new BlockBox(style, source, KindOf(style, level.Style, isClipped), content, isClipped, marker) { IsHeightGiven = BoxSizing.GivesHeight(style, level.Block.IsHeightKnown), Placing = PlacingOf(style, level.Block) }, level.Block, IsInLine(style.Box.Display), _fixed.Count);
                break;
        }
    }

    /// <summary>Makes the marker of a list item (CSS Lists 3, section 3): in its lines, before all that is there, or beside it.</summary>
    /// <param name="item">The style of the list item, or of a block that is none.</param>
    /// <param name="source">What the list item is of.</param>
    /// <param name="part">What part of its element the marker is.</param>
    /// <param name="depth">How many elements are around the marker, as counters have it.</param>
    /// <param name="lines">The lines of the list item, which has nothing yet.</param>
    /// <returns>The marker that is beside it; null where there is none there.</returns>
    private BlockBox? MarkerOf(ComputedStyle item, BoxSource source, CssPseudoElement part, int depth, InlineContentBuilder lines)
    {
        if (item.Box.Display != Keyword.ListItem)
        {
            return null;
        }

        var style = styles.StyleOf(source.Element, part, item) ?? styles.AnonymousIn(item);
        var isOwn = GeneratedContent.IsAsked(style);

        if (!isOwn && (style.Content.Content is KeywordValue { Keyword: Keyword.None } || item.List.ListStyleType is KeywordValue))
        {
            return null;
        }

        var language = source.Language;
        var isInside = item.List.ListStylePosition == Keyword.Inside;
        var own = isInside ? lines : _spare.TryPop(out var spare) ? spare : new InlineContentBuilder();
        source = source with { Part = part };
        generated.Count(style, source.Element, depth);

        if (isInside)
        {
            own.Start(new InlineBox(style, source));
        }

        if (isOwn)
        {
            generated.Write(style, source, language, depth, own);
        }
        else
        {
            generated.WriteMarker(item, style, source, depth, own);
        }

        if (isInside)
        {
            own.End();

            if (!isOwn)
            {
                // Where it ends with a space, that of the source between the start of the list item and what is in it is no other.
                own.JoinNextSpace();
            }

            return null;
        }

        var marker = own.IsEmpty ? null : new BlockBox(style, source, BlockKind.Root, own.Finish(style, decorated: null, isFirst: true));
        _spare.Push(own);

        return marker;
    }

    /// <summary>Adds a line break, or a place where a line may break, each a character as the HTML Standard has them (15.3.4, Phrasing content).</summary>
    private static void AddBreak(InlineContentBuilder lines, ComputedStyle style, BoxSource source)
    {
        if (source.Element.LocalName == "br")
        {
            lines.Break(style, source);
        }
        else
        {
            lines.Add("\u200B", style, source);
        }
    }

    private static bool IsReplaced(IElement element) => element.NamespaceUri == NamespaceNames.SvgUri || (element.NamespaceUri == NamespaceNames.HtmlUri && element.LocalName is "img" or "video");

    private static bool IsInLine(Keyword display) => display is Keyword.Inline or Keyword.InlineBlock or Keyword.InlineTable or Keyword.InlineFlex or Keyword.InlineGrid;

    /// <summary>
    /// Gives whether what goes out of a box is cut. How the root overflows is how the page does, and where the root says nothing of it, how <c>body</c> does (CSS
    /// Overflow 3, section 3.3): neither is cut.
    /// </summary>
    private static bool IsClipped(IElement element, ComputedStyle style, Level? around) =>
        Overflows(style) && !(around is null || (around is BlockLevel { Outer: null } && element.LocalName == "body" && !Overflows(around.Style)));

    private static bool Overflows(ComputedStyle style) => style.Box.OverflowX != Keyword.Visible || style.Box.OverflowY != Keyword.Visible;

    /// <summary>Gives what a block is to what is around it (CSS Display 3, section 2.1; CSS 2.2, section 9.4.1). What is clipped is a part of the flow, and what scrolls is not (CSS Overflow 3, section 3.1).</summary>
    private static BlockKind KindOf(ComputedStyle style, ComputedStyle? around, bool isClipped) =>
        around is null
            || around.HasBlockChildren
            || style.Box.Display is not (Keyword.Block or Keyword.ListItem or Keyword.RunIn)
            || (isClipped && style.Box.OverflowX is not (Keyword.Visible or Keyword.Clip))
            || style.Box.Float != Keyword.None
            || style.Box.Position is KeywordValue { Keyword: Keyword.Absolute or Keyword.Fixed }
            || style.Page.ColumnCount is not KeywordValue
            || style.Page.ColumnWidth is not KeywordValue
        ? BlockKind.Root
        : BlockKind.Flow;

    /// <summary>An element under way.</summary>
    /// <param name="source">The element.</param>
    /// <param name="style">Its style.</param>
    /// <param name="outer">The element it is in; null for the root.</param>
    private closed class Level(BoxSource source, ComputedStyle style, Level? outer)
    {
        public BoxSource Source { get; } = source;

        public ComputedStyle Style { get; } = style;

        public Level? Outer { get; } = outer;

        public INodeList Nodes { get; } = source.Element.ChildNodes;

        /// <summary>
        /// Gets how many elements are around what is in it, for the counters made there. One with no box is as if it were not there, and its nodes side by side with
        /// those around: the specification counts it, browsers and their tests do not.
        /// </summary>
        public int Inside { get; } = (outer?.Inside ?? 0) + (style.Box.Display == Keyword.Contents ? 0 : 1);

        /// <summary>Gets the styles whose lines are drawn along the text in it, its own first; null for none. What is out of the flow, or in a line as a character is, has none of those around it.</summary>
        public DecoratedStyle? Decorated { get; } = DecoratedStyle.In(style, outer?.Decorated);

        /// <summary>Gets or sets the place of the node that comes next.</summary>
        public int Next { get; set; }

        /// <summary>Gets the block it is, or the one it is in.</summary>
        public abstract BlockLevel Block { get; }
    }

    /// <summary>One with no box, whose nodes are as if it were not there.</summary>
    private sealed class ContentsLevel(BoxSource source, ComputedStyle style, Level outer) : Level(source, style, outer)
    {
        public override BlockLevel Block { get; } = outer.Block;
    }

    private sealed class InlineBoxLevel(BoxSource source, ComputedStyle style, Level outer) : Level(source, style, outer)
    {
        public override BlockLevel Block { get; } = outer.Block;
    }

    private sealed class BlockLevel(BoxSource source, ComputedStyle style, BlockKind kind, bool isClipped, bool isInLine, Level? outer, InlineContentBuilder lines) : Level(source, style, outer)
    {
        public override BlockLevel Block => this;

        public BlockKind Kind { get; } = kind;

        public bool IsClipped { get; } = isClipped;

        /// <summary>Gets whether it has a height that shares of it, in what it holds, are of.</summary>
        public bool IsHeightKnown { get; init; }

        /// <summary>Gets whether it is in a line of the block around it.</summary>
        public bool IsInLine { get; } = isInLine;

        /// <summary>Gets how many fixed boxes come before it in the document.</summary>
        public int FixedBefore { get; init; }

        /// <summary>Gets what gathers the lines under way.</summary>
        public InlineContentBuilder Lines { get; } = lines;

        public List<Box> Boxes { get; } = [];

        /// <summary>Gets or sets whether one of them is in the flow.</summary>
        public bool HasFlow { get; set; }

        /// <summary>Gets or sets the marker beside it, where it is a list item that has one there.</summary>
        public BlockBox? Marker { get; set; }

        public ComputedStyle? AnonymousStyle { get; set; }
    }
}
