using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Registry;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Drafts free texts: the text in its box, upright as the page is shown, and the line of a callout.</summary>
internal static class FreeTextDrafts
{
    private static readonly PdfName BS = PdfName.Get("BS");
    private static readonly PdfName CL = PdfName.Get("CL");
    private static readonly PdfName DA = PdfName.Get("DA");
    private static readonly PdfName DS = PdfName.Get("DS");
    private static readonly PdfName IT = PdfName.Get("IT");
    private static readonly PdfName LE = PdfName.Get("LE");
    private static readonly PdfName Q = PdfName.Get("Q");
    private static readonly PdfName RD = PdfName.Get("RD");
    private static readonly PdfName Rotate = PdfName.Get("Rotate");
    private static readonly PdfName W = PdfName.Get("W");

    /// <summary>How thick the line of a callout is: as a frame's, which viewers draw both from <c>/BS</c>.</summary>
    private const double Line = FrameDrawing.Line;

    /// <summary>How far out of its box the line of a callout goes before it bends, where its tip is farther than twice that.</summary>
    private const double Elbow = 12;

    /// <summary>Drafts <paramref name="text"/> on <paramref name="page"/>, upright where it is shown turned by <paramref name="rotation"/>.</summary>
    public static AnnotationDraft Of(PdfFreeText text, PdfDocument document, PdfPage page, PdfFontRegistry fonts, ClaimJudge judge, PdfPageRotation rotation)
    {
        judge.Text(text.Style, "the free text");
        judge.Frame(text.Frame, "the free text");
        var callout = CalloutOf(text);

        if (callout is not null)
        {
            judge.Color(callout.Color, "the callout's line");
        }

        var area = callout?.Bounds ?? text.Area;

        // What stands alone is drawn at its opacity by itself: a viewer reads the size and the color of a text it edits where the appearance draws it.
        // A letter with an outline, a bold that is imitated too, is two things one over the other, which pdf.js does not compose first.
        var isAlone = callout is null && text.Frame is PdfNoFrame && text.Style.Painting != PdfTextPainting.Outlined
            && !(text.Style.Font is PdfFamilyTextFont { SynthesizeStyles: true } font && FontMatcher.IsBold(font.Weight));
        var laid = new Laid(text, rotation);

        return new AnnotationDraft(
            PdfAnnotationSubtype.FreeText,
            area,
            new AnnotationAppearance.Saved(area, canvas => Draw(canvas, text, laid, callout, isAlone ? text.Opacity : PdfOpacity.Opaque))
            {
                Opacity = isAlone ? PdfOpacity.Opaque : text.Opacity,
                Settings = canvas => Set(canvas, text, laid),
            })
        {
            Entries = EntriesOf(text, document, page, area, callout),
            Need = (16, "a free text annotation"),
            Reports = CutOf(text, laid, fonts) is var cut and > 0
                ? [new PdfOperationEntry(PdfOperationCode.AnnotateTextCut, $"A free text does not fit in its area: {CountText.Of(cut, "character", "characters")} at its end {(cut == 1 ? "was" : "were")} not drawn, and the annotation says it whole.", page.Index)]
                : [],
        };
    }

    private static void Draw(IPdfCanvas canvas, PdfFreeText text, Laid laid, Callout? callout, PdfOpacity opacity)
    {
        var content = canvas.Content;

        if (opacity != PdfOpacity.Opaque)
        {
            _ = content.UseGraphicsState(new PdfGraphicsState { FillOpacity = opacity, StrokeOpacity = opacity });
        }

        if (callout is not null)
        {
            _ = content.Save().SetStrokeColor(callout.Color).SetLineWidth(Line);
            callout.Draw(content);
            _ = content.Restore();
        }

        _ = content.Save();
        laid.Matrix.ApplyTo(content);

        if (text.Frame is PdfLineFrame frame)
        {
            var (right, top) = (laid.Width / 2, laid.Height / 2);
            _ = content.Save().Transform(1, 0, 0, 1, right, top);
            FrameDrawing.Draw(content, frame, right, top);
            _ = content.Restore();
        }

        if (laid.Within is { } within && text.Contents is { } said)
        {
            _ = canvas.DrawText(said, within, text.Style, laid.Block);
        }

        _ = content.Restore();
    }

