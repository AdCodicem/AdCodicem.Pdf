using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What the coordinates of an annotation we write are asked.</summary>
internal static class SpecNumber
{
    /// <summary>
    /// Gives the point at <paramref name="x"/> and <paramref name="y"/>, near enough for something to be drawn beside it: no farther than a length goes.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number, or is over a billion.</exception>
    public static PdfPoint Place(double x, double y)
    {
        ThrowIfFar(x, nameof(x));
        ThrowIfFar(y, nameof(y));
        return new PdfPoint(x, y);

        static void ThrowIfFar(double coordinate, string name)
        {
            if (!(Math.Abs(coordinate) <= PdfLength.Longest))
            {
                throw new ArgumentOutOfRangeException(name, coordinate, "A coordinate is from minus a billion to a billion.");
            }
        }
    }
}
