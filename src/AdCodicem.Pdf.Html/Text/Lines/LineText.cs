using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>The text of a block as its lines are made of it: in the case it is drawn in, with what a line may do after each character, and the glyphs of the part the lines are at.</summary>
/// <remarks>
/// <para>
/// What is known of each character is small, and kept for the whole text. Glyphs are not: they are made some four thousand characters at a time, and let go once the lines have gone past them, so that a
/// text of a thousand pages holds those of a few. Where the text is cut for that depends on the text alone, whatever line asks.
/// </para>
/// <para>Places are in the text as it is drawn, which a letter with a capital of two makes longer (<see cref="PlaceOf"/>).</para>
/// </remarks>
internal sealed class LineText
{
    /// <summary>How many characters have their glyphs at most before the line that is made, which those after it may then go back to.</summary>
    internal const int MostKept = 2 * TextShaper.MostShaped;

    private const char SoftHyphen = '\u00AD';

    private static readonly SearchValues<char> Ends = SearchValues.Create("\n\v\f\u0085\u2028\u2029");
    private static readonly SearchValues<char> Objects = SearchValues.Create("\t\n\v\f\u0085\u2028\u2029");

    /// <summary>What each part of the text is shaped as, but for the tabs and the ends of lines in it, which have no glyph: the lines give them their width.</summary>
    private readonly List<TextPart> _parts = [];
    private readonly byte[] _levels;

    /// <summary>Where the direction of the paragraphs changes from that of the block, then back; null where nothing is read from right to left.</summary>
    private readonly IReadOnlyList<int>? _turns;

    /// <summary>The level of each item that starts or ends an isolate; empty where none does.</summary>
    private readonly byte[] _bounds;

    /// <summary>The place in the content of each character drawn; null where they are the same.</summary>
    private readonly List<int>? _places;

    /// <summary>Where the text is cut for its glyphs: each part goes from one to the next.</summary>
    private readonly List<int> _cuts = [0];

    /// <summary>Of each character that has its glyphs, how far its start is from that of the text, in CSS pixels; and that of the end.</summary>
    private double[] _across = [0];
    private (LayoutUnit Width, int Item)? _lastShown;

    /// <summary>Where what has its glyphs starts and ends, and the part of <see cref="_parts"/> at the end, with how much of it is before.</summary>
    private int _from;
    private int _to;
    private int _part;
    private int _partUsed;

    /// <summary>Reads a content.</summary>
    /// <param name="content">The content.</param>
    public LineText(InlineContent content)
    {
        Content = content;
        var items = content.Items;
        (Starts, Around) = (new int[items.Count], new InlineLevel?[items.Count]);
        (Text, _places) = Rewrite();
        _levels = new byte[Text.Length];
        Marks = new LineMarks[Text.Length];
        ReadItems(ReadBreaks());
        _turns = LineLevels.Find(this, _levels, out _bounds);
    }

    /// <summary>Gets what it is of.</summary>
    public InlineContent Content { get; }

    /// <summary>Gets the text, in the case it is drawn in.</summary>
    public string Text { get; }

    /// <summary>Gets where each item starts.</summary>
    public int[] Starts { get; }

    /// <summary>Gets the innermost inline box open before each item; null for none.</summary>
    public InlineLevel?[] Around { get; }

    /// <summary>Gets what is known of each character.</summary>
    public LineMarks[] Marks { get; }

    /// <summary>Gets whether something in it is read from right to left: what is on a line is then not drawn in the order it is read.</summary>
    public bool IsTurned => _turns is not null;

    /// <summary>Gets whether a style of it has words cut where no character of them says so.</summary>
    public bool IsHyphenated { get; private set; }

    /// <summary>Gets the glyphs of the part the lines are at, in the order the text is read.</summary>
    public List<TextRun> Runs { get; } = [];

    /// <summary>Gets how many characters there is room for the places of.</summary>
    internal int Room => _across.Length;

