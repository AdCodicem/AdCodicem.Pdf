using System.Runtime.InteropServices;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.Fonts.Registry;
using AdCodicem.Pdf.Fonts.Standard;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Content;

/// <summary>Lays and draws the texts of the fonts registered, each part of one in the face that has its characters.</summary>
/// <remarks>
/// The faces of a text are chosen in the order it is written, as far as its lines go: what was chosen is kept until the next text, and
/// what a text leaves over is not looked at.
/// </remarks>
internal sealed class FaceText : SimpleText
{
    /// <summary>How much an imitated oblique leans: the tangent of 14 degrees, as CSS has it.</summary>
    private const double Lean = 0.2493;

    /// <summary>More glyphs than any writing has in one letter, whose spacings are taken back at once.</summary>
    private const double MostApart = 64;

    /// <summary>The most parts of a text whose memory is kept for the next, some pages of it.</summary>
    private const int MostKept = 1 << 14;

    private readonly List<Item> _items = [];
    private readonly List<PdfGlyph> _glyphs = [];
    private PdfFontRegistry? _fonts;
    private PdfFamilyTextFont? _font;
    private FontResolver? _resolver;
    private FontMeasures? _measures;
    private RegisteredFont? _measured;
    private int _next;

    /// <summary>The encoding of the standard font whose missing characters this lays; null where the text is this one's alone.</summary>
    private SimpleEncoding? _encoding;
    private bool _drawsBoxes;

    /// <summary>What the content is set to: the font, once it was drawn with, and whether it draws bolder.</summary>
    private RegisteredFont? _drawn;
    private EmbeddedFace? _face;
    private bool _isBold;

    /// <inheritdoc/>
    public override double Ascender => Primary.Ascender * 1000d / Primary.UnitsPerEm;

    /// <inheritdoc/>
    public override double Descender => Primary.Descender * 1000d / Primary.UnitsPerEm;

    /// <inheritdoc/>
    protected override string Refusal => "No font registered has a glyph for";

    /// <summary>Gets a value indicating whether a face lighter than the style is drawn thicker.</summary>
    public bool IsBold => Font.SynthesizeStyles && Style.Painting != PdfTextPainting.Invisible && FontMatcher.IsBold(Font.Weight);

    /// <summary>Gets how many parts of a text there is memory for.</summary>
    public int Kept => Math.Max(_items.Capacity, _glyphs.Capacity);

    /// <summary>Gets the families the text asks for, and the face it asks of them.</summary>
    private PdfFamilyTextFont Font => _font!;

    private PdfFontFace Primary => _resolver!.Primary.Face;

    /// <summary>Starts a text, with no line yet.</summary>
    /// <param name="text">The text.</param>
    /// <param name="fonts">The fonts registered.</param>
    /// <param name="font">Those the text asks for, whatever the style's own is.</param>
    /// <param name="style">How the text looks.</param>
    /// <param name="drawsBoxes">Whether a missing character is a box drawn, where the glyph a face has for one is forbidden.</param>
    /// <exception cref="InvalidOperationException">No font is registered.</exception>
    public void Begin(ReadOnlyMemory<char> text, PdfFontRegistry fonts, PdfFamilyTextFont font, PdfTextStyle style, bool drawsBoxes)
    {
        if (!ReferenceEquals(_font, font) || _resolver is null)
        {
            _resolver = fonts.ResolverOf(font);
            _font = font;
        }

        _fonts = fonts;
        _encoding = null;
        _drawsBoxes = drawsBoxes;
        Clear(_items);
        Clear(_glyphs);
        _next = 0;
        _resolver.Begin(text);
        Begin(text, style);
    }

    /// <summary>Starts a text whose own font is a standard one: this lays the parts that font lacks, each a fallback.</summary>
    public void BeginFallback(ReadOnlyMemory<char> text, PdfFontRegistry fonts, SimpleEncoding encoding, PdfFamilyTextFont font, PdfTextStyle style)
    {
        Begin(text, fonts, font, style, drawsBoxes: false);
        _encoding = encoding;
    }

