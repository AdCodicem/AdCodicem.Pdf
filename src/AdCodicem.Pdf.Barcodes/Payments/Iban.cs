using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>An International Bank Account Number (ISO 13616), such as <c>DE71110220330123456789</c>.</summary>
/// <remarks>
/// Written <c>(Iban)"DE71 1102 2033 0123 4567 89"</c>. The spaces it is printed with are no part of it, and its letters are in upper case. It is refused
/// unless its country has IBANs in SWIFT's registry, of its length, and its check digits are right; whether the account exists is the bank's to say.
/// </remarks>
[ValueObject<string>(
    MinLength = 15,
    MaxLength = 33,
    ExplicitConversionFromValue = true,
    Unicode = false,
    Description = "An International Bank Account Number (ISO 13616), without spaces.")]
public readonly partial struct Iban : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    // The length of the IBAN of each country of SWIFT's registry, release 101: a country's two letters, then the length.
    private const string Lengths =
        "AD24AE23AL28AT20AZ28BA20BE16BG22BH22BI27BR29BY28CH21CR22CY28CZ24DE22DJ27DK18DO28EE20EG29ES24FI18FK18FO18FR27GB22GE22GI23GL18GR27GT28HN28HR21HU28" +
        "IE22IL23IQ23IS26IT27JO30KW30KZ20LB28LC32LI21LT20LU20LV21LY25MC27MD24ME22MK19MN20MR27MT31MU30NI28NL18NO15OM23PK24PL28PS29PT25QA29RO24RS22RU33" +
        "SA24SC31SD18SE24SI19SK24SM27SO23ST25SV28TL23TN24TR26UA29VA22VG24XK20YE30";

    // The members of the European Economic Area: those of the European Union, and Iceland, Liechtenstein and Norway.
    private const string EuropeanEconomicArea = "ATBEBGCYCZDEDKEEESFIFRGRHRHUIEISITLILTLULVMTNLNOPLPTROSESISK";

    /// <summary>Tells whether the account is in the European Economic Area, whose banks a SEPA credit transfer finds without a BIC.</summary>
    internal bool IsInEuropeanEconomicArea => Find(EuropeanEconomicArea, Value.AsSpan(0, 2), 2) >= 0;

    /// <summary>Leaves out the spaces, and writes the letters in upper case.</summary>
    /// <param name="value">The IBAN as written.</param>
    /// <returns>The IBAN.</returns>
    public static string NormalizeValue(string value) => PaymentCharacters.Compact(value);

    /// <summary>Accepts an IBAN of the length its country has, whose check digits are right.</summary>
    /// <param name="value">The IBAN, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        if (value.Length < 2 || !PaymentCharacters.AreLettersOrDigits(value))
        {
            return ValidationResult.InvalidFormat("An IBAN starts with two letters, and has letters and digits alone.");
        }

        var country = value.AsSpan(0, 2);

        if (Find(Lengths, country, 4) is not (>= 0 and var place))
        {
            return ValidationResult.InvalidFormat($"No IBAN starts with {country}: its first two letters are a country of SWIFT's registry.");
        }

        var length = ((Lengths[place + 2] - '0') * 10) + Lengths[place + 3] - '0';

        if (value.Length != length)
        {
            return ValidationResult.InvalidFormat(FormattableString.Invariant($"An IBAN that starts with {country.ToString()} has {length} characters, and this one {value.Length}."));
        }

        return PaymentCharacters.HasCheckDigits(value)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("The check digits of the IBAN, its third and fourth characters, are wrong: one of its characters is not as it should be.");
    }

    /// <summary>Finds a country in a table whose entries start with one and have a length.</summary>
    /// <returns>Where its entry starts, or -1.</returns>
    private static int Find(string table, ReadOnlySpan<char> country, int step)
    {
        for (var place = 0; place < table.Length; place += step)
        {
            if (table[place] == country[0] && table[place + 1] == country[1])
            {
                return place;
            }
        }

        return -1;
    }
}
