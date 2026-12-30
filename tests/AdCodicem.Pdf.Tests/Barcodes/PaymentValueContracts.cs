using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>What an IBAN owes as a value object, and its rule.</summary>
public sealed class IbanContract : ValueObjectContract<Iban, string>
{
    /// <summary>
    /// One IBAN for each country of SWIFT's registry, release 101, of 2026: the examples iban.com/structure publishes, read on 2026-12-30, whose check digits
    /// and lengths python-stdnum 2.2, which carries that release, agrees with.
    /// </summary>
    private const string PublishedExamples =
        """
        AD1400080001001234567890 AE460090000000123456789 AL35202111090000000001234567 AT483200000012345864 AZ77VTBA00000000001234567890
        BA393385804800211234 BE71096123456769 BG19STSA93000123456789 BH02CITI00001077181611 BI1320001100010000123456789 BR1500000000000010932840814P2
        BY86AKBB10100000002966000000 CH5604835012345678009 CR23015108410026012345 CY21002001950000357001234567 CZ5508000000001234567899
        DE75512108001245126199 DJ2110002010010409943020008 DK9520000123456789 DO22ACAU00000000000123456789 EE471000001020145685 EG800002000156789012345180002
        ES7921000813610123456789 FI1410093000123458 FK12SC987654321098 FO0664600004330406 FR7630006000011234567890189 GB42BARC20036255555555
        GE60NB0000000123456789 GI56XAPO000001234567890 GL9264710002171039 GR9608100010000001234567890 GT20AGRO00000000001234567890 HN54PISA00000000000000123124
        HR1723600001101234565 HU93116000060000000012345676 IE06BOFI90008412345671 IL170108000000012612345 IQ20CBIQ861800101010500 IS750001121234563108962099
        IT60X0542811101000000123456 JO71CBJO0000000000001234567890 KW81CBKU0000000000001234560101 KZ244350000012344567 LB92000700000000123123456123
        LC14BOSL123456789012345678901234 LI7408806123456789012 LT601010012345678901 LU120010001234567891 LV97HABA0012345678910 LY38021001000000123456789
        MC5810096180790123456789085 MD21EX000000000001234567 ME25510000012345678920 MK07200002785123453 MN580050099123456789 MR1300020001010000123456753
        MT31MALT01100000000000000000123 MU43BOMM0101123456789101000MUR NI79BAMC00000000000003123123 NL02ABNA0123456789 NO8330001234567 OM040280000012345678901
        PK36SCBL0000001123456702 PL10105000997603123456789123 PS92PALS000000000400123456702 PT50003310311234567890197 QA54QNBA000000000000693123456
        RO66BACX0000001234567890 RS35105008123123123173 RU0204452560040702810412345678901 SA4420000001234567891234 SC74MCBL01031234567890123456USD SD8811123456789012
        SE7280000810340009783242 SI56192001234567892 SK8975000000000012345671 SM76P0854009812123456789123 SO061000001123123456789 ST23000200000289355710148
        SV43ACAT00000000000000123123 TL380010012345678910106 TN5904018104004942712345 TR190006200009112345678901 UA903052992990004149123456789 VA59001123000012345678
        VG07ABVI0000000123456789 XK051212012345678906 YE20ALMF0000000000001234560101
        """;

