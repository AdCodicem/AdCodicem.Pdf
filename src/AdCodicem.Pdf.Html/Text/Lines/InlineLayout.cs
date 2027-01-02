using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Puts the texts of a document in lines, as CSS Text, CSS Inline and CSS Overflow have it.</summary>
/// <param name="fonts">The fonts.</param>
/// <param name="hyphenator">What cuts the words of a text that asks for it; null where the options name none.</param>
/// <param name="guard">What says a limit is reached.</param>
/// <param name="findings">Where a font that cannot be used whole is said to be one.</param>
/// <param name="cache">The glyphs of the texts already shaped; null for a cache of its own.</param>
/// <param name="cancellationToken">What stops it.</param>
internal sealed class InlineLayout(PdfFontRegistry fonts, IPdfHyphenator? hyphenator, LimitGuard guard, RenderFindings findings, ShapeCache? cache, CancellationToken cancellationToken) : IInlineLayout, IDisposable
{
    /// <summary>How many lines are made as long as each other at most (CSS Text 4, section 6.3.2, leaves it to us): a heading has less, and a paragraph is not to be measured over and over.</summary>
    internal const int MostBalanced = 10;

    private const string Ellipsis = "\u2026";

    private readonly TextShaper _shaper = new(fonts, new ShapingLimit(guard.Limits.MaxShapingStepsPerCharacter), cache);
    private readonly HashSet<(PdfFontFace Face, PdfDiagnosticCode Code)> _told = [];
    private readonly WordHyphens _hyphens = new(hyphenator, findings);
    private LineFonts? _lineFonts;

    /// <summary>Gets what the lines need of the fonts.</summary>
    internal LineFonts Fonts => _lineFonts ??= new LineFonts(fonts, _shaper);

    /// <inheritdoc/>
    public IntrinsicSizes Measure(InlineContent content, LayoutUnit? height, BlockLayout boxes)
    {
        var text = content.Lines ?? new LineText(content);
        var asides = new MeasuredAsides(content, height, boxes);
        var (least, most) = (Widest(isLeast: true), Widest(isLeast: false));
        Tell();

        // A line set in because it does not start the text may be the widest.
        return new IntrinsicSizes(least, LayoutUnit.Longer(least, most));

        LayoutUnit Widest(bool isLeast)
        {
            var finder = new LineFinder(new MeasuredLines(text, height, isLeast, boxes, Fonts, _shaper, _hyphens, cancellationToken));
            var (widest, hyphens) = (isLeast ? asides.Least() : 0, 0);

            for (int? place = 0; place is { } start;)
            {
                var indent = IndentOf(text, start, isFirst: start == 0 && content.IsFirst, width: null);

                if ((isLeast ? finder.FindLeast(start, indent, MayHyphenate(content.Style, hyphens)) : finder.Find(start, text.ItemAt(start), double.PositiveInfinity, indent, mayHyphenate: false, asides)) is not { } end)
                {
                    // Floats with no line among them.
                    widest = Math.Max(widest, asides.Take());
                    break;
                }

                widest = Math.Max(widest, end.Width + asides.Take());
                hyphens = end.Kind == LineBreakKind.Hyphen ? hyphens + 1 : 0;
                place = end.IsLast ? null : end.Place;
            }

            // Up to the next length the layout counts: the text fits in its own width.
            return LayoutUnit.Of(Math.Ceiling(widest * LayoutUnit.Pixel.Count) / LayoutUnit.Pixel.Count);
        }
    }

