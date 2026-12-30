using System.Globalization;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport.Barcodes;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The codes we draw, rendered by two rasterizers at two resolutions and read by two decoders, none of them ours.</summary>
[Collection(BarcodeRefereeCollection.Name)]
public class BarcodeRefereeTests(BarcodeRefereeContainer container, RefereeOutput output)
{
    /// <summary>The size of a module, in points: 0.42 mm, two and a half pixels at the lower resolution.</summary>
    /// <remarks>
    /// Near two pixels, zxing-cpp misses pages whose bars are right: at 1 point, MuPDF and 150 dpi, it read 6 of 25 renderings, each bar of all of
    /// them within 0.053 module of its width, and the 25 once enlarged twice. At 0.96 and from 1.05 up it read them all.
    /// </remarks>
    private const double Module = 1.2;

    [Fact]
    public async Task Every_reference_payload_reads_back_exactly()
    {
        Assert.SkipWhen(container.Unavailable is not null, container.Unavailable ?? string.Empty);
        var payloads = BarcodePayload.All;
        var path = output.PathOf("reference-payloads.pdf");

        await using (var file = File.Create(path))
        {
            var document = new PdfGenerator().Begin(file);

            foreach (var payload in payloads)
            {
                Draw(document, payload);
            }

            document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        }

        var readings = await new BarcodeReferee(container).ReadAsync(path);

        readings.Should().HaveCount(payloads.Count * 2 * BarcodeReferee.Resolutions.Count);
        readings.SelectMany(reading => Faults(payloads[reading.Page - 1], reading)).Should().BeEmpty();
    }

    /// <summary>Adds a page a little larger than the code, which stands a tenth of a point off the pixels' grid.</summary>
    private static void Draw(IPdfDocumentWriter document, BarcodePayload payload)
    {
        // The other symbologies join here with their slices.
        switch (payload.Symbology)
        {
            case "code128":
                LinearBarcode linear = Code128.Create(payload.Text!);
                var across = linear.WidthAt(Module);
                document.AddPage(new PdfPageSize(across + 20, 80)).DrawBarcode(linear, 10.1, 10.1, across, 60);
                break;
            case "pdf417":
                var options = new Pdf417Options
                {
                    Correction = payload.Level is { } level ? new Pdf417CorrectionAtLevel((Pdf417CorrectionLevel)level) : new Pdf417CorrectionAsNeeded(),
                    Columns = payload.Columns is { } columns ? new Pdf417FixedColumns((Pdf417ColumnCount)columns) : new Pdf417ColumnsAsNeeded(),
                    IsCompact = payload.Compact,
                    DeclareEncoding = payload.DeclareEncoding,
                };
                var matrix = payload.Text is { } text ? Pdf417.Create(text, options) : Pdf417.Create(payload.Bytes, options);
                var width = matrix.WidthAt(Module);
                document.AddPage(new PdfPageSize(width + 20, matrix.HeightForWidth(width) + 20)).DrawBarcode(matrix, 10.1, 10.1, width);
                break;
            default:
                throw new InvalidOperationException($"No code is made of {payload.Symbology}.");
        }
    }

    private static IEnumerable<string> Faults(BarcodePayload payload, BarcodeReading reading)
    {
        var place = string.Create(CultureInfo.InvariantCulture, $"{payload.Id}, {reading.Rasterizer} at {reading.Resolution} dpi");
        var bytes = Convert.ToHexStringLower(payload.Bytes);

        var identifier = payload.Symbology switch
        {
            "code128" => "]C0",
            _ => "]L2",
        };

        if (reading.Zxing is not [var found] || found.Identifier != identifier || found.Bytes != bytes)
        {
            yield return $"{place}: zxing-cpp reads {string.Join(", ", reading.Zxing)}";
        }

        // zbar reads no PDF417.
        if (payload.Symbology != "pdf417" && reading.Zbar != bytes)
        {
            yield return $"{place}: zbar reads {reading.Zbar ?? "nothing"}";
        }
    }
}