    private static readonly string[] Published = PublishedExamples.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);

    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues =>
        [.. Published, "DE71 1102 2033 0123 4567 89", "de71110220330123456789", "FR14\u00A02004\u00A01010\u00A00505\u00A00001\u00A03M02\u00A0606", " CH44 3199 9123 0008 8901 2\u202F"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues =>
    [
        "", " ", "DE", "DE7", "DE72110220330123456789", "DE7111022033012345678", "DE711102203301234567890", "DE71110220330123456798", "US71110220330123456789", "71DE110220330123456789",
        "DE71-1102-2033-0123-4567-89", "DE71110220330123456\u0667\u0668\u0669", "DE71110220330123456789\n", "D\u00C971110220330123456789", new('D', 100_000), "GB\u017F9NWBK60161331926819",
    ];

    [Fact]
    public void Every_country_of_the_registry_is_known()
    {
        Published.Select(iban => iban[..2]).Should().OnlyHaveUniqueItems().And.HaveCount(89);
    }

    [Fact]
    public void An_iban_of_another_length_than_its_countrys_is_refused_whatever_its_check_digits()
    {
        foreach (var iban in Published)
        {
            foreach (var changed in (string[])[iban[..^1], iban + "0"])
            {
                var digits = PaymentCharacters.CheckDigits(changed);
                var length = changed.Length;

                Iban.TryCreate($"{changed[..2]}{digits:00}{changed[4..]}", out _, out var validation).Should().BeFalse(changed);
                validation.ErrorMessage.Should().Match(length is 14 or 34 ? "*" : $"An IBAN that starts with {iban[..2]} has {iban.Length} characters, and this one {length}.");
            }
        }
    }

    [Fact]
    public void An_iban_with_a_character_changed_or_two_neighbors_swapped_is_refused()
    {
        const string Iban = "FR1420041010050500013M02606";

        for (var index = 2; index < Iban.Length; index++)
        {
            var changed = new StringBuilder(Iban) { [index] = Iban[index] == '9' ? '0' : char.IsAsciiDigit(Iban[index]) ? (char)(Iban[index] + 1) : 'N' }.ToString();
            Pdf.Barcodes.Iban.TryCreate(changed, out _, out var validation).Should().BeFalse(changed);
            validation.ErrorMessage.Should().StartWith("The check digits of the IBAN");

            if (index > 4 && Iban[index] != Iban[index - 1])
            {
                Pdf.Barcodes.Iban.TryCreate($"{Iban[..(index - 1)]}{Iban[index]}{Iban[index - 1]}{Iban[(index + 1)..]}", out _).Should().BeFalse();
            }
        }
    }

    [Fact]
    public void Check_digits_that_none_is_given_are_refused_though_their_remainder_is_right()
    {
        // The digits go from 02 to 98 (ISO 7064, modulo 97-10): 97 more or less has the same remainder. BE68539007547034 is the example of SWIFT's registry.
        Iban.TryCreate("BE02000000000000", out _).Should().Be(PaymentCharacters.CheckDigits("BE00000000000000") == 2);

        var found = 0;

        for (var account = 0; account < 1_000 && found < 2; account++)
        {
            var bban = account.ToString("000000000000", CultureInfo.InvariantCulture);
            var digits = PaymentCharacters.CheckDigits($"BE00{bban}");
            Iban.TryCreate($"BE{digits:00}{bban}", out _).Should().BeTrue();

            if (digits is 97 or 98 or 2)
            {
                found++;
                Iban.TryCreate($"BE{(digits == 2 ? 99 : digits - 97):00}{bban}", out _).Should().BeFalse();
            }
        }

        found.Should().Be(2);
    }

    [Fact]
    public void An_iban_refused_says_why()
    {
        Refusal("US64SVBKUS6S3300958879").Should().Be("No IBAN starts with US: its first two letters are a country of SWIFT's registry.");
        Refusal("DE71-1022-0330-1234").Should().Be("An IBAN starts with two letters, and has letters and digits alone.");

        foreach (var text in new[] { "", "D", "DE", "DE7", "RF", "RF1", "RF04", "RF0D3" })
        {
            Iban.ValidateValue(text).IsValid.Should().BeFalse();
            CreditorReference.ValidateValue(text).IsValid.Should().BeFalse();
            SwissQrReference.ValidateValue(text).IsValid.Should().BeFalse();
        }

        static string Refusal(string value) => Iban.TryCreate(value, out _, out var validation) ? "accepted" : validation.ErrorMessage!;
    }

    [Fact]
    public void An_iban_is_written_without_spaces_and_read_whatever_its_case()
    {
        var iban = (Iban)"ch44 3199 9123 0008 8901 2";

        iban.Value.Should().Be("CH4431999123000889012");
        iban.ToString().Should().Be("CH4431999123000889012");
        iban.Should().Be((Iban)"CH4431999123000889012");
        FluentActions.Invoking(() => (Iban)"CH4531999123000889012").Should().Throw<ValueObjectException>();
    }

    [Fact]
    public void The_european_economic_area_is_its_thirty_countries()
    {
        // The European Union's twenty-seven, with Iceland, Liechtenstein and Norway (Agreement on the European Economic Area).
        Published.Where(iban => Iban.Create(iban).IsInEuropeanEconomicArea).Select(iban => iban[..2]).Should().BeEquivalentTo(
            "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GR", "HR", "HU", "IE", "IS", "IT", "LI", "LT", "LU", "LV", "MT", "NL", "NO", "PL", "PT", "RO", "SE", "SI", "SK");
    }
}

