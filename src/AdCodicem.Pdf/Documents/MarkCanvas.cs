using System.Buffers;
using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a mark is drawn on: the content put around a page's, or a form.</summary>
/// <param name="fonts">The fonts it is drawn with.</param>
/// <param name="writer">What writes the content.</param>
/// <param name="inherits">Whether the content starts with what was set where it is shown, as a form's does.</param>
/// <param name="judge">What judges what a caller draws by what the document claims, as it judges what <paramref name="writer"/> writes.</param>
internal sealed class MarkCanvas(MarkFonts fonts, PdfContentWriter writer, bool inherits, ClaimJudge judge) : GeneratedCanvas(fonts, "drawing", inherits)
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
    /// <param name="judge">What judges what it draws by what the document claims.</param>
    public static void Draw(PageEdit.PlacedDrawing placed, PdfPage page, MarkFonts fonts, IBufferWriter<byte> output, PdfResourceScope resources, ClaimJudge judge)
    {
        var around = new PdfContentWriter(output, resources);
        _ = around.BeginMarkedContent(MarkArtifact.Tag).Save();
        PageMatrix.FromDisplay(page.CropBox, page.Rotate, page.UserUnit).ApplyTo(around);
        RunWithin(around, placed.Draw, fonts, inherits: false, judge);
        _ = around.Restore().EndMarkedContent().Finish();
    }

    /// <summary>
    /// Draws what the caller does for one page of a mark, in a box of its own whose lower-left corner is at <paramref name="x"/> and <paramref name="y"/>: what goes past
    /// it is not shown.
    /// </summary>
    /// <param name="around">What writes the mark.</param>
    /// <param name="x">Where the box starts.</param>
    /// <param name="y">How high it starts.</param>
    /// <param name="width">How wide it is.</param>
    /// <param name="height">How high it is.</param>
    /// <param name="draw">What the caller draws.</param>
    /// <param name="fonts">The fonts it may draw with.</param>
    /// <param name="inherits">Whether the mark's content starts with what was set where it is shown, as a form's does.</param>
    /// <param name="judge">What judges what it draws by what the document claims.</param>
    public static void DrawIn(
        PdfContentWriter around, double x, double y, double width, double height, Action<IPdfCanvas> draw, MarkFonts fonts, bool inherits, ClaimJudge judge)
    {
        _ = around.Save().Transform(1, 0, 0, 1, x, y).Rectangle(0, 0, width, height).Clip().EndPath();
        RunWithin(around, draw, fonts, inherits, judge);
        _ = around.Restore();
    }

    /// <summary>Has the caller draw on a canvas of its own, closed whatever happens.</summary>
    /// <param name="draw">What the caller draws.</param>
    /// <param name="fonts">The fonts it may draw with.</param>
    /// <param name="writer">What writes the content, which <paramref name="judge"/> judges as well.</param>
    /// <param name="inherits">Whether the content starts with what was set where it is shown.</param>
    /// <param name="judge">What judges what it draws by what the document claims.</param>
    public static void Run(Action<IPdfCanvas> draw, MarkFonts fonts, PdfContentWriter writer, bool inherits, ClaimJudge judge)
    {
        var canvas = new MarkCanvas(fonts, writer, inherits, judge);

        try
        {
            draw(canvas);

            // A failure the caller caught left a text half drawn.
            fonts.ThrowIfOver();
            judge.ThrowIfRefused();
        }
        finally
        {
            canvas.Close();
        }
    }

    /// <summary>Has the caller draw in a content of its own within that of <paramref name="around"/>.</summary>
    private static void RunWithin(PdfContentWriter around, Action<IPdfCanvas> draw, MarkFonts fonts, bool inherits, ClaimJudge judge)
    {
        var writer = around.Nest(judge);
        Run(draw, fonts, writer, inherits, judge);
        _ = writer.Finish();
    }

    /// <inheritdoc/>
    private protected override void JudgeText(PdfTextStyle style, bool isShaped) => judge.Text(style, isShaped: isShaped);

    /// <inheritdoc/>
    private protected override void JudgeContent() => judge.Start();
}
