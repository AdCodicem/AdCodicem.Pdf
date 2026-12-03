using System.Text;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Tells whether a string is a date in one of the forms readers accept: ISO 32000-1's <c>D:YYYYMMDDHHmmSSOHH'mm</c>
/// (7.9.4) and what poppler reads besides — no <c>D:</c>, the fields after the year left off from any one on, the time
/// zone's hour, minutes and apostrophes left off, and the year 2000 written <c>19100</c>, as writers of the last century did.
/// </summary>
/// <remarks>
/// A date is ASCII: one written as a text string, UTF-16BE or, in ISO 32000-2, UTF-8 behind its byte order mark (7.9.2.2),
/// is read as the characters it holds. The year is four digits; the month from 01 to 12, the day from 01 to 31, the hour from 00 to 23, the minute and
/// the second from 00 to 59, each present only where the one before is; the zone <c>Z</c>, <c>+</c> or <c>-</c>, then an
/// hour from 00 to 23, an apostrophe, minutes from 00 to 59 and an apostrophe, each optional. Nothing else follows. What
/// ISO 32000 leaves open is accepted: a day past the month's last, the 31st of April, which no reader checks.
/// </remarks>
internal static class DateSyntax
{
    /// <summary>Determines whether <paramref name="bytes"/>, a string's bytes as the file wrote them, are a date.</summary>
    public static bool IsDate(ReadOnlySpan<byte> bytes)
    {
        if (bytes is [0xFE, 0xFF, ..])
        {
            // A text string: its characters, one byte each where every one is ASCII.
            var text = Encoding.BigEndianUnicode.GetString(bytes[2..]);
            Span<byte> ascii = stackalloc byte[Math.Min(text.Length, 64)];

            if (text.Length > ascii.Length)
            {
                return false;
            }

            for (var index = 0; index < text.Length; index++)
            {
                if (text[index] > 0x7F)
                {
                    return false;
                }

                ascii[index] = (byte)text[index];
            }

            return IsAsciiDate(ascii);
        }

        // A text string ISO 32000-2 writes as UTF-8, behind its byte order mark (7.9.2.2.1): ASCII is itself there.
        return IsAsciiDate(bytes is [0xEF, 0xBB, 0xBF, ..] ? bytes[3..] : bytes);
    }

    private static bool IsAsciiDate(ReadOnlySpan<byte> date)
    {
        if (date.StartsWith("D:"u8))
        {
            date = date[2..];
        }

        var at = 0;

        // The year a writer of the last century wrote as 19 and the years since 1900, 2000 as 19100, which poppler reads.
        if (date.Length > 14 && date.StartsWith("19"u8) && date[2] == '1')
        {
            at = 2;

            if (!Digits(date, ref at, 3, 100, 199))
            {
                return false;
            }
        }
        else if (!Digits(date, ref at, 4, 0, 9999))
        {
            return false;
        }

        // Month, day, hour, minute and second, each present only where the one before is.
        ReadOnlySpan<int> highest = [12, 31, 23, 59, 59];
        ReadOnlySpan<int> lowest = [1, 1, 0, 0, 0];

        for (var field = 0; field < highest.Length && at < date.Length && IsDigit(date[at]); field++)
        {
            if (!Digits(date, ref at, 2, lowest[field], highest[field]))
            {
                return false;
            }
        }

        if (at == date.Length)
        {
            return true;
        }

        var zone = date[at++];

        if (zone is not ((byte)'Z' or (byte)'+' or (byte)'-'))
        {
            return false;
        }

        if (at < date.Length && IsDigit(date[at]) && !Digits(date, ref at, 2, 0, 23))
        {
            return false;
        }

        if (at < date.Length && date[at] == '\'')
        {
            at++;
        }

        if (at < date.Length && IsDigit(date[at]) && !Digits(date, ref at, 2, 0, 59))
        {
            return false;
        }

        if (at < date.Length && date[at] == '\'')
        {
            at++;
        }

        return at == date.Length;
    }

    private static bool Digits(ReadOnlySpan<byte> date, ref int at, int count, int lowest, int highest)
    {
        if (date.Length - at < count)
        {
            return false;
        }

        var value = 0;

        for (var index = 0; index < count; index++)
        {
            var digit = date[at + index];

            if (!IsDigit(digit))
            {
                return false;
            }

            value = (value * 10) + (digit - '0');
        }

        at += count;
        return value >= lowest && value <= highest;
    }

    private static bool IsDigit(byte value) => value is >= (byte)'0' and <= (byte)'9';
}
