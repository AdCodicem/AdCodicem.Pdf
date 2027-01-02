using System.Buffers;
using System.Text;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Gathers what is put in lines together, and processes its white space as it comes (CSS Text 3, section 4.1.1). Used for one content after the other.</summary>
internal sealed class InlineContentBuilder
{
    private const char LineFeed = '\n';

    /// <summary>A space like another (CSS Text 3, section 4): HTML has it where it is written as a reference alone.</summary>
    private const char CarriageReturn = '\r';
    private const char ZeroWidthSpace = '\u200B';

    private static readonly SearchValues<char> Spaces = SearchValues.Create(" \t\n\r");

    private readonly StringBuilder _text = new();
    private readonly List<InlineItem> _items = [];
    private List<InlineMark> _marks = [];
    private InlineLevel? _around;

    /// <summary>The boxes open here.</summary>
    private InlineLevel? _open;

    /// <summary>Where the last text is among the items.</summary>
    private int _lastText;

    /// <summary>Whether a space that collapses would be lost: one comes before it, or it starts a line.</summary>
    private bool _isSpaced = true;

    /// <summary>How much of the text is not to be taken away, whatever comes after it.</summary>
    private int _kept;

    /// <summary>Whether the last character is a space a line feed came to, which a zero width space after it takes away (CSS Text 3, section 4.1.3).</summary>
    private bool _isFeed;

    /// <summary>Whether a line may end after the last space.</summary>
    private bool _spaceWraps;

    private readonly List<int> _wraps = [];

    /// <summary>Whether a line was ended by something that is no text.</summary>
    private bool _hasBreak;

    /// <summary>Gets whether something was gathered that is in the flow.</summary>
    internal bool IsInFlow { get; private set; }

    /// <summary>Gets whether nothing was gathered: what there was is white space that is lost.</summary>
    internal bool IsEmpty => _items.Count == 0 && _marks.Count == 0;

    /// <summary>Gets whether all that was gathered is out of the flow: it makes no line.</summary>
    internal bool IsAside => _items.Count > 0 && !IsInFlow;