    /// <inheritdoc/>
    public IEnumerable<PlacedLine> LayOut(InlineContent content, InlinePlace from, ContainingBlock around, ILineSpace space, BlockLayout boxes)
    {
        // What is known of the text is kept from page to page, and let go with its last line.
        var text = content.Lines ??= new LineText(content);
        var context = new LaidOutLines(text, around, boxes, Fonts, _shaper, _hyphens, cancellationToken);
        var finder = new LineFinder(context);
        var asides = new LineAsides(text, space);
        using var builder = new LineBuilder(context);
        var style = content.Style;
        var clamp = style.Decoration.LineClamp is NumberValue { Number: var most } ? (int)Math.Min(most, int.MaxValue) : int.MaxValue;
        var place = from.Text > content.Text.Length ? default(int?) : text.Find(from.Text);
        var item = place is { } first ? Math.Max(from.Item, text.ItemAt(first)) : 0;
        var hyphens = from.Hyphens;
        var (number, top, wraps) = (from.Lines, LayoutUnit.Zero, default(double?));

        while (place is { } start)
        {
            cancellationToken.ThrowIfCancellationRequested();
            top = item < content.Items.Count && content.Items[item] is InlineClear { Sides: var sides } ? space.Clear(sides, top) : top;

            // A line with nothing on it is none (CSS 2.2, section 9.4.2), and does not ask for room.
            if (item > context.LastShown)
            {
                PlaceRest(asides, context, content, space, (start, item, top), number, around);
                space.End(top);
                break;
            }

            if (number >= clamp)
            {
                break;
            }

            var highest = (Float: asides.PlaceFirst(item, top, context), Top: top);
            var room = space.Find(top, LayoutUnit.Zero);
            var indent = IndentOf(text, start, isFirst: number == 0 && content.IsFirst, around.Width);
            var mayHyphenate = MayHyphenate(style, hyphens);
            wraps ??= style.Text.TextWrapStyle == Keyword.Balance && room is { IsNarrowed: false, Until: null } && !content.Items.Any(static one => one is InlineAside)
                ? Balance(finder, text, around.Width, room.Width.Pixels)
                : double.PositiveInfinity;
            var height = LayoutUnit.Zero;
            number++;

            while (true)
            {
                var end = FindBeside(finder, asides, space, (start, item), (wraps.Value, indent, mayHyphenate, style.Text.TextWrapMode != Keyword.Nowrap), height, ref top, ref room, cancellationToken);
                var nextItem = text.ItemAfter(end);
                var past = text.PastOf(end, nextItem);
                var width = room.Width.Pixels - asides.WidthBefore(past);
                var next = end.IsLast ? default(int?) : end.Place;
                var isRightToLeft = text.IsRightToLeftAt(start);
                var isHyphenated = end.Kind == LineBreakKind.Hyphen;
                IReadOnlyList<TextRun> ellipsis = [];
                var align = AlignmentOf(style, end.Kind == LineBreakKind.Forced);
                var fill = align == Keyword.Justify ? width : default(double?);

                if (number == clamp && next is not null && nextItem <= context.LastShown)
                {
                    (next, ellipsis) = (null, WriteEllipsis(Ellipsis, style, isRightToLeft));
                }
                else if (!LineFinder.Fits(end.Width, width) && style.Box.OverflowX != Keyword.Visible)
                {
                    ellipsis = WriteEllipsis(style.Decoration.TextOverflow is ListValue { Items: [_, var last, ..] } ? last : style.Decoration.TextOverflow, style, isRightToLeft);
                }

                if (ellipsis.Count > 0 && align == Keyword.Justify && !LineFinder.Fits(end.Width, width))
                {
                    // What is left of a line that had too much on it is where it was.
                    (align, fill) = (Keyword.Start, null);
                }

                var (shown, shownPast) = (default(double?), past);

                if (ellipsis.Count > 0 && text.IsTurned)
                {
                    // What has no room is known once the line is in the order it is drawn in: it may be the first letters of a text.
                    (shown, end) = (width - LineFonts.WidthOf(ellipsis), end with { Kind = LineBreakKind.Emergency, Width = Math.Min(end.Width, width) });
                }
                else if (ellipsis.Count > 0)
                {
                    end = Shorten(finder, text, start, end, width, indent, LineFonts.WidthOf(ellipsis));
                    shownPast = Math.Min(text.PastOf(end, text.ItemAt(end.Place)), past);
                }

                var after = new InlinePlace(next is { } place2 ? text.PlaceOf(place2) : content.Text.Length + 1, number, isHyphenated ? hyphens + 1 : 0, nextItem);
                var line = builder.Build((start, item), end, shownPast, indent, ellipsis, shown, fill, after);
                Tell();

                // Floats further down may leave less room than where the line starts.
                if (room.Until is { } until && until < top + line.Height && line.Height > height && space.Find(top, line.Height) is var lower && lower != room with { Until = lower.Until })
                {
                    (height, room) = (line.Height, lower);
                    continue;
                }

                if (next is null)
                {
                    content.Lines = null;
                }

                // Where they are is known once they are there: one may be under those that are before it.
                room = asides.PlaceBeside(past) ? space.Find(top, line.Height) : room;

                // A space that hangs is drawn where there is no room for it, and is not counted.
                var taken = LineFinder.Fits(end.Width, width) ? LayoutUnit.Shorter(line.Width, room.Width - LayoutUnit.Of(indent)) : line.Width;
                var left = room.Left + LeftOf(align, style, room.Width, indent, taken, isRightToLeft);

                // What is not counted goes out at the end of the line.
                var placed = new PlacedLine(isRightToLeft ? left + taken - line.Width : left, top, line);
                PlacePositioned(content.Items, (item, past), builder.Asides, highest, placed, LayoutUnit.Of(indent), context, around, space);
                asides.PlaceUnder(past, top + line.Height);

                yield return placed;

                (place, item, hyphens) = (next, nextItem, after.Hyphens);
                top += line.Height;
                break;
            }
        }

        content.Lines = null;
    }