    /// <summary>Sets what the text is drawn with first, where any is.</summary>
    private static void Set(GeneratedCanvas canvas, PdfFreeText text, Laid laid)
    {
        if (laid.Within is { } within && text.Contents is { } said)
        {
            canvas.SetText(said, within, text.Style, laid.Block);
        }
    }

    /// <summary>Gives how many characters of <paramref name="text"/> do not fit.</summary>
    /// <exception cref="ArgumentException">The text reaches farther than a number of a PDF file does.</exception>
    private static int CutOf(PdfFreeText text, Laid laid, PdfFontRegistry fonts)
    {
        var said = text.Contents.AsMemory();

        if (laid.Within is not { } within)
        {
            return Count(said.Span);
        }

        var lines = fonts.Lay(said, text.Style);
        var step = text.Style.Size * laid.Block.LineSpacing;
        GeneratedCanvas.AddLines(lines, within.Width, within.Height, step);

        if (!lines.IsBlank)
        {
            // Here rather than at the save, which draws it: the caller still has it in hand.
            lines.RefuseOutOfReach(within.Left, within.Top - GeneratedCanvas.BaselineOf(lines, step, text.Style), step, within.Width);
        }

        return Count(said.Span[lines.Position..]);

        static int Count(ReadOnlySpan<char> text)
        {
            var count = 0;

            foreach (var _ in text.EnumerateRunes())
            {
                count++;
            }

            return count;
        }
    }

    private static PdfDictionary EntriesOf(PdfFreeText text, PdfDocument document, PdfPage page, PdfRectangle area, Callout? callout)
    {
        var entries = new PdfDictionary(10);
        entries.Set(DA, FreeTextFormat.AppearanceOf(text.Style, document));
        entries.Set(DS, PdfString.FromText(FreeTextFormat.StyleOf(text)));
        entries.Set(AnnotationKeys.RC, PdfString.FromText(FreeTextFormat.MarkupOf(text)));
        entries.Set(Q, PdfInteger.Create((int)text.Alignment));
        entries.Set(IT, PdfName.Get(text.Kind switch
        {
            PdfPlainFreeText => "FreeText",
            PdfCalloutFreeText => "FreeTextCallout",
            PdfTypewrittenFreeText => "FreeTextTypeWriter",
        }));

        // Said even where it is none: a viewer that draws the text again puts a line of 1 around it otherwise.
        var border = new PdfDictionary(1);
        border.Set(W, PdfPageCollection.Number(text.Frame is PdfNoFrame && callout is null ? 0 : Line));
        entries.Set(BS, border);

        if (page.Rotate.Value != 0)
        {
            // Of no edition of ISO 32000: viewers turn the text by it when they draw it again, MuPDF and pdf.js among them.
            entries.Set(Rotate, PdfInteger.Create(page.Rotate.Value));
        }

        if (callout is not null)
        {
            var points = new PdfArray(callout.Points.Length * 2);

            foreach (var point in callout.Points)
            {
                points.Add(PdfPageCollection.Number(point.X));
                points.Add(PdfPageCollection.Number(point.Y));
            }

            entries.Set(CL, points);
            entries.Set(LE, PdfName.Get(callout.Ending.Value));
            entries.Set(RD, new PdfArray([
                PdfPageCollection.Number(text.Area.Left - area.Left), PdfPageCollection.Number(text.Area.Bottom - area.Bottom),
                PdfPageCollection.Number(area.Right - text.Area.Right), PdfPageCollection.Number(area.Top - text.Area.Top)]));
        }

        return entries;
    }

