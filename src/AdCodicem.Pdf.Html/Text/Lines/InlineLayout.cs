using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Puts the texts of a document in lines, as CSS Text, CSS Inline and CSS Overflow have it.</summary>
/// <param name="fonts">The fonts.</param>
/// <param name="guard">What says a limit is reached.</param>
/// <param name="findings">Where a font that cannot be used whole is said to be one.</param>
/// <param name="cache">The glyphs of the texts already shaped; null for a cache of its own.</param>
/// <param name="cancellationToken">What stops it.</param>
internal sealed class InlineLayout(PdfFontRegistry fonts, LimitGuard guard, RenderFindings findings, ShapeCache? cache, CancellationToken cancellationToken) : IInlineLayout, IDisposable
{
    /// <summary>How many lines are made as long as each other at most (CSS Text 4, section 6.3.2, leaves it to us): a heading has less, and a paragraph is not to be measured over and over.</summary>
    internal const int MostBalanced = 10;

    private const string Ellipsis = "\u2026";

    private readonly TextShaper _shaper = new(fonts, new ShapingLimit(guard.Limits.MaxShapingStepsPerCharacter), cache);
    private readonly HashSet<(PdfFontFace Face, PdfDiagnosticCode Code)> _told = [];
    private LineFonts? _lineFonts;

    /// <summary>Gets what the lines need of the fonts.</summary>
    internal LineFonts Fonts => _lineFonts ??= new LineFonts(fonts, _shaper);

    /// <inheritdoc/>
    public IntrinsicSizes Measure(InlineContent content, LayoutUnit? height, BlockLayout boxes)
    {
        var text = content.Lines ?? new LineText(content);
        var (least, most) = (Widest(isLeast: true), Widest(isLeast: false));
        Tell();

        // A line set in because it does not start the text may be the widest.
        return new IntrinsicSizes(least, LayoutUnit.Longer(least, most));

        LayoutUnit Widest(bool isLeast)
        {
            var finder = new LineFinder(new MeasuredLines(text, height, isLeast, boxes, Fonts, _shaper, cancellationToken));
            var widest = 0d;

            for (int? place = 0; place is { } start;)
            {
                var indent = IndentOf(text, start, isFirst: start == 0 && content.IsFirst, width: null);

                if ((isLeast ? finder.FindLeast(start, indent) : finder.Find(start, double.PositiveInfinity, indent)) is not { } end)
                {
                    break;
                }

                widest = Math.Max(widest, end.Width);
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
        var context = new LaidOutLines(text, around, boxes, Fonts, _shaper, cancellationToken);
        var finder = new LineFinder(context);
        using var builder = new LineBuilder(context);
        var (style, width) = (content.Style, around.Width.Pixels);
        var clamp = style.Decoration.LineClamp is NumberValue { Number: var most } ? (int)Math.Min(most, int.MaxValue) : int.MaxValue;
        var place = from.Text > content.Text.Length ? default(int?) : text.Find(from.Text);
        var hyphens = from.Hyphens;
        var (number, top, wraps) = (from.Lines, LayoutUnit.Zero, default(double?));

        while (place is { } start && number < clamp)
        {
            cancellationToken.ThrowIfCancellationRequested();
            wraps ??= style.Text.TextWrapStyle == Keyword.Balance ? Balance(finder, text, around.Width, width) : width;
            var indent = IndentOf(text, start, isFirst: number == 0 && content.IsFirst, around.Width);

            if (finder.Find(start, wraps.Value, indent) is not { } end)
            {
                break;
            }

            number++;
            hyphens = end.Kind == LineBreakKind.Hyphen ? hyphens + 1 : 0;
            var next = end.IsLast ? default(int?) : end.Place;
            var isRightToLeft = text.IsRightToLeftAt(start);
            IReadOnlyList<TextRun> ellipsis = [];

            if (number == clamp && next is { } after && finder.Find(after, width, 0) is not null)
            {
                (next, ellipsis) = (null, WriteEllipsis(Ellipsis, style, isRightToLeft));
            }
            else if (!LineFinder.Fits(end.Width, width) && style.Box.OverflowX != Keyword.Visible)
            {
                ellipsis = WriteEllipsis(style.Decoration.TextOverflow is ListValue { Items: [_, var last, ..] } ? last : style.Decoration.TextOverflow, style, isRightToLeft);
            }

            var shown = default(double?);

            if (ellipsis.Count > 0 && text.IsTurned)
            {
                // What has no room is known once the line is in the order it is drawn in: it may be the first letters of a text.
                (shown, end) = (width - LineFonts.WidthOf(ellipsis), end with { Kind = LineBreakKind.Emergency, Width = Math.Min(end.Width, width) });
            }
            else if (ellipsis.Count > 0)
            {
                end = Shorten(finder, text, start, end, width, indent, LineFonts.WidthOf(ellipsis));
            }

            var line = builder.Build(start, end, indent, ellipsis, shown, new InlinePlace(next is { } place2 ? text.PlaceOf(place2) : content.Text.Length + 1, number, hyphens));
            Tell();
            place = next;

            // A space that hangs is drawn where there is no room for it, and is not counted.
            var room = around.Width - LayoutUnit.Of(indent);
            var taken = LineFinder.Fits(end.Width, width) ? LayoutUnit.Shorter(line.Width, room) : line.Width;

            if (next is null)
            {
                content.Lines = null;
            }

            var left = LeftOf(style, around, indent, taken, end.Kind == LineBreakKind.Forced, isRightToLeft);

            // What is not counted goes out at the end of the line.
            yield return new PlacedLine(isRightToLeft ? left + taken - line.Width : left, top, line);

            top += line.Height;
        }

        content.Lines = null;
    }

    /// <inheritdoc/>
    public void Dispose() => _shaper.Dispose();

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
            var (lines, place) = (0, 0);

            while (finder.Find(place, available, IndentOf(text, place, isFirst: lines == 0 && text.Content.IsFirst, around)) is { } end)
            {
                lines++;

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

    /// <summary>Gives where the text of a line starts, from the left of its block (CSS Text 3, section 7.1).</summary>
    private static LayoutUnit LeftOf(ComputedStyle style, in ContainingBlock around, double indent, LayoutUnit width, bool isEnded, bool isRightToLeft)
    {
        var text = style.Text;
        var align = isEnded && text.TextAlignLast != Keyword.Auto ? text.TextAlignLast : text.TextAlign;
        var before = LayoutUnit.Of(indent);
        var room = around.Width - before - width;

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
