using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// The core's own path from a text to a page: a glyph a character, in the order they are written, without kerning, ligature or
/// reordering, on lines broken at spaces. One lays every text of a document, a text at a time.
/// </summary>
/// <remarks>
/// A line holds where it starts and ends in the text, whose characters are looked up again when it is drawn: nothing is allocated for a
/// character.
/// </remarks>
internal sealed class SimpleText
{
    /// <summary>How wide the box drawn for a missing character is, in thousandths of the size, its margins included.</summary>
    internal const int BoxAdvance = 600;

    /// <summary>What an outline, and the edge of a box, is wide: this part of the size.</summary>
    private const double OutlineRatio = 1 / 30d;

    /// <summary>What a width that is computed may pass the one it is held to by, for its last digits.</summary>
    private const double Tolerance = 1 + 1e-9;

    private const byte Space = 32;

    private static readonly PdfName Span = PdfName.Get("Span");
    private static readonly PdfName ActualText = PdfName.Get("ActualText");

    private readonly List<Line> _lines = [];
    private readonly byte[] _codes = new byte[1024];
    private readonly byte[] _space = [Space];
    private int _pending;
    private ReadOnlyMemory<char> _text;
    private PdfTextStyle _style = PdfTextStyle.Default;
    private StandardFontResource? _font;
    private double _scale;

    /// <summary>How far from the start of its line the text goes, in points: either way, and further than its end where a spacing is negative.</summary>
    private double _reach;
    private bool _drawn;
    private bool _missing;

    private enum PieceKind
    {
        /// <summary>A code of the font's.</summary>
        Code,

        /// <summary>A white space the encoding lacks, drawn as the space, as wide as the character asks for.</summary>
        WhiteSpace,

        /// <summary>Characters that show nothing and have no width.</summary>
        Nothing,

        /// <summary>Characters the encoding lacks, drawn as a box.</summary>
        Missing,

        /// <summary>The end of a line of the text's.</summary>
        LineBreak,
    }

    /// <summary>Gets the font the text is drawn with.</summary>
    public StandardFontResource Font => _font!;

    /// <summary>Gets how many lines were added.</summary>
    public int LineCount => _lines.Count;

    /// <summary>Gets where the next line starts in the text.</summary>
    public int Position { get; private set; }

    /// <summary>Gets a value indicating whether the lines hold the whole text.</summary>
    public bool IsAtEnd => Position == _text.Length;

    /// <summary>Gets a value indicating whether the lines draw nothing, a space included.</summary>
    public bool IsBlank => !_drawn;

    /// <summary>Gets the room added after each character, in points, which a line's last has none of.</summary>
    private double Gap => _style.CharacterSpacing * _scale;

    /// <summary>Gives how wide a line is, in points, without the spaces it ends with where it was broken there.</summary>
    internal double LineWidth(int line) => _lines[line].Width;

    /// <summary>Starts a text, with no line yet.</summary>
    public void Begin(ReadOnlyMemory<char> text, StandardFontResource font, PdfTextStyle style)
    {
        _lines.Clear();
        _text = text;
        _font = font;
        _style = style;
        _scale = style.HorizontalScale / 100;
        _drawn = _missing = false;
        _reach = 0;
        Position = 0;
    }

    /// <summary>Adds the rest of the text as one line, a line break in it a space.</summary>
    public void AddLine()
    {
        var width = 0d;
        var visible = 0d;

        for (var at = 0; at < _text.Length;)
        {
            var piece = Next(at, breaks: false);
            Take(piece);
            width += Advance(piece);
            Reach(width);
            visible = piece.Kind == PieceKind.Nothing ? visible : width - Gap;
            at += piece.Length;
        }

        _lines.Add(new Line(0, _text.Length, visible));
        Position = _text.Length;
    }

    /// <summary>
    /// Adds the line that starts at <see cref="Position"/>: up to a line break, or the last space before what passes
    /// <paramref name="available"/>, or, in a word wider than that, the last character that does not; one character at least.
    /// </summary>
    public void AddLine(double available)
    {
        var start = Position;
        var room = available * Tolerance;
        var (at, width) = (start, 0d);
        var (end, endWidth) = (-1, 0d);

        // The width of the line without what follows its last letter: the spaces it ends with, and the room added after each character.
        var visible = 0d;

        while (at < _text.Length)
        {
            var piece = Next(at, breaks: true);

            if (piece.Kind == PieceKind.LineBreak)
            {
                Close(start, at, visible, at + piece.Length);
                return;
            }

            var next = width + Advance(piece);
            Reach(next);

            // A mark on a space makes it a box, which is seen.
            if (piece.Kind != PieceKind.Missing && IsBreakingSpace(_text.Span[at]))
            {
                (at, width) = (at + piece.Length, next);
                (end, endWidth) = (at, visible);
                continue;
            }

            if (piece.Kind == PieceKind.Nothing)
            {
                at += piece.Length;
                continue;
            }

            if (next - Gap > room && at > start)
            {
                Close(start, end < 0 ? at : end, end < 0 ? visible : endWidth, end < 0 ? at : end);
                return;
            }

            (at, width, visible) = (at + piece.Length, next, next - Gap);
        }

        Close(start, at, visible, at);
    }

