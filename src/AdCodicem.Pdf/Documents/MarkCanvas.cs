using System.Buffers;
using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a mark is drawn on: the content put around a page's, or a form.</summary>
/// <param name="fonts">The fonts it is drawn with.</param>
/// <param name="writer">What writes the content.</param>
/// <param name="inherits">Whether the content starts with what was set where it is shown, as a form's does.</param>
/// <param name="judge">What judges what a caller draws by what the document claims, as it judges what <paramref name="writer"/> writes; null where nothing does.</param>
internal sealed class MarkCanvas(MarkFonts fonts, PdfContentWriter writer, bool inherits, ClaimJudge? judge = null) : GeneratedCanvas(fonts, "drawing", inherits)
{
    /// <inheritdoc/>
    protected override PdfContentWriter Writer { get; } = writer;

    /// <summary>
    /// Draws what the caller does on a page, as an artifact without a type: in a content of its own, so that it can neither end what is
    /// around it nor leave anything open.
    /// </summary>
    /// <param name="placed">What the caller draws.</param>
    /// <param name="page">The page, as the save leaves it.</param>
    /// <param name="fonts">The fonts it may draw with.</param>
    /// <param name="output">What receives the content.</param>
    /// <param name="resources">The names it calls its resources by.</param>
    /// <param name="judge">What judges what it draws by what the document claims; null where it claims nothing.</param>
    public static void Draw(PageEdit.PlacedDrawing placed, PdfPage page, MarkFonts fonts, IBufferWriter<byte> output, PdfResourceScope resources, ClaimJudge? judge)
    {
        var around = new PdfContentWriter(output, resources);
        _ = around.BeginMarkedContent(MarkArtifact.Tag).Save();
        PageMatrix.FromDisplay(page.CropBox, page.Rotate, page.UserUnit).ApplyTo(around);
        var canvas = new MarkCanvas(fonts, new PdfContentWriter(output, resources) { Judge = judge }, inherits: false, judge);

        try
        {
            placed.Draw(canvas);

            // A failure the caller caught left a text half drawn.
            fonts.ThrowIfOver();
            judge?.ThrowIfRefused();
            _ = canvas.Writer.Finish();
        }
        finally
        {
            canvas.Close();
        }

        _ = around.Restore().EndMarkedContent().Finish();
    }

    /// <inheritdoc/>
    private protected override void JudgeText(PdfTextStyle style, bool isShaped) => judge?.Text(style, isShaped: isShaped);

    /// <inheritdoc/>
    private protected override void JudgeContent() => judge?.Start();
}
