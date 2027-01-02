using System.Runtime.InteropServices;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Finds which way each character of a block is read, from the text and from what its styles say of it (CSS Writing Modes 4, section 2.4).</summary>
/// <remarks>
/// Unicode's rules are asked with the characters that embed, isolate and override around what each box holds. They are in a copy of each paragraph, made for that and no longer: the text that is shaped,
/// cut in lines and written in the document has none that its author did not write. A box that is open over several paragraphs is in each of them.
/// </remarks>
internal sealed class LineLevels
{
    /// <summary>How many boxes, each in the one before, are told to the rules: one inside of as many is past the deepest level, where it has none of its own. Nor is it told as an isolate, which would still part what is around it.</summary>
    private const int MostOpen = 125;

    /// <summary>The level of an item that parts nothing.</summary>
    internal const byte NoLevel = byte.MaxValue;
    private const int None = -1;

    private readonly string _text;
    private readonly byte[] _levels;
    private readonly BidiDirection _direction;
    private readonly char? _override;

    /// <summary>The boxes that say something, the outermost first, each with the item that starts it where that is in the paragraph, and <see cref="None"/> where it is before.</summary>
    private readonly List<(InlineBox Box, int Item)> _open = [];

    /// <summary>Where the characters that part an isolate from what is around it are in the paragraph, each with the item it stands for.</summary>
    private readonly List<(int At, int Item)> _bounds = [];
    private byte[] _boundLevels = [];

    /// <summary>The paragraph as the rules read it, and which parts of the text are where in it.</summary>
    private readonly List<char> _paragraph = [];
    private readonly List<(int At, int Place, int Length)> _copied = [];

    /// <summary>Where the direction of the paragraphs changes.</summary>
    private readonly List<int> _turns = [];
    private byte[] _found = [];

    /// <summary>Whether the boxes are open in the paragraph, which they are once it has a character or an isolate in it.</summary>
    private bool _isStarted;
    private bool _isRightToLeft;

    private LineLevels(InlineContent content, string text, byte[] levels)
    {
        (_text, _levels, _isRightToLeft) = (text, levels, content.Style.IsRightToLeft);
        _direction = content.Bidi == Keyword.Plaintext ? BidiDirection.FromText : _isRightToLeft ? BidiDirection.RightToLeft : BidiDirection.LeftToRight;
        _override = content.Bidi is Keyword.BidiOverride or Keyword.IsolateOverride ? _isRightToLeft ? '\u202E' : '\u202D' : null;
    }

    /// <summary>Finds the level of each character.</summary>
    /// <param name="text">The text.</param>
    /// <param name="levels">Where they are written, each being zero.</param>
    /// <param name="bounds">The level of each item that starts or ends an isolate, and <see cref="NoLevel"/> for the others; empty where there is none. What is on one side of it is not in order with what is on the other.</param>
    /// <returns>Where the direction of the paragraphs changes from that of the block, then back, in order; empty where all have that of the block. Null where nothing is read from right to left.</returns>
    public static IReadOnlyList<int>? Find(LineText text, byte[] levels, out byte[] bounds)
    {
        bounds = [];
        var content = text.Content;
        var (isTold, isRightToLeft) = (false, content.Style.IsRightToLeft);

        for (var level = content.Around; level is not null; level = level.Outer)
        {
            Look(level.Box);
        }

        foreach (var item in content.Items)
        {
            if (item is InlineStart { Box: var box })
            {
                Look(box);
            }
        }

        if (!isRightToLeft && !BidiLevels.MayTurn(text.Text))
        {
            return null;
        }

        var found = new LineLevels(content, text.Text, levels);

        if (isTold || found._override is not null)
        {
            found.ReadItems(text);
            bounds = found._boundLevels;
        }
        else
        {
            found.ReadText();
        }

        foreach (var level in levels)
        {
            isRightToLeft |= (level & 1) != 0;
        }

        return isRightToLeft || found._turns.Count > 0 ? found._turns : null;

        void Look(InlineBox box) => (isTold, isRightToLeft) = (isTold || IsTold(box), isRightToLeft || box.Style.IsRightToLeft);
    }

    private static bool IsTold(InlineBox box) => box.Style.Box.UnicodeBidi != Keyword.Normal;

    private static bool Isolates(InlineBox box) => box.Style.Box.UnicodeBidi is not (Keyword.Normal or Keyword.Embed or Keyword.BidiOverride);

    /// <summary>Reads a text that no box says anything of.</summary>
    private void ReadText()
    {
        for (var at = 0; at < _text.Length;)
        {
            var length = BidiLevels.Resolve(_text.AsSpan(at), _direction, _levels.AsSpan(at), out var level);
            Turn(at, level, isEmpty: length == 1 && BidiLevels.LengthOfParagraph(_text.AsSpan(at), out var isEnded) == 1 && isEnded);
            at += length;
        }
    }

