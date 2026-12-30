using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.TestSupport.Barcodes;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What <c>qpdf --check</c>, which decodes every stream and reads every page's content, says of the documents M10's tests write.</summary>
[Collection(RefereeCollection.Name)]
public class BarcodeQpdfRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Theory]
    [InlineData(PdfOutputVersion.Pdf17, true)]
    [InlineData(PdfOutputVersion.Pdf17, false)]
    [InlineData(PdfOutputVersion.Pdf20, true)]
    public async Task Qpdf_finds_no_fault_with_the_codes_and_the_slips_we_draw(PdfOutputVersion version, bool compress)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf($"codes-qpdf-{version}-{compress}.pdf");

        await using (var file = File.Create(path))
        {
            var document = new PdfGenerator(new PdfGenerationOptions { Version = version, Compress = compress }, new PdfFontRegistry(options => options.AddLiberationFonts())).Begin(file);

            foreach (var payload in BarcodePayload.All)
            {
                BarcodeRefereeTests.Draw(document, payload);
            }

            foreach (var language in Enum.GetValues<SwissQrLanguage>())
            {
                document.AddPage(PdfPageSize.A4).DrawSwissQrBill(ReceivedSwissQrBillTests.OfSwissQrBill, language);
            }

            document.Finish(cancellationToken: TestContext.Current.CancellationToken);
        }

        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));

        (exitCode, stderr).Should().Be((0, string.Empty), stdout);
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public async Task Qpdf_finds_no_more_fault_with_a_document_that_got_codes(PdfSaveMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var options = new PdfSaveOptions { Mode = mode };
        var written = new List<(string File, string Path)>();
        _ = BatesSet.Write((file, document) => Save("bates", file, document), numbering => numbering.Barcode(page => Code128.Create(page.Bates), 144, 28));

        foreach (var file in InvoicesToPay.Files)
        {
            InvoicesToPay.Stamp(file, document => Save("sepa", file, document));
        }

        foreach (var (file, path) in written)
        {
            var (before, _) = await CheckAsync(file);
            var (after, said) = await CheckAsync(path);
            after.Should().BeLessThanOrEqualTo(before, $"qpdf reads {file} with its codes no worse than the original:\n{said}");
        }

        void Save(string code, string file, IPdfDocument document)
        {
            written.Add((file, output.PathOf($"{code}-qpdf-{mode}-{Path.GetFileName(file)}")));
            _ = document.Save(written[^1].Path, options, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    private async Task<(int Rank, string Said)> CheckAsync(string path)
    {
        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        return (RewriteRefereeTests.Rank(exitCode), stdout + stderr);
    }
}
