using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport.Barcodes;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The codes we draw, rendered by two rasterizers at two resolutions and read by the decoders there are for them, none of them ours.</summary>
[Collection(BarcodeRefereeCollection.Name)]
public class BarcodeRefereeTests(BarcodeRefereeContainer container, Gs1RefereeContainer engine, RefereeOutput output) : IClassFixture<Gs1RefereeContainer>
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
        var payloads = BarcodePayload.All.Where(payload => !IsGs1(payload)).ToArray();
        var readings = await ReadAsync(payloads, "reference-payloads.pdf");

        string.Join('\n', readings.SelectMany(reading => Faults(payloads[reading.Page - 1], reading))).Should().BeEmpty();
    }

    [Fact]
    public async Task Gs1_element_strings_read_back_and_validate()
    {
        Assert.SkipWhen((container.Unavailable ?? engine.Unavailable) is not null, container.Unavailable ?? engine.Unavailable ?? string.Empty);
        var payloads = BarcodePayload.All.Where(IsGs1).ToArray();
        var readings = await ReadAsync(payloads, "reference-gs1.pdf");

        string.Join('\n', readings.SelectMany(reading => Faults(payloads[reading.Page - 1], reading))).Should().BeEmpty();

        // What the scanner sends, its identifier first, is the data we were given to GS1 too.
        var scans = readings.Select(reading => (payloads[reading.Page - 1].Text, Scan: reading.Zxing[0].Identifier + Encoding.ASCII.GetString(Convert.FromHexString(reading.Zxing[0].Bytes))))
            .Distinct().ToArray();
        var answers = await new Gs1Referee(engine).ReadAsync([.. scans.Select(scan => scan.Scan)]);

        scans.Should().HaveCount(payloads.Length);
        answers.Should().Equal(scans.Select(scan => new Gs1Reading(scan.Text, null)));
    }

    private static bool IsGs1(BarcodePayload payload) => payload.Symbology.StartsWith("gs1", StringComparison.Ordinal);

    /// <summary>Draws a page for each payload, and has it read.</summary>
    private async Task<IReadOnlyList<BarcodeReading>> ReadAsync(BarcodePayload[] payloads, string name)
    {
        var path = output.PathOf(name);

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

        readings.Should().HaveCount(payloads.Length * 2 * BarcodeReferee.Resolutions.Count);
        return readings;
    }

    /// <summary>Adds a page a little larger than the code, which stands a tenth of a point off the pixels' grid.</summary>
    internal static void Draw(IPdfDocumentWriter document, BarcodePayload payload)
    {
        switch (payload.Symbology)
        {
            case "code128":
                DrawLinear(document, payload, Code128.Create(payload.Content!));
                break;
            case "ean13":
                DrawLinear(document, payload, Ean13.Create(payload.Content!));
                break;
            case "ean8":
                DrawLinear(document, payload, Ean8.Create(payload.Content!));
                break;
            case "upca":
                DrawLinear(document, payload, UpcA.Create(payload.Content!));
                break;
            case "upce":
                DrawLinear(document, payload, UpcE.Create(payload.Content!));
                break;
            case "pdf417":
                DrawMatrix(document, payload, StackedRows(payload));
                break;
            case "gs1-128":
                DrawLinear(document, payload, Code128.Create(Gs1Data.Parse(payload.Content!)));
                break;
            case "qr" or "gs1-qr":
                DrawMatrix(document, payload, Qr(payload));
                break;
            case "datamatrix" or "gs1-datamatrix":
                DrawMatrix(document, payload, Matrix(payload));
                break;
            default:
                throw new InvalidOperationException($"No code is made of {payload.Symbology}.");
        }
    }

    private static void DrawLinear(IPdfDocumentWriter document, BarcodePayload payload, LinearBarcode code)
    {
        var width = code.WidthAt(Module);
        document.AddPage(new PdfPageSize(width + 20, 80)).DrawBarcode(code, 10.1, 10.1, width, 60, style => style.NarrowBars(payload.Narrowing));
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
        return IsGs1(payload) ? QrCode.Create(Gs1Data.Parse(payload.Content!), options)
            : payload.Content is { } text ? QrCode.Create(text, options) : QrCode.Create(payload.Bytes, options);
    }

    private static DataMatrix Matrix(BarcodePayload payload)
    {
        var options = new DataMatrixOptions { Shape = payload.Rectangle ? DataMatrixShape.Rectangle : DataMatrixShape.Square, DeclareEncoding = payload.DeclareEncoding };
        return IsGs1(payload) ? DataMatrix.Create(Gs1Data.Parse(payload.Content!), options)
            : payload.Content is { } text ? DataMatrix.Create(text, options) : DataMatrix.Create(payload.Bytes, options);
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
        var matrix = payload.Symbology is "datamatrix" or "gs1-datamatrix";
        // So it does the FNC1 that comes before GS1 data.
        var designator = IsGs1(payload) ? "1d" : payload is { DeclareEncoding: true, Content: { } text } && !Ascii.IsValid(text) ? "1a" : string.Empty;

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
            "gs1-128" => Linear("Code 128", "]C1"),
            // The bars of a UPC-A are those of the EAN-13 with a 0 before it.
            "ean13" or "upca" => Linear("EAN-13", "]E0"),
            "ean8" => Linear("EAN-8", "]E4"),
            "upce" => Linear("UPC-E", "]E0"),
            "pdf417" => Stacked(StackedRows(payload)),
            "datamatrix" => Sized(Matrix(payload), "]d1"),
            "gs1-datamatrix" => Sized(Matrix(payload), "]d2"),
            "gs1-qr" => Square(Qr(payload), "]Q3"),
            _ => Square(Qr(payload), "]Q1"),
        };

        BarcodeFound Linear(string symbology, string identifier) => new(symbology, identifier, bytes, string.Empty, string.Empty, string.Empty);

        // It says how many of the codewords correct, in whole percents.
        BarcodeFound Stacked(Pdf417 code) => new(
            "PDF417", "]L2", bytes, string.Create(CultureInfo.InvariantCulture, $"{100 * (2 << code.CorrectionLevel) / (code.Rows * code.Columns)}%"), string.Empty, string.Empty);

        BarcodeFound Sized(DataMatrix code, string identifier) => new("Data Matrix", identifier, bytes, string.Empty, string.Create(CultureInfo.InvariantCulture, $"{code.Rows}x{code.Columns}"), string.Empty);

        // Its Python package gives ]Q1 for a code with an ECI too, where ISO/IEC 18004 has ]Q2: QrCodeTests reads the ECI.
        BarcodeFound Square(QrCode code, string identifier) => new(
            "QR Code", identifier, bytes, code.Correction.ToString()[..1], code.Version.ToString(), code.Mask.ToString(CultureInfo.InvariantCulture));
    }
}
