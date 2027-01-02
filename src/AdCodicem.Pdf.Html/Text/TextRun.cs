using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>A part of a text drawn by one face, in one direction. Its lengths are in CSS pixels.</summary>
/// <param name="Start">Where it starts in the text.</param>
/// <param name="Length">How many UTF-16 units it is.</param>
/// <param name="Level">Its level (UAX #9): it is read from right to left where that is odd.</param>
/// <param name="Shaped">Its glyphs.</param>
/// <param name="Size">The size they are drawn at: that of the style, or less where others are imitated.</param>
/// <param name="Rise">How far over the baseline they are.</param>
/// <param name="LetterSpacing">What is added after each cluster.</param>
/// <param name="Imitations">What of the style the face lacks.</param>
/// <param name="IsMissing">Whether no font has its characters, which the face's box stands for.</param>
/// <param name="IsFallback">Whether the style asks for another font, which lacks its characters.</param>
internal sealed record TextRun(int Start, int Length, byte Level, ShapedText Shaped, double Size, double Rise, double LetterSpacing, GlyphImitations Imitations, bool IsMissing, bool IsFallback = false)
{
    /// <summary>How many points a CSS pixel is.</summary>
    private const double PointsPerPixel = 72d / 96;

    /// <summary>Gets how it was shaped, which its parts are shaped as.</summary>
    public required ShapeSettings Settings { get; init; }

    /// <summary>Gets what is added after a space, which its glyphs have already.</summary>
    public double WordSpacing { get; init; }

    /// <summary>Gets where what its letters may join starts and ends in the text, which its own are in: nothing joins across an end of an isolate.</summary>
    public (int From, int To) Joins { get; init; } = (0, int.MaxValue);

    /// <summary>Gets past its last character in the text.</summary>
    public int End => Start + Length;

    /// <summary>Gets how wide it is, what is added after its last cluster included.</summary>
    public double Width => (Shaped.Advance * Size / Shaped.Run.Face.UnitsPerEm) + (Shaped.ClusterCount * LetterSpacing);

    /// <summary>Draws it.</summary>
    /// <param name="canvas">Where.</param>
    /// <param name="x">Where it starts on the left, in points.</param>
    /// <param name="y">The baseline of the line, in points.</param>
    /// <param name="color">Its color.</param>
    public void Draw(GeneratedCanvas canvas, double x, double y, PdfColor color)
    {
        // A text of no size shows nothing. One larger than a PDF holds goes out of any page: it is there to be read.
        if (PdfLength.TryCreate(Math.Min(Size * PointsPerPixel, PdfLength.Longest), out var size))
        {
            canvas.DrawGlyphs(Shaped.Run, x, y + (Rise * PointsPerPixel), new PdfTextStyle { Size = size, Color = color, CharacterSpacing = LetterSpacing * PointsPerPixel }, Imitations, IsFallback);
        }
    }
}
