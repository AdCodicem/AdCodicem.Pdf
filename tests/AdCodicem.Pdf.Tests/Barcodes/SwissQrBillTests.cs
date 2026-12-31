using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Diagnostics;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>
/// What a Swiss QR-bill holds, what it is refused for, and how its code is written and read back, by version 2.4 of SIX's guidelines, of 24 February 2026.
/// Every name, address and account is one the guidelines print.
/// </summary>
public sealed class SwissQrBillTests
{
    private static readonly Iban QrIban = (Iban)"CH4431999123000889012";
    private static readonly Iban OtherIban = (Iban)"CH5800791123000889012";
    private static readonly SwissQrReference QrReference = (SwissQrReference)"210000000003139471430009017";
    private static readonly CreditorReference IsoReference = (CreditorReference)"RF18539007547034";
    private static readonly SwissQrParty Muster = new("Max Muster & Söhne", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "123");
    private static readonly SwissQrParty Simon = new("Simon Muster", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "1");

    private static SwissQrBillBuilder Start => SwissQrBill.CreateBuilder().PaidTo(OtherIban, Muster);

    /// <summary>
    /// The examples of annex A, the lines of each separated by a bar. The fourth is left out: its reference, RF720191230100405JSH0438, has not the check digits
    /// the guidelines' own rule gives, 24, as python-stdnum 2.2 and SwissQRBill 4.0.0 find too.
    /// </summary>
    public static TheoryData<string, string> Examples => new()
    {
        {
            "1",
            "SPC|0200|1|CH6431961000004421557|S|Max Muster & Söhne|Musterstrasse|123|8000|Seldwyla|CH||||||||50.00|CHF|S|Simon Muster|Musterstrasse|1|8000|Seldwyla|CH|QRR|000008207791225857421286694|Payment of travel|EPD"
        },
        {
            "2",
            "SPC|0200|1|CH4431999123000889012|S|Max Muster & Söhne|Musterstrasse|123|8000|Seldwyla|CH||||||||1949.75|CHF|S|Simon Muster|Musterstrasse|1|8000|Seldwyla|CH|QRR|210000000003139471430009017|Order from 15.10.2020|EPD|//S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30|eBill/B/simon.muster@example.com"
        },
        {
            "3",
            "SPC|0200|1|CH5204835012345671000|S|Muster Stiftung|P.O. box||3001|Bern|CH|||||||||CHF||||||||NON|||EPD"
        },
        {
            "5",
            "SPC|0200|1|CH5800791123000889012|S|Max Muster & Söhne|Musterstrasse|123|9490|Vaduz|LI||||||||199.95|CHF|S|Sarah Beispiel|Musterstrasse|1|8000|Seldwyla|CH|SCOR|RF18539007547034||EPD"
        },
        {
            "6",
            "SPC|0200|1|CH5800791123000889012|S|Max Muster & Söhne|Musterstrasse|123|8000|Seldwyla|CH||||||||199.95|CHF|S|Sarah Beispiel|Musterstrasse|1|78462|Konstanz|DE|SCOR|RF18539007547034||EPD"
        },
    };

    [Theory]
    [MemberData(nameof(Examples))]
    public void An_example_of_the_guidelines_is_written_as_they_write_it(string example, string lines)
    {
        var sarah = new SwissQrParty("Sarah Beispiel", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "1");
        var bill = example switch
        {
            "1" => SwissQrBill.CreateBuilder()
                .PaidTo((Iban)"CH64 3196 1000 0044 2155 7", Muster).OwedBy(Simon).Amount(50m)
                .Reference((SwissQrReference)"00 00082 07791 22585 74212 86694").Message("Payment of travel").Build(),
            "2" => SwissQrBill.CreateBuilder()
                .PaidTo(QrIban, Muster).OwedBy(Simon).Amount(1949.75m).Reference(QrReference).Message("Order from 15.10.2020")
                .BillingInformation("//S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30").AlternativeScheme("eBill/B/simon.muster@example.com").Build(),
            "3" => SwissQrBill.CreateBuilder()
                .PaidTo((Iban)"CH52 0483 5012 3456 7100 0", new("Muster Stiftung", "3001", "Bern", CountryCode.Switzerland, "P.O. box")).Build(),
            "5" => SwissQrBill.CreateBuilder()
                .PaidTo(OtherIban, new("Max Muster & Söhne", "9490", "Vaduz", CountryCode.Liechtenstein, "Musterstrasse", "123"))
                .OwedBy(sarah).Amount(199.95m).Reference(IsoReference).Build(),
            _ => Start.OwedBy(new("Sarah Beispiel", "78462", "Konstanz", (CountryCode)"DE", "Musterstrasse", "1")).Amount(199.95m).Reference(IsoReference).Build(),
        };

        bill.Payload.Should().Be(lines.Replace('|', '\n'));
        SwissQrBill.FromPayload(bill.Payload).Should().Be(bill);
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void An_example_of_the_guidelines_is_read_back_whichever_way_its_lines_end(string example, string lines)
    {
        foreach (var separator in (string[])["\n", "\r\n"])
        {
            var bill = SwissQrBill.FromPayload(lines.Replace("|", separator, StringComparison.Ordinal));

            bill.Payload.Should().Be(lines.Replace('|', '\n'), example);
            bill.ToBuilder().Build().Should().Be(bill);
        }
    }

    [Fact]
    public void A_bill_says_what_it_was_read_from()
    {
        var bill = SwissQrBill.FromPayload(Lines("2"));

        bill.Account.Should().Be(QrIban);
        bill.Creditor.Should().Be(Muster);
        bill.Debtor.Should().Be(Simon);
        bill.Amount.Should().Be(1949.75m);
        bill.Currency.Should().Be(SwissQrCurrency.Francs);
        (bill.Reference is { } reference && reference is SwissQrReference read && read == QrReference).Should().BeTrue();
        bill.Message.Should().Be("Order from 15.10.2020");
        bill.BillingInformation.Should().Be("//S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30");
        bill.AlternativeSchemes.Should().Equal("eBill/B/simon.muster@example.com");
    }

    [Fact]
    public void Lines_the_guidelines_let_out_may_be_there_and_empty()
    {
        SwissQrBill.FromPayload(Lines("3") + "\n\n\n").Should().Be(SwissQrBill.FromPayload(Lines("3")));
        Start.AlternativeScheme("eBill/B/1").Build().Payload.Should().EndWith("\nEPD\n\neBill/B/1");
        SwissQrBill.FromPayload(Lines("3") + "\n\neBill/B/1").AlternativeSchemes.Should().Equal("eBill/B/1");
    }

    [Theory]
    [InlineData("0.01", "0.01")]
    [InlineData("0.5", "0.50")]
    [InlineData("12.3000", "12.30")]
    [InlineData("1000", "1000.00")]
    [InlineData("999999999.99", "999999999.99")]
    public void An_amount_is_written_the_same_in_every_culture_and_read_back(string amount, string written)
    {
        var bill = Start.Amount(decimal.Parse(amount, CultureInfo.InvariantCulture)).Build();
        var culture = CultureInfo.CurrentCulture;

        foreach (var name in (string[])["fr-FR", "de-CH", "ar-SA", "en-US"])
        {
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                bill.ToBuilder().Build().Payload.Split('\n')[18].Should().Be(written);
                SwissQrBill.FromPayload(bill.Payload).Amount.Should().Be(bill.Amount);
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
            }
        }
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("0.001")]
    [InlineData("0.015")]
    [InlineData("1000000000")]
    [InlineData("79228162514264337593543950335")]
    public void An_amount_out_of_bounds_is_a_fault(string amount) =>
        Faults(Start.Amount(decimal.Parse(amount, CultureInfo.InvariantCulture))).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(
            fault => fault.Field == SwissQrBillField.Amount && fault.Section == "4.2.2");

