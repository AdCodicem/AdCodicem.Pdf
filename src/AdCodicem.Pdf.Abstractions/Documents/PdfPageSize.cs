using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>The size of a page, in points of a seventy-second of an inch.</summary>
public sealed record PdfPageSize
{
    /// <summary>The least side a page has, in points: what readers take (ISO 32000-1, Annex C).</summary>
    internal const double Least = 3;

    /// <summary>The greatest side a page has, in points: 200 inches, what readers take (ISO 32000-1, Annex C).</summary>
    internal const double Greatest = 14_400;

    /// <summary>Gives a size.</summary>
    /// <param name="width">The width, in points, from 3 to 14,400.</param>
    /// <param name="height">The height, in points, from 3 to 14,400.</param>
    /// <exception cref="ArgumentOutOfRangeException">A side is out of its bounds.</exception>
    public PdfPageSize(double width, double height)
    {
        Width = Side(width, nameof(width));
        Height = Side(height, nameof(height));
    }

    /// <summary>A3, upright: 297 by 420 millimeters.</summary>
    public static PdfPageSize A3 { get; } = new(841.89, 1190.551);

    /// <summary>A4, upright: 210 by 297 millimeters.</summary>
    public static PdfPageSize A4 { get; } = new(595.276, 841.89);

    /// <summary>A5, upright: 148 by 210 millimeters.</summary>
    public static PdfPageSize A5 { get; } = new(419.528, 595.276);

    /// <summary>US Letter, upright: 8.5 by 11 inches.</summary>
    public static PdfPageSize Letter { get; } = new(612, 792);

    /// <summary>US Legal, upright: 8.5 by 14 inches.</summary>
    public static PdfPageSize Legal { get; } = new(612, 1008);

    /// <summary>Gets the width, in points.</summary>
    public double Width { get; }

    /// <summary>Gets the height, in points.</summary>
    public double Height { get; }

    /// <summary>Gives the size with its longer side across: the same where it is so already.</summary>
    /// <returns>The size, lying.</returns>
    public PdfPageSize Landscape() => Width >= Height ? this : new(Height, Width);

    /// <summary>Gives the size as text: <c>612 x 792</c>.</summary>
    /// <returns>The width and the height.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Width} x {Height}");

    private static double Side(double value, string name) =>
        value is >= Least and <= Greatest ? value : throw new ArgumentOutOfRangeException(name, value, "A page's side is from 3 to 14,400 points.");
}