    /// <summary>Refuses the lines where one holds a character the font lacks, naming them.</summary>
    /// <exception cref="ArgumentException">One does.</exception>
    public void RefuseMissingCharacters()
    {
        if (!_missing)
        {
            return;
        }

        var missing = new MissingCharacters();

        foreach (var line in _lines)
        {
            for (var at = line.Start; at < line.End;)
            {
                var piece = Next(at, breaks: false);

                if (piece.Kind == PieceKind.Missing)
                {
                    missing.Add(_text.Span.Slice(at, piece.Length));
                }

                at += piece.Length;
            }
        }

        throw new ArgumentException($"The font {Font.Metrics.Name} has no glyph for {missing}, and the options refuse a missing character.", "text");
    }

    /// <summary>Draws the lines, in a graphics state of their own the caller saved: what they set stays in it.</summary>
    /// <param name="content">The page's content.</param>
    /// <param name="font">What names the font in it.</param>
    /// <param name="x">The left edge of the lines.</param>
    /// <param name="y">The baseline of the first.</param>
    /// <param name="step">How far each is under the one before.</param>
    /// <param name="width">The width they are aligned in.</param>
    /// <param name="alignment">How they are.</param>
    /// <param name="shared">Whether the caller writes this content too, and may have set what a text does not say; or it starts with what another set.</param>
    public void Draw(PdfContentWriter content, PdfReference font, double x, double y, double step, double width, PdfTextAlignment alignment, bool shared)
    {
        if (_style.Language is { } language)
        {
            var properties = new PdfDictionary(1);
            properties.Set(PdfName.Lang, PdfString.FromText(language));
            content.BeginMarkedContent(Span, properties);
        }

        Set(content, font, shared);

        for (var i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var offset = alignment switch
            {
                PdfTextAlignment.Center => (width - line.Width) / 2,
                PdfTextAlignment.Right => width - line.Width,
                _ => 0,
            };

            Draw(content, line, x + offset, y - (i * step));
        }

        if (_style.Language is not null)
        {
            content.EndMarkedContent();
        }
    }

    /// <summary>Refuses the lines where drawing them would write a number a PDF file does not hold.</summary>
    /// <exception cref="ArgumentException">It would.</exception>
    public void RefuseOutOfReach(double x, double y, double step, double width)
    {
        // Where it starts in the width it is aligned in, then as far as it goes, and a box more.
        var reach = Math.Abs(width) + _reach + (_style.Size * _scale);

        // The box of a missing character scales a space up to its width, at most by a few times.
        if (!ContentNumber.IsWritable(Math.Abs(x) + (2 * reach))
            || !ContentNumber.IsWritable(Math.Abs(y) + (_lines.Count * step) + _style.Size)
            || !ContentNumber.IsWritable(_style.HorizontalScale * BoxAdvance / Font.Metrics.WidthOf(Space, Font.Metrics.Encoding)))
        {
            throw new ArgumentException("The text reaches farther than a number of a PDF file does.");
        }
    }

    private void Set(PdfContentWriter content, PdfReference font, bool shared)
    {
        if (_style.Painting == PdfTextPainting.Filled && (shared || _style.Color != PdfColor.Black))
        {
            content.SetFillColor(_style.Color);
        }

        if (_style.Painting == PdfTextPainting.Outlined || (_missing && _style.Painting != PdfTextPainting.Invisible))
        {
            content.SetStrokeColor(_style.Color).SetLineWidth(_style.Size * OutlineRatio);

            if (shared)
            {
                content.SetDash([]);
            }
        }

        content.SetFont(font, _style.Size);

        if (shared || _style.CharacterSpacing != 0)
        {
            content.SetCharacterSpacing(_style.CharacterSpacing);
        }

        if (shared || _style.WordSpacing != 0)
        {
            content.SetWordSpacing(_style.WordSpacing);
        }

        if (shared || _style.HorizontalScale != 100)
        {
            content.SetHorizontalScaling(_style.HorizontalScale);
        }

        if (shared || _style.Painting != PdfTextPainting.Filled)
        {
            content.SetTextRenderingMode(_style.Painting switch
            {
                PdfTextPainting.Outlined => PdfTextRenderingMode.Stroke,
                PdfTextPainting.Invisible => PdfTextRenderingMode.Invisible,
                _ => PdfTextRenderingMode.Fill,
            });
        }

        if (shared)
        {
            content.SetTextRise(0);
        }
    }

