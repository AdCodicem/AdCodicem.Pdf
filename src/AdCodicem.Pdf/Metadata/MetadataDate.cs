using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Metadata;

/// <summary>
/// A date as the document information dictionary (ISO 32000-2, 7.9.4) or XMP (ISO 16684-1, 8.2.1.1) writes one: a year,
/// then each field the text gives, down to the second, and the offset from universal time when it gives one.
/// </summary>
/// <remarks>
/// The two forms carry the same fields but for a fraction of a second, which XMP alone writes and which is not kept, and an
/// hour without its minutes, which a PDF date alone writes and which XMP is given with its minutes at zero. A field a text
/// leaves out is -1; a date without an offset says nothing of its relation to universal time.
/// </remarks>
/// <param name="Year">The year, 0 to 9999.</param>
/// <param name="Month">The month, 1 to 12, or -1.</param>
/// <param name="Day">The day, 1 to 31, or -1.</param>
/// <param name="Hour">The hour, 0 to 23, or -1.</param>
/// <param name="Minute">The minute, 0 to 59, or -1.</param>
/// <param name="Second">The second, 0 to 59, or -1.</param>
/// <param name="Offset">The offset from universal time in minutes, or null when the text gives none.</param>
internal readonly record struct MetadataDate(int Year, int Month, int Day, int Hour, int Minute, int Second, int? Offset)
{
    /// <summary>
    /// Reads a PDF date: <c>D:YYYYMMDDHHmmSSOHH'mm</c>, the prefix optional, each field after the year optional once those
    /// before it are given, the offset <c>Z</c> or a sign, its hours and its minutes, with or without the apostrophes; each
    /// field in its range, and nothing after.
    /// </summary>
    public static bool TryParsePdf(string text, out MetadataDate date)
    {
        date = default;
        var at = text.StartsWith("D:", StringComparison.Ordinal) ? 2 : 0;

        if (!TryDigits(text, ref at, 4, out var year))
        {
            return false;
        }

        Span<int> fields = [-1, -1, -1, -1, -1];

        for (var i = 0; i < fields.Length && at < text.Length && char.IsAsciiDigit(text[at]); i++)
        {
            if (!TryDigits(text, ref at, 2, out fields[i]))
            {
                return false;
            }
        }

        int? offset = null;

        if (at < text.Length)
        {
            var sign = text[at++];

            if (sign == 'Z')
            {
                offset = 0;

                // LibreOffice follows Z with an apostrophe, and some writers with 00'00', which say the same.
                if (at < text.Length && text[at] == '\'' && at + 1 == text.Length)
                {
                    at++;
                }
                else if (at < text.Length && (!TryZoneDigits(text, ref at, out var zero, out _) || zero != 0))
                {
                    return false;
                }
            }
            else if (sign is '+' or '-')
            {
                if (!TryZoneDigits(text, ref at, out var minutes, out var whole) || !whole)
                {
                    return false;
                }

                offset = sign == '-' ? -minutes : minutes;
            }
            else
            {
                return false;
            }
        }

        date = new MetadataDate(year, fields[0], fields[1], fields[2], fields[3], fields[4], offset);
        return at == text.Length && date.IsValid();
    }

    /// <summary>
    /// Reads an XMP date: <c>YYYY</c>, <c>YYYY-MM</c>, <c>YYYY-MM-DD</c>, then <c>Thh:mm</c>, <c>Thh:mm:ss</c> or
    /// <c>Thh:mm:ss.s</c>, its fraction of any length, and <c>Z</c> or <c>±hh:mm</c>, optional; each field in its range, and
    /// nothing after.
    /// </summary>
    public static bool TryParseXmp(string text, out MetadataDate date)
    {
        date = default;
        var at = 0;
        int month = -1, day = -1, hour = -1, minute = -1, second = -1;

        if (!TryDigits(text, ref at, 4, out var year)
            || (Next(text, ref at, '-') && (!TryDigits(text, ref at, 2, out month)
                || (Next(text, ref at, '-') && (!TryDigits(text, ref at, 2, out day)
                    || (Next(text, ref at, 'T') && (!TryDigits(text, ref at, 2, out hour) || !Next(text, ref at, ':') || !TryDigits(text, ref at, 2, out minute)
                        || (Next(text, ref at, ':') && !TryDigits(text, ref at, 2, out second)))))))))
        {
            return false;
        }

        if (second >= 0 && Next(text, ref at, '.'))
        {
            var start = at;

            while (at < text.Length && char.IsAsciiDigit(text[at]))
            {
                at++;
            }

            if (at == start)
            {
                return false;
            }
        }

        int? offset = null;

        if (hour >= 0 && at < text.Length)
        {
            var sign = text[at++];

            if (sign == 'Z')
            {
                offset = 0;
            }
            else if (sign is '+' or '-' && TryDigits(text, ref at, 2, out var hours) && Next(text, ref at, ':') && TryDigits(text, ref at, 2, out var minutes)
                && hours <= 23 && minutes <= 59)
            {
                offset = (sign == '-' ? -1 : 1) * ((hours * 60) + minutes);
            }
            else
            {
                return false;
            }
        }

        date = new MetadataDate(year, month, day, hour, minute, second, offset);
        return at == text.Length && date.IsValid();
    }

    /// <summary>The date <paramref name="moment"/> names, to the second, with its offset: a fraction of a second is not kept.</summary>
    public static MetadataDate Of(DateTimeOffset moment) =>
        new(moment.Year, moment.Month, moment.Day, moment.Hour, moment.Minute, moment.Second, (int)(moment.Offset.Ticks / TimeSpan.TicksPerMinute));

    /// <summary>
    /// Writes the date as a PDF date, <c>D:YYYYMMDDHHmmSS</c> down to the last field it holds, then <c>Z</c> or
    /// <c>±HH'mm</c> (ISO 32000-2, 7.9.4).
    /// </summary>
    public string ToPdf()
    {
        var text = new StringBuilder("D:", 23);
        _ = text.Append(CultureInfo.InvariantCulture, $"{Year:0000}");

        foreach (var field in (ReadOnlySpan<int>)[Month, Day, Hour, Minute, Second])
        {
            if (field < 0)
            {
                break;
            }

            _ = text.Append(CultureInfo.InvariantCulture, $"{field:00}");
        }

        if (Offset is { } offset && Hour >= 0)
        {
            _ = offset == 0
                ? text.Append('Z')
                : text.Append(CultureInfo.InvariantCulture, $"{(offset < 0 ? '-' : '+')}{Math.Abs(offset) / 60:00}'{Math.Abs(offset) % 60:00}");
        }

        return text.ToString();
    }

    /// <summary>
    /// Writes the date as an XMP date, down to the last field it holds — an hour given its minutes —, then <c>Z</c> or
    /// <c>±hh:mm</c> when it holds a time and an offset.
    /// </summary>
    public string ToXmp()
    {
        var text = new StringBuilder(25);
        _ = text.Append(CultureInfo.InvariantCulture, $"{Year:0000}");

        if (Month >= 0)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"-{Month:00}");
        }

        if (Day >= 0)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"-{Day:00}");
        }

        if (Hour >= 0)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"T{Hour:00}:{Math.Max(Minute, 0):00}");

            if (Second >= 0)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $":{Second:00}");
            }

            if (Offset is { } offset)
            {
                _ = offset == 0
                    ? text.Append('Z')
                    : text.Append(CultureInfo.InvariantCulture, $"{(offset < 0 ? '-' : '+')}{Math.Abs(offset) / 60:00}:{Math.Abs(offset) % 60:00}");
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Determines whether the two dates name the same moment: the same instant when both give an offset, otherwise the same
    /// fields, a field one leaves out taken at its first value — January, the first day, midnight.
    /// </summary>
    public bool SameMoment(MetadataDate other)
    {
        var left = Seconds(this);
        var right = Seconds(other);
        return Offset is { } offset && other.Offset is { } otherOffset
            ? left - (offset * 60L) == right - (otherOffset * 60L)
            : left == right;
    }

    /// <summary>
    /// The date's fields as seconds from the proleptic Gregorian calendar's origin, in plain arithmetic — no
    /// <see cref="DateTime"/>, whose range a year 0 shifted by an offset, or 9999 shifted the other way, leaves.
    /// </summary>
    private static long Seconds(MetadataDate date)
    {
        // Days from the civil date (H. Hinnant's algorithm), the year starting in March.
        var month = Math.Max(date.Month, 1);
        long year = date.Year - (month <= 2 ? 1 : 0);
        var era = (year >= 0 ? year : year - 399) / 400;
        var yearOfEra = year - (era * 400);
        var dayOfYear = ((153 * (month + (month > 2 ? -3 : 9))) + 2) / 5 + Math.Max(date.Day, 1) - 1;
        var dayOfEra = (yearOfEra * 365) + (yearOfEra / 4) - (yearOfEra / 100) + dayOfYear;
        var days = (era * 146097) + dayOfEra;
        return (((days * 24) + Math.Max(date.Hour, 0)) * 3600) + (Math.Max(date.Minute, 0) * 60) + Math.Max(date.Second, 0);
    }

    private bool IsValid() =>
        Month is -1 or (>= 1 and <= 12) && Day is -1 or (>= 1 and <= 31) && Hour is -1 or (>= 0 and <= 23)
        && Minute is -1 or (>= 0 and <= 59) && Second is -1 or (>= 0 and <= 59);

    private static bool TryDigits(string text, ref int at, int count, out int value)
    {
        value = 0;

        if (at + count > text.Length)
        {
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            var c = text[at + i];

            if (!char.IsAsciiDigit(c))
            {
                return false;
            }

            value = (value * 10) + (c - '0');
        }

        at += count;
        return true;
    }

    /// <summary>Reads an offset's <c>HH'mm</c>, the apostrophes optional, its minutes optional; true when what it read is one.</summary>
    private static bool TryZoneDigits(string text, ref int at, out int minutes, out bool whole)
    {
        minutes = 0;
        whole = TryDigits(text, ref at, 2, out var hours) && hours <= 23;

        if (!whole)
        {
            return false;
        }

        _ = Next(text, ref at, '\'');

        if (at < text.Length)
        {
            if (!TryDigits(text, ref at, 2, out var mm) || mm > 59)
            {
                return false;
            }

            minutes = mm;
            _ = Next(text, ref at, '\'');
        }

        minutes += hours * 60;
        return true;
    }

    private static bool Next(string text, ref int at, char expected)
    {
        if (at < text.Length && text[at] == expected)
        {
            at++;
            return true;
        }

        return false;
    }
}
