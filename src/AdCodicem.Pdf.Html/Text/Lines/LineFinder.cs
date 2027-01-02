using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Finds where each line of a text ends: the first that fits, as late as it can (CSS Text 3, section 5).</summary>
/// <remarks>
/// A line is read once, from its start to the first place it does not fit at, and no more than one word past its end: what it costs is what its length does. The widths are those of the text shaped
/// whole; where a line ends across what is drawn together, its last letters are shaped again, when the two may not say the same.
/// </remarks>
/// <param name="context">The text, and what is in it.</param>
internal sealed class LineFinder(LineContext context)
{
    /// <summary>What a sum of widths may be over by, which is none to see: the last of what a length of the layout counts.</summary>
    private const double Slack = 1d / 64;

    /// <summary>How many letters at the start of a line are shaped again at most, and how many times its last are: a font may say that none of its letters can be parted from the next, and a spacing may
    /// bring all of them to the end of the line. Past that a line may be some hundredths of a letter too long.</summary>
    private const int MostHead = 64;
    private const int MostTails = 64;

    /// <summary>How many places with no room for their hyphen are passed for the rest of a word to fit: letters that take no room would have each line read them all. No word has room for so many.</summary>
    private const int MostTight = 16;

    /// <summary>How many characters with no place for a line to end at are gone back over for a word to cut: more are no words, and would be gone over again on each line.</summary>
    private const int MostSeen = 2 * WordHyphens.LongestWord;

    private double _available;
    private int _start;
    private FindMode _mode;

    /// <summary>How far the line has gone, with the white space at its end that is not counted, and how much that is.</summary>
    private double _across;
    private double _hung;

    /// <summary>What the boxes open there are to add at the end of the line.</summary>
    private double _cloned;

    /// <summary>Where what the line shows ends, so far.</summary>
    private int _shown;

    /// <summary>What the first letters of the line, shaped as those of one, take more than where they are in the text.</summary>
    private double _head;

    /// <summary>How many times the last letters were shaped again.</summary>
    private int _tails;

    private LineEnd? _last;
    private LineEnd? _emergency;

    /// <summary>The first place where there is room for the letters, and not for the hyphen that would be after them.</summary>
    private LineEnd? _tight;
    private int _tights;
    private LineEnd? _found;

    /// <summary>How far the line goes after each character since the last place it may end at, what the boxes open there add in, where a word may have to be cut: no more of them than two words have.</summary>
    private readonly double[] _seen = new double[MostSeen];
    private int _seenFrom;
    private int _seenCount;

    /// <summary>The word looked for last, and the hyphen: each line of a long word asks for the same.</summary>
    private (int Start, int End, bool IsWord) _word;
    private (ComputedStyle? Style, string Language, double Width) _hyphen = (null, string.Empty, 0);

    /// <summary>Whether the line may end with a hyphen, and whether that may be where no character says so.</summary>
    private bool _mayHyphenate;
    private bool _mayCut;

    /// <summary>A place the line may end at, until it is known what ends with it.</summary>
    private (int Place, LineBreakKind Kind, int Item)? _pending;

    /// <summary>What takes note of the floats the line comes to; null where they are of no matter.</summary>
    private ILineAsides? _asides;

    /// <summary>Gets the text.</summary>
    public LineText Text => context.Text;

    /// <summary>Gives whether something fits, but for what is too little to see.</summary>
    /// <param name="width">How wide it is.</param>
    /// <param name="available">How wide it may be.</param>
    /// <returns>Whether it does.</returns>
    public static bool Fits(double width, double available) => width - available <= Slack;

    /// <summary>Finds the end of a line.</summary>
    /// <param name="start">Where it starts.</param>
    /// <param name="available">How wide it may be.</param>
    /// <param name="indent">What is before its text, which is in that width.</param>
    /// <param name="mayHyphenate">Whether it may end with a hyphen.</param>
    /// <returns>Where it ends; null where no line is left.</returns>
    public LineEnd? Find(int start, double available, double indent, bool mayHyphenate) => Find(start, context.Text.ItemAt(start), available, indent, mayHyphenate, asides: null);

    /// <summary>Finds the end of a line that may have floats in it.</summary>
    /// <param name="start">Where it starts.</param>
    /// <param name="item">The first item on it.</param>
    /// <param name="available">How wide it may be.</param>
    /// <param name="indent">What is before its text, which is in that width.</param>
    /// <param name="mayHyphenate">Whether it may end with a hyphen.</param>
    /// <param name="asides">What says how much of it they take.</param>
    /// <returns>Where it ends; null where no line is left.</returns>
    public LineEnd? Find(int start, int item, double available, double indent, bool mayHyphenate, ILineAsides? asides)
    {
        _asides = asides;
        var end = Find(start, item, available, indent, mayHyphenate, FindMode.Line);
        _asides = null;

        return end;
    }