    /// <summary>Gives the level of a character: it is read from right to left where that is odd (UAX #9).</summary>
    /// <param name="place">Its place.</param>
    /// <returns>The level.</returns>
    public byte LevelAt(int place) => _levels[place];

    /// <summary>Gives the level of what parts an isolate from the text around it, where an item starts or ends one.</summary>
    /// <param name="item">The item, by its place among the others.</param>
    /// <returns>The level; null for an item that parts nothing.</returns>
    public byte? BoundAt(int item) => _bounds.Length == 0 || _bounds[item] == LineLevels.NoLevel ? null : _bounds[item];

    /// <summary>Gives whether the paragraph that a line is in goes from right to left.</summary>
    /// <param name="place">Where the line starts.</param>
    /// <returns>Whether it does.</returns>
    public bool IsRightToLeftAt(int place)
    {
        var isOther = false;

        if (_turns is { Count: > 0 })
        {
            var (low, high) = (0, _turns.Count);

            while (low < high)
            {
                var middle = (low + high) >>> 1;
                (low, high) = _turns[middle] <= place ? (middle + 1, high) : (low, middle);
            }

            isOther = (low & 1) != 0;
        }

        return Content.Style.IsRightToLeft != isOther;
    }

    /// <summary>Gives where a place is in the text of the content.</summary>
    /// <param name="place">The place in the text drawn: one a line may end at.</param>
    /// <returns>The place.</returns>
    public int PlaceOf(int place) => _places is null ? place : place == Text.Length ? Content.Text.Length : _places[place];

    /// <summary>Gives where a place of the content is in the text drawn.</summary>
    /// <param name="place">The place in the text of the content.</param>
    /// <returns>The place.</returns>
    public int Find(int place)
    {
        if (_places is null)
        {
            return place;
        }

        var (low, high) = (0, _places.Count);

        while (low < high)
        {
            var middle = (low + high) >>> 1;
            (low, high) = _places[middle] < place ? (middle + 1, high) : (low, middle);
        }

        return low;
    }

    /// <summary>Gives where an item ends.</summary>
    /// <param name="item">The item, by its place among the others.</param>
    /// <returns>The place.</returns>
    public int EndOf(int item) => Starts[item] + Content.Items[item] switch
    {
        InlineText => (item + 1 < Starts.Length ? Starts[item + 1] : Text.Length) - Starts[item],
        InlineAtomic => 1,
        InlineStart or InlineEnd or InlineAside or InlineClear => 0,
    };

    /// <summary>Gives the first item of a line: what ends where the line before does is of that one.</summary>
    /// <param name="place">Where the line starts.</param>
    /// <returns>The item, by its place among the others; how many there are where there is none.</returns>
    public int ItemAt(int place)
    {
        if (place == 0)
        {
            return 0;
        }

        var (low, high) = (0, Starts.Length);

        while (low < high)
        {
            var middle = (low + high) >>> 1;
            (low, high) = EndOf(middle) < place ? (middle + 1, high) : (low, middle);
        }

        // What ends here is a text or a box of the line before, then the inline boxes that end with it.
        while (low < Starts.Length && (Content.Items[low] is InlineEnd || Starts[low] < place) && EndOf(low) == place)
        {
            low++;
        }

        return low;
    }

    /// <summary>Gives the first item of the line after another: what is out of the flow where that one ends is with it, unless a character ends it, which that comes after. So are the inline
    /// boxes that start there and have nothing to show, as browsers have it: a float in a link is beside the word before.</summary>
    /// <param name="end">Where the other ends.</param>
    /// <returns>The item, by its place among the others, which is the last of the line that ends where its text goes on; how many there are where there is none.</returns>
    public int ItemAfter(in LineEnd end)
    {
        if (end.IsLast)
        {
            return Starts.Length;
        }

        var item = ItemAt(end.Place);

        if (end.Kind == LineBreakKind.Forced)
        {
            return item;
        }

        while (item < Starts.Length && (Content.Items[item] is InlineAside or InlineEnd ? item + 1 : EmptyEnd(item)) is var next && next > item)
        {
            item = next;
        }

        return item;
    }

