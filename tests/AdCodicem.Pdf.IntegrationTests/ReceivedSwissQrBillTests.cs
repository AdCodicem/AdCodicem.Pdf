using System.Text;
using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The codes of Swiss QR-bills other producers drew, as a scanner reads them, given to our reader of their text.</summary>
[Collection(BarcodeRefereeCollection.Name)]
public class ReceivedSwissQrBillTests(BarcodeRefereeContainer container)
{
    /// <summary>Gets the bill SwissQRBill drew for the corpus.</summary>
    internal static SwissQrBill OfSwissQrBill { get; } =
        SwissQrBill.CreateBuilder()
            .PaidTo((Iban)"CH4431999123000889012", new("Robert Schneider AG", "2501", "Biel", CountryCode.Switzerland, "Rue du Lac", "1268/2/22"))
            .OwedBy(new("Pia-Maria Rutschmann-Schnyder", "9400", "Rorschach", CountryCode.Switzerland, "Grosse Marktgasse", "28"))
            .Amount(123_949.75m).Reference((SwissQrReference)"210000000003139471430009017").Message("Instruction of 15.09.2019")
            .BillingInformation("//S1/01/20170309/11/10201409/20/14000000/22/36958/30/CH106017086/40/1020/41/3010")
            .AlternativeScheme("UV;UltraPay005;12345").AlternativeScheme("XY;XYService;54321").Build();

    private static readonly SwissQrParty Creditor = new("Max Muster & Söhne", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "123");
    private static readonly SwissQrParty Charity = new("Muster Stiftung", "3001", "Bern", CountryCode.Switzerland, "P.O. box");
    private static readonly SwissQrParty Debtor = new("Simon Muster", "8000", "Seldwyla", CountryCode.Switzerland, "Musterstrasse", "1");
    private static readonly SwissQrBillBuilder Invoice =
        SwissQrBill.CreateBuilder().PaidTo((Iban)"CH4431999123000889012", Creditor).Reference((SwissQrReference)"210000000003139471430009017");
    private static readonly SwissQrBillBuilder Gift = SwissQrBill.CreateBuilder().PaidTo((Iban)"CH5204835012345671000", Charity);

    /// <summary>Gets the bills qrbill drew for the corpus.</summary>
    internal static IReadOnlyList<SwissQrBill> OfQrbill { get; } =
    [
        Invoice.Build().ToBuilder().OwedBy(Debtor).Amount(1949.75m).Message("Order from 15.10.2020")
            .BillingInformation("//S1/10/1234/11/201021/30/102673386/32/7.7/40/0:30")
            .AlternativeScheme("Name AV1: UV;UltraPay005;12345").AlternativeScheme("Name AV2: XY;XYService;54321").Build(),
        Invoice.Build(),
        SwissQrBill.CreateBuilder().PaidTo((Iban)"CH5204835012345671000", Creditor).Reference((CreditorReference)"RF18539007547034").InEuros().Amount(199.95m)
            .OwedBy(new("Sarah Beispiel", "78462", "Konstanz", (CountryCode)"DE", "Musterstrasse", "1")).Build(),
        Gift.Build().ToBuilder().Message("Donation to the Winterfest campaign").Build(),
        Gift.Build().ToBuilder().OwedBy(Debtor).InEuros().Amount(999_999_999.99m).Build(),
    ];

    /// <summary>The slip of SwissQRBill, whose lines end in a line feed.</summary>
    [Fact]
    public Task The_bill_drawn_by_SwissQRBill_is_read() => ReadsAsync(
        "vendor/swissqrbill/pdfbox-swiss-qr-bill-a4.pdf", OfSwissQrBill);

    /// <summary>The slips of qrbill, whose lines end in a carriage return and a line feed, as <c>build_corpus.py</c> has it draw them.</summary>
    [Fact]
    public Task The_bills_drawn_by_qrbill_are_read() => ReadsAsync(
        "documents/invoice/chromium-swiss-qr-bills.pdf", [.. OfQrbill]);

    private async Task ReadsAsync(string document, params SwissQrBill[] bills)
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);

        var readings = await new BarcodeReferee(container).ReadAsync(Corpus.PathOf(document));

        readings.Should().HaveCount(bills.Length * 2 * BarcodeReferee.Resolutions.Count);

        foreach (var reading in readings)
        {
            var text = Encoding.UTF8.GetString(Convert.FromHexString(reading.Zxing.Should().ContainSingle(reading.ToString()).Which.Bytes));
            SwissQrBill.FromPayload(text).Should().Be(bills[reading.Page - 1], reading.ToString());
        }
    }
}
