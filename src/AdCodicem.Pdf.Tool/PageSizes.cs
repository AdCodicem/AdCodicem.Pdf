using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>A page's size, as the command line writes it.</summary>
internal static class PageSizes
{
    private const double PointsPerMillimeter = 72 / 25.4;

    // ISO 32000-2's annex C: a page is at most 14,400 units on a side.
    private const double MaxSide = 14400;

    /// <summary>An A4 page, its sides rounded to a hundredth of a point.</summary>
    public static PdfRectangle A4 { get; } = new(0, 0, Math.Round(210 * PointsPerMillimeter, 2), Math.Round(297 * PointsPerMillimeter, 2));

    /// <summary>Reads <paramref name="value"/>: <c>a4</c>, <c>letter</c>, or <c>WIDTHxHEIGHT</c> in points; any other is refused, <paramref name="others"/> named before them.</summary>
    /// <exception cref="ToolUsageException">The value is no size.</exception>
    public static PdfRectangle Parse(string value, string others = "")
    {
        if (string.Equals(value, "a4", StringComparison.OrdinalIgnoreCase))
        {
            return A4;
        }

        if (string.Equals(value, "letter", StringComparison.OrdinalIgnoreCase))
        {
            return PdfRectangle.Letter;
        }

        var times = value.IndexOf('x', StringComparison.OrdinalIgnoreCase);

        return times > 0
            && double.TryParse(value.AsSpan(0, times), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var width)
            && double.TryParse(value.AsSpan(times + 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var height)
            && width is > 0 and <= MaxSide && height is > 0 and <= MaxSide
            ? new PdfRectangle(0, 0, width, height)
            : throw new ToolUsageException($"Invalid size '{value.Printable()}': {others}a4, letter, or WIDTHxHEIGHT in points, each up to {MaxSide}.");
    }

    /// <summary>Reads <paramref name="value"/>, as <see cref="Parse"/> does, as the size the library knows by that name.</summary>
    /// <exception cref="ToolUsageException">The value is no size, or no page's.</exception>
    public static PdfPageSize SizeOf(string value)
    {
        if (string.Equals(value, "a4", StringComparison.OrdinalIgnoreCase))
        {
            return PdfPageSize.A4;
        }

        var sides = Parse(value);

        try
        {
            return new PdfPageSize(sides.Width, sides.Height);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ToolUsageException($"Invalid size '{value.Printable()}': a page's side is at least 3 points.");
        }
    }
}
