using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Objects;

/// <summary>Represents a PDF real number.</summary>
/// <remarks>
/// PDF reals admit no exponent notation, which is why formatting for output never goes through the
/// default <see cref="double"/> conversion. A real read from a file is the double nearest to the decimal it wrote, and
/// is finite: a number beyond what a double holds reads as null, reported as
/// <see cref="Diagnostics.PdfDiagnosticCodes.SyntaxNumberOutOfRange"/>.
/// </remarks>
public sealed class PdfReal : PdfObject
{
    /// <summary>The real zero.</summary>
    public static readonly PdfReal Zero = new(0d);

    /// <summary>Initializes a new real with the given value.</summary>
    public PdfReal(double value) => Value = value;

    /// <summary>Gets the value.</summary>
    public double Value { get; }

    /// <summary>
    /// Returns the real as PDF writes one: the shortest decimal that reads back to <see cref="Value"/>, with no exponent
    /// and always with a decimal point — <c>0.0000001</c> for 1E-07, <c>4.0</c> for four, which tells it from the
    /// integer.
    /// </summary>
    /// <remarks>
    /// Nothing is rounded: a value read from a file reads as the decimal the file wrote, up to the 17 significant digits a
    /// double holds, and a computed one shows its binary remainder (0.1 + 0.2 gives <c>0.30000000000000004</c>). The text
    /// is at most 327 characters, whatever the value. A value that is not finite, which only a caller can build, gives
    /// <c>NaN</c>, <c>Infinity</c> or <c>-Infinity</c>.
    /// </remarks>
    public override string ToString()
    {
        if (!double.IsFinite(Value))
        {
            return Value.ToString("R", CultureInfo.InvariantCulture);
        }

        Span<byte> text = stackalloc byte[MaxFormattedLength];
        return Encoding.ASCII.GetString(text[..Format(Value, text)]);
    }

    /// <summary>The most bytes <see cref="Format"/> writes: <c>-0.</c>, 323 zeros and the 5 of -5E-324, the negative double nearest zero.</summary>
    internal const int MaxFormattedLength = 327;

    /// <summary>
    /// Writes a finite double as PDF writes a real, <see cref="ToString"/>'s text in ASCII, and returns how many bytes that
    /// took.
    /// </summary>
    /// <param name="value">The value, finite.</param>
    /// <param name="destination">Where the text goes: <see cref="MaxFormattedLength"/> bytes hold every value.</param>
    internal static int Format(double value, Span<byte> destination)
    {
        // "R" is the shortest text that reads back to the value; it writes an exponent below 10^-4 and from 10^17.
        Span<byte> shortest = stackalloc byte[32];
        _ = value.TryFormat(shortest, out var length, "R", CultureInfo.InvariantCulture);
        shortest = shortest[..length];

        var e = shortest.IndexOf((byte)'E');

        if (e < 0)
        {
            shortest.CopyTo(destination);

            if (shortest.Contains((byte)'.'))
            {
                return length;
            }

            ".0"u8.CopyTo(destination[length..]);
            return length + 2;
        }

        _ = int.TryParse(shortest[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exponent);
        var sign = shortest[0] == (byte)'-' ? 1 : 0;
        var mantissa = shortest[sign..e];
        var point = mantissa.IndexOf((byte)'.');

        // The digits, without the mantissa's point, and where the point falls among them once the exponent is applied.
        Span<byte> digits = stackalloc byte[mantissa.Length];
        var count = point < 0 ? Copy(mantissa, digits) : Copy(mantissa[..point], digits) + Copy(mantissa[(point + 1)..], digits[point..]);
        digits = digits[..count];
        var whole = (point < 0 ? mantissa.Length : point) + exponent;

        var written = 0;

        if (sign == 1)
        {
            destination[written++] = (byte)'-';
        }

        if (whole <= 0)
        {
            // 0.000ddd: the point, then as many zeros as the exponent puts before the first digit.
            "0."u8.CopyTo(destination[written..]);
            written += 2;
            destination.Slice(written, -whole).Fill((byte)'0');
            written += -whole;
            written += Copy(digits, destination[written..]);
            return written;
        }

        // ddd000.0: the digits the whole part takes, the zeros the exponent adds past them, and the point. "R" writes an
        // exponent from 10^17 only, where the whole part holds every digit, so the fraction is the 0 that keeps the value a
        // real; one a runtime writes sooner keeps its digits there.
        var wholeDigits = Math.Min(whole, digits.Length);
        written += Copy(digits[..wholeDigits], destination[written..]);
        destination.Slice(written, whole - wholeDigits).Fill((byte)'0');
        written += whole - wholeDigits;
        destination[written++] = (byte)'.';
        written += wholeDigits < digits.Length ? Copy(digits[wholeDigits..], destination[written..]) : Copy("0"u8, destination[written..]);
        return written;
    }

    private static int Copy(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        source.CopyTo(destination);
        return source.Length;
    }
}
