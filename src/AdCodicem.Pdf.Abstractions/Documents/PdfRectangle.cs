using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A rectangle in default user space units, normalized: <see cref="Left"/> never past <see cref="Right"/>, nor
/// <see cref="Bottom"/> past <see cref="Top"/>, whichever corners it was given (ISO 32000-1, 7.9.5).
/// </summary>
public readonly struct PdfRectangle : IEquatable<PdfRectangle>
{
    /// <summary>The US Letter page, 612 by 792 points: the media box readers give a page that has none.</summary>
    public static readonly PdfRectangle Letter = new(0, 0, 612, 792);

    /// <summary>The A4 page, 210 by 297 millimeters: 595.276 by 841.89 points.</summary>
    public static readonly PdfRectangle A4 = new(0, 0, 595.276, 841.89);

    /// <summary>Initializes a rectangle from two opposite corners, in either order.</summary>
    /// <param name="x1">The horizontal coordinate of one corner.</param>
    /// <param name="y1">The vertical coordinate of that corner.</param>
    /// <param name="x2">The horizontal coordinate of the opposite corner.</param>
    /// <param name="y2">The vertical coordinate of the opposite corner.</param>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number.</exception>
    public PdfRectangle(double x1, double y1, double x2, double y2)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(double.IsFinite(x1) && double.IsFinite(y1) && double.IsFinite(x2) && double.IsFinite(y2), true, "corners");
        Left = Math.Min(x1, x2);
        Bottom = Math.Min(y1, y2);
        Right = Math.Max(x1, x2);
        Top = Math.Max(y1, y2);
    }

    /// <summary>Gets the horizontal coordinate of the lower-left corner.</summary>
    public double Left { get; }

    /// <summary>Gets the vertical coordinate of the lower-left corner.</summary>
    public double Bottom { get; }

    /// <summary>Gets the horizontal coordinate of the upper-right corner.</summary>
    public double Right { get; }

    /// <summary>Gets the vertical coordinate of the upper-right corner.</summary>
    public double Top { get; }

    /// <summary>Gets the rectangle's width.</summary>
    public double Width => Right - Left;

    /// <summary>Gets the rectangle's height.</summary>
    public double Height => Top - Bottom;

    /// <summary>Gets a value indicating whether the rectangle covers no area: its width or its height is zero.</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Compares two rectangles for equality.</summary>
    public static bool operator ==(PdfRectangle left, PdfRectangle right) => left.Equals(right);

    /// <summary>Compares two rectangles for inequality.</summary>
    public static bool operator !=(PdfRectangle left, PdfRectangle right) => !left.Equals(right);

    /// <summary>
    /// Gives the part of this rectangle that <paramref name="other"/> covers too, or null where they share no area.
    /// </summary>
    /// <param name="other">The rectangle to intersect with.</param>
    /// <returns>The intersection, or null where it covers no area.</returns>
    public PdfRectangle? IntersectionWith(PdfRectangle other)
    {
        var left = Math.Max(Left, other.Left);
        var bottom = Math.Max(Bottom, other.Bottom);
        var right = Math.Min(Right, other.Right);
        var top = Math.Min(Top, other.Top);
        return left < right && bottom < top ? new PdfRectangle(left, bottom, right, top) : null;
    }

    /// <inheritdoc/>
    public bool Equals(PdfRectangle other) =>
        Left.Equals(other.Left) && Bottom.Equals(other.Bottom) && Right.Equals(other.Right) && Top.Equals(other.Top);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is PdfRectangle other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Left, Bottom, Right, Top);

    /// <summary>Gives the rectangle as a PDF array would write it: <c>[0 0 612 792]</c>.</summary>
    /// <returns>The rectangle's four coordinates, lower-left first.</returns>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"[{Left} {Bottom} {Right} {Top}]");
}
