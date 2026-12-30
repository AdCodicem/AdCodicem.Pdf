using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The code of a SEPA credit transfer holds, byte for byte, what segno's holds for the same data.</summary>
/// <remarks>The names and the accounts are those EPC069-12 prints, and examples of SWIFT's registry of IBANs.</remarks>
[Collection(BarcodeRefereeCollection.Name)]
public class SepaTransferRefereeTests(BarcodeRefereeContainer container, RefereeOutput output)
{
    private static readonly decimal[] Amounts = [0.01m, 0.1m, 12.3m, 100m, 1234.56m, 999_999_999.99m];

    [Fact]
    public async Task Every_transfer_says_what_segno_says_for_the_same_data()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var transfers = Transfers().ToArray();
        var path = output.PathOf("sepa-transfers.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(transfers.Select(Arguments)), TestContext.Current.CancellationToken);

        var codes = await new BarcodeReferee(container).ReadSepaCodesOfSegnoAsync(path);

        codes.Should().HaveCount(transfers.Length).And.HaveCountGreaterThan(200);
        codes.Select(code => Encoding.UTF8.GetString(Convert.FromHexString(code))).Should().Equal(transfers.Select(transfer => Encoding.UTF8.GetString(transfer.ToPayload())));
    }

    [Fact]
    public async Task The_code_drawn_reads_back_as_the_transfer()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);

        // The examples of the guidelines, a transfer that says the least, and one of 331 bytes, the most.
        var least = SepaTransfer.CreateBuilder().To("Franz Mustermänn", (Iban)"DE71110220330123456789");
        SepaTransfer[] transfers =
        [
            least.Build().ToBuilder().ThroughBank((Bic)"BHBLDEHHXXX").Amount(12.3m).For((PaymentPurpose)"GDDS").Reference((CreditorReference)"RF18539007547034").Build(),
            SepaTransfer.CreateBuilder().To("François D'Alsace S.A.", (Iban)"FR1420041010050500013M02606").Amount(12.3m).Message("Client:Marie Louise La Lune").Build(),
            least.Build(),
            least.Build().ToBuilder().Message(new string('é', 132) + new string('a', 8)).Build(),
        ];
        var path = output.PathOf("sepa-codes.pdf");

        await using (var file = File.Create(path))
        {
            var document = new PdfGenerator().Begin(file);

            foreach (var transfer in transfers)
            {
                // 3 cm, as the guide draws it: a module of 1.1 points at the greatest version, 13.
                document.AddPage(new PdfPageSize(105, 105)).DrawBarcode(transfer.ToQrCode(), 10.1, 10.1, 85);
            }

            document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        }

        var readings = await new BarcodeReferee(container).ReadAsync(path);

        readings.Should().HaveCount(transfers.Length * 2 * BarcodeReferee.Resolutions.Count);
        readings.Should().AllSatisfy(reading =>
        {
            var expected = Convert.ToHexStringLower(transfers[reading.Page - 1].ToPayload());
            var code = reading.Zxing.Should().ContainSingle().Subject;
            (code.Symbology, code.Level, code.Bytes).Should().Be(("QR Code", "M", expected), "{0} at {1} dpi reads page {2}", reading.Rasterizer, reading.Resolution, reading.Page);
            reading.Zbar.Should().Be(expected);
        });
    }

    /// <summary>Every bank or none, amount, purpose or none, and reference or text: segno asks for an amount, and for one of the last two, and has no note.</summary>
    private static IEnumerable<SepaTransfer> Transfers() =>
        from payee in new[]
        {
            SepaTransfer.CreateBuilder().To("Franz Mustermänn", (Iban)"DE71110220330123456789").ThroughBank((Bic)"BHBLDEHHXXX"),
            SepaTransfer.CreateBuilder().To("François D'Alsace S.A.", (Iban)"FR1420041010050500013M02606"),
            SepaTransfer.CreateBuilder().To("Żółta Łódź, Ελλάς, България", (Iban)"MT84MALT011000012345MTLCAST001S"),
        }
        from amount in Amounts
        from purpose in new PaymentPurpose?[] { null, (PaymentPurpose)"GDDS", (PaymentPurpose)"CHAR" }
        from remittance in new Func<SepaTransferBuilder, SepaTransferBuilder>[]
        {
            builder => builder.Reference((CreditorReference)"RF18539007547034"),
            builder => builder.Reference((CreditorReference)"RF240191230100405JSH0438"),
            builder => builder.Message("Client:Marie Louise La Lune"),
            builder => builder.Message(new('m', 140)),
        }
        select Purpose(remittance(payee.Build().ToBuilder().Amount(amount)), purpose).Build();

    private static SepaTransferBuilder Purpose(SepaTransferBuilder builder, PaymentPurpose? purpose) => purpose is { } code ? builder.For(code) : builder;

    private static Dictionary<string, string?> Arguments(SepaTransfer transfer) => new()
    {
        ["name"] = transfer.Name,
        ["iban"] = transfer.Iban.Value,
        ["amount"] = transfer.Amount!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["bic"] = transfer.Bic?.Value,
        ["purpose"] = transfer.Purpose?.Value,
        ["reference"] = transfer.Remittance is SepaReferenceRemittance reference ? reference.Reference.Value : null,
        ["text"] = transfer.Remittance is SepaTextRemittance text ? text.Text : null,
    };
}
