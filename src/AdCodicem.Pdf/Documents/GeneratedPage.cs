using System.Buffers;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>A page of a new document, until the next one or the document's end finishes it.</summary>
internal sealed class GeneratedPage(GeneratedDocument document, IBufferWriter<byte> output, PdfPageSize size) : IPdfPageWriter
{
    private readonly GeneratedDocument _document = document;
    private readonly PdfResourceScope _resources = new();
    private PdfContentWriter? _content;
    private bool _finished;

    /// <summary>Whether the caller was given the content, whose text settings what is drawn after may have to undo.</summary>
    private bool _shared;

    /// <inheritdoc/>
    public PdfPageSize Size { get; } = size;

    /// <inheritdoc/>
    public PdfContentWriter Content
    {
        get
        {
            _shared = true;
            return Writer;
        }
    }

    /// <summary>Gets the resources the content names.</summary>
    public PdfDictionary Resources => _resources.ToResources();

    private PdfContentWriter Writer => _content ??= new PdfContentWriter(output, _resources);

    /// <inheritdoc/>
    public void DrawText(string text, double x, double y, PdfTextStyle style)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(style);
        PdfContentWriter.CheckNumber(x, nameof(x));
        PdfContentWriter.CheckNumber(y, nameof(y));
        ThrowIfFinished();
        var layout = _document.Text;
        layout.Begin(text.AsMemory(), _document.FontOf(style.Font), style);
        layout.AddLine();
        Draw(layout, x, y, 0, 0, PdfTextAlignment.Left);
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
        block ??= PdfTextBlockOptions.Default;
        var font = _document.FontOf(style.Font);
        var layout = _document.Text;
        layout.Begin(text, font, style);
        var step = style.Size * block.LineSpacing;

        // A height the caller computed as so many lines holds them, whatever its last digits.
        while (!layout.IsAtEnd && (layout.LineCount + 1) * step <= rectangle.Height * (1 + 1e-9))
        {
            layout.AddLine(rectangle.Width);
        }

        // The letters stand in the middle of their line's height, from their highest to their lowest.
        var shape = font.Metrics.Shape;
        var baseline = ((step - ((shape.Ascender - shape.Descender) * style.Size / 1000)) / 2) + (shape.Ascender * style.Size / 1000);
        Draw(layout, rectangle.Left, rectangle.Top - baseline, step, rectangle.Width, block.Alignment);
        return new PdfTextFit(layout.LineCount * step, text[layout.Position..]);
    }

    /// <summary>Finishes the content, unless the caller did.</summary>
    /// <exception cref="InvalidOperationException">Something is left open in it.</exception>
    public void Complete()
    {
        if (!Writer.IsFinished)
        {
            Writer.Finish();
        }

        _finished = true;
    }

    /// <summary>Has the page refuse every later call, its document having failed.</summary>
    public void Abandon() => _finished = true;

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
        Writer.Save();
        layout.Draw(Writer, _document.ReferenceTo(layout.Font), x, y, step, width, alignment, _shared);
        Writer.Restore();
    }

    private void ThrowIfFinished()
    {
        if (_finished || _content is { IsFinished: true })
        {
            throw new InvalidOperationException("The page is finished.");
        }
    }
}
