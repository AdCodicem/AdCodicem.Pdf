using System.Globalization;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Formats the numbers the library writes in content: at most four decimals, ten for what multiplies coordinates, no exponent, and
/// never <c>-0</c>.
/// </summary>
/// <remarks>
/// Four decimals of a point are less than a ten-thousandth of a millimeter. A matrix's first four elements multiply what is
/// drawn, and their error with it: 72/2540, which takes hundredths of a millimeter to points, would put the far corner of an A4
/// page a point away. A number read from a file is written otherwise, as
/// the shortest decimal that reads back to it (<see cref="Objects.PdfReal.Format"/>).
/// </remarks>
internal static class ContentNumber
{
    /// <summary>The most bytes a number takes: a sign, the 39 digits <see cref="Largest"/> has, a period and four decimals.</summary>
    public const int MaxLength = 45;

    /// <summary>The largest magnitude written: a single's, which many readers hold a number in (ISO 32000-1, Annex C).</summary>
    public const double Largest = float.MaxValue;

    /// <summary>The magnitude below which a number's ten-thousandths are counted by a <see cref="long"/> without losing any a double holds.</summary>
    private const double Counted = 1e11;

    /// <summary>The magnitude below which a scale's ten decimals are counted so.</summary>
    private const double CountedScale = 1e5;

    /// <summary>Tells whether <paramref name="value"/> can be written: finite, and no larger than <see cref="Largest"/>.</summary>
    public static bool IsWritable(double value) => Math.Abs(value) <= Largest;

    /// <summary>Writes <paramref name="value"/>, which <see cref="IsWritable"/>, and gives how many bytes it takes, <see cref="MaxLength"/> at most.</summary>
    public static int Format(double value, Span<byte> destination)
    {
        if (Math.Abs(value) >= Counted)
        {
            _ = value.TryFormat(destination, out var length, "0.####", CultureInfo.InvariantCulture);
            return length;
        }

        return Format(value, 10_000, destination);
    }

    /// <summary>Writes <paramref name="value"/>, which multiplies coordinates, as <see cref="Format(double, Span{byte})"/> does, with ten decimals at most below <see cref="CountedScale"/>.</summary>
    public static int FormatScale(double value, Span<byte> destination) =>
        Math.Abs(value) < CountedScale ? Format(value, 10_000_000_000, destination) : Format(value, destination);

    /// <summary>Tells whether <paramref name="value"/>, which is not negative, is written <c>0</c>.</summary>
    public static bool IsWrittenZero(double value) => value * 10_000 < 0.5;

    /// <summary>Gives <paramref name="value"/> as a reader has it, rounded to the four decimals it is written with.</summary>
    public static double Written(double value) => Math.Round(value * 10_000, MidpointRounding.AwayFromZero) / 10_000;

    /// <summary>Gives <paramref name="point"/> as a reader has it: two points a computation leaves a hair apart are one there.</summary>
    public static PdfPoint Written(PdfPoint point) => new(Written(point.X), Written(point.Y));

    /// <summary>Tells whether <paramref name="area"/> has no width or no height once written.</summary>
    public static bool IsWrittenEmpty(PdfRectangle area) =>
        new PdfRectangle(Written(area.Left), Written(area.Bottom), Written(area.Right), Written(area.Top)).IsEmpty;

    private static int Format(double value, long scale, Span<byte> destination)
    {
        var units = (long)Math.Round(value * scale, MidpointRounding.AwayFromZero);
        var written = 0;

        if (units < 0)
        {
            destination[written++] = (byte)'-';
            units = -units;
        }

        var (whole, fraction) = Math.DivRem(units, scale);
        _ = whole.TryFormat(destination[written..], out var digits, default, CultureInfo.InvariantCulture);
        written += digits;

        if (fraction == 0)
        {
            return written;
        }

        destination[written++] = (byte)'.';

        for (var unit = scale / 10; fraction > 0; unit /= 10)
        {
            var (digit, rest) = Math.DivRem(fraction, unit);
            destination[written++] = (byte)('0' + digit);
            fraction = rest;
        }

        return written;
    }
}