    /// <summary>Finds the end of the shortest line there can be.</summary>
    /// <param name="start">Where it starts.</param>
    /// <param name="indent">What is before its text.</param>
    /// <param name="mayHyphenate">Whether it may end with a hyphen.</param>
    /// <returns>Where it ends; null where no line is left.</returns>
    public LineEnd? FindLeast(int start, double indent, bool mayHyphenate) => Find(start, context.Text.ItemAt(start), double.NegativeInfinity, indent, mayHyphenate, FindMode.Least);

    /// <summary>Finds how much of a line there is room for where the rest is not shown: as many characters as fit, which may be none.</summary>
    /// <param name="start">Where the line starts.</param>
    /// <param name="available">How wide that may be.</param>
    /// <param name="indent">What is before its text, which is in that width.</param>
    /// <returns>Where what is shown ends.</returns>
    public int Clip(int start, double available, double indent) => Find(start, context.Text.ItemAt(start), available, indent, mayHyphenate: false, FindMode.Clip) is { } end ? end.Shown : start;

    private LineEnd? Find(int start, int item, double available, double indent, bool mayHyphenate, FindMode mode)
    {
        var text = context.Text;
        var items = text.Content.Items;
        (_available, _start, _mode) = (available, start, mode);
        (_across, _hung, _cloned, _shown, _head) = (indent, 0, 0, start, 0);
        (_tails, _tights) = (0, 0);
        (_last, _emergency, _tight, _found, _pending) = (null, null, null, null, null);
        (_mayHyphenate, _mayCut) = (mayHyphenate, mayHyphenate && text.IsHyphenated);
        (_seenFrom, _seenCount) = (start, 0);
        text.StartAt(start);
        var isEmpty = true;

        if (item < items.Count && text.Around[item] is { } around)
        {
            var open = context.OpenOf(around);
            (_across, _cloned) = (indent + open.Start, open.End);
        }

        for (; item < items.Count; item++)
        {
            if (items[item] is not InlineEnd && Settle())
            {
                return _found;
            }

            switch (items[item])
            {
                case InlineStart { Box: var box }:
                    var edges = context.EdgesOf(box);
                    _across += edges.StartOf(box.Style.IsRightToLeft);
                    _cloned += LineContext.IsCloned(box) ? edges.EndOf(box.Style.IsRightToLeft) : 0;
                    isEmpty &= edges == default;
                    break;

                case InlineEnd { Box: var box }:
                    edges = context.EdgesOf(box);
                    _across += edges.EndOf(box.Style.IsRightToLeft);
                    _cloned -= LineContext.IsCloned(box) ? edges.EndOf(box.Style.IsRightToLeft) : 0;
                    isEmpty &= edges == default;

                    // A box that ends after a character ends on its line.
                    if (_seenCount is > 0 and <= MostSeen)
                    {
                        _seen[_seenCount - 1] = _across + _cloned;
                    }

                    break;

                case InlineAtomic:
                    isEmpty = false;
                    var place = text.Starts[item];
                    _across += context.WidthOf(item);
                    (_hung, _shown) = (0, place + 1);
                    See();
                    Offer(place, item);
                    break;

                case InlineAside when _asides is not null:
                    _available -= _asides.Meet(item, _across - _hung + _cloned, _available);
                    break;

                case InlineText:
                    isEmpty = false;

                    if (Read(item))
                    {
                        return _found;
                    }

                    break;
            }
        }

        // A line with nothing on it is none (CSS 2.2, section 9.4.2).
        if (isEmpty)
        {
            return null;
        }

        _pending = (text.Text.Length, LineBreakKind.Forced, item);
        Settle();

        return _found;
    }

