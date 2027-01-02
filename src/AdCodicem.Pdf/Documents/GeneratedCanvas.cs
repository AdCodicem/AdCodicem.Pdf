using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a page and a form of a new document are drawn on alike, until <see cref="Close"/>.</summary>
/// <param name="document">The document, whose fonts and layout serve every canvas: a text is laid and drawn in one call.</param>
/// <param name="name">What the canvas is, for its refusals.</param>
/// <param name="inherits">Whether the content starts with what was set where it is shown, as a form's does, and a page's not.</param>
internal abstract class GeneratedCanvas(DrawingHost document, string name, bool inherits = false) : IPdfCanvas
{
    private readonly DrawingHost _document = document;
    private readonly string _name = name;
    private readonly bool _inherits = inherits;
    private bool _finished;

    /// <summary>Whether the caller was given the content, whose text settings what is drawn after may have to undo.</summary>
    private bool _shared;

    /// <inheritdoc/>
    public IPdfFontRegistry Fonts => _document.Fonts;

    /// <inheritdoc/>
    public PdfContentWriter Content
    {
        get
        {
            ThrowIfClosed();
            JudgeContent();
            _shared = true;
            return Writer;
        }
    }

    /// <summary>
    /// Gets what writes the content for a drawing of the library's own, which leaves no color, no text setting and no dash set for the text drawn after: that one is
    /// then written as where nothing else is drawn. Nothing judges what is written by it.
    /// </summary>
    internal PdfContentWriter Shapes => Writer;

    /// <summary>Gets what writes the content.</summary>
    protected abstract PdfContentWriter Writer { get; }

    /// <inheritdoc/>
    public void DrawText(string text, double x, double y, PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        PdfContentWriter.CheckNumber(x, nameof(x));
        PdfContentWriter.CheckNumber(y, nameof(y));
        ThrowIfFinished();
        JudgeText(style, isShaped: false);

        try
        {
            var layout = _document.TextOf(text.AsMemory(), style);
            layout.AddLine();
            Draw(layout, x, y, 0, 0, PdfTextAlignment.Left);
        }
        catch (PdfFontFormatException)
        {
            _document.FailWhereAFontIsLost();
            throw;
        }
    }

    /// <inheritdoc/>
    public PdfTextFit DrawText(string text, PdfRectangle rectangle, PdfTextStyle style, PdfTextBlockOptions? block = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return DrawText(text.AsMemory(), rectangle, style, block);
    }

    /// <inheritdoc/>
    public PdfTextFit DrawText(ReadOnlyMemory<char> text, PdfRectangle rectangle, PdfTextStyle style, PdfTextBlockOptions? block = null)
    {
        ArgumentNullException.ThrowIfNull(style);
        PdfContentWriter.CheckNumber(rectangle.Left, nameof(rectangle));
        PdfContentWriter.CheckNumber(rectangle.Bottom, nameof(rectangle));
        PdfContentWriter.CheckNumber(rectangle.Right, nameof(rectangle));
        PdfContentWriter.CheckNumber(rectangle.Top, nameof(rectangle));

        if (rectangle.Width <= 0)
        {
            throw new ArgumentException("The rectangle has no width: no text fits in it.", nameof(rectangle));
        }

        ThrowIfFinished();
        JudgeText(style, isShaped: false);

        try
        {
            return DrawBlock(text, rectangle, style, block ?? PdfTextBlockOptions.Default);
        }
        catch (PdfFontFormatException)
        {
            _document.FailWhereAFontIsLost();
            throw;
        }
    }

    private PdfTextFit DrawBlock(ReadOnlyMemory<char> text, PdfRectangle rectangle, PdfTextStyle style, PdfTextBlockOptions block)
    {
        var layout = _document.TextOf(text, style);
        var step = style.Size * block.LineSpacing;

        AddLines(layout, rectangle.Width, rectangle.Height, step);
        Draw(layout, rectangle.Left, rectangle.Top - BaselineOf(layout, step, style), step, rectangle.Width, block.Alignment);
        return new PdfTextFit(layout.LineCount * step, text[layout.Position..]);
    }

    /// <summary>
    /// Sets the color and the font <see cref="DrawText(ReadOnlyMemory{char}, PdfRectangle, PdfTextStyle, PdfTextBlockOptions)"/> would draw the text with first,
    /// and draws nothing.
    /// </summary>
    internal void SetText(string text, PdfRectangle rectangle, PdfTextStyle style, PdfTextBlockOptions block)
    {
        var layout = _document.TextOf(text.AsMemory(), style);
        AddLines(layout, rectangle.Width, rectangle.Height, style.Size * block.LineSpacing);

        if (!layout.IsBlank)
        {
            _ = Writer.SetFillColor(style.Color).SetFont(layout.FontOf(_document), style.Size);
        }
    }

    /// <summary>Wraps a text to <paramref name="width"/>, as many whole lines, <paramref name="step"/> high each, as <paramref name="height"/> holds.</summary>
    internal static void AddLines(SimpleText layout, double width, double height, double step)
    {
        // A height the caller computed as so many lines holds them, whatever its last digits.
        while (!layout.IsAtEnd && (layout.LineCount + 1) * step <= height * (1 + 1e-9))
        {
            layout.AddLine(width);
        }
    }

