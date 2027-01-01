using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Rendering;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Puts the text of a part of a document in lines as wide as the page's content, broken at spaces, and gives each to the pages.</summary>
/// <remarks>
/// A stand-in for the inline layout, which shapes the text and breaks it as its language does: it measures a word at a time, and allocates for each.
/// </remarks>
/// <param name="pages">The pages the lines go to.</param>
/// <param name="fonts">What measures the text.</param>
/// <param name="options">The size of the pages, and their margins.</param>
internal sealed class LineFlow(PageFlow pages, PdfFontRegistry fonts, PdfRenderOptions options)
{
    /// <summary>What HTML and CSS take for a space (HTML, 12.1; CSS Text 3, 4.1). A no-break space is none.</summary>
    private static readonly SearchValues<char> Spaces = SearchValues.Create(" \t\n\f\r");

    private readonly double _width = options.PageSize.Width - options.Margins.Left - options.Margins.Right;
    private readonly Dictionary<TextLook, PdfTextStyle> _styles = [];

    /// <summary>The line under way, whose last piece takes no space after it.</summary>
    private readonly List<LinePiece> _line = [];

    /// <summary>The word under way, which nothing allows a break in yet, in as many pieces as it has looks.</summary>
    private readonly List<(StringBuilder Text, PdfTextStyle Style, INode? Start)> _word = [];

    private double _lineWidth;

    /// <summary>What the walk is at.</summary>
    private INode? _current;

    /// <summary>The look of the space met since the last word of the line, or null where there is none.</summary>
    private PdfTextStyle? _space;

    /// <summary>Gets what the line under way starts with, or the last line given to the pages where there is none; null before any.</summary>
    public INode? LineStart { get; private set; }

    /// <summary>Adds what a walk is at: a text, a line break, or the start or the end of a block.</summary>
    /// <param name="walk">The walk, at a node that is shown.</param>
    /// <returns>Whether there was room for it: false past the last page allowed.</returns>
    public ValueTask<bool> AddAsync(ContentWalk walk)
    {
        _current = walk.Current;
        return walk switch
        {
            { Current: IText text } => AddAsync(text.Data, StyleOf(walk.Look)),
            { Display: ElementDisplay.Block } => EndLineAsync(),
            { Current: IElement { LocalName: "br" }, IsEnd: false } => BreakAsync(StyleOf(walk.Look)),
            _ => ValueTask.FromResult(true),
        };
    }

    /// <summary>Ends the line under way, if it has anything.</summary>
    /// <returns>Whether there was room for it.</returns>
    public async ValueTask<bool> EndLineAsync()
    {
        var added = await EndWordAsync().ConfigureAwait(false) && await WriteLineAsync().ConfigureAwait(false);
        _space = null;
        return added;
    }

    private async ValueTask<bool> AddAsync(string text, PdfTextStyle style)
    {
        for (var start = 0; start < text.Length;)
        {
            var length = text.AsSpan(start).IndexOfAny(Spaces);

            if (length != 0)
            {
                length = length < 0 ? text.Length - start : length;
                AddToWord(text.AsSpan(start, length), style);
                start += length;
                continue;
            }

            if (!await EndWordAsync().ConfigureAwait(false))
            {
                return false;
            }

            _space ??= style;
            length = text.AsSpan(start).IndexOfAnyExcept(Spaces);
            start = length < 0 ? text.Length : start + length;
        }

        return true;
    }

    /// <summary>Ends the line under way at a line break, which makes a line of its own where there is nothing before it.</summary>
    private async ValueTask<bool> BreakAsync(PdfTextStyle style)
    {
        if (!await EndWordAsync().ConfigureAwait(false))
        {
            return false;
        }

        if (_line.Count == 0)
        {
            LineStart = _current;
            _line.Add(new LinePiece(string.Empty, style, 0));
        }

        _space = null;
        return await WriteLineAsync().ConfigureAwait(false);
    }

    private void AddToWord(ReadOnlySpan<char> text, PdfTextStyle style)
    {
        if (_word.Count == 0 || _word[^1].Style != style)
        {
            _word.Add((new StringBuilder(), style, _current));
        }

        _word[^1].Text.Append(text);
    }

    /// <summary>Puts the word under way on the line, or on the next where it does not fit.</summary>
    private async ValueTask<bool> EndWordAsync()
    {
        if (_word.Count == 0)
        {
            return true;
        }

        var (pieces, starts) = (new LinePiece[_word.Count], new INode?[_word.Count]);
        var width = 0d;

        for (var index = 0; index < pieces.Length; index++)
        {
            var (text, style) = (_word[index].Text.ToString(), _word[index].Style);
            starts[index] = _word[index].Start;
            pieces[index] = new LinePiece(text, style, fonts.Measure(text, style));
            width += pieces[index].Width;
        }

        _word.Clear();

        if (_space is { } space && _line.Count > 0)
        {
            var spaceWidth = fonts.Measure(" ", space);

            if (_lineWidth + spaceWidth + width > _width)
            {
                if (!await WriteLineAsync().ConfigureAwait(false))
                {
                    return false;
                }
            }
            else
            {
                AddToLine(new LinePiece(" ", space, spaceWidth));
            }
        }

        _space = null;

        for (var index = 0; index < pieces.Length; index++)
        {
            // What follows a piece that runs out of the page would start where nobody sees it.
            if (_lineWidth > _width && !await WriteLineAsync().ConfigureAwait(false))
            {
                return false;
            }

            if (_line.Count == 0)
            {
                LineStart = starts[index];
            }

            AddToLine(pieces[index]);
        }

        return true;
    }

    private void AddToLine(LinePiece piece)
    {
        _line.Add(piece);
        _lineWidth += piece.Width;
    }

    private async ValueTask<bool> WriteLineAsync()
    {
        if (_line.Count == 0)
        {
            return true;
        }

        var written = await pages.AddLineAsync(Joined(CollectionsMarshal.AsSpan(_line))).ConfigureAwait(false);
        _line.Clear();
        _lineWidth = 0;
        return written;
    }

    /// <summary>Joins the pieces that look alike and follow each other, so that each is drawn, and read back, as one text.</summary>
    private List<LinePiece> Joined(ReadOnlySpan<LinePiece> pieces)
    {
        var joined = new List<LinePiece>();

        for (var start = 0; start < pieces.Length;)
        {
            var (style, end) = (pieces[start].Style, start + 1);

            while (end < pieces.Length && pieces[end].Style == style)
            {
                end++;
            }

            var text = new StringBuilder();

            foreach (var piece in pieces[start..end])
            {
                text.Append(piece.Text);
            }

            var whole = text.ToString();
            joined.Add(new LinePiece(whole, style, fonts.Measure(whole, style)));
            start = end;
        }

        return joined;
    }

    private PdfTextStyle StyleOf(TextLook look)
    {
        ref var style = ref CollectionsMarshal.GetValueRefOrAddDefault(_styles, look, out _);
        return style ??= look.ToStyle();
    }
}
