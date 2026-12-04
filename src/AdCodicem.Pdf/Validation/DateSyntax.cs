using System.Text;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Tells whether a string is a date readers read as one: what poppler's date parser accepts, ISO 32000-1's
/// <c>D:YYYYMMDDHHmmSSOHH'mm</c> (7.9.4) among it.
/// </summary>
/// <remarks>
/// <para>
/// poppler reads a date as a text string's characters, the non-ASCII ones dropped, which must number two at least; leaves a
/// leading <c>D:</c> off; and reads, as C's <c>sscanf</c> does, a year of up to four digits, then the month, the day, the
/// hour, the minute and the second of two digits each, the zone's sign and its hour and minutes, as many as are there, from
/// the first, whatever follows them. A year it reads is a date unless it is 0 or less. A year below 1930 in a string longer
/// than 14 characters is the 19100 a writer of the last century wrote for 2000 — two digits, then three, then the month to
/// the second, all seven fields required. It checks no field's range: a month 42 is a date to it, as to the reader.
/// </para>
/// <para>
/// What it refuses is what no field reads from: words (<c>Fri, Jan 20, 1995</c>), an empty string, a year of zero. The
/// characters a text string holds are bounded by the string, which the reader holds already; at most its first 256 bytes
/// and 64 characters are looked at, a date being 23.
/// </para>
/// </remarks>
internal static class DateSyntax
{
    /// <summary>The most characters a date is looked at through: ISO 32000-1's longest is 23.</summary>
    private const int Longest = 64;

    /// <summary>
    /// The most bytes looked at for those characters: four for each, so that a string of characters poppler drops costs no
    /// more than a date, however long the file writes it.
    /// </summary>
    private const int Scanned = 4 * Longest;

    /// <summary>Determines whether <paramref name="bytes"/>, a string's bytes as the file wrote them, are a date poppler reads.</summary>
    public static bool IsDate(ReadOnlySpan<byte> bytes)
    {
        Span<byte> ascii = stackalloc byte[Longest];
        var length = 0;
        bytes = bytes[..Math.Min(bytes.Length, Scanned)];

        if (bytes is [0xFE, 0xFF, ..])
        {
            // A UTF-16BE text string (7.9.2.2): its characters, the non-ASCII ones dropped, as poppler drops them.
            for (var index = 2; index + 1 < bytes.Length && length < Longest; index += 2)
            {
                var character = (bytes[index] << 8) | bytes[index + 1];

                if (character < 0x80)
                {
                    ascii[length++] = (byte)character;
                }
            }
        }
        else
        {
            // PDFDocEncoding, or ISO 32000-2's UTF-8 behind its byte order mark (7.9.2.2.1): ASCII is itself in both.
            var text = bytes is [0xEF, 0xBB, 0xBF, ..] ? bytes[3..] : bytes;

            for (var index = 0; index < text.Length && length < Longest; index++)
            {
                if (text[index] < 0x80)
                {
                    ascii[length++] = text[index];
                }
            }
        }

        return Reads(ascii[..length]);
    }

    private static bool Reads(ReadOnlySpan<byte> date)
    {
        if (date.Length < 2)
        {
            return false;
        }

        if (date.StartsWith("D:"u8))
        {
            date = date[2..];
        }

        var at = 0;

        if (!Field(date, ref at, 4, out var year))
        {
            return false;
        }

        // poppler's work-around for Distiller 3, which stored 2000 as 19100: two digits, three, then six fields of two.
        if (year < 1930 && date.Length > 14)
        {
            at = 0;
            ReadOnlySpan<int> widths = [2, 3, 2, 2, 2, 2, 2];
            var century = 0;
            var years = 0;

            for (var field = 0; field < widths.Length; field++)
            {
                if (!Field(date, ref at, widths[field], out var value))
                {
                    return false;
                }

                (century, years) = field switch
                {
                    0 => (value, years),
                    1 => (century, value),
                    _ => (century, years),
                };
            }

            year = (century * 100) + years;
        }

        return year > 0;
    }

    /// <summary>
    /// Reads an integer as <c>sscanf</c>'s <c>%Nd</c> does: white space skipped, then a sign and digits, <paramref name="width"/>
    /// characters at most; false where no digit is read.
    /// </summary>
    private static bool Field(ReadOnlySpan<byte> date, ref int at, int width, out int value)
    {
        value = 0;

        while (at < date.Length && date[at] is (byte)' ' or (byte)'\t' or (byte)'\n' or (byte)'\v' or (byte)'\f' or (byte)'\r')
        {
            at++;
        }

        var end = Math.Min(date.Length, at + width);
        var negative = false;

        if (at < end && date[at] is (byte)'+' or (byte)'-')
        {
            negative = date[at] == '-';
            at++;
        }

        var digits = 0;

        while (at < end && date[at] is >= (byte)'0' and <= (byte)'9')
        {
            value = (value * 10) + (date[at] - '0');
            at++;
            digits++;
        }

        value = negative ? -value : value;
        return digits > 0;
    }
}
