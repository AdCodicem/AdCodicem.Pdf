using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Content;

/// <summary>Lays and draws the texts of a standard font, a code of its encoding a character: nothing is allocated for one.</summary>
internal sealed class StandardText : SimpleText
{
    private const byte Space = 32;

    private readonly byte[] _codes = new byte[1024];
    private readonly byte[] _space = [Space];
    private int _pending;
    private StandardFontResource? _font;

    /// <summary>What lays the characters the font lacks, with the fonts registered, and how: made at the first text that needs it.</summary>
    private FaceText? _faces;
    private PdfFontRegistry? _fonts;
    private (StandardFontResource Font, PdfTextStyle Asked, PdfTextStyle Given)? _facesStyle;
    private bool _fallsBack;

    /// <inheritdoc/>
    public override double Ascender => Font.Metrics.Shape.Ascender;

    /// <inheritdoc/>
    public override double Descender => Font.Metrics.Shape.Descender;

    /// <inheritdoc/>
    protected override string Refusal => _fonts is null ? $"The font {Font.Metrics.Name} has no glyph for" : $"Neither the font {Font.Metrics.Name} nor one registered has a glyph for";

    /// <summary>Determines whether an encoding has a code for a character.</summary>
    internal static bool Has(SimpleEncoding encoding, int codePoint) => codePoint <= char.MaxValue && encoding.TryEncode((char)codePoint, out _);

    /// <inheritdoc/>
    protected override bool TryAddMissing(MissingCharacters missing, ReadOnlySpan<char> characters) =>
        missing.TryAddLacking(characters, this, static (text, codePoint) => Has(text.Font.Metrics.Encoding, codePoint) || text._fonts?.Covers(codePoint) == true);

    /// <summary>Counts, of characters seen as one, those the font lacks; all of them where it has each, but not together.</summary>
    private void AddLacking(MissingCharacters missing, ReadOnlySpan<char> characters)
    {
        if (!missing.TryAddLacking(characters, Font.Metrics.Encoding, Has))
        {
            missing.Add(characters);
        }
    }

    /// <summary>Gets the font the text is drawn with.</summary>
    private StandardFontResource Font => _font!;

    /// <summary>Starts a text, with no line yet.</summary>
    /// <param name="text">The text.</param>
    /// <param name="font">Its font.</param>
    /// <param name="fonts">The fonts registered, which the characters it lacks are looked for in; null for none.</param>
    /// <param name="style">How it looks.</param>
    public void Begin(ReadOnlyMemory<char> text, StandardFontResource font, PdfFontRegistry? fonts, PdfTextStyle style)
    {
        (_font, _fonts, _fallsBack) = (font, fonts, false);
        Begin(text, style);
    }

    /// <inheritdoc/>
    public override void Prepare(GeneratedDocument document)
    {
        // The standard font is never opened: there is nothing to refuse in it.
        for (var at = _fallsBack ? 0 : Position; at < Position;)
        {
            var piece = Next(at, breaks: true);

            if (piece.Kind == PieceKind.Fallback)
            {
                _faces!.PrepareAt(document, at);
            }

            at += piece.Length;
        }
    }

    /// <inheritdoc/>
    /// <remarks>The box of a missing character scales a space up to its width, at most by a few times.</remarks>
    protected override bool IsWritable() => (!_fallsBack || FaceText.IsSpacingWritable(Style)) && ContentNumber.IsWritable(Style.HorizontalScale * BoxAdvance / Font.Metrics.WidthOf(Space, Font.Metrics.Encoding));

    /// <inheritdoc/>
    protected override void Set(PdfContentWriter content, GeneratedDocument document, bool shared) =>
        TextSettings.Set(content, document.ReferenceTo(Font), Style, shared, strokes: HasMissing || (_fallsBack && _faces!.IsBold));

    /// <inheritdoc/>
    protected override void Draw(PdfContentWriter content, GeneratedDocument document, Line line, double x, double y)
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

