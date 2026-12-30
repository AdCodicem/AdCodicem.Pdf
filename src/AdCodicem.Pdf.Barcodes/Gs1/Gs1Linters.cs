using System.Buffers;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// What GS1's dictionary has checked of a value beyond its characters and its length: a method for each linter it names, under the same name.
/// Each goes over the value once.
/// </summary>
internal static class Gs1Linters
{
    /// <summary>The digits a company prefix has at least.</summary>
    private const int ShortestCompanyPrefix = 4;

    /// <summary>The characters of check pairs, in the order of their values.</summary>
    private const string Characters32 = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private static readonly SearchValues<char> ImporterCharacters = SearchValues.Create(Gs1CharacterSet.Characters64);

    /// <summary>What each character of a value weighs in its check pair, from the last one: the prime numbers.</summary>
    private static ReadOnlySpan<byte> Primes => [2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67, 71, 73, 79, 83];

    /// <summary>The last digit is the check digit of the others.</summary>
    public static Gs1Flaw? Csum(ReadOnlySpan<char> part) =>
        RetailNumber.CheckDigit(part[..^1]) is var check && part[^1] != check
            ? new(part.Length - 1, $"the check digit of these digits is {check}, and {part[^1]} was given: a digit is wrong.")
            : null;

    /// <summary>The last two characters are the check pair of the others.</summary>
    public static Gs1Flaw? Csumalpha(ReadOnlySpan<char> part)
    {
        if (part.Length < 2)
        {
            return new(part.Length, "it ends with two check characters.");
        }

        var sum = 0;

        for (var index = 0; index < part.Length - 2; index++)
        {
            sum += Gs1CharacterSet.Characters82.IndexOf(part[index], StringComparison.Ordinal) * Primes[part.Length - 3 - index];
        }

        sum %= 1021;
        ReadOnlySpan<char> pair = [Characters32[sum / 32], Characters32[sum % 32]];
        return part[^2..].SequenceEqual(pair)
            ? null
            : new(part.Length - 2, $"its two check characters are {pair}, and {part[^2..]} were given: a character is wrong.");
    }

    /// <summary>It starts with the digits of a company prefix. Whether GS1 gave that prefix to anyone is not known here.</summary>
    public static Gs1Flaw? Gcppos1(ReadOnlySpan<char> part) =>
        part[..int.Min(part.Length, ShortestCompanyPrefix)].IndexOfAnyExceptInRange('0', '9') is >= 0 and var place
            ? new(place, FormattableString.Invariant($"it starts with a company prefix, {ShortestCompanyPrefix} digits at least."))
            : part.Length < ShortestCompanyPrefix
                ? new(part.Length, FormattableString.Invariant($"it starts with a company prefix, {ShortestCompanyPrefix} digits at least."))
                : null;

    /// <summary>A company prefix starts at its second character.</summary>
    public static Gs1Flaw? Gcppos2(ReadOnlySpan<char> part) => Gcppos1(part[1..]) is { } flaw ? flaw with { Place = flaw.Place + 1 } : null;

    /// <summary>It is base64url, whole and in its one form (RFC 4648).</summary>
    public static Gs1Flaw? Cset64(ReadOnlySpan<char> part)
    {
        var data = part.TrimEnd('=');
        var padding = part.Length - data.Length;

        if (data.Contains('='))
        {
            return new(data.IndexOf('='), "an equals sign is at the end of base64url alone.");
        }

        if (padding > 2 || (padding > 0 && part.Length % 4 != 0))
        {
            return new(data.Length, "its equals signs do not complete a group of four characters.");
        }

        // What the last group has of bits beyond whole bytes: 6 for one character, which holds no byte, 4 for two, 2 for three.
        var spare = data.Length % 4 is 0 ? 0 : 8 - (data.Length % 4 * 2);
        return spare == 6
            ? new(data.Length - 1, "its last character, alone in its group, holds no whole byte.")
            : (Gs1CharacterSet.Characters64.IndexOf(data[^1], StringComparison.Ordinal) & ((1 << spare) - 1)) != 0
                ? new(data.Length - 1, "its last character has bits past the last byte.")
                : null;
    }

    /// <summary>It is not a number.</summary>
    public static Gs1Flaw? Hasnondigit(ReadOnlySpan<char> part) =>
        part.ContainsAnyExceptInRange('0', '9') ? null : new(0, "it has a character that is no digit.");

    public static Gs1Flaw? Hh(ReadOnlySpan<char> part) => Number(part) > 23 ? new(0, $"{part} is no hour: 00 to 23.") : null;

    public static Gs1Flaw? Mi(ReadOnlySpan<char> part) => Number(part) > 59 ? new(0, $"{part} is no minute: 00 to 59.") : null;

    public static Gs1Flaw? Ss(ReadOnlySpan<char> part) => Number(part) > 59 ? new(0, $"{part} is no second: 00 to 59.") : null;

