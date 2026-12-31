using System.Globalization;
using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The texts of the Swiss QR codes we write and those we refuse, read and checked by SwissQRBill, which is not ours.</summary>
/// <remarks>Every name, address and account is one SIX's guidelines print.</remarks>
[Collection(SwissQrBillRefereeCollection.Name)]
public class SwissQrBillRefereeTests(SwissQrBillRefereeContainer container, RefereeOutput output)
{
    private static readonly Iban QrIban = (Iban)"CH4431999123000889012";
    private static readonly Iban OtherIban = (Iban)"CH5800791123000889012";

    private static readonly SwissQrParty[] Parties =
    [
        new("Max Muster & Söhne", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "123"),
        new("Muster Stiftung", "3001", "Bern", CountryCode.Switzerland, "P.O. box"),
        new("Max Muster & Söhne", "9490", "Vaduz", CountryCode.Liechtenstein),
        new("Sarah Beispiel", "78462", "Konstanz", (CountryCode)"DE", buildingNumber: "1"),
        new(new('é', 70), new('9', 16), new('ß', 35), CountryCode.Switzerland, new('ü', 70), new('a', 16)),
    ];

    [Fact]
    public async Task Every_bill_we_write_is_valid_and_reads_back_to_the_same_data()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var bills = Bills().ToArray();

        var readings = await new SwissQrBillReferee(container, output).ReadAsync("swiss-qr-bills.txt", [.. bills.Select(bill => bill.Payload)]);

        readings.Should().HaveCount(bills.Length).And.HaveCountGreaterThan(500);

