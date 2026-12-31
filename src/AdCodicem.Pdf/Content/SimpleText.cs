using System.Runtime.InteropServices;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// The core's own path from a text to a page: a glyph a character, in the order they are written, without kerning, ligature or
/// reordering, on lines broken at spaces. One lays every text of a document in one kind of font, a text at a time.
/// </summary>
/// <remarks>A line holds where it starts and ends in the text, whose characters are looked up again when it is drawn.</remarks>
internal abstract class SimpleText
{
    /// <summary>How wide the box drawn for a missing character is, in thousandths of the size, its margins included.</summary>
    internal const int BoxAdvance = 600;

    /// <summary>What a width that is computed may pass the one it is held to by, for its last digits.</summary>
    private const double Tolerance = 1 + 1e-9;

    private static readonly PdfName Span = PdfName.Get("Span");
    private static readonly PdfName ActualText = PdfName.Get("ActualText");

    private readonly List<Line> _lines = [];
    private bool _drawn;

    protected enum PieceKind
    {
        /// <summary>What a font has for them.</summary>
        Glyphs,

        /// <summary>A white space the font lacks, drawn as its space, as wide as the character asks for.</summary>
        WhiteSpace,

        /// <summary>Characters that show nothing and have no width.</summary>
        Nothing,

        /// <summary>Characters a font registered has, and the standard one the text asks for lacks.</summary>
        Fallback,

        /// <summary>Characters no font has, drawn as a box.</summary>
        Missing,

        /// <summary>The end of a line of the text's.</summary>
        LineBreak,
    }

    /// <summary>Gets how far above the baseline the letters of the font go, in thousandths of the size.</summary>
    public abstract double Ascender { get; }

    /// <summary>Gets how far from the baseline they go under it, as a negative number of the same.</summary>
    public abstract double Descender { get; }

    /// <summary>Gets how many lines were added.</summary>
    public int LineCount => _lines.Count;

    /// <summary>Gets where the next line starts in the text.</summary>
    public int Position { get; private set; }

    /// <summary>Gets a value indicating whether the lines hold the whole text.</summary>
    public bool IsAtEnd => Position == Text.Length;

    /// <summary>Gets a value indicating whether the lines draw nothing, a space included.</summary>
    public bool IsBlank => !_drawn;

    /// <summary>Gets the room added after each character, in points, which a line's last has none of.</summary>
    private double Gap => Style.CharacterSpacing * Scale;

    /// <summary>Gives how wide a line is, in points, without the spaces it ends with where it was broken there.</summary>
    internal double LineWidth(int line) => _lines[line].Width;

    /// <summary>Gets the lines.</summary>
    protected ReadOnlySpan<Line> Lines => CollectionsMarshal.AsSpan(_lines);

    /// <summary>Gets the text.</summary>
    protected ReadOnlyMemory<char> Text { get; private set; }

    /// <summary>Gets how it looks.</summary>
    protected PdfTextStyle Style { get; private set; } = PdfTextStyle.Default;

    /// <summary>Gets what the horizontal scale of the style multiplies by.</summary>
    protected double Scale { get; private set; }

    /// <summary>Gets a value indicating whether a line holds a character no font has.</summary>
    protected bool HasMissing { get; private set; }

    /// <summary>Gets how far from the start of its line the text goes, in points: either way, and further than its end where a spacing is negative.</summary>
    protected double Farthest { get; private set; }

    /// <summary>Starts a text, with no line yet.</summary>
    protected void Begin(ReadOnlyMemory<char> text, PdfTextStyle style)
    {
        _lines.Clear();
        Text = text;
        Style = style;
        Scale = style.HorizontalScale / 100;
        _drawn = HasMissing = false;
        Farthest = 0;
        Position = 0;
    }