    public static Gs1Flaw? Hhmi(ReadOnlySpan<char> part) => Hh(part[..2]) ?? (Mi(part[2..]) is { } flaw ? flaw with { Place = flaw.Place + 2 } : null);

    /// <summary>An hour and a minute, or 9999 for none.</summary>
    public static Gs1Flaw? Hhmi9999(ReadOnlySpan<char> part) => part is "9999" ? null : Hhmi(part);

    /// <summary>A date whose day may be 00, for the month as a whole.</summary>
    /// <remarks>
    /// The century is told from the day it is read, which matters to 29 February alone, and to the year 00 alone: 2000 has that day, 2100 has not.
    /// It is 2000 until 2050, by GS1's rule, and here always: what is accepted does not depend on a clock.
    /// </remarks>
    public static Gs1Flaw? Yymmd0(ReadOnlySpan<char> part) => Day(2000 + Number(part[..2]), part[2..], 2, orNone: true);

    public static Gs1Flaw? Yymmdd(ReadOnlySpan<char> part) => Day(2000 + Number(part[..2]), part[2..], 2, orNone: false);

    public static Gs1Flaw? Yyyymmdd(ReadOnlySpan<char> part) => Day(Number(part[..4]), part[4..], 4, orNone: false);

    /// <summary>Below zero is said by a hyphen after the number.</summary>
    public static Gs1Flaw? Hyphen(ReadOnlySpan<char> part) =>
        part.IndexOfAnyExcept('-') is >= 0 and var place ? new(place, "a hyphen alone follows the number, for one below zero.") : null;

    /// <summary>An account number: its country, and its check digits (ISO 13616).</summary>
    public static Gs1Flaw? Iban(ReadOnlySpan<char> part)
    {
        // Eleven is what GS1's own linter takes: no country has less than 15.
        if (part.Length < 11)
        {
            return new(part.Length, "an IBAN has 11 characters at least.");
        }

        // Kosovo has accounts, and no code in ISO 3166.
        if (part[..2] is not "XK" && Iso3166alpha2(part[..2]) is { } flaw)
        {
            return flaw;
        }

        var remainder = 0;

        for (var index = 0; index < part.Length; index++)
        {
            // Its first four characters are read last.
            var place = (index + 4) % part.Length;
            var character = part[place];

            if (char.IsAsciiDigit(character))
            {
                remainder = ((remainder * 10) + character - '0') % 97;
            }
            else if (char.IsAsciiLetterUpper(character))
            {
                remainder = ((remainder * 100) + character - 'A' + 10) % 97;
            }
            else
            {
                return new(place, "an IBAN has digits and capitals alone.");
            }
        }

        return remainder == 1 ? null : new(2, "the check digits of this IBAN are wrong: a character is.");
    }

    public static Gs1Flaw? Importeridx(ReadOnlySpan<char> part) =>
        part.IndexOfAnyExcept(ImporterCharacters) is >= 0 and var place ? new(place, "an importer's index is a letter, a digit, - or _.") : null;

    public static Gs1Flaw? Iso3166(ReadOnlySpan<char> part) => Listed(Gs1Dictionary.Countries, part, "the number of a country (ISO 3166-1)");

    /// <summary>A country, or 999 for several.</summary>
    public static Gs1Flaw? Iso3166999(ReadOnlySpan<char> part) => part is "999" ? null : Iso3166(part);

    public static Gs1Flaw? Iso3166alpha2(ReadOnlySpan<char> part) => Listed(Gs1Dictionary.CountryLetters, part, "the two letters of a country (ISO 3166-1)");

    public static Gs1Flaw? Iso4217(ReadOnlySpan<char> part) => Listed(Gs1Dictionary.Currencies, part, "the number of a currency (ISO 4217)");

    public static Gs1Flaw? Iso5218(ReadOnlySpan<char> part) => Among("0129", part, "a sex: 0, 1, 2 or 9 (ISO/IEC 5218)");

    /// <summary>A latitude, from 0 at the south pole, in ten-millionths of a degree.</summary>
    public static Gs1Flaw? Latitude(ReadOnlySpan<char> part) =>
        part.SequenceCompareTo("1800000000") > 0 ? new(0, "a latitude is 1800000000 at most.") : null;

    /// <summary>A longitude, eastward from 0, in ten-millionths of a degree.</summary>
    public static Gs1Flaw? Longitude(ReadOnlySpan<char> part) =>
        part.SequenceCompareTo("3600000000") > 0 ? new(0, "a longitude is 3600000000 at most.") : null;

    public static Gs1Flaw? Mediatype(ReadOnlySpan<char> part) => Listed(Gs1Dictionary.Media, part, "a type of medium");

    public static Gs1Flaw? Packagetype(ReadOnlySpan<char> part) => Listed(Gs1Dictionary.Packages, part, "a type of package");

    public static Gs1Flaw? Nonzero(ReadOnlySpan<char> part) => part.ContainsAnyExcept('0') ? null : new(0, "a measure is not zero.");

