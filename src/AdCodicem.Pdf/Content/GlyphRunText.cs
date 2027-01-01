using System.Runtime.InteropServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Content;

/// <summary>Draws the runs of glyphs of a document, one at a time.</summary>
/// <remarks>
/// <para>
/// A viewer moves by the widths the font declares, rounded, and by the character spacing after each glyph. Where that is not where the run
/// has the next glyph, the difference is written, rounded, and what the rounding leaves is carried to the next: no error adds up.
/// </para>
/// <para>
/// The code of a glyph that draws a cluster alone maps to the cluster's characters. Several glyphs that draw one are marked with its text,
/// the first mapped to it and the others to U+FFFD, for a reader that knows no such mark.
/// </para>
/// </remarks>
internal sealed class GlyphRunText
{
    /// <summary>The bytes of codes an operator shows at most: PDF/A-1 bounds a string to 65,535 bytes and an array to 8,191 elements, and PDF/A-2 a string to 32,767.</summary>
    private const int MaxShown = 2048;

    private static readonly PdfName Span = PdfName.Get("Span");

    private readonly List<PdfTextPiece> _pieces = [];
    private readonly byte[] _codes = new byte[MaxShown];
    private int _length;
    private int _start;
    private PdfContentWriter? _content;
    private EmbeddedFace? _face;
    private PdfTextStyle _style = PdfTextStyle.Default;
    private double _toThousandths;

    /// <summary>Where the glyphs have the next one, in thousandths of the size.</summary>
    private double _pen;

    /// <summary>Where a viewer would draw it.</summary>
    private double _position;
    private int _rise;

    /// <summary>Refuses a run whose place, or whose glyphs' places, a PDF file does not hold.</summary>
    /// <remarks>It asks the font for each width the run is drawn with, so that what refuses one does before anything is written.</remarks>
    /// <exception cref="ArgumentException">One is.</exception>
    /// <exception cref="PdfLimitExceededException">A width takes more work than the guards the font is read under allow, and they throw.</exception>
    public static void RefuseOutOfReach(PdfFontResource font, PdfGlyphRun run, double x, PdfTextStyle style)
    {
        var (reach, widths) = (0d, 0d);

        foreach (var glyph in run.Glyphs)
        {
            reach += Math.Abs((double)glyph.Advance) + Math.Abs((double)glyph.OffsetX);
            widths += Math.Abs((double)font.WidthOf(glyph.Id));
        }

        var unit = 1000d / run.Face.UnitsPerEm;
        var spacing = run.Glyphs.Length * (Math.Abs(style.CharacterSpacing) + Math.Abs(style.WordSpacing));
        var adjustments = (reach * unit) + (spacing * 1000 / style.Size) + widths;

        // Its height is not looked at: a rise, an int of the face's units at a size of a billion points at most, takes no height a reader holds past what it holds.
        if (!ContentNumber.IsWritable(adjustments)
            || !ContentNumber.IsWritable(Math.Abs(x) + (adjustments * style.Size * style.HorizontalScale / 100_000)))
        {
            throw new ArgumentException("The run reaches farther than a number of a PDF file does.", nameof(run));
        }
    }

    /// <summary>Draws a run that has a glyph, in a graphics state of its own the caller saved.</summary>
    /// <param name="content">The content.</param>
    /// <param name="document">The document, which names its fonts.</param>
    /// <param name="face">The face of the run, in the document.</param>
    /// <param name="run">The run.</param>
    /// <param name="x">Where it starts.</param>
    /// <param name="y">Its baseline.</param>
    /// <param name="style">How it looks.</param>
    /// <param name="imitations">What of the style the face lacks.</param>
    /// <param name="shared">Whether something else may have set what the text does not say.</param>
    public void Draw(PdfContentWriter content, DrawingHost document, EmbeddedFace face, PdfGlyphRun run, double x, double y, PdfTextStyle style, GlyphImitations imitations, bool shared)
    {
        if (style.Language is { } language)
        {
            var properties = new PdfDictionary(1);
            properties.Set(PdfName.Lang, PdfString.FromText(language.Value));
            content.BeginMarkedContent(Span, properties);
        }

        var glyphs = run.Glyphs;
        var isBold = imitations.HasFlag(GlyphImitations.Bold) && style.Painting != PdfTextPainting.Invisible;
        face.Imitations |= isBold ? imitations : imitations & ~GlyphImitations.Bold;
        TextSettings.Set(content, document.ReferenceTo(face.Font), style, shared, strokes: isBold);

        if (isBold)
        {
            TextSettings.SetBold(content, style, isBold);
        }

        content.BeginText();

        if (imitations.HasFlag(GlyphImitations.Oblique))
        {
            content.SetTextMatrix(1, 0, TextSettings.Lean, 1, x, y);
        }
        else
        {
            content.MoveText(x, y);
        }

        Begin(content, face, style, 1000d / run.Face.UnitsPerEm);

        for (var first = 0; first < glyphs.Length;)
        {
            var next = first + 1;

            while (next < glyphs.Length && glyphs[next].Cluster == glyphs[first].Cluster)
            {
                next++;
            }

            var text = TextOf(run, first, next);
            Add(text, glyphs[first..next], IsSpace(text[^1]));
            first = next;
        }

        End();
        content.EndText();

        if (style.Language is not null)
        {
            content.EndMarkedContent();
        }
    }