    private void Draw(PdfContentWriter content, Line line, double x, double y)
    {
        var open = false;

        for (var at = line.Start; at < line.End;)
        {
            var piece = Next(at, breaks: false);

            if (piece.Kind == PieceKind.Missing)
            {
                if (open)
                {
                    Show(content);
                    content.EndText();
                    open = false;
                }

                var characters = _text.Span.Slice(at, piece.Length);
                Font.Missing.Add(characters);
                DrawBox(content, characters, x, y);
            }
            else if (piece.Kind != PieceKind.Nothing)
            {
                if (!open)
                {
                    content.BeginText().MoveText(x, y);
                    open = true;
                }

                Font.Use(piece.Code);

                if (piece.Kind == PieceKind.WhiteSpace)
                {
                    Show(content);
                    BeginActualText(content, _text.Span.Slice(at, piece.Length));
                    content.ShowText(new PdfTextPiece(_space, Font.Metrics.WidthOf(Space, Font.Metrics.Encoding) - piece.Width)).EndMarkedContent();
                }
                else
                {
                    _codes[_pending++] = piece.Code;

                    if (_pending == _codes.Length)
                    {
                        Show(content);
                    }
                }
            }

            x += Advance(piece);
            at += piece.Length;
        }

        if (open)
        {
            Show(content);
            content.EndText();
        }
    }

    private void Show(PdfContentWriter content)
    {
        if (_pending > 0)
        {
            content.ShowText(_codes.AsSpan(0, _pending));
            _pending = 0;
        }
    }

    /// <summary>
    /// Draws a box for characters the font lacks, and says what they are: a space as wide as the box, where an extractor finds them, since
    /// it finds none where a path alone is drawn.
    /// </summary>
    private void DrawBox(PdfContentWriter content, ReadOnlySpan<char> characters, double x, double y)
    {
        var unit = _style.Size / 1000;
        BeginActualText(content, characters);

        if (_style.Painting != PdfTextPainting.Invisible)
        {
            content.Rectangle(x + (75 * unit * _scale), y, 450 * unit * _scale, 660 * unit).Stroke();
        }

        Font.Use(Space);
        content.BeginText()
            .SetHorizontalScaling(_style.HorizontalScale * BoxAdvance / Font.Metrics.WidthOf(Space, Font.Metrics.Encoding))
            .MoveText(x, y)
            .ShowText((ReadOnlySpan<byte>)_space)
            .SetHorizontalScaling(_style.HorizontalScale)
            .EndText()
            .EndMarkedContent();
    }

    private static void BeginActualText(PdfContentWriter content, ReadOnlySpan<char> characters)
    {
        // Half of a surrogate pair, alone, is no character: decoding puts U+FFFD in its place.
        var properties = new PdfDictionary(1);
        properties.Set(ActualText, PdfString.FromText(Encoding.Unicode.GetString(MemoryMarshal.AsBytes(characters))));
        content.BeginMarkedContent(Span, properties);
    }

    private void Close(int start, int end, double width, int next)
    {
        for (var at = start; at < end;)
        {
            var piece = Next(at, breaks: false);
            Take(piece);
            at += piece.Length;
        }

        _lines.Add(new Line(start, end, width));
        Position = next;
    }

    private void Reach(double width) => _reach = Math.Max(_reach, Math.Abs(width));

    private void Take(Piece piece)
    {
        _drawn |= piece.Kind != PieceKind.Nothing;
        _missing |= piece.Kind == PieceKind.Missing;
    }

    /// <summary>Gives how far <paramref name="piece"/> moves the position, in points (ISO 32000-1, 9.4.4).</summary>
    private double Advance(Piece piece) => piece.Kind == PieceKind.Nothing
        ? 0
        : ((piece.Width * _style.Size / 1000) + _style.CharacterSpacing + (piece.Kind != PieceKind.Missing && piece.Code == Space ? _style.WordSpacing : 0)) * _scale;