    /// <inheritdoc/>
    public void DrawGlyphs(PdfGlyphRun run, double x, double y, PdfTextStyle style) => DrawGlyphs(run, x, y, style, GlyphImitations.None);

    /// <summary>Draws a run of glyphs, imitating what its face lacks.</summary>
    /// <param name="run">The run.</param>
    /// <param name="x">Where it starts.</param>
    /// <param name="y">Its baseline.</param>
    /// <param name="style">How it looks; its font is that of the run.</param>
    /// <param name="imitations">What of the style the face lacks: a bold and an oblique are drawn here, and every one is reported.</param>
    /// <param name="isFallback">Whether the style asks for another font, which lacks its characters: that is reported too.</param>
    internal void DrawGlyphs(PdfGlyphRun run, double x, double y, PdfTextStyle style, GlyphImitations imitations, bool isFallback = false)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(style);
        PdfContentWriter.CheckNumber(x, nameof(x));
        PdfContentWriter.CheckNumber(y, nameof(y));
        ThrowIfFinished();
        JudgeText(style, isShaped: true);

        try
        {
            DrawRun(run, x, y, style, imitations, isFallback);
        }
        catch (PdfFontFormatException)
        {
            _document.FailWhereAFontIsLost();
            throw;
        }
    }

    private void DrawRun(PdfGlyphRun run, double x, double y, PdfTextStyle style, GlyphImitations imitations, bool isFallback)
    {
        var face = _document.FaceOf(run.Face);

        if (_document.RefusesMissingCharacters && GlyphRunText.MissingOf(run) is { Count: > 0 } missing)
        {
            throw new ArgumentException($"The run draws {missing} by the glyph its font has for a missing character, and the options refuse one.", nameof(run));
        }

        if (run.Glyphs.IsEmpty)
        {
            return;
        }

        GlyphRunText.RefuseOutOfReach(face.Font, run, x, style);
        Writer.Save();

        try
        {
            _document.Glyphs.Draw(Writer, _document, face, run, x, y, style, imitations, _inherits || _shared);

            if (isFallback)
            {
                // The spaces among them, every font has.
                foreach (var word in run.Text.AsSpan().SplitAny(' ', '\u00A0'))
                {
                    face.Fallback.Add(run.Text.AsSpan(word));
                }
            }

            Writer.Restore();
        }
        catch
        {
            // Where the font file cannot be read further, the content ends in the middle of a text.
            _document.Fail();
            throw;
        }
    }

    /// <summary>Has the canvas refuse every later call: it is written, or its document failed.</summary>
    public void Close() => _finished = true;

    /// <summary>Draws a line of text whose middle is at <paramref name="center"/>, in a band <paramref name="height"/> high.</summary>
    /// <param name="text">The text, one line whatever its length.</param>
    /// <param name="center">Where the middle of the line is across.</param>
    /// <param name="bottom">Where the band starts.</param>
    /// <param name="height">How high it is: the letters stand in the middle of it.</param>
    /// <param name="style">How the text looks.</param>
    public void DrawCentered(string text, double center, double bottom, double height, PdfTextStyle style)
    {
        var layout = _document.TextOf(text.AsMemory(), style);
        layout.AddLine();
        Draw(layout, center - (layout.LineWidth(0) / 2), bottom + height - BaselineOf(layout, height, style), 0, 0, PdfTextAlignment.Left);
    }

    /// <summary>
    /// Gives how far under the top of a line its baseline is: the letters stand in the middle of its height, from their highest to
    /// their lowest.
    /// </summary>
    internal static double BaselineOf(SimpleText layout, double step, PdfTextStyle style) =>
        ((step - ((layout.Ascender - layout.Descender) * style.Size / 1000)) / 2) + (layout.Ascender * style.Size / 1000);

    private void Draw(SimpleText layout, double x, double y, double step, double width, PdfTextAlignment alignment)
    {
        if (_document.RefusesMissingCharacters)
        {
            layout.RefuseMissingCharacters();
        }

        if (layout.IsBlank)
        {
            return;
        }

        // What refuses the text comes before the font is named: a font the document names is one it shows a glyph of.
        layout.RefuseOutOfReach(x, y, step, width);
        layout.Prepare(_document);
        Writer.Save();

        try
        {
            layout.Draw(Writer, _document, x, y, step, width, alignment, _inherits || _shared);
            Writer.Restore();
        }
        catch
        {
            // As for a run of glyphs, the content ends in the middle of a text.
            _document.Fail();
            throw;
        }
    }

    /// <summary>Judges a text before it is drawn, where what is drawn is held to a conformance.</summary>
    private protected virtual void JudgeText(PdfTextStyle style, bool isShaped)
    {
    }

    /// <summary>Judges, before the caller writes the content itself, what it starts with, where what is drawn is held to a conformance.</summary>
    private protected virtual void JudgeContent()
    {
    }

    private void ThrowIfFinished()
    {
        ThrowIfClosed();

        if (Writer.IsFinished)
        {
            throw Finished();
        }
    }

    private void ThrowIfClosed()
    {
        if (_finished)
        {
            throw Finished();
        }

        // What draws a form may finish the document meanwhile.
        _document.ThrowIfOver();
    }

    private InvalidOperationException Finished() => new($"The {_name} is finished.");
}