    /// <summary>Starts to show glyphs where the text object the caller began stands, its font and its settings set.</summary>
    /// <param name="content">The content.</param>
    /// <param name="face">The face of the glyphs.</param>
    /// <param name="style">How they look.</param>
    /// <param name="toThousandths">What makes thousandths of the size of the glyphs' advances and offsets.</param>
    public void Begin(PdfContentWriter content, EmbeddedFace face, PdfTextStyle style, double toThousandths)
    {
        (_content, _face, _style, _toThousandths) = (content, face, style, toThousandths);
        (_pen, _position, _rise) = (0, 0, 0);

        // What was drawn before may have been refused halfway.
        (_length, _start) = (0, 0);
        _pieces.Clear();
    }

    /// <summary>Shows the glyphs of a cluster.</summary>
    /// <param name="text">The characters they draw.</param>
    /// <param name="glyphs">The glyphs.</param>
    /// <param name="isSpace">Whether the word spacing is added after them.</param>
    public void Add(ReadOnlySpan<char> text, ReadOnlySpan<PdfGlyph> glyphs, bool isSpace)
    {
        var (content, font) = (_content!, _face!.Font);
        var isShort = text.Length <= UnicodeMap.MaxLength;
        var code = isShort ? (ushort)0 : font.Use(glyphs[0].Id);
        var says = isShort && font.TryUse(glyphs[0].Id, text, out code);
        var isMarked = glyphs.Length > 1 || !says;
        var isMissing = false;
        var spacing = _style.CharacterSpacing * 1000 / _style.Size;

        if (isMarked)
        {
            Show(content);
        }

        for (var i = 0; i < glyphs.Length; i++)
        {
            var glyph = glyphs[i];
            isMissing |= glyph.Id == 0;

            if (i > 0)
            {
                code = font.Use(glyph.Id);
            }

            if (glyph.OffsetY != _rise)
            {
                Show(content);
                _rise = glyph.OffsetY;
                content.SetTextRise(_rise * _toThousandths * _style.Size / 1000);
            }

            if (isMarked && i == 0)
            {
                SimpleText.BeginActualText(content, text);
            }

            var adjustment = Math.Round(_position - _pen - (glyph.OffsetX * _toThousandths), MidpointRounding.AwayFromZero);

            if (adjustment != 0)
            {
                Adjust(adjustment);
                _position -= adjustment;
            }

            if (_length == MaxShown)
            {
                Show(content);
            }

            Add(code);
            _position += font.WidthOf(glyph.Id) + spacing;
            _pen += glyph.Advance * _toThousandths;
        }

        // A viewer adds the word spacing to no code of two bytes.
        _pen += spacing + (isSpace ? _style.WordSpacing * 1000 / _style.Size : 0);

        if (isMarked)
        {
            Show(content);
            content.EndMarkedContent();
        }

        if (isMissing)
        {
            _face.Missing.AddLacking(text, _face.Face.Coverage);
        }
    }

    /// <summary>Shows what is left, before the text object ends.</summary>
    public void End() => Show(_content!);

    /// <summary>Gives the characters a face has no glyph for, which the run draws by glyph 0.</summary>
    public static MissingCharacters MissingOf(PdfGlyphRun run)
    {
        var missing = new MissingCharacters();
        var last = -1;

        for (var i = 0; i < run.Glyphs.Length; i++)
        {
            var cluster = run.Glyphs[i].Cluster;

            if (run.Glyphs[i].Id == 0 && cluster != last)
            {
                var (first, next) = (i, i + 1);

                while (first > 0 && run.Glyphs[first - 1].Cluster == cluster)
                {
                    first--;
                }

                while (next < run.Glyphs.Length && run.Glyphs[next].Cluster == cluster)
                {
                    next++;
                }

                missing.AddLacking(TextOf(run, first, next), run.Face.Coverage);
                last = cluster;
            }
        }

        return missing;
    }

    /// <summary>
    /// Gives the characters the glyphs from <paramref name="first"/> to <paramref name="next"/> draw: up to where the cluster after them in
    /// the text starts. Those before the first cluster of all are its own, so that the run loses none.
    /// </summary>
    internal static ReadOnlySpan<char> TextOf(PdfGlyphRun run, int first, int next)
    {
        var glyphs = run.Glyphs;
        var ascends = glyphs[0].Cluster <= glyphs[^1].Cluster;
        var (isLowest, isHighest) = ascends ? (first == 0, next == glyphs.Length) : (next == glyphs.Length, first == 0);
        var start = isLowest ? 0 : glyphs[first].Cluster;
        var end = isHighest ? run.Text.Length : glyphs[ascends ? next : first - 1].Cluster;
        return run.Text.AsSpan(start..end);
    }

    /// <summary>Tells whether the style's word spacing follows <paramref name="character"/> (<see cref="PdfTextStyle.WordSpacing"/>).</summary>
    private static bool IsSpace(char character) =>
        character is ' ' or '\t' || UnicodeText.IsLineBreak(character) || (UnicodeText.IsWhiteSpace(character) && character != '\u00A0');

    private void Add(ushort code)
    {
        _codes[_length++] = (byte)(code >> 8);
        _codes[_length++] = (byte)code;
    }

    /// <summary>Moves what follows back by <paramref name="adjustment"/>, in thousandths of the size.</summary>
    private void Adjust(double adjustment)
    {
        _pieces.Add(new PdfTextPiece(_codes.AsMemory(_start.._length), adjustment));
        _start = _length;
    }

    private void Show(PdfContentWriter content)
    {
        if (_start < _length)
        {
            _pieces.Add(new PdfTextPiece(_codes.AsMemory(_start.._length)));
        }

        if (_pieces.Count > 0)
        {
            content.ShowText(CollectionsMarshal.AsSpan(_pieces));
        }

        _pieces.Clear();
        (_start, _length) = (0, 0);
    }
}
