using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the coordinates and the lengths of an annotation we write are asked.</summary>
internal static class SpecNumber
{
    /// <summary>
    /// The largest coordinate of an annotation placed by a point, some 350 km: past it, a double and the single many viewers hold a coordinate in lose
    /// what is drawn beside the point.
    /// </summary>
    internal const double Farthest = 1e9;

    /// <summary>Gives the point at <paramref name="x"/> and <paramref name="y"/>, near enough for something to be drawn beside it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number, or is over a billion.</exception>
    public static PdfPoint Place(double x, double y)
    {
        ThrowIfFar(x, nameof(x));
        ThrowIfFar(y, nameof(y));
        return new PdfPoint(x, y);

        static void ThrowIfFar(double coordinate, string name)
        {
            if (!(Math.Abs(coordinate) <= Farthest))
            {
                throw new ArgumentOutOfRangeException(name, coordinate, "A coordinate is from minus a billion to a billion.");
            }
        }
    }

    /// <summary>Gives <paramref name="length"/> back, which is above 0 as it is written, and no longer than a coordinate goes.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not.</exception>
    public static double Length(double length, string name) =>
        length <= Farthest && !ContentNumber.IsWrittenZero(length)
            ? length
            : throw new ArgumentOutOfRangeException(name, length, "A length is above 0, and a billion at most.");
}