    [Theory]
    [InlineData("NICHT ZUR ZAHLUNG VERWENDEN")]
    [InlineData("NE PAS UTILISER POUR LE PAIEMENT")]
    [InlineData("NON UTILIZZARE PER IL PAGAMENTO")]
    [InlineData("DO NOT USE FOR PAYMENT")]
    [InlineData("BETG DUVRAR PER IL PAJAMENT")]
    public void A_bill_that_is_not_to_be_paid_has_an_amount_of_zero_and_says_so(string message)
    {
        var bill = Start.Amount(0).Message(message).Build();

        bill.Payload.Split('\n')[18].Should().Be("0.00");
        SwissQrBill.FromPayload(bill.Payload).Should().Be(bill);

        foreach (var other in (SwissQrBillBuilder[])[bill.ToBuilder().Amount(1), bill.ToBuilder().LeaveAmountBlank(), bill.ToBuilder().WithoutMessage(), bill.ToBuilder().Message(message + ".")])
        {
            Faults(other).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(fault => fault.Field == SwissQrBillField.Amount && fault.Section == "4.4");
        }
    }

    [Fact]
    public void A_text_has_as_many_characters_as_its_field_and_no_more()
    {
        foreach (var (field, maximum, give) in Texts())
        {
            Faults(give(new('é', maximum))).Should().BeEmpty($"{field} takes {maximum} characters");
            Faults(give(new('é', maximum + 1))).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(
                fault => fault.Field == field && fault.Message.Contains(FormattableString.Invariant($"{maximum} characters at most, and this one {maximum + 1}.")));
        }
    }

    [Fact]
    public void A_blank_text_is_a_fault()
    {
        foreach (var (field, _, give) in Texts())
        {
            foreach (var blank in (string[])["", " ", "\u00A0"])
            {
                Faults(give(blank)).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(fault => fault.Field == field && fault.Message.EndsWith("is blank."));
            }
        }
    }

    [Theory]
    [InlineData("\n", "U+000A:")]
    [InlineData("\r", "U+000D:")]
    [InlineData("\u007F", "U+007F:")]
    [InlineData("\u009F", "U+009F:")]
    [InlineData("\u0180", "\"\u0180\" (U+0180)")]
    [InlineData("\u0217", "\"\u0217\" (U+0217)")]
    [InlineData("\u021C", "\"\u021C\" (U+021C)")]
    [InlineData("\u2019", "\"\u2019\" (U+2019)")]
    [InlineData("\u2028", "U+2028:")]
    [InlineData("\u202E", "U+202E:")]
    [InlineData("\u0301", "U+0301:")]
    [InlineData("\uE000", "U+E000:")]
    [InlineData("\uD83D\uDE00", "\"\uD83D\uDE00\" (U+1F600)")]
    public void A_character_the_guidelines_do_not_allow_is_a_fault_that_names_it(string character, string name)
    {
        foreach (var (field, _, give) in Texts())
        {
            Faults(give("a" + character)).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(
                fault => fault.Field == field && fault.Section == "4.1.1" && fault.Message.Contains($"a QR-bill may not hold, {name}"));
        }
    }

    [Fact]
    public void A_lone_surrogate_is_a_fault() =>
        Faults(Start.Message("a\uD83D")).Should().ContainSingle().Which.Message.Should().Contain("U+D83D:");

    [Fact]
    public void Every_character_the_guidelines_allow_is_taken_and_no_other()
    {
        for (var code = 1; code <= char.MaxValue; code++)
        {
            var allowed = code is (>= 0x20 and <= 0x7E) or (>= 0xA0 and <= 0x17F) or (>= 0x218 and <= 0x21B) or 0x20AC;
            (SwissQrGuidelines.FindForbidden([(char)code]) < 0).Should().Be(allowed);
        }
    }

