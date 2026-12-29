using System.Buffers;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What the marks of a page are drawn on, over its content or under it: the page's own default space.</summary>
/// <param name="fonts">The fonts they are drawn with.</param>
/// <param name="output">What receives the content.</param>
/// <param name="resources">The names it calls its resources by.</param>
internal sealed class MarkCanvas(MarkFonts fonts, IBufferWriter<byte> output, PdfResourceScope resources) : GeneratedCanvas(fonts, "mark")
{
    private static readonly PdfName Artifact = PdfName.Get("Artifact");
    private static readonly PdfName Pagination = PdfName.Get("Pagination");

    /// <inheritdoc/>
    protected override PdfContentWriter Writer { get; } = new(output, resources);

    /// <summary>Draws a mark, as an artifact: what assistive technology passes over, and no part of what the document says.</summary>
    /// <param name="mark">The mark.</param>
    /// <param name="page">The page.</param>
    public void Draw(PdfMark mark, PdfPage page)
    {
        var properties = new PdfDictionary(1);
        properties.Set(PdfName.Type, Pagination);
        _ = Writer.BeginMarkedContent(Artifact, properties);

        switch (mark)
        {
            case PdfStamp stamp:
                Draw(stamp, page.CropBox);
                break;
        }

        _ = Writer.EndMarkedContent();
        _ = Writer.Finish();
    }

    /// <summary>Draws a stamp in the middle of <paramref name="box"/>, its elements stacked from the top.</summary>
    private void Draw(PdfStamp stamp, PdfRectangle box)
    {
        var height = 0d;

        foreach (var element in stamp.Elements)
        {
            height += HeightOf(element);
        }

        var top = ((box.Bottom + box.Top) / 2) + (height / 2);
        var center = (box.Left + box.Right) / 2;

        foreach (var element in stamp.Elements)
        {
            switch (element)
            {
                case PdfStampLine line:
                    top -= HeightOf(line);
                    DrawCentered(line.Text, center, top, HeightOf(line), line.Style);
                    break;
            }
        }
    }

    private static double HeightOf(PdfStampElement element) => element switch
    {
        PdfStampLine line => line.Style.Size * PdfTextBlockOptions.Default.LineSpacing,
    };
}