    /// <summary>Gives what draws the characters at <paramref name="at"/> that a reader sees as one.</summary>
    private Piece Next(int at, bool breaks)
    {
        var text = _text.Span;
        var character = text[at];
        var metrics = Font.Metrics;
        var encoding = metrics.Encoding;

        if (character is (>= '\n' and <= '\r') or '\u0085' or '\u2028' or '\u2029')
        {
            var length = character == '\r' && at + 1 < text.Length && text[at + 1] == '\n' ? 2 : 1;
            return breaks
                ? new Piece(PieceKind.LineBreak, length)
                : new Piece(PieceKind.Code, length, Space, metrics.WidthOf(Space, encoding));
        }

        if (character == '\t')
        {
            return new Piece(PieceKind.Code, 1, Space, metrics.WidthOf(Space, encoding));
        }

        // No character under U+0300 joins the one before it, but for the soft hyphen, which shows nothing.
        var cluster = character < '\u0300' && (at + 1 == text.Length || text[at + 1] < '\u0300') ? 1 : StringInfo.GetNextTextElementLength(text[at..]);

        if (cluster == 1)
        {
            if (IsIgnorable(character))
            {
                return new Piece(PieceKind.Nothing, 1);
            }

            if (encoding.TryEncode(character, out var code))
            {
                return new Piece(PieceKind.Code, 1, code, metrics.WidthOf(code, encoding));
            }

            if (WhiteSpaceWidth(character, metrics) is var width and >= 0)
            {
                return new Piece(PieceKind.WhiteSpace, 1, Space, width);
            }
        }

        return NextOf(text.Slice(at, cluster), encoding);
    }

    /// <summary>Gives what draws one or several characters seen as one: the one they are once composed, where the encoding has it.</summary>
    private Piece NextOf(ReadOnlySpan<char> cluster, SimpleEncoding encoding)
    {
        var (first, second, count) = ('\0', '\0', 0);

        foreach (var character in cluster)
        {
            if (IsIgnorable(character))
            {
                continue;
            }

            // No three characters compose into one that a standard font has.
            if (++count > 2)
            {
                break;
            }

            (first, second) = count == 1 ? (character, '\0') : (first, character);
        }

        if (count == 0)
        {
            return new Piece(PieceKind.Nothing, cluster.Length);
        }

        return ComposedCharacters.TryCompose(first, second, out var composed) && count <= 2 && encoding.TryEncode(composed, out var code)
            ? new Piece(PieceKind.Code, cluster.Length, code, Font.Metrics.WidthOf(code, encoding))
            : new Piece(PieceKind.Missing, cluster.Length, Space, BoxAdvance);
    }

    /// <summary>Determines whether a line may end after <paramref name="character"/>: a space, but those that forbid it.</summary>
    private static bool IsBreakingSpace(char character) =>
        character is ' ' or '\t' or '\u1680' or (>= '\u2000' and <= '\u200B' and not '\u2007') or '\u205F' or '\u3000';

    /// <summary>Determines whether <paramref name="character"/> shows nothing where nothing shapes the text (Unicode's Default_Ignorable_Code_Point).</summary>
    private static bool IsIgnorable(char character) =>
        character is '\u00AD' or '\u034F' or '\u061C' or (>= '\u180B' and <= '\u180F') or (>= '\u200B' and <= '\u200F') or (>= '\u202A' and <= '\u202E')
            or (>= '\u2060' and <= '\u206F') or (>= '\uFE00' and <= '\uFE0F') or '\uFEFF';

    /// <summary>Gives how wide a white space the encoding lacks is, in thousandths of the size, or -1 where <paramref name="character"/> is none.</summary>
    private static double WhiteSpaceWidth(char character, StandardFontMetrics metrics) => character switch
    {
        '\u00A0' or '\u1680' => metrics.WidthOf(Space, metrics.Encoding),
        '\u2000' or '\u2002' => 500,
        '\u2001' or '\u2003' or '\u3000' => 1000,
        '\u2004' => 1000 / 3d,
        '\u2005' => 250,
        '\u2006' => 1000 / 6d,

        // As wide as a digit, and as a period, where the font has them; Symbol does, and ZapfDingbats has an ornament of its own there.
        '\u2007' => metrics.WidthOf((byte)'0', metrics.Encoding),
        '\u2008' => metrics.WidthOf((byte)'.', metrics.Encoding),
        '\u2009' or '\u202F' => 200,
        '\u200A' => 100,
        '\u205F' => 4000 / 18d,
        _ => -1,
    };

    /// <summary>A line: what it holds of the text, and how wide that is without the spaces it was broken at.</summary>
    private readonly record struct Line(int Start, int End, double Width);

    /// <summary>What draws one or several characters of the text.</summary>
    private readonly record struct Piece(PieceKind Kind, int Length, byte Code = 0, double Width = 0);
}
