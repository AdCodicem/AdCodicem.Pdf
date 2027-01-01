using AdCodicem.Pdf.Html.Css;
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
    /// <summary>The nodes walked between two checks of the token.</summary>
    private const int NodesPerCheck = 4096;

    private readonly Stack<Level> _levels = [];

    /// <summary>What gathers lines, used again once the block it was for has ended.</summary>
    private readonly Stack<InlineContentBuilder> _spare = [];

    private Box? _root;
    private int _walked;

    /// <summary>Makes the box of an element, and of all that is in it.</summary>
    /// <param name="root">The element, the root of a document.</param>
    /// <returns>The box, or null where the element is not displayed.</returns>
    internal Box? Build(IElement root)
    {
        _root = null;
        Open(root);

        while (_levels.TryPeek(out var level))
        {
            if (++_walked % NodesPerCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (level.Next == level.Nodes.Length)
            {
                AddPart(level, CssPseudoElement.After);
                Close(_levels.Pop());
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
                Place(new ReplacedBox(style, source), around?.Block, isInLine: IsInLine(style.Box.Display));
            }

            return;
        }

        var isClipped = IsClipped(element, style, around);
        Level level = style.Box.Display switch
        {
            Keyword.Contents => new ContentsLevel(source, style, around!.Block),
            Keyword.Inline => new InlineBoxLevel(source, style, around!.Block),
            _ => new BlockLevel(source, style, KindOf(style, around?.Style, isClipped), isClipped, IsInLine(style.Box.Display), around?.Block, _spare.TryPop(out var lines) ? lines : new InlineContentBuilder()),
        };

        if (level is InlineBoxLevel)
        {
            level.Block.Lines.Start(new InlineBox(style, source));
        }

        _levels.Push(level);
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
                Place(new BlockBox(block.Style, block.Source, block.Kind, content, block.IsClipped), block.Around, block.IsInLine);
                break;
        }
    }

    /// <summary>Puts a box in the block it is in, in its lines or after what comes before.</summary>
    private void Place(Box box, BlockLevel? around, bool isInLine)
    {
        if (around is null)
        {
            _root = box;
        }
        else if (isInLine)
        {
            around.Lines.Add(box);
        }
        else
        {
            EndLines(around);
            around.Boxes.Add(box);
        }
    }

    /// <summary>Puts the lines before a block, or after the last, in a block of their own.</summary>
    private void EndLines(BlockLevel block)
    {
        if (!block.Lines.IsEmpty)
        {
            block.AnonymousStyle ??= styles.AnonymousIn(block.Style);
            block.Boxes.Add(new BlockBox(block.AnonymousStyle, block.Source, BlockKind.Anonymous, block.Lines.Finish(block.AnonymousStyle)));
        }
    }

    private BlockContent Finish(BlockLevel block)
    {
        if (block.Boxes.Count == 0)
        {
            return ContentOf(block.Lines, block.Style);
        }

        EndLines(block);

        return new BlockChildren(block.Boxes);
    }

    private static BlockContent ContentOf(InlineContentBuilder lines, ComputedStyle style) => lines.IsEmpty ? new BlockChildren([]) : lines.Finish(style);

    private void AddPart(Level level, CssPseudoElement part)
    {
        var element = level.Source.Element;

        if (styles.StyleOf(element, part, level.Style) is not { } style || style.Box.Display == Keyword.None || generated.TextOf(style, element) is not { } text)
        {
            return;
        }

        var source = level.Source with { Part = part };
        var lines = level.Block.Lines;

        switch (style.Box.Display)
        {
            case Keyword.Contents:
                lines.Add(text, style, source);
                break;

            case Keyword.Inline:
                lines.Start(new InlineBox(style, source));
                lines.Add(text, style, source);
                lines.End();
                break;

            default:
                var own = _spare.TryPop(out var spare) ? spare : new InlineContentBuilder();
                own.Add(text, style, source);
                var content = ContentOf(own, style);
                _spare.Push(own);
                var isClipped = Overflows(style);
                Place(new BlockBox(style, source, KindOf(style, level.Style, isClipped), content, isClipped), level.Block, IsInLine(style.Box.Display));
                break;
        }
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
        Overflows(style) && !(around is null || (around is BlockLevel { Around: null } && element.LocalName == "body" && !Overflows(around.Style)));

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
    private closed class Level(BoxSource source, ComputedStyle style)
    {
        public BoxSource Source { get; } = source;

        public ComputedStyle Style { get; } = style;

        public INodeList Nodes { get; } = source.Element.ChildNodes;

        /// <summary>Gets or sets the place of the node that comes next.</summary>
        public int Next { get; set; }

        /// <summary>Gets the block it is, or the one it is in.</summary>
        public abstract BlockLevel Block { get; }
    }

    /// <summary>One with no box, whose nodes are as if it were not there.</summary>
    private sealed class ContentsLevel(BoxSource source, ComputedStyle style, BlockLevel block) : Level(source, style)
    {
        public override BlockLevel Block { get; } = block;
    }

    private sealed class InlineBoxLevel(BoxSource source, ComputedStyle style, BlockLevel block) : Level(source, style)
    {
        public override BlockLevel Block { get; } = block;
    }

    private sealed class BlockLevel(BoxSource source, ComputedStyle style, BlockKind kind, bool isClipped, bool isInLine, BlockLevel? around, InlineContentBuilder lines) : Level(source, style)
    {
        public override BlockLevel Block => this;

        public BlockKind Kind { get; } = kind;

        public bool IsClipped { get; } = isClipped;

        /// <summary>Gets whether it is in a line of the block around it.</summary>
        public bool IsInLine { get; } = isInLine;

        public BlockLevel? Around { get; } = around;

        /// <summary>Gets what gathers the lines under way.</summary>
        public InlineContentBuilder Lines { get; } = lines;

        public List<Box> Boxes { get; } = [];

        public ComputedStyle? AnonymousStyle { get; set; }
    }
}