    /// <inheritdoc/>
    protected override bool TryAddMissing(MissingCharacters missing, ReadOnlySpan<char> characters) =>
        missing.TryAddLacking(characters, this, static (text, codePoint) => text._resolver!.AsksForOneWith(codePoint) || text._fonts!.Covers(codePoint));

    /// <summary>Gives how wide what starts at <paramref name="at"/> is, in thousandths of the size, and how many characters it is; null where no face has them.</summary>
    public double? WidthAt(int at, out int length)
    {
        var item = ItemAt(at);
        length = item.Length;
        return item.Kind == FontClusterKind.Missing ? null : item.Width;
    }

    /// <summary>Does for what starts at <paramref name="at"/> what <see cref="SimpleText.Prepare"/> does for the lines.</summary>
    public void PrepareAt(DrawingHost document, int at)
    {
        var item = ItemAt(at);
        Prepare(document.FaceOf(item.Font.Face), item);
    }

    /// <summary>Draws the characters from <paramref name="start"/> to <paramref name="end"/>, and leaves what it set as it was but for the font.</summary>
    public void DrawPart(PdfContentWriter content, DrawingHost document, int start, int end, double x, double y)
    {
        (_drawn, _face, _isBold) = (null, null, false);
        Draw(content, document, new Line(start, end, 0), x, y);
        SetBold(content, false);
    }

    /// <inheritdoc/>
    /// <remarks>It opens each font the lines are drawn with, and asks it for each width, which is what may refuse one.</remarks>
    public override void Prepare(DrawingHost document)
    {
        var (last, face) = (default(RegisteredFont), default(EmbeddedFace));

        foreach (var line in Lines)
        {
            for (var at = line.Start; at < line.End;)
            {
                var item = ItemAt(at);

                if (item.Font != last)
                {
                    last = item.Font;
                    face = document.FaceOf(last.Face);
                }

                Prepare(face!, item);
                at += item.Length;
            }
        }
    }

    /// <summary>Tells whether the spacings are ones a PDF file holds as adjustments, in thousandths of the size.</summary>
    /// <remarks>A viewer adds no word spacing to a code of two bytes, and one of characters within a letter whose accent is apart: both are adjusted.</remarks>
    public static bool IsSpacingWritable(PdfTextStyle style) =>
        ContentNumber.IsWritable(((Math.Abs(style.WordSpacing) + (MostApart * Math.Abs(style.CharacterSpacing))) * 1000 / style.Size) + int.MaxValue);

    /// <inheritdoc/>
    protected override bool IsWritable() => IsSpacingWritable(Style);

    /// <inheritdoc/>
    protected override Piece Next(int at, bool breaks)
    {
        var item = ItemAt(at);

        return item.Kind switch
        {
            _ when breaks && UnicodeText.IsLineBreak(Text.Span[at]) => new Piece(PieceKind.LineBreak, item.Length),
            FontClusterKind.Nothing => new Piece(PieceKind.Nothing, item.Length),
            FontClusterKind.Missing => new Piece(PieceKind.Missing, item.Length, item.Width),
            FontClusterKind.WhiteSpace => new Piece(PieceKind.WhiteSpace, item.Length, item.Width, item.IsSpace),
            _ => new Piece(PieceKind.Glyphs, item.Length, item.Width, item.IsSpace),
        };
    }

    /// <inheritdoc/>
    protected override void Set(PdfContentWriter content, DrawingHost document, bool shared)
    {
        var strokes = HasMissing;

        foreach (var line in Lines)
        {
            for (var at = line.Start; at < line.End;)
            {
                var item = ItemAt(at);
                strokes |= Thickens(item.Font);
                at += item.Length;
            }
        }

        _face = FirstFace(document);
        (_drawn, _isBold) = (null, false);
        TextSettings.Set(content, document.ReferenceTo(_face.Font), Style, shared, strokes);
    }

    /// <inheritdoc/>
    public override PdfFontReference FontOf(DrawingHost document) => document.ReferenceTo(FirstFace(document).Font);