    /// <summary>Gets whether all that was gathered is white space, kept or not: a flexible box and a grid make no item of it (CSS Flexible Box Layout 1, section 4).</summary>
    internal bool IsBlank
    {
        get
        {
            if (_hasBreak || _items.Exists(static item => item is not InlineText))
            {
                return false;
            }

            foreach (var chunk in _text.GetChunks())
            {
                if (chunk.Span.ContainsAnyExcept(Spaces))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Starts an inline box.</summary>
    /// <param name="box">The box.</param>
    internal void Start(InlineBox box)
    {
        Add(new InlineStart(box));
        _open = new InlineLevel(box, _open);
    }

    /// <summary>Ends the innermost inline box.</summary>
    internal void End()
    {
        Add(new InlineEnd(_open!.Box));
        _open = _open.Outer;
    }

    /// <summary>Has the last space there is, which does not collapse, stand for the white space that comes next, where that does.</summary>
    internal void JoinNextSpace()
    {
        if (EndsWith(' '))
        {
            (_isSpaced, _kept, _spaceWraps) = (true, _text.Length, true);
        }
    }

    /// <summary>Adds a box that is in the line as a character is.</summary>
    /// <param name="box">The box.</param>
    internal void Add(Box box)
    {
        Add(new InlineAtomic(_text.Length, box));
        _text.Append(box is PageTotalBox { Total: var total } ? total.Letter : InlineContent.Object);
        (_isSpaced, _isFeed) = (false, false);
    }

    /// <summary>Gives something to the margins of the pages from here on.</summary>
    /// <param name="assignment">What is given.</param>
    internal void Assign(PageAssignment assignment) => _marks.Add(new InlineMark(_text.Length, assignment));

    /// <summary>Gives something to the margins of the pages with the box that was added last: on the page that has it.</summary>
    /// <param name="assignment">What is given.</param>
    internal void AssignWithBox(PageAssignment assignment) => _marks.Add(new InlineMark(_text.Length - 1, assignment));

    /// <summary>Gives something to the margins of the pages where the text starts.</summary>
    /// <param name="assignments">What is given.</param>
    internal void AssignBefore(IReadOnlyList<PageAssignment> assignments)
    {
        // Made first: a list moves all it has for each of those it is given one after the other.
        InlineMark[] marks = [.. assignments.Select(static assignment => new InlineMark(0, assignment))];
        _marks.InsertRange(0, marks);
    }

    /// <summary>Adds a box that is out of the flow: the text is as if it were not there.</summary>
    /// <param name="box">The box.</param>
    internal void AddAside(Box box)
    {
        var isInFlow = IsInFlow;
        Add(new InlineAside(_text.Length, box));
        IsInFlow = isInFlow;
    }

    /// <summary>Takes back the boxes out of the flow, where nothing else was gathered.</summary>
    /// <returns>The boxes.</returns>
    internal IReadOnlyList<Box> TakeAsides()
    {
        Box[] boxes = [.. _items.Select(item => ((InlineAside)item).Box)];
        _items.Clear();

        return boxes;
    }

    /// <summary>Ends the line.</summary>
    /// <param name="style">The style of what ends it.</param>
    /// <param name="source">What ends it.</param>
    internal void Break(ComputedStyle style, BoxSource source)
    {
        var start = _text.Length;
        _text.Append(LineFeed);
        (_isSpaced, _isFeed, _hasBreak) = (true, false, true);
        AddText(start, style, source);

        if (style.Box.Clear != Keyword.None)
        {
            Add(new InlineClear(_text.Length, style.Box.Clear));
        }
    }

    /// <summary>Adds a text.</summary>
    /// <param name="text">The text, as it is in the document.</param>
    /// <param name="style">The style of what it is in.</param>
    /// <param name="source">What it is in.</param>
    internal void Add(ReadOnlySpan<char> text, ComputedStyle style, BoxSource source)
    {
        if (text.IsEmpty)
        {
            return;
        }

        var start = _text.Length;

        switch (style.Text.WhiteSpaceCollapse)
        {
            case Keyword.Preserve or Keyword.BreakSpaces:
                _text.Append(text).Replace(CarriageReturn, ' ', start, text.Length);
                (_isSpaced, _isFeed) = (text[^1] == LineFeed, false);
                break;

            case Keyword.PreserveSpaces:
                _text.Append(text).Replace('\t', ' ', start, text.Length).Replace(LineFeed, ' ', start, text.Length).Replace(CarriageReturn, ' ', start, text.Length);
                (_isSpaced, _isFeed) = (false, false);
                break;

            default:
                start = Collapse(text, start, keepsFeeds: style.Text.WhiteSpaceCollapse == Keyword.PreserveBreaks, style.Text.TextWrapMode != Keyword.Nowrap);
                break;
        }

        AddText(start, style, source);
    }

    /// <summary>Gives what was gathered, and starts again with what comes after it.</summary>
    /// <param name="style">The style of the block it is in.</param>
    /// <param name="decorated">The styles of the boxes around it whose lines are drawn along its text; null for none.</param>
    /// <param name="bidi">The <c>unicode-bidi</c> of the element.</param>
    /// <param name="isFirst">Whether nothing of that block is before it.</param>
    /// <returns>The content.</returns>
    internal InlineContent Finish(ComputedStyle style, DecoratedStyle? decorated, Keyword bidi, bool isFirst)
    {
        // As long as they are, and no longer: a document has as many contents as it has blocks with a text.
        var content = new InlineContent(style, _text.ToString(), [.. _items], _around) { Wraps = _wraps.Count == 0 ? [] : [.. _wraps], Decorated = decorated, Bidi = bidi, IsFirst = isFirst, Marks = _marks.Count == 0 ? [] : _marks };
        Clear();

        return content;
    }

    /// <summary>Lets go of what was gathered, and starts again with what comes after it.</summary>
    /// <returns>What of it the margins of the pages are given.</returns>
    internal IEnumerable<PageAssignment> Drop()
    {
        var marks = _marks;
        Clear();

        return marks.Select(static mark => mark.Assignment);
    }

    private void Clear()
    {
        _text.Clear();
        _items.Clear();
        _wraps.Clear();
        _marks = _marks.Count == 0 ? _marks : [];
        (_isSpaced, _isFeed, _kept, IsInFlow, _hasBreak) = (true, false, 0, false, false);
    }

    /// <summary>Adds a text whose white space collapses.</summary>
    /// <returns>Where it starts, which is a character before where it was to start where it took the last space away.</returns>
    private int Collapse(ReadOnlySpan<char> text, int start, bool keepsFeeds, bool wraps)
    {
        while (!text.IsEmpty)
        {
            var length = text.IndexOfAny(Spaces);

            if (length != 0)
            {
                length = length < 0 ? text.Length : length;

                if (_isFeed && text[0] == ZeroWidthSpace)
                {
                    start = Math.Min(start, TakeSpace());
                }

                _text.Append(text[..length]);
                (_isSpaced, _isFeed) = (false, false);
                text = text[length..];
                continue;
            }

            length = text.IndexOfAnyExcept(Spaces);
            length = length < 0 ? text.Length : length;
            var feeds = text[..length].Count(LineFeed);
            text = text[length..];

            if (feeds > 0 && keepsFeeds)
            {
                if (_isSpaced && EndsWithSpace())
                {
                    start = Math.Min(start, TakeSpace());
                }

                _text.Append(LineFeed, feeds);
                (_isSpaced, _isFeed) = (true, false);
            }
            else if (_isSpaced)
            {
                _isFeed |= feeds > 0 && EndsWithSpace();

                // The one that is lost leaves what it allows (CSS Text 3, section 4.1.1).
                if (wraps && !_spaceWraps && EndsWith(' '))
                {
                    _wraps.Add(_text.Length);
                    _spaceWraps = true;
                }
            }
            else if (feeds == 0 || !EndsWith(ZeroWidthSpace))
            {
                _text.Append(' ');
                (_isSpaced, _isFeed, _spaceWraps) = (true, feeds > 0, wraps);
            }
        }

        return start;
    }

    private bool EndsWithSpace() => _text.Length > _kept && EndsWith(' ');

    private bool EndsWith(char character) => _text.Length > 0 && _text[^1] == character;

    /// <summary>Takes the last space away, which may be that of a text already added.</summary>
    /// <returns>The length of the text without it.</returns>
    private int TakeSpace()
    {
        var length = --_text.Length;

        // What it allowed goes with it.
        if (_wraps.Count > 0 && _wraps[^1] > length)
        {
            _wraps.RemoveAt(_wraps.Count - 1);
        }

        // What came after the space stays before what comes next.
        for (var index = _marks.Count - 1; index >= 0 && _marks[index].Start > length; index--)
        {
            _marks[index] = _marks[index] with { Start = length };
        }

        // What is out of the flow and came after it is where it was.
        for (var index = _items.Count - 1; index >= 0 && _items[index] is InlineAside { Start: var at } aside && at > length; index--)
        {
            _items[index] = aside with { Start = length };
        }

        if (_items.Count > _lastText && _items[_lastText] is InlineText last && last.Start + last.Length > length)
        {
            if (last.Length == 1)
            {
                _items.RemoveAt(_lastText);
            }
            else
            {
                _items[_lastText] = last with { Length = last.Length - 1 };
            }
        }

        return length;
    }

    private void AddText(int start, ComputedStyle style, BoxSource source)
    {
        if (_text.Length > start)
        {
            Add(new InlineText(start, _text.Length - start, style, source));
            _lastText = _items.Count - 1;
        }
    }

    private void Add(InlineItem item)
    {
        if (_items.Count == 0)
        {
            _around = _open;
        }

        _items.Add(item);
        IsInFlow = true;
    }
}