    /// <summary>Adds the rest of the text as one line, a line break in it a space.</summary>
    public void AddLine()
    {
        var width = 0d;
        var visible = 0d;

        for (var at = 0; at < Text.Length;)
        {
            var piece = Next(at, breaks: false);
            Take(piece);
            width += Advance(piece);
            Reach(width);
            visible = piece.Kind == PieceKind.Nothing ? visible : width - Gap;
            at += piece.Length;
        }

        _lines.Add(new Line(0, Text.Length, visible));
        Position = Text.Length;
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

        while (at < Text.Length)
        {
            var piece = Next(at, breaks: true);

            if (piece.Kind == PieceKind.LineBreak)
            {
                Close(start, at, visible, at + piece.Length);
                return;
            }

            var next = width + Advance(piece);
            Reach(next);

            // A mark on a space makes it a box or a letter of its own, which is seen.
            if (piece.Kind != PieceKind.Missing && IsBreakingSpace(Text.Span.Slice(at, piece.Length)))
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
        if (!HasMissing)
        {
            return;
        }

        var (missing, apart) = (new MissingCharacters(), new MissingCharacters());

        foreach (var line in _lines)
        {
            for (var at = line.Start; at < line.End;)
            {
                var piece = Next(at, breaks: false);

                if (piece.Kind == PieceKind.Missing && !TryAddMissing(missing, Text.Span.Slice(at, piece.Length)))
                {
                    apart.Add(Text.Span.Slice(at, piece.Length));
                }

                at += piece.Length;
            }
        }

        var named = missing.Count > 0 ? $"{missing}" : $"{apart} together";
        throw new ArgumentException($"{Refusal} {named}, and the options refuse a missing character.", "text");
    }

    /// <summary>Has the document ready for what draws the lines, so that a font which cannot be drawn with is refused before anything is written.</summary>
    public abstract void Prepare(DrawingHost document);

    /// <summary>Draws the lines, in a graphics state of their own the caller saved: what they set stays in it.</summary>
    /// <param name="content">The page's content.</param>
    /// <param name="document">The document, which names its fonts.</param>
    /// <param name="x">The left edge of the lines.</param>
    /// <param name="y">The baseline of the first.</param>
    /// <param name="step">How far each is under the one before.</param>
    /// <param name="width">The width they are aligned in.</param>
    /// <param name="alignment">How they are.</param>
    /// <param name="shared">Whether the caller writes this content too, and may have set what a text does not say; or it starts with what another set.</param>
    public void Draw(PdfContentWriter content, DrawingHost document, double x, double y, double step, double width, PdfTextAlignment alignment, bool shared)
    {
        if (Style.Language is { } language)
        {
            var properties = new PdfDictionary(1);
            properties.Set(PdfName.Lang, PdfString.FromText(language.Value));
            content.BeginMarkedContent(Span, properties);
        }

        Set(content, document, shared);

        for (var i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            var offset = alignment switch
            {
                PdfTextAlignment.Center => (width - line.Width) / 2,
                PdfTextAlignment.Right => width - line.Width,
                _ => 0,
            };

            Draw(content, document, line, x + offset, y - (i * step));
        }

        if (Style.Language is not null)
        {
            content.EndMarkedContent();
        }
    }

    /// <summary>Refuses the lines where drawing them would write a number a PDF file does not hold.</summary>
    /// <exception cref="ArgumentException">It would.</exception>
    public void RefuseOutOfReach(double x, double y, double step, double width)
    {
        // Where it starts in the width it is aligned in, then as far as it goes, and a box more.
        var reach = Math.Abs(width) + Farthest + (Style.Size * Scale);

        if (!ContentNumber.IsWritable(Math.Abs(x) + (2 * reach))
            || !ContentNumber.IsWritable(Math.Abs(y) + (_lines.Count * step) + Style.Size)
            || !IsWritable())
        {
            throw new ArgumentException("The text reaches farther than a number of a PDF file does.");
        }
    }

    /// <summary>Gets what a refusal says of the characters no font has, before it names them.</summary>
    protected abstract string Refusal { get; }

    /// <summary>Counts, of characters seen as one that no font has, those every font lacks; false where each is in one font or another.</summary>
    protected abstract bool TryAddMissing(MissingCharacters missing, ReadOnlySpan<char> characters);

    /// <summary>Gives what draws the characters at <paramref name="at"/> that a reader sees as one.</summary>
    protected abstract Piece Next(int at, bool breaks);

    /// <summary>Tells whether the numbers this kind of font is drawn with, beside the places, are ones a PDF file holds.</summary>
    protected abstract bool IsWritable();

    /// <summary>Sets what the lines are drawn with.</summary>
    protected abstract void Set(PdfContentWriter content, DrawingHost document, bool shared);

    /// <summary>Gives the font the lines start with, which are not blank.</summary>
    public abstract PdfFontReference FontOf(DrawingHost document);

    /// <summary>Draws a line from where it starts.</summary>
    protected abstract void Draw(PdfContentWriter content, DrawingHost document, Line line, double x, double y);

    /// <summary>Gives how far <paramref name="piece"/> moves the position, in points (ISO 32000-1, 9.4.4).</summary>
    protected double Advance(Piece piece) => piece.Kind == PieceKind.Nothing
        ? 0
        : ((piece.Width * Style.Size / 1000) + Style.CharacterSpacing + (piece.IsSpace ? Style.WordSpacing : 0)) * Scale;

    /// <summary>Draws the box of a missing character, unless the text is invisible, within what says the character.</summary>
    /// <param name="content">The content.</param>
    /// <param name="advance">How far the box moves the position, in thousandths of the size.</param>
    /// <param name="x">Where it starts.</param>
    /// <param name="y">The baseline.</param>
    protected void DrawBox(PdfContentWriter content, double advance, double x, double y)
    {
        var unit = Style.Size / 1000;

        if (Style.Painting != PdfTextPainting.Invisible)
        {
            content.Rectangle(x + (advance / 8 * unit * Scale), y, advance * 3 / 4 * unit * Scale, 660 * unit).Stroke();
        }
    }

    /// <summary>Marks what follows as showing <paramref name="characters"/>.</summary>
    internal static void BeginActualText(PdfContentWriter content, ReadOnlySpan<char> characters)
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

    private void Reach(double width) => Farthest = Math.Max(Farthest, Math.Abs(width));

    private void Take(Piece piece)
    {
        _drawn |= piece.Kind != PieceKind.Nothing;
        HasMissing |= piece.Kind == PieceKind.Missing;
    }

    /// <summary>Determines whether a line may end after some characters seen as one: a space, and what shows nothing after it.</summary>
    private static bool IsBreakingSpace(ReadOnlySpan<char> characters)
    {
        if (!IsBreakingSpace(characters[0]))
        {
            return false;
        }

        for (var at = 1; at < characters.Length;)
        {
            if (!UnicodeText.IsIgnorable(UnicodeText.CodePointAt(characters, at, out var length)))
            {
                return false;
            }

            at += length;
        }

        return true;
    }

    /// <summary>Determines whether a line may end after <paramref name="character"/>: a space, but those that forbid it.</summary>
    private static bool IsBreakingSpace(char character) =>
        character is ' ' or '\t' or '\u1680' or (>= '\u2000' and <= '\u200B' and not '\u2007') or '\u205F' or '\u3000';

    /// <summary>A line: what it holds of the text, and how wide that is without the spaces it was broken at.</summary>
    protected readonly record struct Line(int Start, int End, double Width);

    /// <summary>What draws one or several characters of the text.</summary>
    /// <param name="Kind">What it is.</param>
    /// <param name="Length">How many characters it draws.</param>
    /// <param name="Width">How wide it is, in thousandths of the size.</param>
    /// <param name="IsSpace">Whether the word spacing is added after it.</param>
    /// <param name="Code">The code that draws it in a standard font.</param>
    protected readonly record struct Piece(PieceKind Kind, int Length, double Width = 0, bool IsSpace = false, byte Code = 0);
}