    /// <summary>Gives the face of the first character that shows something.</summary>
    private EmbeddedFace FirstFace(DrawingHost document)
    {
        var first = default(RegisteredFont);

        foreach (var line in Lines)
        {
            for (var at = line.Start; first is null && at < line.End;)
            {
                var item = ItemAt(at);
                first = item.Kind == FontClusterKind.Nothing ? null : item.Font;
                at += item.Length;
            }
        }

        return document.FaceOf(first!.Face);
    }

    /// <inheritdoc/>
    protected override void Draw(PdfContentWriter content, DrawingHost document, Line line, double x, double y)
    {
        var open = default(RegisteredFont);

        for (var at = line.Start; at < line.End;)
        {
            var item = ItemAt(at);
            var characters = item.Length;

            // What shows nothing goes with what comes before it, so that it is extracted.
            while (at + characters < line.End && ItemAt(at + characters) is { Kind: FontClusterKind.Nothing } silent)
            {
                characters += silent.Length;
            }

            var text = Text.Span.Slice(at, characters);
            var isBox = item.Kind == FontClusterKind.Missing && (_drawsBoxes || !_fonts!.MeasuresOf(item.Font).HasBox);

            if (item.Kind != FontClusterKind.Nothing)
            {
                if (open is not null && (isBox || open != item.Font))
                {
                    End(content, document);
                    open = null;
                }

                if (item.Font != _drawn)
                {
                    Use(content, document, item.Font);
                }

                var face = _face!;

                if (isBox)
                {
                    DrawBox(content, document, face, item, text, x, y);
                }
                else
                {
                    if (open is null)
                    {
                        Begin(content, document, face, item.Font, x, y);
                        open = item.Font;
                    }

                    // A tab or a line end is extracted as the space it is drawn as.
                    var says = item.Kind != FontClusterKind.Space || text[0] == ' ' ? text : characters == item.Length ? " " : string.Concat(" ", text[item.Length..]);
                    document.Glyphs.Add(says, CollectionsMarshal.AsSpan(_glyphs).Slice(item.FirstGlyph, item.GlyphCount), item.IsSpace);
                }

                if (item.IsFallback || _encoding is not null)
                {
                    AddFallback(face, Text.Span.Slice(at, item.Length));
                }

                if (item.Kind == FontClusterKind.Glyphs && (UnicodeScript.NeedsShaping(item.Script) || (item.GlyphCount > 1 && item.Script == UnicodeScript.Hangul)))
                {
                    document.ReportUnshaped(item.Script);
                }

                x += Advance(Next(at, breaks: false));
            }

            at += characters;
        }

        if (open is not null)
        {
            End(content, document);
        }
    }

    /// <summary>Asks the font for each width, and puts the accents of a letter over it.</summary>
    /// <remarks>
    /// A font made to be shaped leaves its accents beside the letter, for its own tables to place, and one of cells gives each its own. One
    /// whose middle is outside the letter goes over the letter's; the others are where the font means them, and so are those that belong
    /// elsewhere, as a tie between two letters, but for the cell <see cref="ClusterGlyphs"/> takes them back by.
    /// </remarks>
    private void Prepare(EmbeddedFace face, in Item item)
    {
        var glyphs = CollectionsMarshal.AsSpan(_glyphs).Slice(item.FirstGlyph, item.GlyphCount);
        var isCentered = glyphs.Length > 1 && UnicodeComposition.CentersMarks(Text.Span.Slice(item.Start, item.Length));
        var (pen, letter, start) = (0d, default(PdfRectangle?), 0d);

        foreach (ref var glyph in glyphs)
        {
            face.Font.WidthOf(glyph.Id);

            if (isCentered && glyph.Advance != 0)
            {
                (letter, start) = (face.Font.BoxOf(glyph.Id), pen);
            }
            else if (isCentered && letter is { } under && face.Font.BoxOf(glyph.Id) is { } accent)
            {
                var middle = pen - start + ((accent.Left + accent.Right) / 2);
                var offset = middle < under.Left || middle > under.Right ? ((under.Left + under.Right) / 2) - middle : 0;
                glyph = glyph with { OffsetX = (int)Math.Round(offset, MidpointRounding.AwayFromZero) };
            }
            else if (glyph.OffsetX != 0 && face.Font.BoxOf(glyph.Id) is { } drawn && drawn.Left + drawn.Right < 0)
            {
                // The font draws it back over the letter already, for all the width it gives it.
                glyph = glyph with { OffsetX = 0 };
            }

            pen += glyph.Advance;
        }
    }