    /// <summary>Goes over a text; gives whether the line ends in it.</summary>
    private bool Read(int item)
    {
        var text = context.Text;
        var (place, end) = (Math.Max(text.Starts[item], _start), text.EndOf(item));

        for (; place < end; place++)
        {
            if (_pending is not null && Settle())
            {
                return true;
            }

            context.ShapeTo(place);

            if (place == _start)
            {
                ReadHead();
            }

            var width = text.Text[place] == '\t' ? context.TabFrom(_across, context.TextAt(item).Style) : text.AcrossTo(place + 1) - text.AcrossTo(place);
            var marks = text.Marks[place];
            _across += width;

            if ((marks & (LineMarks.Lost | LineMarks.Hangs)) != 0)
            {
                _hung += width;
            }
            else if ((LineBreakKind)(marks & LineMarks.Break) != LineBreakKind.Hyphen && !LineText.IsEnd(text.Text[place]))
            {
                (_hung, _shown) = (0, place + 1);
            }

            See();
            Offer(place, item);
        }

        return false;
    }

    /// <summary>Shapes the first letters of a line again where the end of the one before parted what was drawn together.</summary>
    private void ReadHead()
    {
        var text = context.Text;

        if (text.IsSafeAt(_start))
        {
            return;
        }

        var run = text.Runs[text.RunAt(_start)];
        var next = _start + 1;

        while (next < run.End && next - _start < MostHead && !text.IsSafeAt(next))
        {
            next++;
        }

        _head = context.Cut(run, _start, next).Width - (text.AcrossTo(next) - text.AcrossTo(_start));
        _across += _head;
    }

    /// <summary>Keeps how far the line goes after a character, for a word to be cut there.</summary>
    private void See()
    {
        if (_mayCut && _seenCount++ is var index && index < MostSeen)
        {
            _seen[index] = _across + _cloned;
        }
    }

    /// <summary>Takes a place for one the line may end at, where it may.</summary>
    private void Offer(int place, int item)
    {
        var marks = context.Text.Marks[place];
        var kind = (LineBreakKind)(marks & LineMarks.Break);

        if (kind == LineBreakKind.Hyphen && !_mayHyphenate)
        {
            // It is a place between two letters as any other.
            marks = LineText.Ask((LineMarks)LineBreakKind.Emergency, context.TextAt(item).Style);
            kind = (LineBreakKind)(marks & LineMarks.Break);
        }

        if (kind == LineBreakKind.Emergency && _mode == FindMode.Least && (marks & LineMarks.IsAnywhere) == 0)
        {
            kind = LineBreakKind.None;
        }

        if (_mode == FindMode.Clip)
        {
            kind = kind == LineBreakKind.Forced ? kind : (marks & LineMarks.ClusterEnd) != 0 ? LineBreakKind.Emergency : LineBreakKind.None;
        }

        if (kind != LineBreakKind.None)
        {
            _pending = (place + 1, kind, item);
        }
    }

    /// <summary>Sees whether the line fits at the place offered, which is that of its end where it is the last it does not fit at; gives whether its end is known.</summary>
    private bool Settle()
    {
        if (_pending is not { } pending)
        {
            return false;
        }

        _pending = null;
        var (place, kind, item) = pending;

        // A space that is kept goes out of a line that is ended only as far as there is no room for it (CSS Text 3, section 4.1.2).
        if (kind == LineBreakKind.Forced && _mode != FindMode.Least && _hung > 0 && (context.Text.Marks[_shown] & LineMarks.Hangs) != 0)
        {
            _hung = Math.Clamp(_across + _cloned - _available, 0, _hung);
            _shown = LineText.IsEnd(context.Text.Text[place - 1]) ? place - 1 : place;
        }

        var (width, hyphen) = (_across - _hung + _cloned, 0d);

        if (kind == LineBreakKind.Hyphen)
        {
            var (style, language) = context.TextAt(item);
            hyphen = HyphenOf(style, language);
            width += hyphen;
        }

        // What the last letters take on their own changes by little: it is of no matter but where the line is about full.
        // A line with all the room there is ends only where it has to.
        if (_mode == FindMode.Least || (double.IsPositiveInfinity(_available) ? kind == LineBreakKind.Forced : Math.Abs(width - _available) < context.Style.Font.FontSize))
        {
            width += TailOf(_shown);
        }

        var end = new LineEnd(place, _shown, kind, width);
        var fits = Fits(width, _available);

        // The hyphen may have no room where the rest of the word has.
        if (kind == LineBreakKind.Hyphen && !fits && _tights < MostTight && Fits(width - hyphen, _available))
        {
            _tight ??= end;
            _tights++;

            return false;
        }

        if (kind == LineBreakKind.Forced || !fits)
        {
            var earlier = fits ? null : (_mayCut ? Cut(place, item) : null) ?? _last ?? _emergency ?? _tight;
            _found = earlier ?? (_mode == FindMode.Clip && !fits ? end with { Shown = _start } : end with { IsLast = item == context.Text.Content.Items.Count });
        }
        else if (kind == LineBreakKind.Emergency)
        {
            _emergency = end;
        }
        else
        {
            _last = end;
            (_seenFrom, _seenCount) = (place, 0);
        }

        return _found is not null;
    }