                var characters = Text.Span.Slice(at, piece.Length);
                AddLacking(Font.Missing, characters);
                DrawBox(content, characters, x, y);
            }
            else if (piece.Kind == PieceKind.Fallback)
            {
                if (open)
                {
                    Show(content);
                    content.EndText();
                    open = false;
                }

                var (start, from) = (at, x);

                // What shows nothing among them is extracted with them.
                for (var next = piece; next.Kind is PieceKind.Fallback or PieceKind.Nothing;)
                {
                    piece = next;
                    x += Advance(piece);
                    at += piece.Length;

                    if (at == line.End)
                    {
                        break;
                    }

                    next = Next(at, breaks: false);
                }

                _faces!.DrawPart(content, document, start, at, from, y);
                content.SetFont(document.ReferenceTo(Font), Style.Size);
                continue;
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
                    BeginActualText(content, Text.Span.Slice(at, piece.Length));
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
        BeginActualText(content, characters);
        DrawBox(content, BoxAdvance, x, y);
        Font.Use(Space);
        content.BeginText()
            .SetHorizontalScaling(Style.HorizontalScale * BoxAdvance / Font.Metrics.WidthOf(Space, Font.Metrics.Encoding))
            .MoveText(x, y)
            .ShowText((ReadOnlySpan<byte>)_space)
            .SetHorizontalScaling(Style.HorizontalScale)
            .EndText()
            .EndMarkedContent();
    }

    /// <inheritdoc/>
    protected override Piece Next(int at, bool breaks)
    {
        var text = Text.Span;
        var character = text[at];
        var metrics = Font.Metrics;
        var encoding = metrics.Encoding;

        if (UnicodeText.IsLineBreak(character))
        {
            var length = character == '\r' && at + 1 < text.Length && text[at + 1] == '\n' ? 2 : 1;
            return breaks
                ? new Piece(PieceKind.LineBreak, length)
                : SpaceOf(length);
        }

        if (character == '\t')
        {
            return SpaceOf(1);
        }

        // No character under U+0300 joins the one before it, but for the soft hyphen, which shows nothing.
        var cluster = character < '\u0300' && (at + 1 == text.Length || text[at + 1] < '\u0300') ? 1 : StringInfo.GetNextTextElementLength(text[at..]);

        if (cluster == 1)
        {
            if (UnicodeText.IsIgnorable(character))
            {
                return new Piece(PieceKind.Nothing, 1);
            }

            if (encoding.TryEncode(character, out var code))
            {
                return PieceOf(1, code);
            }

            if (UnicodeText.IsWhiteSpace(character))
            {
                return new Piece(
                    PieceKind.WhiteSpace,
                    1,
                    UnicodeText.WhiteSpaceWidth(character, metrics.WidthOf(Space, encoding), metrics.WidthOf((byte)'0', encoding), metrics.WidthOf((byte)'.', encoding)),
                    IsSpace: true,
                    Space);
            }
        }

        return NextOf(at, text.Slice(at, cluster), encoding);
    }

    /// <summary>Gives what draws one or several characters seen as one: the one they are once composed, where the encoding has it.</summary>
    private Piece NextOf(int at, ReadOnlySpan<char> cluster, SimpleEncoding encoding)
    {
        Span<int> composed = stackalloc int[UnicodeComposition.Room];

        return UnicodeComposition.Compose(cluster, composed) switch
        {
            0 => new Piece(PieceKind.Nothing, cluster.Length),
            1 when composed[0] <= char.MaxValue && encoding.TryEncode((char)composed[0], out var code) => PieceOf(cluster.Length, code),
            _ => NextFallback(at) ?? new Piece(PieceKind.Missing, cluster.Length, BoxAdvance),
        };
    }

    /// <summary>Gives what a font registered draws for the characters at <paramref name="at"/>; null where none has them.</summary>
    private Piece? NextFallback(int at)
    {
        if (_fonts is null)
        {
            return null;
        }

        if (!_fallsBack)
        {
            _faces ??= new FaceText();
            _faces.BeginFallback(Text, _fonts, Font.Metrics.Encoding, FacesStyle());
            _fallsBack = true;
        }

        return _faces!.WidthAt(at, out var length) is { } width ? new Piece(PieceKind.Fallback, length, width) : null;
    }

    /// <summary>Gives the style nearest to the font among the families of the options: a sans-serif for Helvetica, in the font's own weight and slope.</summary>
    private PdfTextStyle FacesStyle()
    {
        if (_facesStyle is { } known && known.Font == Font && ReferenceEquals(known.Asked, Style))
        {
            return known.Given;
        }

        var name = Font.Metrics.Name;
        var family = name.StartsWith("Times", StringComparison.Ordinal) ? PdfFontFamily.Serif
            : name.StartsWith("Courier", StringComparison.Ordinal) ? PdfFontFamily.Monospace
            : PdfFontFamily.SansSerif;
        var given = Style with
        {
            Font = PdfTextFont.OfFamily(family),
            Weight = name.Contains("Bold", StringComparison.Ordinal) ? PdfFontWeight.Bold : PdfFontWeight.Regular,
            Slope = name.Contains("Italic", StringComparison.Ordinal) ? PdfFontSlope.Italic
                : name.Contains("Oblique", StringComparison.Ordinal) ? PdfFontSlope.Oblique
                : PdfFontSlope.Upright,
        };
        _facesStyle = (Font, Style, given);
        return given;
    }

    private Piece SpaceOf(int length) => PieceOf(length, Space);

    /// <summary>Gives a code, after which the word spacing is added where it is the space.</summary>
    private Piece PieceOf(int length, byte code) => new(PieceKind.Glyphs, length, Font.Metrics.WidthOf(code, Font.Metrics.Encoding), code == Space, code);
}