    private static Callout? CalloutOf(PdfFreeText text)
    {
        if (text.Kind is not PdfCalloutFreeText { Tip: var tip } drawn)
        {
            return null;
        }

        var box = text.Area;
        var across = Math.Max(box.Left - tip.X, tip.X - box.Right);
        var along = Math.Max(box.Bottom - tip.Y, tip.Y - box.Top);
        var (middleX, middleY) = (box.Left + (box.Width / 2), box.Bottom + (box.Height / 2));
        var reach = Math.Min(Elbow, Math.Max(across, along) / 2);
        var (start, bend) = across >= along
            ? tip.X < box.Left
                ? (new PdfPoint(box.Left, middleY), new PdfPoint(box.Left - reach, middleY))
                : (new PdfPoint(box.Right, middleY), new PdfPoint(box.Right + reach, middleY))
            : tip.Y < box.Bottom
                ? (new PdfPoint(middleX, box.Bottom), new PdfPoint(middleX, box.Bottom - reach))
                : (new PdfPoint(middleX, box.Top), new PdfPoint(middleX, box.Top + reach));
        var isStraight = across >= along ? tip.Y == middleY : tip.X == middleX;
        return new Callout(isStraight ? [tip, start] : [tip, bend, start], drawn, box);
    }

    /// <summary>Where a free text is laid: in its area, as the page shows it.</summary>
    private sealed class Laid
    {
        public Laid(PdfFreeText text, PdfPageRotation rotation)
        {
            Matrix = PageMatrix.FromDisplay(text.Area, rotation, 1);
            (Width, Height) = rotation.Value % 180 == 0 ? (text.Area.Width, text.Area.Height) : (text.Area.Height, text.Area.Width);
            Block = PdfTextBlockOptions.Default with { Alignment = text.Alignment };
            var border = FrameDrawing.BorderOf(text.Frame);
            Within = Width > 2 * border && Height > 2 * border ? new PdfRectangle(border, border, Width - border, Height - border) : null;
        }

        /// <summary>Gets what takes the area, from its lower left corner as shown, to the page.</summary>
        public PageMatrix Matrix { get; }

        /// <summary>Gets how wide the area is, as shown.</summary>
        public double Width { get; }

        /// <summary>Gets how high the area is, as shown.</summary>
        public double Height { get; }

        /// <summary>Gets what the frame leaves of the area for the text; null where that is nothing.</summary>
        public PdfRectangle? Within { get; }

        /// <summary>Gets how the lines are laid.</summary>
        public PdfTextBlockOptions Block { get; }
    }

    /// <summary>The line of a callout.</summary>
    private sealed class Callout
    {
        public Callout(PdfPoint[] points, PdfCalloutFreeText drawn, PdfRectangle box)
        {
            (Points, Ending, Color) = (points, drawn.Ending, drawn.Color);
            var bounds = new DrawnBounds();
            bounds.Include(new PdfPoint(box.Left, box.Bottom), 0);
            bounds.Include(new PdfPoint(box.Right, box.Top), 0);
            bounds.Include(points, isClosed: false, Line);
            LineEndings.Include(ref bounds, Ending, points[0], points[1], Line);
            var held = bounds.ToRectangle();

            // As far above the box as under it: ISO 32000 writes the sides of /RD from the left, the top, the right and the bottom, and MuPDF and PDFBox
            // read them from the left, the bottom, the right and the top.
            var past = Math.Max(box.Bottom - held.Bottom, held.Top - box.Top);
            Bounds = new PdfRectangle(held.Left, PageMatrix.Held(box.Bottom - past), held.Right, PageMatrix.Held(box.Top + past));
        }

        /// <summary>Gets the points the line goes through, its tip first.</summary>
        public PdfPoint[] Points { get; }

        /// <summary>Gets what it is ended with at its tip.</summary>
        public PdfLineEnding Ending { get; }

        /// <summary>Gets what color it is.</summary>
        public PdfColor Color { get; }

        /// <summary>Gets what holds the line and the box.</summary>
        public PdfRectangle Bounds { get; }

        /// <summary>Draws it.</summary>
        public void Draw(PdfContentWriter content)
        {
            var (tip, next) = (Points[0], Points[1]);
            var length = double.Hypot(next.X - tip.X, next.Y - tip.Y);
            var share = Math.Min(LineEndings.SetbackOf(Ending, Line) / length, 1);
            LineEndings.Trace(content, [new PdfPoint(tip.X + ((next.X - tip.X) * share), tip.Y + ((next.Y - tip.Y) * share)), .. Points[1..]], isClosed: false);
            _ = content.Stroke();
            LineEndings.Draw(content, Ending, tip, next, Line, fills: false);
        }
    }
}