    [Theory]
    [InlineData("29999", false)]
    [InlineData("30000", true)]
    [InlineData("31999", true)]
    [InlineData("32000", false)]
    public void A_qr_iban_goes_with_a_qr_reference_in_francs_and_another_iban_with_any_other(string bank, bool isQrIban)
    {
        foreach (var country in (string[])["CH", "LI"])
        {
            var iban = $"{country}00{bank}123000889012";
            var builder = SwissQrBill.CreateBuilder().PaidTo((Iban)$"{country}{PaymentCharacters.CheckDigits(iban):00}{iban[4..]}", Muster);

            Fields(builder.Reference(QrReference)).Should().Equal(isQrIban ? [] : [SwissQrBillField.Reference]);
            Fields(builder.InEuros()).Should().Equal(isQrIban ? SwissQrBillField.Currency : SwissQrBillField.Reference);
            Fields(builder.Reference(IsoReference)).Should().Equal(isQrIban ? [SwissQrBillField.Currency, SwissQrBillField.Reference] : []);
            Fields(builder.WithoutReference()).Should().Equal(isQrIban ? [SwissQrBillField.Currency, SwissQrBillField.Reference] : []);
            Fields(builder.InFrancs()).Should().Equal(isQrIban ? [SwissQrBillField.Reference] : []);
            Fields(builder.Reference(IsoReference)).Should().Equal(isQrIban ? [SwissQrBillField.Reference] : []);
        }
    }

    [Fact]
    public void A_qr_iban_in_euros_breaks_the_section_that_pays_it_in_francs_alone() =>
        Faults(Start.PaidTo(QrIban, Muster).Reference(QrReference).InEuros()).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(
            fault => fault.Field == SwissQrBillField.Currency && fault.Section == "2.10");

    [Fact]
    public void An_account_of_another_country_is_a_fault() =>
        Faults(SwissQrBill.CreateBuilder().PaidTo((Iban)"DE71110220330123456789", Muster).Reference(QrReference).InEuros())
            .Should().ContainSingle().Which.Field.Should().Be(SwissQrBillField.Account);

    [Fact]
    public void A_postal_code_is_written_without_its_country()
    {
        Fields(Start.PaidTo(OtherIban, Party(postalCode: "CH-8000")).OwedBy(Party(postalCode: "ch-8000"))).Should().Equal(SwissQrBillField.CreditorPostalCode, SwissQrBillField.DebtorPostalCode);
        Fields(Start.PaidTo(OtherIban, Party(postalCode: "CH8000"))).Should().BeEmpty();
    }

    [Fact]
    public void The_message_and_the_billing_information_share_140_characters()
    {
        Start.Message(new('m', 100)).BillingInformation("//S1" + new string('b', 36)).Build().Message.Should().HaveLength(100);

        Faults(Start.Message(new('m', 101)).BillingInformation("//S1" + new string('b', 36))).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(
            fault => fault.Field == SwissQrBillField.Message && fault.Message.EndsWith("and these have 141.") && fault.Section == "4.3.3");
        Fields(Start.Message(new('m', 141)).BillingInformation("//S1" + new string('b', 137))).Should().Equal(SwissQrBillField.Message, SwissQrBillField.BillingInformation);
    }

    [Theory]
    [InlineData("//S1", true)]
    [InlineData("//S", false)]
    [InlineData("/S1/", false)]
    [InlineData("S1//", false)]
    public void Billing_information_names_its_syntax(string text, bool isTaken) =>
        Fields(Start.BillingInformation(text)).Should().Equal(isTaken ? [] : [SwissQrBillField.BillingInformation]);

    [Fact]
    public void A_bill_has_two_alternative_schemes_at_most()
    {
        var builder = Start.AlternativeScheme("eBill/B/1").AlternativeScheme("Name AV2: UV;XY");
        var bill = builder.Build();

        bill.AlternativeSchemes.Should().Equal("eBill/B/1", "Name AV2: UV;XY");
        SwissQrBill.FromPayload(bill.Payload).Should().Be(bill);

        Faults(builder.AlternativeScheme("c")).Should().ContainSingle().Which.Message.Should().Be("A bill has two alternative schemes at most, and this one 3.");
        bill.AlternativeSchemes.Should().HaveCount(2, "what is built is no longer the builder's");
        builder.WithoutAlternativeSchemes().Build().AlternativeSchemes.Should().BeEmpty();
    }

    [Fact]
    public void Every_fault_is_given_at_once_in_the_order_of_the_code()
    {
        var builder = SwissQrBill.CreateBuilder()
            .AlternativeScheme("")
            .BillingInformation("S1")
            .Message("\t")
            .PaidTo(QrIban, new("", "CH-1", "", CountryCode.Switzerland, "", ""))
            .OwedBy(new("", "CH-1", "", CountryCode.Switzerland, "", ""))
            .InEuros()
            .Amount(-1);

        Fields(builder).Should().Equal(
            SwissQrBillField.CreditorName, SwissQrBillField.CreditorStreet, SwissQrBillField.CreditorBuildingNumber, SwissQrBillField.CreditorPostalCode, SwissQrBillField.CreditorTown,
            SwissQrBillField.Amount, SwissQrBillField.Currency,
            SwissQrBillField.DebtorName, SwissQrBillField.DebtorStreet, SwissQrBillField.DebtorBuildingNumber, SwissQrBillField.DebtorPostalCode, SwissQrBillField.DebtorTown,
            SwissQrBillField.Reference, SwissQrBillField.Message, SwissQrBillField.BillingInformation, SwissQrBillField.AlternativeSchemes);

        var exception = FluentActions.Invoking(builder.Build).Should().Throw<SwissQrBillException>().Which;
        exception.Should().BeAssignableTo<PdfException>();
        exception.Faults.Items.Should().Equal(Faults(builder));
        exception.Message.Should().StartWith("The Swiss QR-bill has faults. CreditorName: The name is blank. CreditorStreet: The street is blank.");
    }