    /// <summary>Counts the characters a style's own fonts lack: of a letter and its accent, the one of them they do.</summary>
    private void AddFallback(EmbeddedFace face, ReadOnlySpan<char> characters)
    {
        var isLacking = _encoding is { } encoding
            ? face.Fallback.TryAddLacking(characters, encoding, StandardText.Has)
            : face.Fallback.TryAddLacking(characters, _resolver!, static (resolver, codePoint) => resolver.AsksForOneWith(codePoint));

        // They have each, but no one of them has all.
        if (!isLacking)
        {
            face.Fallback.Add(characters);
        }
    }

    private static void End(PdfContentWriter content, DrawingHost document)
    {
        document.Glyphs.End();
        content.EndText();
    }

    private void Begin(PdfContentWriter content, DrawingHost document, EmbeddedFace face, RegisteredFont font, double x, double y)
    {
        content.BeginText();

        if (Font.SynthesizeStyles && FontMatcher.SynthesizesOblique(font.Face, Font.Slope))
        {
            face.IsLeaned = true;
            content.SetTextMatrix(1, 0, Lean, 1, x, y);
        }
        else
        {
            content.MoveText(x, y);
        }

        document.Glyphs.Begin(content, face, Style, 1);
    }

    private static void Clear<T>(List<T> list)
    {
        list.Clear();

        if (list.Capacity > MostKept)
        {
            list.Capacity = 0;
        }
    }

    /// <summary>Sets the font, and what draws it bolder where it has to be, if they are not.</summary>
    private void Use(PdfContentWriter content, DrawingHost document, RegisteredFont font)
    {
        var face = document.FaceOf(font.Face);

        if (face != _face)
        {
            _face = face;
            content.SetFont(document.ReferenceTo(face.Font), Style.Size);
        }

        _drawn = font;

        var isBold = Thickens(font);
        face.IsThickened |= isBold;
        SetBold(content, isBold);
    }

    private void SetBold(PdfContentWriter content, bool isBold)
    {
        if (isBold == _isBold)
        {
            return;
        }

        _isBold = isBold;

        if (Style.Painting == PdfTextPainting.Outlined)
        {
            content.SetLineWidth(Style.Size * TextSettings.OutlineRatio * (isBold ? 2 : 1));
        }
        else
        {
            content.SetTextRenderingMode(isBold ? PdfTextRenderingMode.FillAndStroke : PdfTextRenderingMode.Fill);
        }
    }

    private bool Thickens(RegisteredFont font) => IsBold && FontMatcher.SynthesizesBold(font.Face, Font.Weight);

