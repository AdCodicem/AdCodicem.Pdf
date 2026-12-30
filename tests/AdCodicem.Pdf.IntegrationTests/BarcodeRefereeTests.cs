using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport.Barcodes;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The codes we draw, rendered by two rasterizers at two resolutions and read by the decoders there are for them, none of them ours.</summary>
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
        string.Join('\n', readings.SelectMany(reading => Faults(payloads[reading.Page - 1], reading))).Should().BeEmpty();
    }

    /// <summary>Adds a page a little larger than the code, which stands a tenth of a point off the pixels' grid.</summary>
    private static void Draw(IPdfDocumentWriter document, BarcodePayload payload)
    {
        // The other symbologies join here with their slices.
        switch (payload.Symbology)
        {
            case "code128":
                DrawLinear(document, Code128.Create(payload.Content!));
                break;
            case "ean13":
                DrawLinear(document, Ean13.Create(payload.Content!));
                break;
            case "ean8":
                DrawLinear(document, Ean8.Create(payload.Content!));
                break;
            case "upca":
                DrawLinear(document, UpcA.Create(payload.Content!));
                break;
            case "upce":
                DrawLinear(document, UpcE.Create(payload.Content!));
                break;
            case "pdf417":
                DrawMatrix(document, payload, StackedRows(payload));
                break;
            case "qr":
                DrawMatrix(document, payload, Qr(payload));
                break;
            case "datamatrix":
                DrawMatrix(document, payload, Matrix(payload));
                break;
            default:
                throw new InvalidOperationException($"No code is made of {payload.Symbology}.");
        }
    }

    private static void DrawLinear(IPdfDocumentWriter document, LinearBarcode code)
    {
        var width = code.WidthAt(Module);
        document.AddPage(new PdfPageSize(width + 20, 80)).DrawBarcode(code, 10.1, 10.1, width, 60);
    }

    private static void DrawMatrix(IPdfDocumentWriter document, BarcodePayload payload, MatrixBarcode code)
    {
        var width = code.WidthAt(Module);
        document.AddPage(new PdfPageSize(width + 20, code.HeightForWidth(width) + 20)).DrawBarcode(code, 10.1, 10.1, width, style => style.NarrowBars(payload.Narrowing));
    }

    private static Pdf417 StackedRows(BarcodePayload payload)
    {
        var options = new Pdf417Options
        {
            Correction = payload.Level is { } level ? new Pdf417CorrectionAtLevel((Pdf417CorrectionLevel)level) : new Pdf417CorrectionAsNeeded(),
            Columns = payload.Columns is { } columns ? new Pdf417FixedColumns((Pdf417ColumnCount)columns) : new Pdf417ColumnsAsNeeded(),
            IsCompact = payload.Compact,
            DeclareEncoding = payload.DeclareEncoding,
        };
        return payload.Content is { } text ? Pdf417.Create(text, options) : Pdf417.Create(payload.Bytes, options);
    }

    private static QrCode Qr(BarcodePayload payload)
    {
        var options = new QrCodeOptions
        {
            Correction = payload.Level is { } level ? (QrCodeCorrection)level : QrCodeOptions.Default.Correction,
            MinimumVersion = payload.Version is { } version ? (QrCodeVersion)version : QrCodeOptions.Default.MinimumVersion,
            DeclareEncoding = payload.DeclareEncoding,
        };
        return payload.Content is { } text ? QrCode.Create(text, options) : QrCode.Create(payload.Bytes, options);
    }

    private static DataMatrix Matrix(BarcodePayload payload)
    {
        var options = new DataMatrixOptions { Shape = payload.Rectangle ? DataMatrixShape.Rectangle : DataMatrixShape.Square, DeclareEncoding = payload.DeclareEncoding };
        return payload.Content is { } text ? DataMatrix.Create(text, options) : DataMatrix.Create(payload.Bytes, options);
    }

    private static IEnumerable<string> Faults(BarcodePayload payload, BarcodeReading reading)
    {
        var place = string.Create(CultureInfo.InvariantCulture, $"{payload.Id}, {reading.Rasterizer} at {reading.Resolution} dpi");
        var expected = Expected(payload);

        if (reading.Zxing is not [{ } found] || found != expected)
        {
            yield return $"{place}: zxing-cpp reads {string.Join(", ", reading.Zxing)}, not {expected}";
        }

        // dmtxread knows Data Matrix alone, and no ECI: it gives the number of UTF-8's, 26, for a character.
        var matrix = payload.Symbology == "datamatrix";
        var designator = payload is { DeclareEncoding: true, Content: { } text } && !Ascii.IsValid(text) ? "1a" : string.Empty;

        // zbar reads no PDF417 and no Data Matrix, and a UPC-E of number system 0 alone.
        if (reading.Zbar != (matrix || payload.Symbology == "pdf417" || payload.Id == "upce-system-1" ? null : expected.Bytes))
        {
            yield return $"{place}: zbar reads {reading.Zbar ?? "nothing"}";
        }

        if (reading.Dmtx != (matrix ? designator + expected.Bytes : null))
        {
            yield return $"{place}: dmtxread reads {reading.Dmtx ?? "nothing"}";
        }
    }

    /// <summary>What zxing-cpp says of a code: beside its content, what the encoder chose.</summary>
    private static BarcodeFound Expected(BarcodePayload payload)
    {
        var bytes = Convert.ToHexStringLower(payload.Bytes);
        return payload.Symbology switch
        {
            "code128" => Linear("Code 128", "]C0"),
            // The bars of a UPC-A are those of the EAN-13 with a 0 before it.
            "ean13" or "upca" => Linear("EAN-13", "]E0"),
            "ean8" => Linear("EAN-8", "]E4"),
            "upce" => Linear("UPC-E", "]E0"),
            "pdf417" => Stacked(StackedRows(payload)),
            "datamatrix" => Sized(Matrix(payload)),
            _ => Square(Qr(payload)),
        };

        BarcodeFound Linear(string symbology, string identifier) => new(symbology, identifier, bytes, string.Empty, string.Empty, string.Empty);

        // It says how many of the codewords correct, in whole percents.
        BarcodeFound Stacked(Pdf417 code) => new(
            "PDF417", "]L2", bytes, string.Create(CultureInfo.InvariantCulture, $"{100 * (2 << code.CorrectionLevel) / (code.Rows * code.Columns)}%"), string.Empty, string.Empty);

        BarcodeFound Sized(DataMatrix code) => new("Data Matrix", "]d1", bytes, string.Empty, string.Create(CultureInfo.InvariantCulture, $"{code.Rows}x{code.Columns}"), string.Empty);

        // Its Python package gives ]Q1 for a code with an ECI too, where ISO/IEC 18004 has ]Q2: QrCodeTests reads the ECI.
        BarcodeFound Square(QrCode code) => new(
            "QR Code", "]Q1", bytes, code.Correction.ToString()[..1], code.Version.ToString(), code.Mask.ToString(CultureInfo.InvariantCulture));
    }
}