    [Fact]
    public void A_bill_that_does_not_say_who_is_paid_is_a_fault_among_the_others() =>
        Fields(SwissQrBill.CreateBuilder().Amount(-1)).Should().Equal(SwissQrBillField.Creditor, SwissQrBillField.Amount);

    [Fact]
    public void A_bill_takes_997_bytes_and_no_more()
    {
        // Letters of two bytes each bring the bill near the bound, and an alternative scheme in ASCII to it.
        var full = Party(new('é', 70), new('é', 70), new('é', 16), new('é', 16), new('é', 35));
        var builder = Start.PaidTo(OtherIban, full).OwedBy(full).Message(new('é', 36)).AlternativeScheme(new('x', 19));
        var room = SwissQrGuidelines.MaximumPayloadLength - Encoding.UTF8.GetByteCount(builder.Build().Payload);

        room.Should().BeInRange(0, 80);
        var bill = builder.WithoutAlternativeSchemes().AlternativeScheme(new('x', 19 + room)).Build();
        Encoding.UTF8.GetByteCount(bill.Payload).Should().Be(997);
        SwissQrBill.FromPayload(bill.Payload).Should().Be(bill);

        Faults(builder.WithoutAlternativeSchemes().AlternativeScheme(new('x', 20 + room))).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(
            fault => fault.Field == SwissQrBillField.Payload && fault.Message.StartsWith("The bill takes 998 bytes"));
    }

    [Fact]
    public void What_a_builder_was_given_is_undone_by_a_verb_and_kept_by_a_bill_already_built()
    {
        var builder = Start.OwedBy(Simon).InEuros().Amount(5).Reference(IsoReference).Message("m").BillingInformation("//S1").AlternativeScheme("a");
        var full = builder.Build();

        full.ToBuilder().Build().Should().Be(full);
        full.GetHashCode().Should().Be(full.ToBuilder().Build().GetHashCode());
        full.ToBuilder().Amount(6).Build().Should().NotBe(full);
        Start.Build().Equals(null).Should().BeFalse();

        builder.LeaveDebtorBlank().InFrancs().LeaveAmountBlank().WithoutReference().WithoutMessage().WithoutBillingInformation().WithoutAlternativeSchemes().Build().Should().Be(Start.Build());
        full.Currency.Should().Be(SwissQrCurrency.Euros);
    }