    /// <summary>
    /// Draws a box for characters no face has, and says what they are: a space as wide as the box, where an extractor finds them, since it
    /// finds none where a path alone is drawn.
    /// </summary>
    private void DrawBox(PdfContentWriter content, DrawingHost document, EmbeddedFace face, Item item, ReadOnlySpan<char> characters, double x, double y)
    {
        face.Missing.AddLacking(Text.Span.Slice(item.Start, item.Length), item.Font.Face.Coverage);
        BeginActualText(content, characters);
        DrawBox(content, item.Width, x, y);
        var measures = _fonts!.MeasuresOf(item.Font);
        var glyph = measures.FirstWideGlyph;
        var isSpace = glyph == measures.SpaceGlyph;

        // A face without a space has another glyph stand under the box, unseen. One without a glyph that has a width has nothing to give.
        if (glyph != 0)
        {
            var scale = Style.HorizontalScale * item.Width / measures.WidthOf(glyph);
            var code = face.Font.Use(glyph);
            content.BeginText();

            if (!isSpace)
            {
                content.SetTextRenderingMode(PdfTextRenderingMode.Invisible);
            }

            content.SetHorizontalScaling(ContentNumber.IsWritable(scale) ? scale : Style.HorizontalScale)
                .MoveText(x, y)
                .ShowText((ReadOnlySpan<byte>)[(byte)(code >> 8), (byte)code])
                .SetHorizontalScaling(Style.HorizontalScale);

            if (!isSpace)
            {
                content.SetTextRenderingMode(Style.Painting switch
                {
                    PdfTextPainting.Outlined => PdfTextRenderingMode.Stroke,
                    PdfTextPainting.Invisible => PdfTextRenderingMode.Invisible,
                    _ => _isBold ? PdfTextRenderingMode.FillAndStroke : PdfTextRenderingMode.Fill,
                });
            }

            content.EndText();
        }

        content.EndMarkedContent();
    }

    /// <summary>Gives what starts at a character, its face chosen where the text was not read as far.</summary>
    private Item ItemAt(int at)
    {
        if (_next < _items.Count && _items[_next].Start == at)
        {
            return _items[_next++];
        }

        while (_items.Count == 0 || _items[^1].Start < at)
        {
            Read();
        }

        var (low, high) = (0, _items.Count - 1);

        while (low < high)
        {
            var middle = (low + high) >>> 1;
            (low, high) = _items[middle].Start < at ? (middle + 1, high) : (low, middle);
        }

        _next = low + 1;
        return _items[low];
    }

    /// <summary>Chooses the face of the next characters, and their glyphs.</summary>
    private void Read()
    {
        _resolver!.TryRead(out var cluster);
        var characters = Text.Span.Slice(cluster.Start, cluster.Length);

        // Those that show nothing open the text apart from what they come with, which may end a line.
        var silent = 0;

        while (cluster.Kind != FontClusterKind.Nothing && UnicodeText.IsIgnorable(UnicodeText.CodePointAt(characters, silent, out var length)))
        {
            silent += length;
        }

        if (silent > 0)
        {
            _items.Add(new Item(cluster.Start, silent, FontClusterKind.Nothing, cluster.Font));
            cluster = cluster with { Start = cluster.Start + silent, Length = cluster.Length - silent };
            characters = characters[silent..];
        }

        if (cluster.Font != _measured)
        {
            (_measured, _measures) = (cluster.Font, _fonts!.MeasuresOf(cluster.Font));
        }

        var first = _glyphs.Count;
        var width = ClusterGlyphs.Add(characters, cluster, _measures!, _glyphs);
        _items.Add(new Item(
            cluster.Start,
            cluster.Length,
            cluster.Kind,
            cluster.Font,
            width,
            first,
            _glyphs.Count - first,
            ClusterGlyphs.IsSpace(characters, cluster.Kind),
            cluster.Script,
            cluster.IsFallback));
    }

    /// <summary>What a face draws for characters a reader sees as one.</summary>
    /// <param name="Start">Where they start.</param>
    /// <param name="Length">How many they are.</param>
    /// <param name="Kind">What draws them.</param>
    /// <param name="Font">The face.</param>
    /// <param name="Width">How wide they are, in thousandths of the size.</param>
    /// <param name="FirstGlyph">The first of their glyphs.</param>
    /// <param name="GlyphCount">How many those are.</param>
    /// <param name="IsSpace">Whether the word spacing is added after them.</param>
    /// <param name="Script">Their script; -1 for what several share.</param>
    /// <param name="IsFallback">Whether the style asks for another font, which lacks them.</param>
    private readonly record struct Item(
        int Start, int Length, FontClusterKind Kind, RegisteredFont Font, double Width = 0, int FirstGlyph = 0, int GlyphCount = 0, bool IsSpace = false, int Script = -1, bool IsFallback = false);
}
