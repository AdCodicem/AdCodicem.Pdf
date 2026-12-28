using System.Runtime.InteropServices;
using System.Text;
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
    private static readonly PdfName ActualText = PdfName.Get("ActualText");

    private readonly List<PdfTextPiece> _pieces = [];
    private readonly byte[] _codes = new byte[MaxShown];
    private int _length;
    private int _start;

    /// <summary>Refuses a run whose place, or whose glyphs' places, a PDF file does not hold.</summary>
    /// <remarks>It asks the font for each width the run is drawn with, so that what refuses one does before anything is written.</remarks>
    /// <exception cref="ArgumentException">One is.</exception>
    /// <exception cref="PdfLimitExceededException">A width takes more work than the guards the font is read under allow, and they throw.</exception>
    public static void RefuseOutOfReach(PdfFontResource font, PdfGlyphRun run, double x, double y, PdfTextStyle style)
    {
        var (reach, rise, widths) = (0d, 0d, 0d);

        foreach (var glyph in run.Glyphs)
        {
            reach += Math.Abs((double)glyph.Advance) + Math.Abs((double)glyph.OffsetX);
            rise = Math.Max(rise, Math.Abs((double)glyph.OffsetY));
            widths += Math.Abs((double)font.WidthOf(glyph.Id));
        }

        var unit = 1000d / run.Face.UnitsPerEm;
        var spacing = run.Glyphs.Length * (Math.Abs(style.CharacterSpacing) + Math.Abs(style.WordSpacing));
        var adjustments = (reach * unit) + (spacing * 1000 / style.Size) + widths;

        if (!ContentNumber.IsWritable(adjustments)
            || !ContentNumber.IsWritable(Math.Abs(x) + (adjustments * style.Size * style.HorizontalScale / 100_000))
            || !ContentNumber.IsWritable(Math.Abs(y) + (rise * unit * style.Size / 1000)))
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
    /// <param name="shared">Whether something else may have set what the text does not say.</param>
    public void Draw(PdfContentWriter content, GeneratedDocument document, EmbeddedFace face, PdfGlyphRun run, double x, double y, PdfTextStyle style, bool shared)
    {
        if (style.Language is { } language)
        {
            var properties = new PdfDictionary(1);
            properties.Set(PdfName.Lang, PdfString.FromText(language));
            content.BeginMarkedContent(Span, properties);
        }

        var glyphs = run.Glyphs;
        var toThousandths = 1000d / run.Face.UnitsPerEm;
        var (spacing, wordSpacing) = (style.CharacterSpacing * 1000 / style.Size, style.WordSpacing * 1000 / style.Size);

        // Where the run has the next glyph, and where a viewer would draw it, in thousandths of the size.
        var (pen, position, rise) = (0d, 0d, 0);
        var font = face.Font;
        TextSettings.Set(content, document.ReferenceTo(font), style, shared, strokes: false);
        content.BeginText().MoveText(x, y);

        for (var first = 0; first < glyphs.Length;)
        {
            var next = first + 1;

            while (next < glyphs.Length && glyphs[next].Cluster == glyphs[first].Cluster)
            {
                next++;
            }

            var text = TextOf(run, first, next);
            var isShort = text.Length <= UnicodeMap.MaxLength;
            var code = isShort ? (ushort)0 : font.Use(glyphs[first].Id);
            var says = isShort && font.TryUse(glyphs[first].Id, text, out code);
            var isMarked = next - first > 1 || !says;

            if (isMarked)
            {
                Show(content);
            }

            for (var i = first; i < next; i++)
            {
                var glyph = glyphs[i];

                if (i > first)
                {
                    code = font.Use(glyph.Id);
                }

                if (glyph.OffsetY != rise)
                {
                    Show(content);
                    rise = glyph.OffsetY;
                    content.SetTextRise(rise * toThousandths * style.Size / 1000);
                }

                if (isMarked && i == first)
                {
                    Mark(content, text);
                }

                var adjustment = Math.Round(position - pen - (glyph.OffsetX * toThousandths), MidpointRounding.AwayFromZero);

                if (adjustment != 0)
                {
                    Adjust(adjustment);
                    position -= adjustment;
                }

                if (_length == MaxShown)
                {
                    Show(content);
                }

                Add(code);
                position += font.WidthOf(glyph.Id) + spacing;
                pen += glyph.Advance * toThousandths;
            }

            // A viewer adds the word spacing to no code of two bytes.
            pen += spacing + (IsSpace(text[^1]) ? wordSpacing : 0);

            if (isMarked)
            {
                Show(content);
                content.EndMarkedContent();
            }

            for (var i = first; i < next; i++)
            {
                if (glyphs[i].Id == 0)
                {
                    face.Missing.Add(text);
                    break;
                }
            }

            first = next;
        }

        Show(content);
        content.EndText();

        if (style.Language is not null)
        {
            content.EndMarkedContent();
        }
    }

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

                missing.Add(TextOf(run, first, next));
                last = cluster;
            }
        }

        return missing;
    }

    /// <summary>
    /// Gives the characters the glyphs from <paramref name="first"/> to <paramref name="next"/> draw: up to where the cluster after them in
    /// the text starts. Those before the first cluster of all are its own, so that the run loses none.
    /// </summary>
    private static ReadOnlySpan<char> TextOf(PdfGlyphRun run, int first, int next)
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

    private static void Mark(PdfContentWriter content, ReadOnlySpan<char> text)
    {
        // Half of a surrogate pair, alone, is no character: decoding puts U+FFFD in its place.
        var properties = new PdfDictionary(1);
        properties.Set(ActualText, PdfString.FromText(Encoding.Unicode.GetString(MemoryMarshal.AsBytes(text))));
        content.BeginMarkedContent(Span, properties);
    }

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