        foreach (var (bill, reading) in bills.Zip(readings))
        {
            reading.Messages.Should().BeEmpty(bill.Payload);
            reading.Written.Should().Be(bill.Payload);
            reading.Fields.Should().Equal(Fields(bill));
        }
    }

    /// <summary>A bill changed so as to break one rule, by the line it breaks it at, and the field SwissQRBill finds wrong.</summary>
    [Fact]
    public async Task What_we_refuse_to_read_it_refuses_too()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        (int Line, string Text, string Field)[] changes =
        [
            (1, "BCD", "qrText"), (2, "0100", "version"), (3, "2", "codingType"), (31, "END", "trailer"),
            (4, "CH4531999123000889012", "account"), (4, "DE71110220330123456789", "account"), (4, "CH5800791123000889012", "reference"),
            (6, "", "creditor.name"), (9, "", "creditor.postalCode"), (10, "", "creditor.town"), (11, "", "creditor.countryCode"), (11, "C1", "creditor.countryCode"),
            (19, "1000000000.00", "amount"), (19, "-1.00", "amount"), (20, "USD", "currency"),
            (22, "", "debtor.name"), (25, "", "debtor.postalCode"), (26, "", "debtor.town"), (27, "", "debtor.countryCode"),
            (28, "SCOR", "referenceType"), (29, "210000000003139471430009016", "reference"), (29, "RF18539007547034", "reference"), (29, "", "reference"),
            (30, new('m', 100), "unstructuredMessage"), (32, "S1/10/1234", "billInformation"), (33, new('a', 101), "altSchemes"),
        ];
        var lines = SwissQrBill.CreateBuilder()
            .PaidTo(QrIban, Parties[0]).OwedBy(Parties[1]).Amount(1949.75m).Reference((SwissQrReference)"210000000003139471430009017").Message("Order from 15.10.2020")
            .BillingInformation("//S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30").AlternativeScheme("eBill/B/simon.muster@example.com").Build().Payload.Split('\n');

        // The fourth example of the guidelines' annex A, whose reference has other check digits than their own rule gives, 24.
        var example = SwissQrBill.CreateBuilder().PaidTo(OtherIban, Parties[0]).Reference((CreditorReference)"RF240191230100405JSH0438").Build().Payload;
        var texts = changes.Select(change => string.Join('\n', [.. lines[..(change.Line - 1)], change.Text, .. lines[change.Line..]])).Append(example.Replace("RF24", "RF72", StringComparison.Ordinal)).ToArray();
        changes = [.. changes, (29, "RF720191230100405JSH0438", "reference")];

        var readings = await new SwissQrBillReferee(container, output).ReadAsync("swiss-qr-bills-refused.txt", texts);

        readings.Should().HaveCount(texts.Length);

        foreach (var ((change, text), reading) in changes.Zip(texts).Zip(readings))
        {
            var place = string.Create(CultureInfo.InvariantCulture, $"line {change.Line} is {change.Text}");
            // Of the additional lines, and of the message only for the length it shares with them, a fault leaves the bill.
            var check = SwissQrBill.CheckPayload(text);
            (change.Line is 30 or 32 or 33 ? check is SwissQrBillWithFaults : check is SwissQrBillFaults).Should().BeTrue(place);
            reading.Messages.Should().Contain(message => message.StartsWith($"ERROR {change.Field} ", StringComparison.Ordinal), $"{place}: {string.Join(", ", reading.Messages)}");
        }
    }

    /// <summary>Every account with each reference and each currency it takes, each amount, each debtor or none, and each text; then every character a bill takes. Those of the corpus come first.</summary>
    private static IEnumerable<SwissQrBill> Bills()
    {
        // Those of the corpus, whose texts CorpusBarcodeTests finds in the codes we draw.
        foreach (var received in (SwissQrBill[])[ReceivedSwissQrBillTests.OfSwissQrBill, .. ReceivedSwissQrBillTests.OfQrbill])
        {
            yield return received;
        }

        SwissQrBillBuilder[] accounts =
        [
            SwissQrBill.CreateBuilder().PaidTo(QrIban, Parties[0]).Reference((SwissQrReference)"210000000003139471430009017"),
            SwissQrBill.CreateBuilder().PaidTo((Iban)"CH6431961000004421557", Parties[1]).Reference((SwissQrReference)"000008207791225857421286694"),
            SwissQrBill.CreateBuilder().PaidTo(OtherIban, Parties[2]).Reference((CreditorReference)"RF18539007547034"),
            SwissQrBill.CreateBuilder().PaidTo(OtherIban, Parties[0]).Reference((CreditorReference)"RF240191230100405JSH0438").InEuros(),
            SwissQrBill.CreateBuilder().PaidTo((Iban)"CH5204835012345671000", Parties[1]),
            SwissQrBill.CreateBuilder().PaidTo((Iban)"LI7408806123456789012", Parties[2]).InEuros(),
        ];
        decimal?[] amounts = [null, 0.01m, 50m, 1949.75m, 999_999_999.99m];
        Func<SwissQrBillBuilder, SwissQrBillBuilder>[] texts =
        [
            builder => builder,
            builder => builder.Message("Payment of travel"),
            builder => builder.BillingInformation("//S1/10/10201409/11/190512/20/1400.000-53/30/106017086/31/180508/32/7.7/40/2:10;0:30"),
            builder => builder.Message(new('m', 90)).BillingInformation("//S1/01/20170309/11/10201409/20/14000000/22/369 58"),
            builder => builder.AlternativeScheme("eBill/B/simon.muster@example.com"),
            builder => builder.Message("a").BillingInformation("//S1").AlternativeScheme("Name AV1: UV;UltraPay005;12345").AlternativeScheme(new('é', 100)),
        ];

        foreach (var account in accounts)
        {
            foreach (var amount in amounts)
            {
                foreach (var debtor in (SwissQrParty?[])[null, .. Parties])
                {
                    foreach (var text in texts)
                    {
                        var builder = text(account.Build().ToBuilder());
                        _ = amount is { } value ? builder.Amount(value) : builder;
                        yield return (debtor is null ? builder : builder.OwedBy(debtor)).Build();
                    }
                }
            }
        }

        foreach (var message in (string[])["NICHT ZUR ZAHLUNG VERWENDEN", "NE PAS UTILISER POUR LE PAIEMENT", "NON UTILIZZARE PER IL PAGAMENTO", "DO NOT USE FOR PAYMENT", "BETG DUVRAR PER IL PAJAMENT"])
        {
            yield return accounts[0].Build().ToBuilder().Amount(0).Message(message).Build();
        }

        // Blanks apart, which it cuts at both ends and joins, and we do not.
        var characters = Enumerable.Range(0x21, 0x20AC - 0x20).Select(code => (char)code)
            .Where(character => character != '\u00A0' && accounts[4].Message(character.ToString()).Check() is SwissQrBill);

        foreach (var message in characters.Chunk(140))
        {
            yield return accounts[4].Message(new(message)).Build();
        }
    }

    private static Dictionary<string, string> Fields(SwissQrBill bill)
    {
        var (type, reference) = bill.Reference switch
        {
            SwissQrReference value => ("QRR", value.Value),
            CreditorReference value => ("SCOR", value.Value),
            null => ("NON", null),
        };
        var fields = new Dictionary<string, string?>
        {
            ["account"] = bill.Account.Value,
            ["amount"] = bill.Amount?.ToString("0.00", CultureInfo.InvariantCulture),
            ["currency"] = bill.Currency is SwissQrCurrency.Euros ? "EUR" : "CHF",
            ["referenceType"] = type,
            ["reference"] = reference,
            ["message"] = bill.Message,
            ["billingInformation"] = bill.BillingInformation,
        };
        Add("creditor", bill.Creditor);
        Add("debtor", bill.Debtor);

        for (var index = 0; index < bill.AlternativeSchemes.Count; index++)
        {
            fields[string.Create(CultureInfo.InvariantCulture, $"alternativeScheme{index + 1}")] = bill.AlternativeSchemes[index];
        }

        return fields.Where(field => field.Value is not null).ToDictionary(field => field.Key, field => field.Value!);

        void Add(string name, SwissQrParty? party)
        {
            fields[$"{name}Name"] = party?.Name;
            fields[$"{name}Street"] = party?.Street;
            fields[$"{name}BuildingNumber"] = party?.BuildingNumber;
            fields[$"{name}PostalCode"] = party?.PostalCode;
            fields[$"{name}Town"] = party?.Town;
            fields[$"{name}Country"] = party?.Country.Value;
        }
    }
}