    [Fact]
    public void What_is_no_value_is_refused_by_the_call_that_gives_it()
    {
#pragma warning disable VO0010 // What a caller reaches through an array or a field never set, and the builder refuses.
        FluentActions.Invoking(() => Start.PaidTo(default, Muster)).Should().Throw<ArgumentException>().WithParameterName("account");
        FluentActions.Invoking(() => Start.Reference(default(SwissQrReference))).Should().Throw<ArgumentException>().WithParameterName("reference");
        FluentActions.Invoking(() => Start.Reference(default(CreditorReference))).Should().Throw<ArgumentException>().WithParameterName("reference");
        FluentActions.Invoking(() => new SwissQrParty("a", "b", "c", default)).Should().Throw<ArgumentException>().WithParameterName("country");
#pragma warning restore VO0010
        FluentActions.Invoking(() => Start.Reference(default(SwissQrBillReference))).Should().Throw<ArgumentException>().WithParameterName("reference");
        FluentActions.Invoking(() => Start.PaidTo(OtherIban, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Start.OwedBy(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Start.Message(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Start.BillingInformation(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Start.AlternativeScheme(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new SwissQrParty(null!, "b", "c", CountryCode.Switzerland)).Should().Throw<ArgumentNullException>().WithParameterName("name");
        FluentActions.Invoking(() => new SwissQrParty("a", null!, "c", CountryCode.Switzerland)).Should().Throw<ArgumentNullException>().WithParameterName("postalCode");
        FluentActions.Invoking(() => new SwissQrParty("a", "b", null!, CountryCode.Switzerland)).Should().Throw<ArgumentNullException>().WithParameterName("town");
        FluentActions.Invoking(() => SwissQrBill.FromPayload(null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => SwissQrBill.CheckPayload(null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
    }

    [Theory]
    [InlineData(1, "BCD", SwissQrBillField.Payload, "*its first line is not SPC.")]
    [InlineData(1, "\uFEFFSPC", SwissQrBillField.Payload, "*its first line is not SPC.")]
    [InlineData(2, "0100", SwissQrBillField.Payload, "*another version than 0200*")]
    [InlineData(3, "2", SwissQrBillField.Payload, "*another coding than 1*")]
    [InlineData(4, "", SwissQrBillField.Account, "*")]
    [InlineData(4, "CH44 3199 9123 0008 8901 2", SwissQrBillField.Account, "The account is written without spaces.")]
    [InlineData(4, "CH4531999123000889012", SwissQrBillField.Account, "The check digits of the IBAN*")]
    [InlineData(4, "DE71110220330123456789", SwissQrBillField.Account, "*starts with CH or LI.")]
    [InlineData(5, "K", SwissQrBillField.Creditor, "The address is a combined one, K, which the guidelines withdrew*")]
    [InlineData(5, "", SwissQrBillField.Creditor, "The type of the address is not S*")]
    [InlineData(6, "", SwissQrBillField.CreditorName, "The name is blank.")]
    [InlineData(9, "", SwissQrBillField.CreditorPostalCode, "The postal code is blank.")]
    [InlineData(10, "", SwissQrBillField.CreditorTown, "The town is blank.")]
    [InlineData(11, "", SwissQrBillField.CreditorCountry, "The country is not two letters*")]
    [InlineData(11, "C H", SwissQrBillField.CreditorCountry, "The country is not two letters*")]
    [InlineData(12, "S", SwissQrBillField.UltimateCreditor, "*12 to 18*")]
    [InlineData(18, "CH", SwissQrBillField.UltimateCreditor, "*12 to 18*")]
    [InlineData(20, "", SwissQrBillField.Currency, "*neither CHF nor EUR.")]
    [InlineData(20, "USD", SwissQrBillField.Currency, "*neither CHF nor EUR.")]
    [InlineData(20, "EUR", SwissQrBillField.Currency, "*paid in francs alone*")]
    [InlineData(21, "K", SwissQrBillField.Debtor, "The address is a combined one*")]
    [InlineData(21, "", SwissQrBillField.Debtor, "The type of the address is not S*")]
    [InlineData(27, "", SwissQrBillField.DebtorCountry, "The country is not two letters*")]
    [InlineData(28, "", SwissQrBillField.Reference, "*none of QRR, SCOR and NON.")]
    [InlineData(28, "NON", SwissQrBillField.Reference, "*NON, which says that there is none*")]
    [InlineData(28, "SCOR", SwissQrBillField.Reference, "*at most 25 characters*")]
    [InlineData(29, "210000000003139471430009016", SwissQrBillField.Reference, "The check digit of the QR reference*")]
    [InlineData(29, "21 00000 00003 13947 14300 09017", SwissQrBillField.Reference, "The reference is written without spaces.")]
    [InlineData(29, "", SwissQrBillField.Reference, "*")]
    [InlineData(30, " ", SwissQrBillField.Message, "The message is blank.")]
    [InlineData(31, "", SwissQrBillField.Payload, "Line 31 is not EPD*")]
    public void A_line_that_is_not_as_it_should_be_is_the_one_fault_of_its_field(int line, string text, SwissQrBillField field, string message)
    {
        var fault = ReadFaults(With(line, text)).Should().ContainSingle().Which;

        fault.Field.Should().Be(field);
        fault.Message.Should().Match(message);
    }

    [Fact]
    public void A_code_whose_additional_lines_alone_are_faulty_gives_the_bill_without_them_and_their_faults()
    {
        const string Billing = "//S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30";
        const string Scheme = "eBill/B/simon.muster@example.com";
        var bill = SwissQrBill.FromPayload(Lines("2"));
        var bare = bill.ToBuilder().WithoutBillingInformation().WithoutAlternativeSchemes().Build();

        Read(With(32, "KdNr 4711"), [Scheme], null, (SwissQrBillField.BillingInformation, "*starts with //*"));
        Read(With(33, new('a', 101)), [], Billing, (SwissQrBillField.AlternativeSchemes, "*100 characters at most, and this one 101."));
        Read(With(33, "it\u2019s"), [], Billing, (SwissQrBillField.AlternativeSchemes, "*U+2019*"));
        Read(With(33, " "), [], Billing, (SwissQrBillField.AlternativeSchemes, "The alternative scheme is blank."));

        // Of two schemes the one that is right stays, whichever it is.
        Read(With(33, " ") + "\nXY;1", ["XY;1"], Billing, (SwissQrBillField.AlternativeSchemes, "*is blank."));
        Read(Lines("2") + "\n ", [Scheme], Billing, (SwissQrBillField.AlternativeSchemes, "*is blank."));

        // A third is left out, right or wrong, and so is any line after it.
        foreach (var more in (string[])["\nb\nc", "\nb\n\u2019", "\nb\n"])
        {
            Read(Lines("2") + more + "\n", [Scheme, "b"], Billing, (SwissQrBillField.AlternativeSchemes, "The code of a QR-bill has 34 lines at most, the last two its alternative schemes, and this text 35."));
        }

        // Every one of them at once, in the order of the code.
        Read(
            With(32, "\u2019") + "\n \nc", [Scheme], null,
            (SwissQrBillField.BillingInformation, "*U+2019*"), (SwissQrBillField.BillingInformation, "*starts with //*"),
            (SwissQrBillField.AlternativeSchemes, "*is blank."), (SwissQrBillField.AlternativeSchemes, "*this text 35."));

        void Read(string text, string[] schemes, string? billing, params (SwissQrBillField Field, string Message)[] faults)
        {
            var read = SwissQrBill.CheckPayload(text).Value.Should().BeOfType<SwissQrBillWithFaults>(text).Subject;
            var expected = billing is null ? bare.ToBuilder() : bare.ToBuilder().BillingInformation(billing);

            read.Bill.Should().Be(schemes.Aggregate(expected, (builder, scheme) => builder.AlternativeScheme(scheme)).Build());
            read.Faults.Items.Select(fault => fault.Field).Should().Equal(faults.Select(fault => fault.Field));

            foreach (var (fault, (_, message)) in read.Faults.Items.Zip(faults))
            {
                fault.Message.Should().Match(message);
            }

            FluentActions.Invoking(() => SwissQrBill.FromPayload(text)).Should().Throw<SwissQrBillException>().Which.Faults.Items.Should().Equal(read.Faults.Items);
        }
    }

    [Fact]
    public void A_message_too_long_with_the_billing_information_stays_without_it()
    {
        var read = SwissQrBill.CheckPayload(With(30, new('m', 100))).Value.Should().BeOfType<SwissQrBillWithFaults>().Subject;

        (read.Bill.Message, read.Bill.BillingInformation).Should().Be((new string('m', 100), null));
        read.Faults.Items.Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(
            fault => fault.Field == SwissQrBillField.Message && fault.Message.EndsWith("140 characters at most together, and these have 150."));

        // Too long by itself, it is a fault of its own, and there is no bill.
        ReadFaults(With(30, new('m', 141))).Should().ContainSingle().Which.Field.Should().Be(SwissQrBillField.Message);
    }

    [Fact]
    public void A_fault_in_any_other_line_leaves_no_bill_whatever_is_wrong_with_the_additional_ones()
    {
        foreach (var (line, text, field) in ((int, string, SwissQrBillField)[])
        [
            (4, "CH", SwissQrBillField.Account), (6, "", SwissQrBillField.CreditorName), (12, "S", SwissQrBillField.UltimateCreditor), (19, "x", SwissQrBillField.Amount),
            (20, "USD", SwissQrBillField.Currency), (22, "", SwissQrBillField.DebtorName), (29, "", SwissQrBillField.Reference), (30, " ", SwissQrBillField.Message),
        ])
        {
            var lines = With(line, text).Split('\n');
            (lines[31], lines[32]) = ("S1", " ");

            ReadFaults(string.Join('\n', lines)).Select(fault => fault.Field).Should().Equal(field, SwissQrBillField.BillingInformation, SwissQrBillField.AlternativeSchemes);
        }
    }

    [Fact]
    public void A_bill_too_large_for_its_code_without_its_faulty_lines_is_none()
    {
        // 997 characters at most, and more bytes: no code holds it.
        var full = Party(new('é', 70), new('é', 70), new('é', 16), new('é', 16), new('é', 35));
        var lines = Start.PaidTo(OtherIban, full).OwedBy(full).Build().Payload.Split('\n');
        lines[29] = new('é', 100);

        ReadFaults(string.Join('\n', lines) + "\nS1").Select(fault => fault.Field).Should().Equal(SwissQrBillField.Payload, SwissQrBillField.BillingInformation);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData(".00")]
    [InlineData("1.0")]
    [InlineData("1.000")]
    [InlineData("01.00")]
    [InlineData("00.50")]
    [InlineData("1,00")]
    [InlineData("1'949.75")]
    [InlineData("1 949.75")]
    [InlineData("-1.00")]
    [InlineData("+1.00")]
    [InlineData(" 1.00")]
    [InlineData("1.00 ")]
    [InlineData("1e9")]
    [InlineData("1.0\u0661")]
    [InlineData("1.\u06610")]
    [InlineData("\u0661.00")]
    [InlineData("1000000000.00")]
    public void An_amount_not_written_as_the_guidelines_ask_is_a_fault(string amount) =>
        ReadFaults(With(19, amount)).Should().ContainSingle().Which.Should().Match<SwissQrBillFault>(fault => fault.Field == SwissQrBillField.Amount && fault.Section == "4.2.2");

    [Fact]
    public void An_amount_of_zero_is_read_only_where_the_bill_is_not_to_be_paid() =>
        ReadFaults(With(19, "0.00")).Should().ContainSingle().Which.Section.Should().Be("4.4");

    [Fact]
    public void A_reference_is_read_whatever_the_case_of_its_letters() =>
        SwissQrBill.FromPayload(Lines("5").Replace("RF18", "rf18", StringComparison.Ordinal)).Should().Be(SwissQrBill.FromPayload(Lines("5")));

    [Fact]
    public void The_reference_of_the_guidelines_fourth_example_has_wrong_check_digits()
    {
        ReadFaults(Lines("5").Replace("RF18539007547034", "RF720191230100405JSH0438", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Message.Should().StartWith("The check digits of the creditor reference");
        SwissQrBill.FromPayload(Lines("5").Replace("RF18539007547034", "RF240191230100405JSH0438", StringComparison.Ordinal)).Reference.Should().NotBeNull();
    }

    [Fact]
    public void Every_fault_of_a_code_is_given_at_once()
    {
        var lines = Lines("2").Split('\n');
        (lines[3], lines[4], lines[18], lines[19], lines[26], lines[27], lines[29]) = ("CH", "K", "x", "x", "x", "x", "\t");

        ReadFaults(string.Join('\n', lines)).Select(fault => fault.Field).Should().Equal(
            SwissQrBillField.Account, SwissQrBillField.Creditor, SwissQrBillField.Amount, SwissQrBillField.Currency, SwissQrBillField.DebtorCountry, SwissQrBillField.Reference,
            SwissQrBillField.Message);
        FluentActions.Invoking(() => SwissQrBill.FromPayload("SPC")).Should().Throw<SwissQrBillException>().WithMessage("*31 to 34 lines, and this text 1.");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r")]
    [InlineData("\r\n")]
    public void The_line_end_a_scanner_adds_is_left_out(string suffix)
    {
        // The second has the most lines a code has: one more would be too many.
        foreach (var text in new[] { Lines("3"), Lines("2") + "\nXY;1" })
        {
            var bill = SwissQrBill.FromPayload(text);
            SwissQrBill.FromPayload(text + suffix).Should().Be(bill);
            SwissQrBill.FromPayload(text.Replace("\n", "\r\n", StringComparison.Ordinal) + suffix).Should().Be(bill);
        }
    }

    [Fact]
    public void What_is_wrong_is_given_whatever_else_is_wrong_with_it()
    {
        // A QR-IBAN in euros, under a reference that cannot be read.
        var lines = Lines("2").Split('\n');
        (lines[3], lines[19], lines[27], lines[28]) = (QrIban.Value, "EUR", "QRR", "210000000003139471430009018");

        ReadFaults(string.Join('\n', lines)).Select(fault => fault.Field).Should().Equal(SwissQrBillField.Currency, SwissQrBillField.Reference);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(40)]
    [InlineData(500)]
    public void An_amount_of_more_digits_than_a_code_has_is_refused_as_it_is_written(int digits) =>
        ReadFaults(With(19, new string('9', digits) + ".00")).Should().ContainSingle().Which.Message.Should().StartWith("The amount is not written as it is in a code");

    [Fact]
    public void A_creditor_reference_is_read_without_spaces() =>
        SwissQrBill.CheckPayload(Lines("5").Replace("RF18539007547034", "RF18 5390 0754 7034", StringComparison.Ordinal)).Value.Should().BeOfType<SwissQrBillFaults>()
            .Which.Items.Should().ContainSingle().Which.Message.Should().Be("The reference is written without spaces.");

    [Fact]
    public void An_account_abroad_is_no_qr_iban_whatever_its_digits() =>
        Fields(Start.PaidTo((Iban)"DE62300000000000000000", Party()).InEuros()).Should().Equal(SwissQrBillField.Account);

    [Fact]
    public void A_text_too_long_by_itself_is_one_fault_whatever_it_shares_its_length_with()
    {
        Fields(Start.Message(new('a', 141)).BillingInformation("//S1")).Should().Equal(SwissQrBillField.Message);
        Fields(Start.Message("a").BillingInformation("//S1" + new string('a', 137))).Should().Equal(SwissQrBillField.BillingInformation);
    }

    [Theory]
    [InlineData("\u4E2D", "\"\u4E2D\" (U+4E2D)")]
    [InlineData("\u2003", "U+2003")]
    [InlineData("\u2029", "U+2029")]
    [InlineData("\u0378", "U+0378")]
    [InlineData("\u20DD", "U+20DD")]
    public void A_character_a_code_may_not_hold_is_shown_where_it_can_be_and_named_by_its_code(string character, string shown) =>
        Faults(Start.PaidTo(OtherIban, Party(name: character + "a"))).Should().ContainSingle()
            .Which.Message.Should().StartWith($"The name has a character a QR-bill may not hold, {shown}: ");

    [Fact]
    public void A_text_that_prints_as_nothing_is_blank() =>
        Fields(Start.PaidTo(OtherIban, Party(name: "\u00AD \u00AD"))).Should().Equal(SwissQrBillField.CreditorName);

    [Theory]
    [InlineData("D-78462")]
    [InlineData("FL-9490")]
    [InlineData("LV-1010")]
    public void A_postal_code_with_the_letters_of_a_country_is_refused(string code) =>
        Fields(Start.PaidTo(OtherIban, Party(postalCode: code))).Should().Equal(SwissQrBillField.CreditorPostalCode);

    [Theory]
    [InlineData("KY1-1001")]
    [InlineData("00-950")]
    [InlineData("SW1A 1AA")]
    [InlineData("-1")]
    public void A_postal_code_with_letters_or_a_hyphen_of_its_own_is_taken(string code) =>
        Start.PaidTo(OtherIban, Party(postalCode: code)).Build().Creditor.PostalCode.Should().Be(code);

    [Fact]
    public void A_reference_is_shown_as_the_one_it_is()
    {
        ((SwissQrBillReference)(SwissQrReference)"210000000003139471430009017").ToString().Should().Be("210000000003139471430009017");
        ((SwissQrBillReference)(CreditorReference)"RF18 5390 0754 7034").ToString().Should().Be("RF18539007547034");
        default(SwissQrBillReference).ToString().Should().BeEmpty();
    }

    [Fact]
    public void A_text_with_other_lines_than_those_of_a_code_is_refused()
    {
        var text = Lines("2");

        ReadFaults(Lines("3")[..^4]).Should().ContainSingle().Which.Message.Should().EndWith("31 to 34 lines, and this text 29.");
        ReadFaults(text.Replace("\n", "\r", StringComparison.Ordinal)).Should().ContainSingle().Which.Field.Should().Be(SwissQrBillField.Payload);
        ReadFaults("").Should().ContainSingle().Which.Field.Should().Be(SwissQrBillField.Payload);

        // One line in the middle that ends otherwise than the rest, both ways.
        var place = text.IndexOf("\nCHF\n", StringComparison.Ordinal);
        ReadFaults(text.Insert(place, "\r")).Should().ContainSingle().Which.Section.Should().Be("4.1.4");
        ReadFaults(text.Replace("\n", "\r\n", StringComparison.Ordinal).Replace("\r\nCHF", "\nCHF", StringComparison.Ordinal)).Should().ContainSingle().Which.Section.Should().Be("4.1.4");
        ReadFaults(text.Replace("\nCHF\n", "\nCHF\r", StringComparison.Ordinal) + "\n").Should().ContainSingle().Which.Section.Should().Be("4.1.4");
    }

    [Fact]
    public void A_text_longer_than_a_code_holds_is_refused_before_it_is_read()
    {
        ReadFaults(new('x', 997)).Should().ContainSingle().Which.Message.Should().Contain("its first line is not SPC");
        ReadFaults(new('x', 998)).Should().ContainSingle().Which.Message.Should().Be("The code of a QR-bill has 997 characters at most, and this text 998.");

        var huge = new string('\n', 10_000_000);
        var before = GC.GetAllocatedBytesForCurrentThread();
        SwissQrBill.CheckPayload(huge);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100_000);
    }

    [Fact]
    public void A_bill_reads_back_to_itself()
    {
        var letters = Gen.Elements("aZ09 .,;:'/-éÜßŽžȘșȚț€ÿŁ&@".ToCharArray());

        Gen<string> Text(int maximum) =>
            from length in Gen.Choose(1, maximum)
            from characters in letters.ArrayOf(length)
            let text = new string(characters)
            select string.IsNullOrWhiteSpace(text) ? "x" : text;
        Gen<string?> Maybe(Gen<string> text) => Gen.OneOf(text.Select(value => (string?)value), Gen.Constant((string?)null));

        var party =
            from name in Text(70)
            from street in Maybe(Text(70))
            from number in Maybe(Text(16))
            from postalCode in Text(16).Select(code => code.Replace('-', '/'))
            from town in Text(35)
            from country in Gen.Elements("CH", "LI", "DE", "FR")
            select new SwissQrParty(name, postalCode, town, (CountryCode)country, street, number);
        var bills =
            from creditor in party
            from debtor in Gen.OneOf(party.Select(value => (SwissQrParty?)value), Gen.Constant((SwissQrParty?)null))
            from cents in Gen.Choose(0, int.MaxValue)
            from kind in Gen.Choose(0, 3)
            from message in Maybe(Text(70))
            from billing in Maybe(Text(66))
            from schemes in Text(100).ArrayOf().Select(texts => texts.Take(2).ToArray())
            select Bill(creditor, debtor, cents, kind, message, billing, schemes);

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(1000).WithReplay(0x5EED_1405UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true),
            Prop.ForAll(bills.ToArbitrary(), builder => builder.Check() switch
            {
                SwissQrBill bill => SwissQrBill.FromPayload(bill.Payload).Equals(bill)
                    && SwissQrBill.FromPayload(bill.Payload.Replace("\n", "\r\n", StringComparison.Ordinal)).Equals(bill),
                SwissQrBillFaults faults => faults.Items is [{ Field: SwissQrBillField.Payload }],
                SwissQrBillWithFaults or null => false,
            }));

        static SwissQrBillBuilder Bill(SwissQrParty creditor, SwissQrParty? debtor, int cents, int kind, string? message, string? billing, string[] schemes)
        {
            var builder = SwissQrBill.CreateBuilder().PaidTo(kind == 0 ? QrIban : OtherIban, creditor);
            _ = kind switch { 0 => builder.Reference(QrReference), 1 => builder.Reference(IsoReference).InEuros(), 2 => builder.InEuros(), _ => builder };
            _ = debtor is null ? builder : builder.OwedBy(debtor);
            _ = cents == 0 ? builder : builder.Amount(cents / 100m);
            _ = message is null ? builder : builder.Message(message);
            _ = billing is null ? builder : builder.BillingInformation("//S1" + billing);
            return schemes.Aggregate(builder, (current, scheme) => current.AlternativeScheme(scheme));
        }
    }

    [Fact]
    public void A_damaged_code_gives_a_bill_or_faults_and_never_an_exception()
    {
        var sources = Examples.Select(row => row.Data.Item2.Replace('|', '\n')).ToArray();
        const string Characters = "\n\r \0A0.K/\uD800\uFFFF\u0661";

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(2000).WithReplay(0x5EED_1405UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true),
            Prop.ForAll(Gen.Choose(0, int.MaxValue).ToArbitrary(), seed =>
            {
                var random = new Random(seed);
                var text = new StringBuilder(sources[random.Next(sources.Length)]);

                for (var changes = random.Next(1, 5); changes > 0; changes--)
                {
                    var place = random.Next(text.Length);
                    _ = random.Next(3) switch
                    {
                        0 => text.Remove(place, Math.Min(random.Next(1, 30), text.Length - place)).Append(text.Length == 0 ? "S" : ""),
                        1 => text.Insert(place, Characters[random.Next(Characters.Length)]),
                        _ => text.Replace(text[place], Characters[random.Next(Characters.Length)], place, 1),
                    };
                }

                return SwissQrBill.CheckPayload(text.ToString()) switch
                {
                    SwissQrBill bill => SwissQrBill.FromPayload(bill.Payload).Equals(bill),
                    SwissQrBillFaults faults => faults.Items.Count > 0,
                    SwissQrBillWithFaults read => SwissQrBill.FromPayload(read.Bill.Payload).Equals(read.Bill)
                        && read.Faults.Items is [_, ..] items && items.All(fault => fault.Field >= SwissQrBillField.Message),
                    null => false,
                };
            }));
    }

    private static (SwissQrBillField Field, int Maximum, Func<string, SwissQrBillBuilder> Give)[] Texts() =>
    [
        (SwissQrBillField.CreditorName, 70, text => Start.PaidTo(OtherIban, Party(name: text))),
        (SwissQrBillField.CreditorStreet, 70, text => Start.PaidTo(OtherIban, Party(street: text))),
        (SwissQrBillField.CreditorBuildingNumber, 16, text => Start.PaidTo(OtherIban, Party(number: text))),
        (SwissQrBillField.CreditorPostalCode, 16, text => Start.PaidTo(OtherIban, Party(postalCode: text))),
        (SwissQrBillField.CreditorTown, 35, text => Start.PaidTo(OtherIban, Party(town: text))),
        (SwissQrBillField.DebtorName, 70, text => Start.OwedBy(Party(name: text))),
        (SwissQrBillField.DebtorStreet, 70, text => Start.OwedBy(Party(street: text))),
        (SwissQrBillField.DebtorBuildingNumber, 16, text => Start.OwedBy(Party(number: text))),
        (SwissQrBillField.DebtorPostalCode, 16, text => Start.OwedBy(Party(postalCode: text))),
        (SwissQrBillField.DebtorTown, 35, text => Start.OwedBy(Party(town: text))),
        (SwissQrBillField.Message, 140, text => Start.Message(text)),
        (SwissQrBillField.AlternativeSchemes, 100, text => Start.AlternativeScheme(text)),
    ];

    private static SwissQrParty Party(string name = "a", string? street = "b", string? number = "1", string postalCode = "1", string town = "c") =>
        new(name, postalCode, town, CountryCode.Switzerland, street, number);

    private static string Lines(string example) => Examples.Single(row => row.Data.Item1 == example).Data.Item2.Replace('|', '\n');

    /// <summary>The second example, which has every line but the last, one of them changed, counted from 1.</summary>
    private static string With(int line, string text)
    {
        var lines = Lines("2").Split('\n');
        lines[line - 1] = text;
        return string.Join('\n', lines);
    }

    private static IReadOnlyList<SwissQrBillFault> Faults(SwissQrBillBuilder builder) => Faults(builder.Check());

    private static IReadOnlyList<SwissQrBillFault> ReadFaults(string text) => Faults(SwissQrBill.CheckPayload(text));

    private static IEnumerable<SwissQrBillField> Fields(SwissQrBillBuilder builder) => Faults(builder).Select(fault => fault.Field);

    private static IReadOnlyList<SwissQrBillFault> Faults(SwissQrBillCheck check) => check switch
    {
        SwissQrBill => [],
        SwissQrBillFaults faults => faults.Items,
        SwissQrBillWithFaults or null => throw new InvalidOperationException("The check gives a bill or its faults."),
    };
}