/// <summary>What a BIC owes as a value object, and its rule.</summary>
public sealed class BicContract : ValueObjectContract<Bic, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["BHBLDEHHXXX", "BHBLDEHH", "bhbldehh", "POFI CH BE XXX", "1A2BFR3C4D5"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues =>
        ["", "BHBLDEH", "BHBLDEHHX", "BHBLDEHHXX", "BHBLDEHHXXXX", "BHBL1EHH", "BHBLD1HH", "BHBL-EHH", "BHBLDEHH\n", "\u00C9HBLDEHH", "BHBLDEH\u0661"];
}

/// <summary>What a creditor reference owes as a value object, and its rule.</summary>
public sealed class CreditorReferenceContract : ValueObjectContract<CreditorReference, string>
{
    /// <summary>The example of EPC069-12, then references of the least length and of the greatest, whose check digits python-stdnum 2.2 agrees with.</summary>
    protected override IEnumerable<string> AcceptedValues =>
        ["RF18539007547034", "RF18 5390 0754 7034", "rf18539007547034", "RF25A", "RF40123456789012345678901"];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues =>
    [
        "", "RF", "RF25", "RF98A", "RF19539007547034", "RF18539007547043", "FR18539007547034", "FR90539007547034", "RF79539-007", "18RF539007547034", "RF18-5390", "RFA8539007547034", "RF1A539007547034",
        "RF191234567890123456789012", "RF18539007547034\n",
    ];

    [Fact]
    public void A_reference_is_written_without_its_spaces() => ((CreditorReference)"rf18 5390 0754 7034").Value.Should().Be("RF18539007547034");

    /// <summary>The example of EPC069-12, that of SIX's guidelines with the check digits the rule gives it, then numbers python-stdnum 2.2 gives the same check digits.</summary>
    [Theory]
    [InlineData("539007547034", "RF18539007547034")]
    [InlineData("0191230100405JSH0438", "RF240191230100405JSH0438")]
    [InlineData("inv 2026 118", "RF52INV2026118")]
    [InlineData("A", "RF25A")]
    [InlineData("000117", "RF46000117")]
    [InlineData("000000000000000000000", "RF04000000000000000000000")]
    [InlineData("ZZZZZZZZZZZZZZZZZZZZZ", "RF09ZZZZZZZZZZZZZZZZZZZZZ")]
    public void The_number_of_an_invoice_is_given_its_check_digits(string number, string reference) =>
        CreditorReference.Complete(number).Value.Should().Be(reference);

    [Theory]
    [InlineData("", "*1 to 21 letters or digits*")]
    [InlineData(" ", "*1 to 21 letters or digits*")]
    [InlineData("0000000000000000000000", "*1 to 21 letters or digits*")]
    [InlineData("2026-118", "*1 to 21 letters or digits*")]
    [InlineData("\u00C9T\u00C92026", "*1 to 21 letters or digits*")]
    [InlineData("RF40123456789012345678901", "*1 to 21 letters or digits*")]
    [InlineData("RF18 5390 0754 7034", "*a whole creditor reference already*")]
    public void What_is_no_number_without_its_check_digits_is_not_completed(string number, string message) =>
        FluentActions.Invoking(() => CreditorReference.Complete(number)).Should().Throw<ArgumentException>().WithParameterName(nameof(number)).WithMessage(message);

    [Fact]
    public void No_number_is_not_completed() => FluentActions.Invoking(() => CreditorReference.Complete(null!)).Should().Throw<ArgumentNullException>().WithParameterName("number");
}