    private void ReadItems(LineText text)
    {
        for (var level = text.Content.Around; level is not null; level = level.Outer)
        {
            if (IsTold(level.Box))
            {
                _open.Add((level.Box, None));
            }
        }

        _open.Reverse();
        var items = text.Content.Items;
        _boundLevels = new byte[items.Count];
        _boundLevels.AsSpan().Fill(NoLevel);

        for (var index = 0; index < items.Count; index++)
        {
            switch (items[index])
            {
                case InlineStart { Box: var box } when IsTold(box):
                    _open.Add((box, index));

                    if (!_isStarted && Isolates(box))
                    {
                        // An isolate is as a character of the paragraph, be there nothing in it.
                        Start();
                    }
                    else
                    {
                        Open(_open.Count - 1);
                    }

                    break;

                case InlineEnd { Box: var box } when IsTold(box):
                    Close(_open.Count - 1, index);
                    _open.RemoveAt(_open.Count - 1);
                    break;

                case InlineStart or InlineEnd:
                    break;

                case InlineAtomic or InlineText:
                    Copy(text.Starts[index], text.EndOf(index));
                    break;
            }
        }

        Finish();
    }

    /// <summary>Opens a box in the paragraph, as its style says.</summary>
    private void Open(int index)
    {
        if (!_isStarted || index >= MostOpen)
        {
            return;
        }

        var (box, item) = _open[index];
        var (kind, isRightToLeft) = (box.Style.Box.UnicodeBidi, box.Style.IsRightToLeft);

        if (Isolates(box) && item != None)
        {
            _bounds.Add((_paragraph.Count, item));
        }

        switch (kind)
        {
            case Keyword.Embed:
                _paragraph.Add(isRightToLeft ? '\u202B' : '\u202A');
                break;

            case Keyword.Isolate:
                _paragraph.Add(isRightToLeft ? '\u2067' : '\u2066');
                break;

            case Keyword.Plaintext:
                _paragraph.Add('\u2068');
                break;

            default:
                if (kind == Keyword.IsolateOverride)
                {
                    _paragraph.Add('\u2068');
                }

                _paragraph.Add(isRightToLeft ? '\u202E' : '\u202D');
                break;
        }
    }

    private void Close(int index, int item)
    {
        if (!_isStarted || index >= MostOpen)
        {
            return;
        }

        var kind = _open[index].Box.Style.Box.UnicodeBidi;

        if (kind is not (Keyword.Isolate or Keyword.Plaintext))
        {
            _paragraph.Add('\u202C');
        }

        if (kind is not (Keyword.Embed or Keyword.BidiOverride))
        {
            if (item != None)
            {
                _bounds.Add((_paragraph.Count, item));
            }

            _paragraph.Add('\u2069');
        }
    }

    /// <summary>Copies a part of the text, which may be of several paragraphs.</summary>
    private void Copy(int from, int to)
    {
        while (from < to)
        {
            var length = BidiLevels.LengthOfParagraph(_text.AsSpan(from, to - from), out var isEnded);
            var body = length - (isEnded ? 1 : 0);

            if (body > 0)
            {
                Start();
                Add(from, body);
            }

            from += length;

            if (isEnded)
            {
                End(from - 1);
            }
        }
    }

    private void Start()
    {
        if (_isStarted)
        {
            return;
        }

        _isStarted = true;

        if (_override is { } character)
        {
            _paragraph.Add(character);
        }

        for (var index = 0; index < _open.Count && index < MostOpen; index++)
        {
            Open(index);
        }
    }

    private void Add(int place, int length)
    {
        _copied.Add((_paragraph.Count, place, length));
        _paragraph.AddRange(_text.AsSpan(place, length));
    }

    /// <summary>Ends a paragraph with what ends it.</summary>
    private void End(int place)
    {
        for (var index = Math.Min(_open.Count, MostOpen) - 1; index >= 0; index--)
        {
            Close(index, None);
        }

        if (_isStarted && _override is not null)
        {
            _paragraph.Add('\u202C');
        }

        Add(place, 1);
        Finish();

        foreach (ref var open in CollectionsMarshal.AsSpan(_open))
        {
            open.Item = None;
        }
    }

    /// <summary>Asks the rules of the paragraph, and gives the characters their levels.</summary>
    private void Finish()
    {
        if (_copied.Count == 0)
        {
            return;
        }

        if (_found.Length < _paragraph.Count)
        {
            _found = new byte[Math.Max(_paragraph.Count, 2 * _found.Length)];
        }

        BidiLevels.Resolve(CollectionsMarshal.AsSpan(_paragraph), _direction, _found, out var level);

        foreach (var (at, place, length) in _copied)
        {
            _found.AsSpan(at, length).CopyTo(_levels.AsSpan(place));
        }

        foreach (var (at, item) in _bounds)
        {
            _boundLevels[item] = _found[at];
        }

        Turn(_copied[0].Place, level, isEmpty: !_isStarted);
        _paragraph.Clear();
        _copied.Clear();
        _bounds.Clear();
        _isStarted = false;
    }

    /// <summary>Says which way a paragraph goes. One with nothing in it goes as the one before it, or as the block.</summary>
    private void Turn(int place, byte level, bool isEmpty)
    {
        if (isEmpty)
        {
            _levels[place] = _isRightToLeft ? (byte)1 : (byte)0;
        }
        else if (_isRightToLeft != (level == 1))
        {
            _isRightToLeft = !_isRightToLeft;
            _turns.Add(place);
        }
    }
}
