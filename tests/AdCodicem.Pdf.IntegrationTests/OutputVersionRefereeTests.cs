using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts the documents that declare developer extensions or unusual versions, rewritten under each output version, to pikepdf,
/// running in a container: its <c>pdf_version</c> reads the version the save says it wrote, and its <c>extension_level</c>
/// the level the original declared (M03, slice 7; ADR 40).
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class OutputVersionRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Theory]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", null, "1.7", 3)]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", PdfOutputVersion.Pdf20, "2.0", 3)]
    [InlineData("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf", null, "1.7", 8)]
    [InlineData("vendor/opf-format-corpus/pdfmaker11-word-pdf17-header-says-18.pdf", null, "1.7", 0)]
    [InlineData("vendor/verapdf/pdfa4-metadata-pass.pdf", PdfOutputVersion.Pdf17, "2.0", 0)]
    [InlineData("vendor/verapdf/pdf20-version-mismatch.pdf", null, "2.0", 0)]
    [InlineData("vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum-image.pdf", null, "1.4", 0)]
    [InlineData("vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum-image.pdf", PdfOutputVersion.Pdf17, "1.7", 0)]
    public async Task Pikepdf_reads_the_version_and_the_extension_level_a_rewrite_wrote(string file, PdfOutputVersion? choice, string version, int extensionLevel)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"version-{choice?.ToString() ?? "default"}-{file.Replace('/', '_')}"));
        PdfSaveResult result;

        using (var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            result = document.Save(written, new PdfSaveOptions { Version = choice, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
        }

        result.Version.Should().Be(PdfVersion.Create(version));
        var description = await _pikepdf.DescribeAsync(written);
        description.Version.Should().Be(version, $"pikepdf reads the version {file} rewritten names");
        description.ExtensionLevel.Should().Be(extensionLevel, $"pikepdf reads the extension level {file} declared");
    }

    [Fact]
    public async Task Pikepdf_reads_the_version_an_iso_extension_raised()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 5 >> /ISO_ [<< /BaseVersion /2.0 /ExtensionLevel 32001 >>] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildClassic(1, version: "1.4");
        var written = output.PathOf("version-iso-extension.pdf");

        using (var document = new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken))
        {
            document.Save(written, new PdfSaveOptions { Version = PdfOutputVersion.Pdf17 }, cancellationToken: TestContext.Current.CancellationToken).Version.Should().Be(PdfVersion.Pdf20);
        }

        var description = await _pikepdf.DescribeAsync(written);
        description.Version.Should().Be("2.0");
        description.ExtensionLevel.Should().Be(5);
    }
}