    /// <summary>Gives the last item that has a line be there: a text, a box, or what is around one. It is looked for once, however many pages the lines are on.</summary>
    /// <param name="width">How wide the block is.</param>
    /// <returns>The item, by its place among the others; -1 for none.</returns>
    public int LastShownIn(LayoutUnit width)
    {
        if (_lastShown is not { } known || known.Width != width)
        {
            _lastShown = known = (width, FindLastShown(width));
        }

        return known.Item;
    }

    private int FindLastShown(LayoutUnit width)
    {
        var items = Content.Items;

        for (var index = items.Count - 1; index >= 0; index--)
        {
            var isShown = items[index] switch
            {
                InlineText or InlineAtomic => true,
                InlineStart { Box: var box } => InlineEdges.Of(box.Style, width) != default,
                InlineEnd { Box: var box } => InlineEdges.Of(box.Style, width) != default,
                InlineAside or InlineClear => false,
            };

            if (isShown)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Gives the item after an inline box that has nothing but floats in it.</summary>
    /// <returns>The item, by its place among the others; the one given where that starts no such box.</returns>
    private int EmptyEnd(int item)
    {
        var depth = 0;

        for (var index = item; index < Starts.Length; index++)
        {
            switch (Content.Items[index])
            {
                case InlineStart { Box.Style: var style } when InlineEdges.Of(style, null) == default:
                    depth++;
                    break;

                case InlineEnd when --depth == 0:
                    return index + 1;

                case InlineEnd or InlineAside { Box.Placing: BoxPlacing.Float } when depth > 0:
                    break;

                default:
                    return item;
            }
        }

        return item;
    }

    /// <summary>Gives the first item that is not on a line.</summary>
    /// <param name="end">Where the line ends.</param>
    /// <param name="next">The first item of the line after it.</param>
    /// <returns>The item, by its place among the others: a text that goes on is on both.</returns>
    public int PastOf(in LineEnd end, int next) => next < Starts.Length && Starts[next] < end.Place ? next + 1 : next;

    /// <summary>Gives the end of what a reader sees as one character.</summary>
    /// <param name="place">Its start.</param>
    /// <returns>The place after it.</returns>
    public int NextCharacter(int place)
    {
        while (place < Text.Length && (Marks[place] & LineMarks.ClusterEnd) == 0)
        {
            place++;
        }

        return Math.Min(place + 1, Text.Length);
    }

    /// <summary>Gives the start of what a reader sees as one character.</summary>
    /// <param name="place">Its end, which is not the start of the text.</param>
    /// <returns>The place.</returns>
    public int LastCharacter(int place)
    {
        place--;

        while (place > 0 && (Marks[place - 1] & LineMarks.ClusterEnd) == 0)
        {
            place--;
        }

        return place;
    }

    /// <summary>Gives how far a character is from the start of the text, once it has its glyphs.</summary>
    /// <param name="place">Its place.</param>
    /// <returns>The distance, in CSS pixels. Within what is drawn by one glyph, it is a share of it.</returns>
    public double AcrossTo(int place) => _across[place - _from];

    /// <summary>Gives the run a character is in, once it has its glyphs.</summary>
    /// <param name="place">Its place.</param>
    /// <returns>The run, by its place in <see cref="Runs"/>: the first that ends past it.</returns>
    public int RunAt(int place)
    {
        var (low, high) = (0, Runs.Count);

        while (low < high)
        {
            var middle = (low + high) >>> 1;
            (low, high) = Runs[middle].End <= place ? (middle + 1, high) : (low, middle);
        }

        return low;
    }

    /// <summary>Gives whether the text can be parted at a place without being shaped again.</summary>
    /// <param name="place">The place, which has its glyphs on both sides.</param>
    /// <returns>Whether it can.</returns>
    public bool IsSafeAt(int place) => RunAt(place) is var run && (run == Runs.Count || Runs[run].Start >= place || Runs[run].Shaped.IsSafeToBreakAt(place - Runs[run].Start));

    /// <summary>Lets go of the glyphs before a line, and comes back to them where the line is before.</summary>
    /// <param name="place">Where the line starts.</param>
    public void StartAt(int place)
    {
        if (place >= _from && place - _from <= MostKept)
        {
            return;
        }

        var cut = place;

        if (place < _from || place >= _to)
        {
            while (_cuts[^1] <= place && _cuts[^1] < Text.Length)
            {
                _cuts.Add(CutAfter(_cuts[^1]));
            }

            var index = _cuts.BinarySearch(place);
            cut = _cuts[index < 0 ? ~index - 1 : index];
            Runs.Clear();
            SeekPart(cut);
            (_from, _to) = (cut, cut);
            _across[0] = 0;

            return;
        }

        var gone = RunAt(place);

        if (gone < Runs.Count)
        {
            // An end of a line and a tab are in no run: the line may start at one.
            var start = Math.Min(Runs[gone].Start, place);
            Runs.RemoveRange(0, gone);
            _across.AsSpan(start - _from, _to - start + 1).CopyTo(_across);
            _from = start;
        }
    }

    /// <summary>Has the glyphs made up to a character, and some after it.</summary>
    /// <param name="place">Its place.</param>
    /// <param name="shaper">What makes them.</param>
    /// <param name="cancellationToken">What stops it.</param>
    public void ShapeTo(int place, TextShaper shaper, CancellationToken cancellationToken)
    {
        while (_to <= place && _to < Text.Length)
        {
            var known = _cuts.BinarySearch(_to);

            if (known == _cuts.Count - 1)
            {
                _cuts.Add(CutAfter(_to));
            }

            Shape(_cuts[known + 1], shaper, cancellationToken);
        }
    }

    private static LineBreakStyle BreakStyleOf(ComputedStyle style, string language) => new(
        style.Text.WordBreak switch
        {
            Keyword.BreakAll => WordBreak.BreakAll,
            Keyword.KeepAll => WordBreak.KeepAll,
            _ => WordBreak.Normal,
        },
        style.Text.LineBreak switch
        {
            Keyword.Loose => LineStrictness.Loose,
            Keyword.Strict => LineStrictness.Strict,
            Keyword.Anywhere => LineStrictness.Anywhere,
            _ => LineStrictness.Normal,
        },
        style.Text.Hyphens == Keyword.None,
        ShapingLanguage.Of(language) is ['z', 'h', ..] or "ja");

    /// <summary>Gives what a line may do at a place, as the style of the innermost box around both sides of it has it.</summary>
    internal static LineMarks Ask(LineMarks marks, ComputedStyle style)
    {
        var text = style.Text;
        var kind = (LineBreakKind)(marks & LineMarks.Break);
        var others = marks & ~(LineMarks.Break | LineMarks.IsAnywhere);

        if (kind is LineBreakKind.None or LineBreakKind.Forced)
        {
            return marks;
        }

        if (text.TextWrapMode == Keyword.Nowrap)
        {
            return others;
        }

        if (kind != LineBreakKind.Emergency)
        {
            return marks;
        }

        if (text.Hyphens == Keyword.Auto)
        {
            (marks, others) = (marks | LineMarks.Hyphenates, others | LineMarks.Hyphenates);
        }

        return text.OverflowWrap == Keyword.Anywhere || text.WordBreak == Keyword.BreakWord ? marks | LineMarks.IsAnywhere
            : text.OverflowWrap == Keyword.BreakWord ? marks
            : others;
    }

    /// <summary>Writes the text in the case its styles ask for, and where each item starts in it. Gives it, and the place of each character, or null where nothing changes.</summary>
    private (string Text, List<int>? Places) Rewrite()
    {
        var items = Content.Items;
        var isAsked = false;

        foreach (var item in items)
        {
            isAsked |= item is InlineText text && LetterCase.IsAsked(text.Style);
        }

        var written = isAsked ? new StringBuilder(Content.Text.Length) : null;
        List<int>? places = isAsked ? new(Content.Text.Length) : null;
        var (level, at) = (Content.Around, 0);

        for (var index = 0; index < items.Count; index++)
        {
            (Starts[index], Around[index]) = (at, level);

            switch (items[index])
            {
                case InlineStart start:
                    level = new InlineLevel(start.Box, level);
                    break;

                case InlineEnd:
                    level = level!.Outer;
                    break;

                case InlineAtomic atomic:
                    written?.Append(Content.Text[atomic.Start]);
                    places?.Add(atomic.Start);
                    at++;
                    break;

                case InlineText text when written is not null:
                    LetterCase.Write(Content.Text, text, written, places!);
                    at = written.Length;
                    break;

                case InlineText text:
                    at += text.Length;
                    break;
            }
        }

        return written is null || written.Equals(Content.Text) ? (Content.Text, null) : (written.ToString(), places);
    }

    /// <summary>Finds where the lines may end, by the rules of each text.</summary>
    private LineBreakKind[] ReadBreaks()
    {
        var breaks = new LineBreakKind[Text.Length];
        var runs = new List<LineBreakRun>(Content.Items.Count);

        foreach (var (index, item) in Content.Items.Index())
        {
            switch (item)
            {
                case InlineText text:
                    runs.Add(new LineBreakRun(EndOf(index), BreakStyleOf(text.Style, text.Source.Language)));
                    break;

                case InlineAtomic { Box: PageTotalBox total }:
                    runs.Add(new LineBreakRun(EndOf(index), BreakStyleOf(total.Style, total.Source.Language)));
                    break;

                case InlineAtomic:
                    runs.Add(new LineBreakRun(EndOf(index), default));
                    break;

                case InlineStart or InlineEnd or InlineAside or InlineClear:
                    break;
            }
        }

        LineBreaks.Find(Text, CollectionsMarshal.AsSpan(runs), breaks);

        return breaks;
    }

    /// <summary>Reads what is over the text: what its glyphs are asked by, and what each style says of the ends of lines.</summary>
    private void ReadItems(LineBreakKind[] breaks)
    {
        var items = Content.Items;
        var kind = TextPartKind.Joined;

        // The last character read, and the innermost box that is around it and around what comes next.
        var (last, around) = (-1, Content.Style);

        for (var index = 0; index < items.Count; index++)
        {
            switch (items[index])
            {
                case InlineStart start:
                    var (border, box) = (start.Box.Style.Border, start.Box.Style.Box);
                    kind = start.Box.Style.IsRightToLeft ? Part(kind, box, border.BorderRightWidth, box.PaddingRight, box.MarginRight) : Part(kind, box, border.BorderLeftWidth, box.PaddingLeft, box.MarginLeft);
                    break;

                case InlineEnd end:
                    (border, box) = (end.Box.Style.Border, end.Box.Style.Box);
                    kind = end.Box.Style.IsRightToLeft ? Part(kind, box, border.BorderLeftWidth, box.PaddingLeft, box.MarginLeft) : Part(kind, box, border.BorderRightWidth, box.PaddingRight, box.MarginRight);
                    around = Around[index]!.Outer?.Box.Style ?? Content.Style;
                    break;

                case InlineAtomic:
                    Enter();
                    var own = Around[index]?.Box.Style ?? Content.Style;
                    _parts.Add(new TextPart(1, own, string.Empty, TextPartKind.Object));
                    Marks[Starts[index]] = MarksOf(breaks[Starts[index]]);
                    (last, around) = (Starts[index], own);
                    break;

                case InlineText text:
                    Enter();
                    var (from, to) = (Starts[index], EndOf(index));

                    if (from < to)
                    {
                        _parts.Add(new TextPart(to - from, text.Style, text.Source.Language, kind));
                    }

                    ReadText(text.Style, from, to, breaks);
                    (last, around, kind) = (to - 1, text.Style, TextPartKind.Joined);
                    break;
            }
        }

        foreach (var wrap in Content.Wraps)
        {
            var space = Find(wrap) - 1;

            if (breaks[space] == LineBreakKind.Opportunity)
            {
                Marks[space] = (Marks[space] & ~LineMarks.Break) | MarksOf(LineBreakKind.Opportunity);
            }
        }

        for (var at = 1; at < Marks.Length; at++)
        {
            IsHyphenated |= (Marks[at - 1] & LineMarks.Hyphenates) != 0;

            // A space that would be lost, or go out of the line, never starts one; nor does a soft hyphen, which shows nothing there.
            if (((Marks[at] & (LineMarks.Lost | LineMarks.Hangs)) != 0 || Text[at] == SoftHyphen) && !IsEnd(Text[at - 1]))
            {
                Marks[at - 1] &= ~(LineMarks.Break | LineMarks.IsAnywhere);
            }
        }

        // The end of the text is that of a line, whatever is after it: no line has to end there, but the last.
        if (last >= 0 && !IsEnd(Text[last]))
        {
            Marks[last] &= ~LineMarks.Break;
        }

        void Enter()
        {
            // A space is where its own style says, which those around it have no say in (CSS Text 3, section 5.1).
            if (last >= 0 && Text[last] is not (' ' or '\t'))
            {
                Marks[last] = Ask(Marks[last], around);
            }
        }
    }

    /// <summary>Gives whether a character ends its line wherever it is, and is not drawn: those of the classes BK, LF and NL (CSS Text 3, section 5.1).</summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsEnd(char character) => Ends.Contains(character);

    /// <summary>Adds a part, or what each tab and each end of a line in it leave of it, which have no glyph. That is found as the glyphs are made: a text may have as many as it has characters.</summary>
    private void AddWithoutObjects(List<TextPart> parts, TextPart part, int from)
    {
        for (var to = from + part.Length; from < to; part = part with { Kind = TextPartKind.Joined })
        {
            var length = Text.AsSpan(from, to - from).IndexOfAny(Objects);

            if (length == 0)
            {
                parts.Add(new TextPart(length = 1, part.Style, string.Empty, TextPartKind.Object));
            }
            else
            {
                parts.Add(part with { Length = length = length < 0 ? to - from : length });
            }

            from += length;
        }
    }

    private void ReadText(ComputedStyle style, int from, int to, LineBreakKind[] breaks)
    {
        var text = style.Text;
        var wraps = text.TextWrapMode != Keyword.Nowrap;
        var isLost = text.WhiteSpaceCollapse is Keyword.Collapse or Keyword.PreserveBreaks;
        var space = isLost ? LineMarks.Lost
            : wraps && text.WhiteSpaceCollapse != Keyword.BreakSpaces ? LineMarks.Hangs
            : LineMarks.None;

        for (var at = from; at < to; at++)
        {
            var marks = MarksOf(breaks[at]);

            if (_places is not null && at + 1 < Text.Length && _places[at] == _places[at + 1])
            {
                // Letters a single one is drawn by are as one.
                marks = LineMarks.None;
            }

            if (Text[at] is ' ' or '\t')
            {
                marks |= space;

                if (text.WhiteSpaceCollapse == Keyword.BreakSpaces && at + 1 < Text.Length && !IsEnd(Text[at + 1]))
                {
                    marks = MarksOf(LineBreakKind.Opportunity);
                }
            }

            // The last is asked with what comes after it, but for a space.
            Marks[at] = at < to - 1 || Text[at] is ' ' or '\t' ? Ask(marks, style) : marks;
        }
    }

    private static LineMarks MarksOf(LineBreakKind kind) => (LineMarks)kind | (kind == LineBreakKind.None ? LineMarks.None : LineMarks.ClusterEnd);

    /// <summary>Gives how the text in an inline box is parted from the text around it by what a side of it has: letters are then not drawn together across it (CSS Text 3, section 7.3).</summary>
    private static TextPartKind Part(TextPartKind kind, BoxGroup box, double border, StyleValue padding, StyleValue margin)
    {
        if (kind == TextPartKind.Isolated || box.UnicodeBidi is Keyword.Isolate or Keyword.IsolateOverride or Keyword.Plaintext)
        {
            return TextPartKind.Isolated;
        }

        return border != 0 || !IsNone(padding) || !IsNone(margin) || box.VerticalAlign is not KeywordValue { Keyword: Keyword.Baseline } ? TextPartKind.Apart : kind;

        static bool IsNone(StyleValue value) => value is LengthValue { Pixels: 0 } or PercentageValue { Percent: 0 } or KeywordValue;
    }

    /// <summary>Gives where the text is cut next for its glyphs: after the end of a line that is forced, a space, or else anything a line may end after.</summary>
    private int CutAfter(int start)
    {
        if (Text.Length - start <= TextShaper.MostShaped)
        {
            return Text.Length;
        }

        var text = Text.AsSpan(start, TextShaper.MostShaped);
        var cut = text.LastIndexOfAny(Ends) + 1;
        cut = cut > 0 ? cut : text.LastIndexOf(' ') + 1;

        for (var at = text.Length; cut == 0 && at > 0; at--)
        {
            cut = (Marks[start + at - 1] & LineMarks.ClusterEnd) != 0 ? at : 0;
        }

        return start + (cut > 0 ? cut : char.IsHighSurrogate(text[^1]) ? text.Length - 1 : text.Length);
    }

    private void SeekPart(int place)
    {
        // From where it is: there are as many parts as a document likes, and the lines come back here page after page.
        var start = _to - _partUsed;

        while (start > place)
        {
            start -= _parts[--_part].Length;
        }

        while (_part < _parts.Count && place - start >= _parts[_part].Length)
        {
            start += _parts[_part++].Length;
        }

        _partUsed = place - start;
    }

    /// <summary>Makes the glyphs from where there are none yet to a place.</summary>
    private void Shape(int to, TextShaper shaper, CancellationToken cancellationToken)
    {
        var parts = new List<TextPart>();

        for (var at = _to; at < to;)
        {
            var part = _parts[_part];
            var length = Math.Min(part.Length - _partUsed, to - at);

            // The rest of a part joins what was read of it.
            AddWithoutObjects(parts, part with { Length = length, Kind = _partUsed == 0 ? part.Kind : TextPartKind.Joined }, at);
            at += length;
            (_part, _partUsed) = _partUsed + length == part.Length ? (_part + 1, 0) : (_part, _partUsed + length);
        }

        var first = Runs.Count;
        shaper.Shape(Text.AsMemory(), _to, _levels, CollectionsMarshal.AsSpan(parts), Runs, cancellationToken);

        if (to - _from + 1 > _across.Length)
        {
            Array.Resize(ref _across, Math.Max(to - _from + 1, 2 * _across.Length));
        }

        var across = _across.AsSpan(_to - _from, to - _to + 1);
        var start = across[0];
        across.Clear();

        foreach (var run in CollectionsMarshal.AsSpan(Runs)[first..])
        {
            Measure(run, across.Slice(run.Start - _to, run.Length));
        }

        for (var at = 0; at < across.Length; at++)
        {
            (across[at], start) = (start, start + across[at]);
        }

        _to = to;
    }

    /// <summary>Writes how wide each character of a run is: those drawn together have each a share.</summary>
    private static void Measure(TextRun run, Span<double> widths)
    {
        var glyphs = run.Shaped.Run.Glyphs;
        var scale = run.Size / run.Shaped.Run.Face.UnitsPerEm;
        widths.Fill(double.NaN);

        for (var glyph = 0; glyph < glyphs.Length; glyph++)
        {
            ref var width = ref widths[glyphs[glyph].Cluster];
            width = (double.IsNaN(width) ? run.LetterSpacing : width) + (glyphs[glyph].Advance * scale);
        }

        for (var at = 0; at < widths.Length;)
        {
            var next = at + 1;

            while (next < widths.Length && double.IsNaN(widths[next]))
            {
                next++;
            }

            widths[at..next].Fill(double.IsNaN(widths[at]) ? 0 : widths[at] / (next - at));
            at = next;
        }
    }
}
