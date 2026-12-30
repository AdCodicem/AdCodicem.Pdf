using System.Globalization;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>What a slip prints of a bill, in the groups the guidelines ask for (3.5.3, 3.5.4).</summary>
internal static class SwissQrSlipTexts
{
    private static readonly NumberFormatInfo Amounts = new() { NumberGroupSeparator = " ", NumberDecimalSeparator = "." };

    /// <summary>Gives an amount, a space between its thousands.</summary>
    public static string Amount(decimal amount) => amount.ToString("#,##0.00", Amounts);

    /// <summary>Gives an account, by fours.</summary>
    public static string Account(Iban account) => Grouped(account.Value, 4, 4);

    /// <summary>Gives a reference: a QR reference by fives after its first two digits, a creditor reference by fours.</summary>
    public static string Reference(SwissQrBillReference reference) => reference switch
    {
        SwissQrReference value => Grouped(value.Value, 2, 5),
        CreditorReference value => Grouped(value.Value, 4, 4),
        null => string.Empty,
    };

    /// <summary>Gives the lines of a party: its name, its street and number, its town, its country before the postal code where that is not Switzerland.</summary>
    /// <param name="party">The party.</param>
    /// <param name="withStreet">Whether its street and number are among them, which a receipt may leave out (3.6.2).</param>
    public static IEnumerable<string> Party(SwissQrParty party, bool withStreet)
    {
        yield return party.Name;

        if (withStreet && (party.Street ?? party.BuildingNumber) is not null)
        {
            yield return party is { Street: not null, BuildingNumber: not null } ? $"{party.Street.TrimEnd()} {party.BuildingNumber}" : $"{party.Street}{party.BuildingNumber}";
        }

        var postalCode = party.PostalCode.Trim();
        yield return party.Country == CountryCode.Switzerland ? $"{postalCode} {party.Town}" : $"{party.Country.Value}-{postalCode} {party.Town}";
    }

    /// <summary>Cuts an alternative scheme after its name, which is printed in bold (3.5.5): what comes before its first separator.</summary>
    public static (string Name, string Instruction) AlternativeScheme(string scheme)
    {
        var end = 0;

        while (end < scheme.Length && (char.IsLetterOrDigit(scheme[end]) || scheme[end] == ' '))
        {
            end++;
        }

        return (scheme[..end], scheme[end..]);
    }

    private static string Grouped(string value, int first, int others)
    {
        var text = new System.Text.StringBuilder(value, 0, int.Min(first, value.Length), 2 * value.Length);

        for (var start = first; start < value.Length; start += others)
        {
            text.Append(' ').Append(value.AsSpan(start, int.Min(others, value.Length - start)));
        }

        return text.ToString();
    }
}
