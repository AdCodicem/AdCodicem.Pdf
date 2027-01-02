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
    /// <summary>For how many names of a section the element that runs is taken out of it: each is looked for among those beside it.</summary>
    /// <remarks>No guard (ADR 34): past it, the elements of a section are held longer, and what is drawn is the same.</remarks>
    private const int MostRunning = 1_024;

    /// <summary>What is no letter in HTML.</summary>
    private const string Spaces = " \t\r\n\f";

    private readonly Stack<Level> _levels = [];

    /// <summary>What gathers lines, used again once the block it was for has ended.</summary>
    private readonly Stack<InlineContentBuilder> _spare = [];

    private readonly List<FixedBox> _fixed = [];

    private readonly ElementText _text = new();

    /// <summary>The last element that runs under each name, which the pages may have long after, for some names.</summary>
    private readonly Dictionary<string, IElement> _running = new(StringComparer.Ordinal);

    /// <summary>How much of the document is read: characters, and one for each node.</summary>
    private long _read;

    private Box? _root;

    /// <summary>Whether what is built is a section.</summary>
    private bool _isSection;

    /// <summary>What the sections of the body come to, where it is given in some; null for a document that is whole.</summary>
    private SectionBlocks? _sections;

    /// <summary>The block whose content they are, of the head they come after.</summary>
    private BlockLevel? _holder;

    /// <summary>The body of the head; null where it is not displayed.</summary>
    private Level? _body;

    /// <summary>The root of that head; null where it is not displayed.</summary>
    private BlockLevel? _head;

    /// <summary>What the root of the head has, where the body has a block of its own in it: what comes after the body is known after the last section too.</summary>
    private SectionBlocks? _around;

    /// <summary>
    /// Gets the boxes that stay at one place of each page (<c>position: fixed</c>), in the order of the document. They are in no flow: a page before the element
    /// shows them as one after it does (CSS 2.2, section 9.6.1), so they are known before any page is laid out.
    /// </summary>
    internal IReadOnlyList<FixedBox> Fixed => _fixed;

    /// <summary>Gets or sets how many boxes were made, those of what comes before in the document included: whoever makes them section after section has them go on.</summary>
    internal int Order { get; set; }

    /// <summary>Gets what is told of what is laid out as a block and asks for something else; null where nobody is.</summary>
    internal PlainBlocks? PlainBlocks { get; init; }

    /// <summary>Gets what makes the tables.</summary>
    internal TableBuilder Tables { get; init; } = new(styles, TableLimits.None, cancellationToken);

    /// <summary>Gets the style of the root of what was built last; null before that.</summary>
    internal ComputedStyle? RootStyle { get; private set; }

    /// <summary>Makes the box of an element, and of all that is in it.</summary>
    /// <param name="root">The element, the root of a document.</param>
    /// <returns>The box, or null where the element is not displayed.</returns>
    internal Box? Build(IElement root)
    {
        _root = null;
        _fixed.Clear();
        Open(root, around: null);
        BuildAbove();

        return _root;
    }

    /// <summary>Makes the box of the document that the sections of a body come after: what its own body has is before theirs.</summary>
    /// <param name="root">Its root.</param>
    /// <param name="sections">Receives what its own body has, and is what its box holds.</param>
    /// <returns>The box, or null where nothing of the document is displayed.</returns>
    internal Box? BuildHead(IElement root, SectionBlocks sections)
    {
        _sections = sections;

        return Build(root);
    }

    /// <summary>Ends what the sections are in, once the last was added.</summary>
    internal void EndSections()
    {
        if (_body is { } body)
        {
            AddPart(body, CssPseudoElement.After);
            generated.Leave(body.Outer!.Inside);
        }

        if (_head is { } head)
        {
            AddPart(head, CssPseudoElement.After);
            GiveTo(_holder == head ? _sections! : _around!, head);
        }

        if (_holder is { } holder && holder != _head)
        {
            GiveTo(_sections!, holder);
        }

        _sections!.Complete();
        _around?.Complete();
    }

    /// <summary>Gives the boxes a block has so far to what it holds, which has more once the sections are read.</summary>
    private void GiveTo(SectionBlocks blocks, BlockLevel block)
    {
        // What of the block is under way comes after the sections, where there were any.
        block.HasFlow |= !blocks.IsEmpty;
        EndLines(block);
        EndParts(block);

        // The body, or the lines it is in.
        if (blocks == _around && LastInFlow(block) is BlockBox last)
        {
            _sections!.AddHolder(last);
        }

        blocks.Add(block.Boxes, before: [], block.Waiting);
        block.Boxes.Clear();
        block.Waiting.Clear();
    }

    /// <summary>Makes the boxes of a section: what is in the body of a document of its own.</summary>
    /// <param name="root">The root of that document, whose style is what the section inherits, as is that of the body.</param>
    /// <param name="body">The body.</param>
    /// <param name="sections">Receives its boxes, each a block: none where the root or the body is not displayed.</param>
    /// <param name="hasPlace">Whether it is known of an element itself where it was written.</param>
    internal void BuildSection(IElement root, IElement body, SectionBlocks sections, Func<IElement, bool> hasPlace)
    {
        _fixed.Clear();
        _isSection = true;
        var around = Around(root, outer: null);
        var level = around is null ? null : Around(body, around);

        if (level is null)
        {
            return;
        }

        level.HasFlow = !sections.IsEmpty;

        for (level.Next = 0; level.Next < level.Nodes.Length;)
        {
            Add(level, level.Nodes[level.Next++]);
            BuildAbove();
        }

        EndLines(level);
        EndParts(level);
        sections.Add(level.Boxes, level.Starts, level.Waiting);

        // An element knows what it is in, and so all there is there. Nothing looks for it by that any more.
        // Where one without a place of its own was written is told by what it is in.
        foreach (var element in _running.Values.Where(hasPlace))
        {
            element.Remove();
        }

        body.Remove();
    }

    /// <summary>Gives what a section is in, which has its box already.</summary>
    private BlockLevel? Around(IElement element, Level? outer)
    {
        var source = new BoxSource(element, styles.LanguageOf(element));
        var style = styles.StyleOf(element, outer?.Style);
        RootStyle = outer is null ? style : RootStyle;

        return style.Box.Display == Keyword.None
            ? null
            : new BlockLevel(source, style, BlockKind.Flow, isClipped: false, isInLine: false, outer, new InlineContentBuilder()) { IsHeightKnown = BoxSizing.HasHeight(style, outer?.Block.IsHeightKnown ?? true) };
    }

    private void Add(Level level, INode node)
    {
        _read++;

        switch (node)
        {
            case IText text:
                _read += text.Data.Length;
                _text.Add(text.Data);

                if (level.Block.Lines.IsEmpty && level.Block.IsStructure && text.Data.AsSpan().IndexOfAnyExcept(Spaces) < 0)
                {
                    // What is between two cells is none, whatever becomes of spaces (CSS 2.2, section 17.2.1).
                    break;
                }

                if (level.Block.InlineParts is not null && text.Data.AsSpan().IndexOfAnyExcept(Spaces) < 0)
                {
                    break;
                }

                EndInlineParts(level.Block);
                level.Block.Lines.Add(text.Data, level.Style, level.Source);
                break;
            case IElement element:
                Open(element, level);
                break;
        }
    }

    /// <summary>Goes through what is in the levels that are open.</summary>
    private void BuildAbove()
    {
        while (_levels.TryPeek(out var level))
        {
            // At each, for a stylesheet can have the style of one take long.
            cancellationToken.ThrowIfCancellationRequested();

            if (level.Next == level.Nodes.Length && _sections is not null && (level == _body || level.Outer is null))
            {
                // Their counters go on in the sections, and what the stylesheets put at their end is after these.

                // The pages do not wait for the sections: a text of all of it is that of the head.
                Complete(level);
                Close(_levels.Pop());
                continue;
            }

            if (level.Next == level.Nodes.Length)
            {
                AddPart(level, CssPseudoElement.After);
                Complete(level);
                Close(_levels.Pop());
                generated.Leave(level.Outer?.Inside ?? 0);
                continue;
            }

            Add(level, level.Nodes[level.Next++]);
        }
    }

    private void Open(IElement element, Level? around)
    {
        var source = new BoxSource(element, styles.LanguageOf(element));
        var style = styles.StyleOf(element, around?.Style);
        RootStyle = around is null ? style : RootStyle;

        if (style.Box.Display == Keyword.None || IsLeftOut(element))
        {
            AddHidden(source, style, around);

            return;
        }

        // One with no box of its own changes no counter (CSS Lists 3, section 4.5).
        if (style.Box.Display != Keyword.Contents)
        {
            generated.Count(style, element, around?.Inside ?? 0);
            PlainBlocks?.Tell(style, element);
        }

        if (around is not null && !TableRoles.IsPart(TableRoles.Of(style.Box.Display)) && style.Box.Display != Keyword.Contents)
        {
            EndInlineParts(around.Block);
        }

        if (around is not null && element.NamespaceUri == NamespaceNames.HtmlUri && element.LocalName is "br" or "wbr")
        {
            Assign(around, StringsOfEmpty(source, style, around));
            AddBreak(around.Block.Lines, style, source);
            _text.Add(element.LocalName == "br" ? " " : []);
            return;
        }

        var running = around is null ? null : RunningNameOf(style);

        if (IsReplaced(element))
        {
            // One that is asked to have no box of its own has nothing else to show (CSS Display 3, section 2.5).
            if (style.Box.Display != Keyword.Contents)
            {
                var box = new ReplacedBox(style, source) { Placing = PlacingOf(style, around?.Block), Order = ++Order };
                var strings = around is null ? [] : StringsOfEmpty(source, style, around);

                if (running is not null)
                {
                    Assign(around!, [.. RunningOf(running, box, length: 1, hasPageCounters: false), .. strings]);
                }
                else
                {
                    Place(box, around, IsInLine(style.Box.Display) || TableRoles.IsPart(TableRoles.Of(style.Box.Display)), _fixed.Count, strings);
                }
            }

            return;
        }

        var isClipped = IsClipped(element, style, around);
        Level level = style.Box.Display switch
        {
            Keyword.Contents => new ContentsLevel(source, style, around!),
            Keyword.Inline when running is null => new InlineBoxLevel(source, style, around!),
            _ => new BlockLevel(source, style, running is null ? KindOf(style, around?.Style, isClipped) : BlockKind.Root, isClipped, IsInLine(style.Box.Display), around, _spare.TryPop(out var lines) ? lines : new InlineContentBuilder())
            {
                FixedBefore = _fixed.Count,
                Order = ++Order,
                IsHeightKnown = BoxSizing.HasHeight(style, around?.Block.IsHeightKnown ?? true),
                RunningName = running,
                IsInRunning = generated.IsInRunning,
                Before = _read + generated.Added,
                CountersBefore = generated.PageCounters,

                // What is in a line is on one page with it.
                Outside = around?.Outside ?? (around is not null && (running is not null || PlacingOf(style, around.Block) != BoxPlacing.InFlow || IsInLine(style.Box.Display)) ? [] : null),
            },
        };

        if (level is InlineBoxLevel)
        {
            level.Block.Lines.Start(new InlineBox(style, source) { Order = ++Order });
        }

        _levels.Push(level);
        generated.IsInRunning |= running is not null;

        // Those of a body that is no block are in the one it is in.
        if (_sections is not null && around is null)
        {
            _holder = _head = level.Block;
        }
        else if (_sections is not null && around?.Outer is null && element.LocalName == "body")
        {
            (_body, _holder) = (level, level.Block);
        }

        if (style.Content.StringSet is not KeywordValue)
        {
            level.Strings = new StringsUnderWay(generated.StringsOf(style, source, level.Inside), _text.Start());

            if (level is ContentsLevel { Outside: null, Block: { Lines.IsInFlow: false } block })
            {
                block.Waiting.AddRange(level.Strings.Strings);
            }
            else
            {
                Assign(level, level.Strings.Strings);
            }
        }

        if (level is BlockLevel own)
        {
            generated.Copy = level.Strings?.PartsOf(CssPseudoElement.Marker);
            own.Marker = MarkerOf(style, source, CssPseudoElement.Marker, level.Inside, own.Lines);
            generated.Copy = null;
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
                EndInlineParts(level.Block);
                level.Block.Lines.End();
                break;
            case BlockLevel block:
                var content = Finish(block);

                if (block != _holder && block != _head)
                {
                    _spare.Push(block.Lines);
                }

                var placing = PlacingOf(block.Style, block.Outer?.Block);
                var box = TableRoles.Of(block.Style.Box.Display) == TableRole.Table && content is BlockChildren parts && !IsHolder(block)
                    ? Tables.Build(block.Style, block.Source, [.. parts], placing, block.Order)
                    : new BlockBox(block.Style, block.Source, block.Kind, content, block.IsClipped, block.Marker)
                    {
                        IsHeightGiven = BoxSizing.GivesHeight(block.Style, block.Outer?.Block.IsHeightKnown ?? true),
                        Placing = placing,
                        Order = block.Order,
                    };

                // What is set in a box that is in no flow, or in a line, is set where the box is, or would be.
                IReadOnlyList<PageAssignment> given = block.Outside is { } outside && outside != block.Outer?.Outside ? outside : block.Starts;

                if (block.RunningName is { } name)
                {
                    generated.IsInRunning = block.IsInRunning;
                    Assign(block.Outer!, [.. RunningOf(name, box, _read + generated.Added - block.Before, generated.PageCounters > block.CountersBefore), .. given]);
                }
                else
                {
                    Place(box, block.Outer, block.IsInLine, block.FixedBefore, given);
                }

                if (_head is not null && (block == _holder || block == _head))
                {
                    _sections!.AddHolder(box);
                }

                break;
        }
    }

    /// <summary>Puts a box where it goes, with what it gives to the margins of the pages: on the page that has it, wherever that is at last.</summary>
    private void Place(Box box, Level? around, bool isInLine, int fixedBefore, IReadOnlyList<PageAssignment> given)
    {
        if (around is not null && (around.Outside is not null || box.Placing != BoxPlacing.InFlow))
        {
            Place(box, box.Source.Element, around.Block, isInLine, fixedBefore, around.StackingLevel, around.IsInInline);

            if (around.Outside is null && box.Placing == BoxPlacing.Float && !around.Block.Lines.IsInFlow)
            {
                // A float goes to the page of what comes after it.
                around.Block.Waiting.AddRange(given);
            }
            else
            {
                Assign(around, given);
            }
        }
        else if (around is not null && isInLine)
        {
            Place(box, box.Source.Element, around.Block, isInLine, fixedBefore, around.StackingLevel, around.IsInInline);

            foreach (var assignment in given)
            {
                around.Block.Lines.AssignWithBox(assignment);
            }
        }
        else
        {
            box.AssignBefore(given);
            Place(box, box.Source.Element, around?.Block, isInLine, fixedBefore, around?.StackingLevel, around?.IsInInline == true);
        }
    }

    /// <summary>Gives how a box is placed: the root is in the flow of the page, and nothing floats in what has no flow (CSS Flexible Box Layout, section 3).</summary>
    private static BoxPlacing PlacingOf(ComputedStyle style, BlockLevel? around) =>
        around is null ? BoxPlacing.InFlow
        : style.Box.Position is KeywordValue { Keyword: Keyword.Absolute or Keyword.Fixed } ? BoxPlacing.Absolute
        : style.Box.Float is Keyword.Left or Keyword.Right or Keyword.InlineStart or Keyword.InlineEnd && !around.Style.HasBlockChildren ? BoxPlacing.Float
        : BoxPlacing.InFlow;

    /// <summary>Puts a box in the block it is in, in its lines or after what comes before. One that is fixed goes in none, and before those within it.</summary>
    private void Place(Box box, IElement element, BlockLevel? around, bool isInLine, int fixedBefore, double? stacking, bool isInInline)
    {
        if (around is null)
        {
            _root = box;
        }
        else if (box.Style.Box.Position is KeywordValue { Keyword: Keyword.Fixed })
        {
            _fixed.Insert(fixedBefore, new FixedBox(box, stacking ?? StackingOrder.LevelOf(box.Style), generated.Locate(element)));
        }
        else if (box.Placing != BoxPlacing.InFlow)
        {
            around.Lines.AddAside(box);
        }
        else if (TableRoles.IsPart(TableBuilder.RoleOf(box)) && !around.IsStructure && isInInline)
        {
            (around.InlineParts ??= []).Add(box);
        }
        else if (isInLine)
        {
            around.Lines.Add(box);
        }
        else
        {
            EndLines(around);
            box.AssignBefore(around.Waiting);
            around.Waiting.Clear();
            around.Boxes.Add(box);
            around.HasFlow = true;
            around.HasLooseParts |= !around.IsStructure && TableRoles.IsPart(TableBuilder.RoleOf(box));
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
            AssignToLines(block);
            block.AnonymousStyle ??= styles.AnonymousIn(block.Style);
            block.Boxes.Add(new BlockBox(block.AnonymousStyle, block.Source, BlockKind.Anonymous, block.Lines.Finish(block.AnonymousStyle, block.Decorated, block.Style.Box.UnicodeBidi, isFirst: !block.HasFlow)) { Order = Order });
            block.HasFlow = true;
        }
    }

    /// <summary>Puts the parts of a table that are in lines, with no table around, in one that is in these lines (CSS 2.2, section 17.2.1).</summary>
    private void EndInlineParts(BlockLevel block)
    {
        if (block.InlineParts is { } parts)
        {
            block.InlineParts = null;
            block.Lines.Add(Tables.Build(styles.AnonymousIn(block.Style), block.Source, parts, BoxPlacing.InFlow, parts[0].Order));
        }
    }

    /// <summary>Puts the parts of a table that are among the blocks of one that is no part of any in tables of no element.</summary>
    private void EndParts(BlockLevel block)
    {
        if (!block.HasLooseParts)
        {
            return;
        }

        var all = Tables.Enclose(block.Boxes, block.Style, block.Source);
        block.Boxes.Clear();
        block.Boxes.AddRange(all);
        block.HasLooseParts = false;
    }

    private bool IsHolder(BlockLevel block) => _head is not null && (block == _holder || block == _head);

    private BlockContent Finish(BlockLevel block)
    {
        if (IsHolder(block))
        {
            var blocks = block == _holder ? _sections! : _around = new SectionBlocks(_sections);
            GiveTo(blocks, block);

            return new BlockChildren(blocks);
        }

        if (block.Boxes.Count == 0 && !block.Lines.IsAside && !block.IsStructure)
        {
            if (!block.Lines.IsInFlow)
            {
                GiveWaiting(block);
            }
            else
            {
                AssignToLines(block);
            }

            return ContentOf(block.Lines, block.Style, block.Decorated);
        }

        EndLines(block);
        EndParts(block);
        GiveWaiting(block);

        return new BlockChildren(block.Boxes.ToArray());
    }

    /// <summary>Gives the last box that is in the flow of a block: the margins of the pages are given nothing by one that is not, which goes on any page.</summary>
    private static Box? LastInFlow(BlockLevel block)
    {
        for (var index = block.Boxes.Count - 1; index >= 0; index--)
        {
            if (block.Boxes[index].Placing == BoxPlacing.InFlow)
            {
                return block.Boxes[index];
            }
        }

        return null;
    }

    /// <summary>Gives what waited for a box that did not come to the last one, or to the block where it has none.</summary>
    private static void GiveWaiting(BlockLevel block)
    {
        if (LastInFlow(block) is { } last)
        {
            block.Waiting.ForEach(last.AssignAfter);
        }
        else
        {
            block.Starts.AddRange(block.Waiting);
        }

        block.Waiting.Clear();
    }

    /// <summary>Gives a running element, where there is room for its name: each is looked for by it.</summary>
    private RunningElement[] RunningOf(string name, Box box, long length, bool hasPageCounters)
    {
        if (!generated.TakeName(name, box.Source.Element))
        {
            return [];
        }

        if (_running.Count < MostRunning || _running.ContainsKey(name))
        {
            _running[name] = box.Source.Element;
        }

        return [new RunningElement(name, box, length, hasPageCounters)];
    }

    private static void AssignToLines(BlockLevel block)
    {
        block.Lines.AssignBefore(block.Waiting);
        block.Waiting.Clear();
    }

    private static BlockContent ContentOf(InlineContentBuilder lines, ComputedStyle style, DecoratedStyle? decorated) => lines.IsEmpty ? new BlockChildren([]) : lines.Finish(style, decorated, style.Box.UnicodeBidi, isFirst: true);

    /// <summary>
    /// Gives something to the margins of the pages where the document has come to: along the lines of a block, where it starts, or with the
    /// next box or line in it, and with the last where none comes. So it goes to the next page with what it is before.
    /// </summary>
    private static void Assign(Level level, PageAssignment assignment)
    {
        var block = level.Block;

        if (level.Outside is { } outside)
        {
            outside.Add(assignment);
        }
        else if (block.Lines.IsInFlow)
        {
            block.Lines.Assign(assignment);
        }
        else if (block.Waiting.Count + block.Boxes.Count > 0)
        {
            block.Waiting.Add(assignment);
        }
        else
        {
            block.Starts.Add(assignment);
        }
    }

    private static void Assign(Level level, IReadOnlyList<PageAssignment> assignments)
    {
        foreach (var assignment in assignments)
        {
            Assign(level, assignment);
        }
    }

    /// <summary>Gives the strings of an element that holds nothing.</summary>
    private List<NamedString> StringsOfEmpty(BoxSource source, ComputedStyle style, Level around)
    {
        var strings = generated.StringsOf(style, source, around.Inside);
        generated.Complete(strings, (0, static () => string.Empty), [], source.Element);

        return strings;
    }

    /// <summary>
    /// Sets the strings of an element that is not displayed, where its box would be (CSS GCPM 3, section 1.1.1), and of those in a <c>head</c>: a title, or what a
    /// <c>meta</c> says.
    /// </summary>
    private void AddHidden(BoxSource source, ComputedStyle style, Level? around)
    {
        if (around is null)
        {
            return;
        }

        var element = source.Element;

        if (style.Content.StringSet is not KeywordValue)
        {
            var strings = generated.StringsOf(style, source, around.Inside);
            var start = _text.Start();
            _text.AddAll(element);
            generated.Complete(strings, (_text.LengthFrom(start), () => _text.From(start)), [], element);
            _text.EndHidden(start);

            Assign(around, strings);
        }

        if (element.LocalName != "head" || element.NamespaceUri != NamespaceNames.HtmlUri)
        {
            return;
        }

        foreach (var node in element.ChildNodes)
        {
            if (node is IElement { LocalName: not "head" } inside)
            {
                var own = new BoxSource(inside, styles.LanguageOf(inside));
                AddHidden(own, styles.StyleOf(inside, style), around);
            }
        }
    }

    private void Complete(Level level)
    {
        if (level.Strings is { } under)
        {
            generated.Complete(under.Strings, (_text.LengthFrom(under.Start), () => _text.From(under.Start)), under.Parts, level.Source.Element);
            _text.End();
        }
    }

    private void AddPart(Level level, CssPseudoElement part)
    {
        generated.Copy = level.Strings?.PartsOf(part);
        WritePart(level, part);
        generated.Copy = null;
    }

    private void WritePart(Level level, CssPseudoElement part)
    {
        var element = level.Source.Element;
        var style = styles.StyleOf(element, part, level.Style);

        if (style is null || style.Box.Display == Keyword.None || !GeneratedContent.IsAsked(style))
        {
            return;
        }

        var source = level.Source with { Part = part };

        if (_isSection && style.Box.Position is KeywordValue { Keyword: Keyword.Fixed })
        {
            // It stays once the section is let go, and would hold all that is in the element.
            source = source with { Element = (IElement)element.Clone(deep: false) };
        }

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
                lines.Start(new InlineBox(style, source) { Order = ++Order });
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

                if (TableRoles.IsStructure(TableRoles.Of(style.Box.Display)))
                {
                    content = new BlockChildren(content is InlineContent said ? [new BlockBox(styles.AnonymousIn(style), source, BlockKind.Anonymous, said)] : []);
                }

                var (placing, order) = (PlacingOf(style, level.Block), ++Order);
                var box = TableRoles.Of(style.Box.Display) == TableRole.Table && content is BlockChildren parts
                    ? Tables.Build(style, source, [.. parts], placing, order)
                    : new BlockBox(style, source, KindOf(style, level.Style, isClipped), content, isClipped, marker) { IsHeightGiven = BoxSizing.GivesHeight(style, level.Block.IsHeightKnown), Placing = placing, Order = order };
                Place(box, element, level.Block, IsInLine(style.Box.Display), _fixed.Count, level.StackingLevel, isInInline: false);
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
            own.Start(new InlineBox(style, source) { Order = ++Order });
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

        var marker = own.IsEmpty ? null : new BlockBox(style, source, BlockKind.Root, own.Finish(style, decorated: null, style.Box.UnicodeBidi, isFirst: true));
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

    private static string? RunningNameOf(ComputedStyle style) =>
        style.Box.Display != Keyword.Contents && style.Box.Position is FunctionValue { Name: Keyword.Running, Arguments: IdentValue { Name: var name } } ? name : null;

    /// <summary>Gives whether an element holds nothing that is shown: a page of its own, a sound, an equation.</summary>
    private static bool IsLeftOut(IElement element) =>
        element.NamespaceUri == NamespaceNames.MathMlUri || (element.NamespaceUri == NamespaceNames.HtmlUri && element.LocalName is "audio" or "iframe");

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

    /// <summary>The strings an element under way sets.</summary>
    /// <param name="Strings">The strings.</param>
    /// <param name="Start">Where its text starts.</param>
    private sealed record StringsUnderWay(List<NamedString> Strings, int Start)
    {
        /// <summary>Gets the text of its parts.</summary>
        public Dictionary<CssPseudoElement, List<StringPart>> Parts { get; } = [];

        /// <summary>Gives what receives the text of a part.</summary>
        public List<StringPart> PartsOf(CssPseudoElement part) => Parts[part] = [];
    }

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

        /// <summary>Gets what the margins of the pages are given in the outermost box around that is in no flow, or in a line, or in the element where it is that box; null where there is none.</summary>
        public List<PageAssignment>? Outside { get; init; } = outer?.Outside;

        /// <summary>Gets whether what is in it is in an element that is in lines.</summary>
        public virtual bool IsInInline => false;

        /// <summary>Gets or sets the strings it sets; null where it sets none.</summary>
        public StringsUnderWay? Strings { get; set; }

        /// <summary>Gets the <c>z-index</c> of the outermost box, from it, that has the levels of what is in it to itself; null where there is none.</summary>
        public double? StackingLevel { get; } = outer?.StackingLevel ?? (StackingOrder.IsPositioned(style) && StackingOrder.IsContext(style) ? StackingOrder.LevelOf(style) : null);

        /// <summary>Gets or sets the place of the node that comes next.</summary>
        public int Next { get; set; }

        /// <summary>Gets the block it is, or the one it is in.</summary>
        public abstract BlockLevel Block { get; }
    }

    /// <summary>One with no box, whose nodes are as if it were not there.</summary>
    private sealed class ContentsLevel(BoxSource source, ComputedStyle style, Level outer) : Level(source, style, outer)
    {
        public override BlockLevel Block { get; } = outer.Block;

        public override bool IsInInline { get; } = outer.IsInInline;
    }

    private sealed class InlineBoxLevel(BoxSource source, ComputedStyle style, Level outer) : Level(source, style, outer)
    {
        public override BlockLevel Block { get; } = outer.Block;

        public override bool IsInInline => true;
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

        /// <summary>Gets where it starts among the boxes.</summary>
        public int Order { get; init; }

        /// <summary>Gets how many fixed boxes come before it in the document.</summary>
        public int FixedBefore { get; init; }

        /// <summary>Gets what gathers the lines under way.</summary>
        public InlineContentBuilder Lines { get; } = lines;

        public List<Box> Boxes { get; } = [];

        /// <summary>Gets whether it is a part of a table that holds others, and no flow.</summary>
        public bool IsStructure { get; } = TableRoles.IsStructure(TableRoles.Of(style.Box.Display));

        /// <summary>Gets or sets whether parts of a table that no table is around are among its blocks.</summary>
        public bool HasLooseParts { get; set; }

        /// <summary>Gets or sets those that are in its lines, one after the other; null where there is none.</summary>
        public List<Box>? InlineParts { get; set; }

        /// <summary>Gets what the margins of the pages are given where it starts.</summary>
        public List<PageAssignment> Starts { get; } = [];

        /// <summary>Gets what an element with no box of its own gives to them, and what comes after it and is out of the flow, until the next box or the next line is there.</summary>
        public List<PageAssignment> Waiting { get; } = [];

        /// <summary>Gets the name the margins ask for it by, where it is in them; null where it is not.</summary>
        public string? RunningName { get; init; }

        /// <summary>Gets a value indicating whether what it is in runs.</summary>
        public bool IsInRunning { get; init; }

        /// <summary>Gets how much there was in the document before it.</summary>
        public long Before { get; init; }

        /// <summary>Gets how many counters of the pages there were before it.</summary>
        public int CountersBefore { get; init; }

        /// <summary>Gets or sets whether one in the flow is in it: one of them, or one that came before those it has here.</summary>
        public bool HasFlow { get; set; }

        /// <summary>Gets or sets the marker beside it, where it is a list item that has one there.</summary>
        public BlockBox? Marker { get; set; }

        public ComputedStyle? AnonymousStyle { get; set; }
    }
}
