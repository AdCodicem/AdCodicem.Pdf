using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// A piece of a line of text, or of anything else an annotation lies over: four corners, named as the text reads, so that text that is turned has
/// its upper-left corner where its first letter starts (ISO 32000-2, 12.5.6.10).
/// </summary>
public readonly struct PdfQuad : IEquatable<PdfQuad>
{
    /// <summary>Initializes a quad from its corners.</summary>
    /// <param name="upperLeft">Above the start of the text.</param>
    /// <param name="upperRight">Above its end.</param>
    /// <param name="lowerLeft">Below its start.</param>
    /// <param name="lowerRight">Below its end.</param>
    public PdfQuad(PdfPoint upperLeft, PdfPoint upperRight, PdfPoint lowerLeft, PdfPoint lowerRight) =>
        (UpperLeft, UpperRight, LowerLeft, LowerRight) = (upperLeft, upperRight, lowerLeft, lowerRight);

    /// <summary>Initializes a quad that covers a rectangle, for text that is not turned.</summary>
    /// <param name="area">The rectangle.</param>
    public PdfQuad(PdfRectangle area)
        : this(new PdfPoint(area.Left, area.Top), new PdfPoint(area.Right, area.Top), new PdfPoint(area.Left, area.Bottom), new PdfPoint(area.Right, area.Bottom))
    {
    }

    /// <summary>Gets the corner above the start of the text.</summary>
    public PdfPoint UpperLeft { get; }

    /// <summary>Gets the corner above the end of the text.</summary>
    public PdfPoint UpperRight { get; }

    /// <summary>Gets the corner below the start of the text.</summary>
    public PdfPoint LowerLeft { get; }

    /// <summary>Gets the corner below the end of the text.</summary>
    public PdfPoint LowerRight { get; }

    /// <summary>Gets the smallest upright rectangle that holds the four corners.</summary>
    public PdfRectangle Bounds => new(
        Math.Min(Math.Min(UpperLeft.X, UpperRight.X), Math.Min(LowerLeft.X, LowerRight.X)),
        Math.Min(Math.Min(UpperLeft.Y, UpperRight.Y), Math.Min(LowerLeft.Y, LowerRight.Y)),
        Math.Max(Math.Max(UpperLeft.X, UpperRight.X), Math.Max(LowerLeft.X, LowerRight.X)),
        Math.Max(Math.Max(UpperLeft.Y, UpperRight.Y), Math.Max(LowerLeft.Y, LowerRight.Y)));

    /// <summary>Gets a value indicating whether the quad covers no area, its corners on one line.</summary>
    public bool IsEmpty => !(Math.Abs(Turn(UpperLeft, UpperRight, LowerRight, LowerLeft)) > 0);

    /// <summary>Compares two quads for equality.</summary>
    public static bool operator ==(PdfQuad left, PdfQuad right) => left.Equals(right);

    /// <summary>Compares two quads for inequality.</summary>
    public static bool operator !=(PdfQuad left, PdfQuad right) => !left.Equals(right);

    /// <summary>
    /// Reads the four points of a file in either order: row by row, as Acrobat writes them and viewers read them, or around the quad, as
    /// ISO 32000 describes them; the upper row first or the lower. The corners are
    /// named so that the text is not mirrored.
    /// </summary>
    internal static PdfQuad Of(PdfPoint first, PdfPoint second, PdfPoint third, PdfPoint fourth)
    {
        var around = Cross(first, third, second, fourth);

        if (around)
        {
            // Around: the diagonals join every other point.
            (third, fourth) = (fourth, third);
        }

        if (Turn(first, second, fourth, third) <= 0)
        {
            return new PdfQuad(first, second, third, fourth);
        }

        // The lower row was first; or, where rows are given and the first is plainly the upper, each is from right to left, as Hebrew reads.
        var rise = first.Y + second.Y - third.Y - fourth.Y;
        return !around && rise > Math.Abs(first.X + second.X - third.X - fourth.X)
            ? new PdfQuad(second, first, fourth, third)
            : new PdfQuad(third, fourth, first, second);
    }

    /// <summary>
    /// Gives the quad of a caller, who named its corners as the text reads, so that no reader takes it for mirrored: text that reads from right to left has its
    /// left and its right exchanged, and stays under its upper row. Corners named around the quad are taken as a file's are.
    /// </summary>
    internal PdfQuad LeftToRight() =>
        Cross(UpperLeft, LowerLeft, UpperRight, LowerRight) ? Of(UpperLeft, UpperRight, LowerLeft, LowerRight)
        : Turn(UpperLeft, UpperRight, LowerRight, LowerLeft) > 0 ? new PdfQuad(UpperRight, UpperLeft, LowerRight, LowerLeft)
        : this;

    /// <inheritdoc/>
    public bool Equals(PdfQuad other) =>
        UpperLeft == other.UpperLeft && UpperRight == other.UpperRight && LowerLeft == other.LowerLeft && LowerRight == other.LowerRight;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is PdfQuad other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(UpperLeft, UpperRight, LowerLeft, LowerRight);

    /// <summary>Gives the quad's corners in the order a file has them: upper left, upper right, lower left, lower right.</summary>
    /// <returns>The four corners.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"[{UpperLeft} {UpperRight} {LowerLeft} {LowerRight}]");

    /// <summary>Gives twice the area the four points go round, positive against the clock.</summary>
    private static double Turn(PdfPoint a, PdfPoint b, PdfPoint c, PdfPoint d) => Side(a, c, b, d);

    /// <summary>Gives the cross product of the vector from <paramref name="a"/> to <paramref name="b"/> and that from <paramref name="c"/> to <paramref name="d"/>.</summary>
    private static double Side(PdfPoint a, PdfPoint b, PdfPoint c, PdfPoint d) => ((b.X - a.X) * (d.Y - c.Y)) - ((b.Y - a.Y) * (d.X - c.X));

    /// <summary>Tells whether the segment from <paramref name="a"/> to <paramref name="b"/> crosses that from <paramref name="c"/> to <paramref name="d"/>.</summary>
    private static bool Cross(PdfPoint a, PdfPoint b, PdfPoint c, PdfPoint d) =>
        Side(a, b, a, c) * Side(a, b, a, d) < 0 && Side(c, d, c, a) * Side(c, d, c, b) < 0;
}
