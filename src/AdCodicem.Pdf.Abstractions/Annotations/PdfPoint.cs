using System.Globalization;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A place on a page, in default user space units.</summary>
public readonly struct PdfPoint : IEquatable<PdfPoint>
{
    /// <summary>Initializes a point.</summary>
    /// <param name="x">How far right it is.</param>
    /// <param name="y">How high it is.</param>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not a finite number.</exception>
    public PdfPoint(double x, double y)
    {
        X = double.IsFinite(x) ? x : throw new ArgumentOutOfRangeException(nameof(x), x, "A coordinate is a finite number.");
        Y = double.IsFinite(y) ? y : throw new ArgumentOutOfRangeException(nameof(y), y, "A coordinate is a finite number.");
    }

    /// <summary>Gets how far right the point is.</summary>
    public double X { get; }

    /// <summary>Gets how high the point is.</summary>
    public double Y { get; }

    /// <summary>Compares two points for equality.</summary>
    public static bool operator ==(PdfPoint left, PdfPoint right) => left.Equals(right);

    /// <summary>Compares two points for inequality.</summary>
    public static bool operator !=(PdfPoint left, PdfPoint right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(PdfPoint other) => X.Equals(other.X) && Y.Equals(other.Y);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is PdfPoint other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(X, Y);

    /// <summary>Gives the point's coordinates: <c>(72, 700.5)</c>.</summary>
    /// <returns>The two coordinates, the horizontal one first.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"({X}, {Y})");
}