/// <summary>What a QR reference owes as a value object, and its rule.</summary>
public sealed class SwissQrReferenceContract : ValueObjectContract<SwissQrReference, string>
{
    /// <summary>The references of annexes A and B of SIX's guidelines, version 2.4, then one whose check digit is zero, which python-stdnum 2.2 agrees with.</summary>
    protected override IEnumerable<string> AcceptedValues =>
    [
        "000008207791225857421286694", "210000000003139471430009017", "21 00000 00003 13947 14300 09017", "21\u00A000000\u00A000003\u00A013947\u00A014300\u00A009017",
        "000000000000000000000000110",
    ];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues =>
    [
        "", " ", "000000000000000000000000000", "21000000000313947143000901", "2100000000031394714300090170", "210000000003139471430009016", "210000000003139471430009071",
        "21000000000313947143000901A", "RF18539007547034", "21-00000-00003-13947-14300-09017", "210000000003139471430009017\n", "21000000000313947143000901\u0667",
    ];

    /// <summary>The references of the guidelines' annexes, then numbers python-stdnum 2.2 gives the same check digit.</summary>
    [Theory]
    [InlineData("21 00000 00003 13947 14300 0901", "210000000003139471430009017")]
    [InlineData("00000820779122585742128669", "000008207791225857421286694")]
    [InlineData("00000000000000000000000011", "000000000000000000000000110")]
    [InlineData("00000000000000000002026118", "000000000000000000020261183")]
    [InlineData("99999999999999999999999999", "999999999999999999999999992")]
    public void Twenty_six_digits_are_given_their_check_digit(string digits, string reference) => SwissQrReference.Complete(digits).Value.Should().Be(reference);

    [Theory]
    [InlineData("")]
    [InlineData("2026118")]
    [InlineData("2100000000031394714300090")]
    [InlineData("210000000003139471430009017")]
    [InlineData("00000000000000000000000000")]
    [InlineData("2100000000031394714300090A")]
    public void What_is_not_twenty_six_digits_is_not_completed(string digits) =>
        FluentActions.Invoking(() => SwissQrReference.Complete(digits)).Should().Throw<ArgumentException>().WithParameterName(nameof(digits)).WithMessage("*first 26 digits*");

    [Fact]
    public void No_digits_are_not_completed() => FluentActions.Invoking(() => SwissQrReference.Complete(null!)).Should().Throw<ArgumentNullException>().WithParameterName("digits");

    [Fact]
    public void A_reference_with_a_digit_changed_or_two_unequal_neighbors_swapped_is_refused()
    {
        const string Reference = "210000000003139471430009017";

        for (var index = 0; index < Reference.Length; index++)
        {
            for (var digit = '0'; digit <= '9'; digit++)
            {
                SwissQrReference.TryCreate(new StringBuilder(Reference) { [index] = digit }.ToString(), out _).Should().Be(digit == Reference[index]);
            }

            if (index > 0)
            {
                var swapped = new StringBuilder(Reference) { [index] = Reference[index - 1], [index - 1] = Reference[index] }.ToString();
                SwissQrReference.TryCreate(swapped, out _).Should().Be(swapped == Reference);
            }
        }
    }
}

/// <summary>What a payment's purpose owes as a value object, and its rule.</summary>
public sealed class PaymentPurposeContract : ValueObjectContract<PaymentPurpose, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["GDDS", "gdds", "A", "B2B", " SALA "];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", " ", "GOODS", "GD-S", "G\nD", "\u00C9"];
}

/// <summary>What a country owes as a value object, and its rule.</summary>
public sealed class CountryCodeContract : ValueObjectContract<CountryCode, string>
{
    /// <inheritdoc/>
    protected override IEnumerable<string> AcceptedValues => ["CH", "LI", "fr", " DE "];

    /// <inheritdoc/>
    protected override IEnumerable<string> RejectedValues => ["", "C", "CHE", "C1", "\u00C9T", "C\n"];

    [Fact]
    public void The_two_countries_of_a_qr_bills_account_are_named()
    {
        CountryCode.Switzerland.Should().Be((CountryCode)"CH");
        CountryCode.Liechtenstein.Should().Be((CountryCode)"li");
    }
}