    public static Gs1Flaw? Nozeroprefix(ReadOnlySpan<char> part) => part[0] == '0' ? new(0, "it does not start with a zero.") : null;

    public static Gs1Flaw? Zero(ReadOnlySpan<char> part) => part.IndexOfAnyExcept('0') is >= 0 and var place ? new(place, "it is a zero here.") : null;

    /// <summary>A percent sign is followed by the two hexadecimal digits of a character's byte (RFC 3986).</summary>
    public static Gs1Flaw? Pcenc(ReadOnlySpan<char> part)
    {
        for (var place = 0; place < part.Length; place++)
        {
            if (part[place] == '%' && (place + 2 >= part.Length || !char.IsAsciiHexDigit(part[place + 1]) || !char.IsAsciiHexDigit(part[place + 2])))
            {
                return new(place, "two hexadecimal digits follow a percent sign.");
            }
        }

        return null;
    }

    /// <summary>The number of a piece, then how many there are, in as many digits.</summary>
    public static Gs1Flaw? Pieceoftotal(ReadOnlySpan<char> part)
    {
        var piece = part[..(part.Length / 2)];
        var total = part[piece.Length..];
        return !piece.ContainsAnyExcept('0')
            ? new(0, "pieces are numbered from 1.")
            : piece.SequenceCompareTo(total) > 0
                ? new(0, $"there is no piece {piece} of {total}.")
                : null;
    }

    /// <summary>A place and how many there are, a slash between them.</summary>
    public static Gs1Flaw? Posinseqslash(ReadOnlySpan<char> part)
    {
        const string Form = "it is a place, a slash and how many there are, such as 1/3.";
        var slash = part.IndexOf('/');

        if (slash < 0)
        {
            return new(0, Form);
        }

        var place = part[..slash];
        var count = part[(slash + 1)..];

        if (Wrong(place) is >= 0 and var inPlace)
        {
            return new(inPlace, Form);
        }

        if (Wrong(count) is >= 0 and var inCount)
        {
            return new(slash + 1 + inCount, Form);
        }

        // Neither starts with a zero: the longer is the greater.
        return place.Length > count.Length || (place.Length == count.Length && place.SequenceCompareTo(count) > 0)
            ? new(0, $"there is no place {place} of {count}.")
            : null;

        // The place of what keeps digits from being a number from 1 up; -1 where they are one.
        static int Wrong(ReadOnlySpan<char> digits) => digits is [] or ['0', ..] ? 0 : digits.IndexOfAnyExceptInRange('0', '9');
    }

    public static Gs1Flaw? Winding(ReadOnlySpan<char> part) => Among("019", part, "the way a roll is wound: 0, 1, or 9 where it is not known");

    public static Gs1Flaw? Yesno(ReadOnlySpan<char> part) => Among("01", part, "0 for no or 1 for yes");

    /// <summary>A coupon of North America, in its first form.</summary>
    public static Gs1Flaw? Couponcode(ReadOnlySpan<char> part)
    {
        var coupon = new Gs1CouponReader(part);
        coupon.ReadOffer();
        return coupon.Flaw;
    }

    /// <summary>A coupon of North America, by the number of its offer.</summary>
    public static Gs1Flaw? Couponposoffer(ReadOnlySpan<char> part)
    {
        var coupon = new Gs1CouponReader(part);
        coupon.ReadPositiveOffer();
        return coupon.Flaw;
    }

    /// <summary>Checks a month and a day.</summary>
    /// <param name="year">The year they are of.</param>
    /// <param name="digits">Two digits for each.</param>
    /// <param name="place">Where they are in the value.</param>
    /// <param name="orNone">Whether the day may be 00.</param>
    private static Gs1Flaw? Day(int year, ReadOnlySpan<char> digits, int place, bool orNone)
    {
        var (month, day) = (Number(digits[..2]), Number(digits[2..]));

        if (month is 0 or > 12)
        {
            return new(place, $"{digits[..2]} is no month: 01 to 12.");
        }

        // The Gregorian calendar repeats itself every 400 years, and a DateTime has neither the year 0 nor those past 9999.
        return day <= DateTime.DaysInMonth((year % 400) + 400, month) && (day > 0 || orNone) ? null : new(place + 2, $"{digits[2..]} is no day of that month.");
    }

    private static Gs1Flaw? Listed(string list, ReadOnlySpan<char> code, string what) =>
        Gs1Dictionary.Lists(list, code) ? null : new(0, $"{code} is not {what}.");

    private static Gs1Flaw? Among(string characters, ReadOnlySpan<char> part, string what) =>
        characters.Contains(part[0], StringComparison.Ordinal) ? null : new(0, $"{part} is not {what}.");

    /// <summary>Gives the number a few digits write.</summary>
    private static int Number(ReadOnlySpan<char> digits)
    {
        var number = 0;

        foreach (var digit in digits)
        {
            number = (number * 10) + digit - '0';
        }

        return number;
    }
}