    /// <summary>Gives what finds the lines of a text, apart from what makes them.</summary>
    /// <param name="content">The text.</param>
    /// <param name="around">What it is in.</param>
    /// <param name="boxes">What lays out the boxes among its words.</param>
    /// <returns>The finder.</returns>
    internal LineFinder FinderOf(InlineContent content, ContainingBlock around, BlockLayout boxes) =>
        new(new LaidOutLines(new LineText(content), around, boxes, Fonts, _shaper, _hyphens, cancellationToken));

    /// <inheritdoc/>
    public void Dispose() => _shaper.Dispose();

    /// <summary>Puts at their place the boxes that come after the last line.</summary>
    private static void PlaceRest(LineAsides asides, LaidOutLines context, InlineContent content, ILineSpace space, (int Place, int Item, LayoutUnit Top) start, int number, ContainingBlock around)
    {
        asides.PlaceRest(start.Item, start.Top, LeftOf, context);

        LayoutUnit LeftOf()
        {
            // Where no line was made yet, what is above may still move the block, and floats with it.
            var room = number == 0 ? new FloatRoom(LayoutUnit.Zero, around.Width, Until: null, IsNarrowed: false) : space.Find(start.Top, LayoutUnit.Zero);
            var indent = IndentOf(context.Text, start.Place, isFirst: number == 0 && content.IsFirst, around.Width);
            var left = room.Left + InlineLayout.LeftOf(AlignmentOf(content.Style, isEnded: true), content.Style, room.Width, indent, LayoutUnit.Zero, around.IsRightToLeft);

            return around.IsRightToLeft ? around.Width - left : left;
        }
    }