    /// <summary>Cuts a word of those after the last place the line may end at, as late as there is room for; the first of them, as early as it can be, where the shortest line is looked for.</summary>
    /// <param name="place">The place the line does not fit at.</param>
    /// <param name="item">What is before it.</param>
    /// <returns>Where the line ends; null where no word is cut.</returns>
    private LineEnd? Cut(int place, int item)
    {
        var text = context.Text;
        var least = default(LineEnd?);
        item = Math.Min(item, text.Starts.Length - 1);

        for (var at = place - 1; at >= _seenFrom && _seenCount <= MostSeen; at--)
        {
            var (start, end, isWord) = WordAt(at);

            if (!isWord)
            {
                at = start;
                continue;
            }

            item = TextBefore(at, item);
            var places = context.Hyphens.PlacesIn(text.Text.AsSpan(start, end - start), context.TextAt(item).Language);

            // Those past the end of the line are none of its own: a long word has many, on each of its lines.
            var past = places.BinarySearch(place - start);
            places = places[..(past < 0 ? ~past : past)];

            for (var index = 0; index < places.Length; index++)
            {
                var inWord = places[_mode == FindMode.Least ? index : places.Length - 1 - index];
                var cut = start + inWord;

                if (cut > _seenFrom && cut < place && (text.Marks[cut - 1] & LineMarks.Hyphenates) != 0 && CutAt(cut, TextBefore(cut - 1, item), inWord) is { } found)
                {
                    if (_mode != FindMode.Least)
                    {
                        return found;
                    }

                    least = found;
                    break;
                }
            }

            at = start;
        }

        return least;
    }

    /// <summary>Gives the word a character is in, as <see cref="WordHyphens.TryFind"/> does: all the characters of what it finds have the same answer, those of a word too long included.</summary>
    private (int Start, int End, bool IsWord) WordAt(int at)
    {
        if (at < _word.Start || at >= _word.End)
        {
            var isWord = WordHyphens.TryFind(context.Text.Text, at, out var start, out var end);
            _word = (start, end, isWord);
        }

        return _word;
    }

    /// <summary>Gives how wide the hyphen of a word is.</summary>
    private double HyphenOf(ComputedStyle style, string language)
    {
        if (!ReferenceEquals(_hyphen.Style, style) || _hyphen.Language != language)
        {
            _hyphen = (style, language, LineFonts.WidthOf(context.Fonts.HyphenOf(style, language)));
        }

        return _hyphen.Width;
    }

    /// <summary>Gives the text a character is in, which is before something or is it.</summary>
    private int TextBefore(int place, int item)
    {
        while (context.Text.Starts[item] > place || context.Text.Content.Items[item] is InlineStart or InlineEnd or InlineAside or InlineClear)
        {
            item--;
        }

        return item;
    }

    /// <summary>Ends the line within a word; gives null where its style does not let it be cut there, or there is no room.</summary>
    private LineEnd? CutAt(int place, int item, int cut)
    {
        var (style, language) = context.TextAt(item);
        var width = _seen[place - _seenFrom - 1] + HyphenOf(style, language);
        var isAbout = _mode == FindMode.Least || Math.Abs(width - _available) < context.Style.Font.FontSize;

        // A long word has many places past the end of the line: most are seen to be before anything else is asked.
        if ((!isAbout && !Fits(width, _available)) || !context.Hyphens.HasEnough(cut, style))
        {
            return null;
        }

        // As where a line ends at a character that says so.
        if (isAbout)
        {
            width += TailOf(place);
        }

        return _mode == FindMode.Least || Fits(width, _available) ? new LineEnd(place, place, LineBreakKind.Hyphen, width) : null;
    }

    /// <summary>Gives what the last letters of a line, shaped as those of one, take more than where they are in the text.</summary>
    private double TailOf(int end)
    {
        var text = context.Text;

        if (end <= _start || _tails == MostTails || text.IsSafeAt(end))
        {
            return 0;
        }

        var run = text.Runs[text.RunAt(end - 1)];
        var start = Math.Max(run.Start, _start);
        _tails++;

        return context.Cut(run, start, end).Width - (text.AcrossTo(end) - text.AcrossTo(start)) - (start == _start ? _head : 0);
    }
}