    /// <summary>Finds the end of a line beside the floats there are, or under them where not even its first word has room there.</summary>
    /// <param name="finder">What finds it.</param>
    /// <param name="asides">The floats in it.</param>
    /// <param name="space">The room that the others leave.</param>
    /// <param name="start">Where it starts, and the first item there.</param>
    /// <param name="asked">How wide it may be where there is more room, what is before its text, whether it may end with a hyphen, and whether it may end at all for want of room: where it may not it is
    /// beside the floats all the same, as browsers have it.</param>
    /// <param name="height">How high it is, as far as is known.</param>
    /// <param name="top">Where it is, which may be further down.</param>
    /// <param name="room">The room there.</param>
    /// <param name="cancellationToken">What stops it.</param>
    /// <returns>Where it ends.</returns>
    private static LineEnd FindBeside(
        LineFinder finder, LineAsides asides, ILineSpace space, (int Place, int Item) start, (double Width, double Indent, bool MayHyphenate, bool Wraps) asked, LayoutUnit height, ref LayoutUnit top, ref FloatRoom room, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            asides.Start(top);

            // Something shows on it, which has an end.
            var end = finder.Find(start.Place, start.Item, Math.Min(asked.Width, room.Width.Pixels), asked.Indent, asked.MayHyphenate, asides)!.Value;
            var needed = end.Width + asides.WidthBefore(finder.Text.ItemAfter(end));
            var isMoved = false;

            // The text is gone over again only where there is room for that.
            while (asked.Wraps && needed > 0 && room is { IsNarrowed: true, Until: { } next } && !LineFinder.Fits(needed, room.Width.Pixels))
            {
                (top, room, isMoved) = (next, space.Find(next, height), true);
            }

            if (!isMoved)
            {
                return end;
            }
        }
    }

    /// <summary>Puts the boxes of a line that are out of the flow and are no floats where they would be: after what is before them, on the side the line goes; those that would be blocks under the line,
    /// or at its top where nothing is before them (CSS 2.2, section 10.3.7).</summary>
    /// <param name="items">The items of the text.</param>
    /// <param name="line">The first of the line, and the first after it.</param>
    /// <param name="known">Those that are among what it shows, with where they are on it.</param>
    /// <param name="highest">The last float the line starts with, and where the line was before those put it down: a block at its start is there, as browsers have it, unless it is in an inline box that starts after that float.</param>
    /// <param name="placed">The line.</param>
    /// <param name="indent">Where its left is among what is on it.</param>
    /// <param name="context">What gives the edges of the inline boxes.</param>
    /// <param name="around">The block it is in.</param>
    /// <param name="space">What puts them there.</param>
    private static void PlacePositioned(IReadOnlyList<InlineItem> items, (int First, int Past) line, IReadOnlyList<AsideNode> known, (int? Float, LayoutUnit Top) highest, in PlacedLine placed, LayoutUnit indent, LineContext context, in ContainingBlock around, ILineSpace space)
    {
        var (index, depth, hasBefore) = (0, 0, false);

        for (var item = line.First; item < line.Past; item++)
        {
            if (items[item] is not InlineAside { Box.Placing: not BoxPlacing.Float } aside)
            {
                depth = items[item] switch
                {
                    InlineStart => item > highest.Float ? depth + 1 : 0,
                    InlineEnd => Math.Max(depth - 1, 0),
                    InlineText or InlineAtomic or InlineAside or InlineClear => depth,
                };

                // An inline box that has nothing in it is before what comes next, as browsers have it; one with a float is not.
                hasBefore |= items[item] is InlineText or InlineAtomic || (items[item] is InlineEnd && item > line.First && items[item - 1] is InlineStart) || (items[item] is InlineStart { Box: var box } && context.EdgesOf(box) != default);

                continue;
            }

            // One in what is not shown is at the end of the line.
            var node = index < known.Count && known[index].Item == item ? known[index++] : null;

            if (!aside.Box.Style.WouldBeInLine)
            {
                var (shift, under) = node?.Moved ?? default;
                space.Place(aside, under + (hasBefore ? placed.Top + placed.Line.Height : depth == 0 && highest.Float is not null ? highest.Top : placed.Top), around.IsRightToLeft ? LayoutUnit.Zero - shift : shift);

                continue;
            }

            var (across, down) = node?.Moved is var (right, moved) ? (LayoutUnit.Of(node.Left) - indent + right, moved) : (around.IsRightToLeft ? LayoutUnit.Zero : placed.Line.Width, LayoutUnit.Zero);
            across += placed.Left;
            space.Place(aside, placed.Top + down, around.IsRightToLeft ? around.Width - across : across);
        }
    }

    /// <summary>Gives where the text of a line starts: the first line of a block, and the one after each that is ended, may be set in (CSS Text 3, section 8.1).</summary>
    private static double IndentOf(LineText text, int start, bool isFirst, LayoutUnit? width)
    {
        var (value, isHanging, isEachLine) = (text.Content.Style.Text.TextIndent, false, false);

        if (value is ListValue { Items: var items })
        {
            foreach (var item in items)
            {
                isHanging |= item is KeywordValue { Keyword: Keyword.Hanging };
                isEachLine |= item is KeywordValue { Keyword: Keyword.EachLine };
                value = item is KeywordValue ? value : item;
            }
        }

        if (value is LengthValue { Pixels: 0 })
        {
            return 0;
        }

        var isIndented = isFirst || (isEachLine && start > 0 && LineText.IsEnd(text.Text[start - 1]));

        return isIndented == isHanging ? 0 : (BoxSizing.LengthOf(value, width) ?? LayoutUnit.Zero).Pixels;
    }

    /// <summary>Gives the least width the lines are as many with as with all of it: they are then about as long as each other (CSS Text 4, section 6.3.2).</summary>
    private static double Balance(LineFinder finder, LineText text, LayoutUnit around, double width)
    {
        // A text whose glyphs are not all kept would be shaped again for each width that is tried: ten lines are seldom so long.
        var count = text.Text.Length > LineText.MostKept ? null : Count(width);

        if (count is null or < 2)
        {
            return width;
        }

        var (low, high) = (0d, width);

        while (high - low > 1)
        {
            var middle = (low + high) / 2;
            (low, high) = Count(middle) is { } lines && lines <= count ? (low, middle) : (middle, high);
        }

        return high;

        // Null where they are more than are balanced, or one is longer than there is room for: it would be so at any width under that.
        int? Count(double available)
        {
            var (lines, place, hyphens) = (0, 0, 0);

            while (finder.Find(place, available, IndentOf(text, place, isFirst: lines == 0 && text.Content.IsFirst, around), MayHyphenate(text.Content.Style, hyphens)) is { } end)
            {
                lines++;
                hyphens = end.Kind == LineBreakKind.Hyphen ? hyphens + 1 : 0;

                if (lines > MostBalanced || (!LineFinder.Fits(end.Width, available) && available < width))
                {
                    return null;
                }

                if (end.IsLast)
                {
                    break;
                }

                place = end.Place;
            }

            return lines;
        }
    }

    /// <summary>Gives a line with less on it, for what is written at its end to fit; its first character stays, whatever the room (CSS Overflow 4, section 4).</summary>
    private static LineEnd Shorten(LineFinder finder, LineText text, int start, in LineEnd end, double width, double indent, double ellipsis)
    {
        // The hyphen of a word that is cut goes with the rest of it.
        if (LineFinder.Fits(end.Width + ellipsis, width) && end.Kind != LineBreakKind.Hyphen)
        {
            return end;
        }

        var shown = Math.Min(finder.Clip(start, width - ellipsis, indent), end.Shown);
        shown = shown > start ? shown : Math.Min(text.NextCharacter(start), end.Shown);

        return new LineEnd(shown, shown, LineBreakKind.Emergency, Math.Min(end.Width, width));
    }

    /// <summary>Gives whether one more line may end with a hyphen (CSS Text 4, section 6.3.5).</summary>
    private static bool MayHyphenate(ComputedStyle style, int hyphens) => style.Text.HyphenateLimitLines is not NumberValue { Number: var most } || hyphens < most;

    /// <summary>Gives how a line is aligned (CSS Text 4, sections 7.1 and 7.4): one that is ended, or is the last, is not justified unless the style says so of it.</summary>
    private static Keyword AlignmentOf(ComputedStyle style, bool isEnded) => (isEnded, style.Text.TextAlign, style.Text.TextAlignLast) switch
    {
        (true, Keyword.Justify, Keyword.Auto) => Keyword.Start,
        (true, var all, Keyword.Auto) => all,
        (true, _, var last) => last,
        (false, var all, _) => all,
    };

    /// <summary>Gives where the text of a line starts, from the left of the room there is for it.</summary>
    private static LayoutUnit LeftOf(Keyword align, ComputedStyle style, LayoutUnit around, double indent, LayoutUnit width, bool isRightToLeft)
    {
        // What nothing on it could spread is as the last line (CSS Text 4, section 7.5.3).
        align = align == Keyword.Justify ? (style.Text.TextAlignLast == Keyword.Justify ? Keyword.Center : AlignmentOf(style, isEnded: true)) : align;
        var before = LayoutUnit.Of(indent);
        var room = around - before - width;

        // Where it is too long it goes out at its end.
        align = room < LayoutUnit.Zero ? Keyword.Start : align;
        var isRight = align switch
        {
            Keyword.Right or Keyword.WebkitRight => true,
            Keyword.Left or Keyword.WebkitLeft => false,
            Keyword.End => !isRightToLeft,
            _ => isRightToLeft,
        };

        return (isRightToLeft ? LayoutUnit.Zero : before)
            + (align is Keyword.Center or Keyword.WebkitCenter ? new LayoutUnit(room.Count / 2) : isRight ? room : LayoutUnit.Zero);
    }

    private static string NameOf(PdfFontFace face) => face.PostScriptName ?? "without a name";

    private IReadOnlyList<TextRun> WriteEllipsis(StyleValue value, ComputedStyle style, bool isRightToLeft) => value switch
    {
        KeywordValue { Keyword: Keyword.Ellipsis } => WriteEllipsis(Ellipsis, style, isRightToLeft),
        StringValue { Text: var text } => WriteEllipsis(text.Length <= LineFonts.LongestMark ? text : Ellipsis, style, isRightToLeft),
        _ => [],
    };

    private IReadOnlyList<TextRun> WriteEllipsis(string text, ComputedStyle style, bool isRightToLeft) => Fonts.Write(text, text == Ellipsis ? "..." : text, style, string.Empty, isRightToLeft);

    /// <summary>Says which fonts could not be used whole, each once.</summary>
    private void Tell()
    {
        if (_shaper.OverLimit.Count + _shaper.Unsound.Count == _told.Count)
        {
            return;
        }

        foreach (var face in _shaper.Unsound)
        {
            if (_told.Add((face, PdfDiagnosticCode.TextLayoutTablesIgnored)))
            {
                findings.Record(
                    PdfDiagnosticSeverity.Warning,
                    PdfDiagnosticCode.TextLayoutTablesIgnored,
                    $"The layout tables of the font {NameOf(face)} are wrong: texts are drawn without its ligatures, its kerning and its letters that join.");
            }
        }

        foreach (var face in _shaper.OverLimit)
        {
            if (_told.Add((face, PdfDiagnosticCode.LimitShapingCost)))
            {
                guard.Report(
                    PdfDiagnosticCode.LimitShapingCost,
                    nameof(PdfRenderLimits.MaxShapingStepsPerCharacter),
                    guard.Limits.MaxShapingStepsPerCharacter,
                    $"The layout tables of the font {NameOf(face)} ask for too much work: texts are drawn without what they ask for.",
                    location: null);
            }
        }
    }
}
