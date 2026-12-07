namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Pins the version MuPDF's <c>mutool info</c> and poppler's <c>pdfinfo</c> read on the committed documents that
/// declare unusual versions, the baseline a full rewrite's version is checked against ([#240]).</summary>
/// <remarks>
/// Both read the larger of the header's version and the catalog's <c>/Version</c> — the iBooks Author file's catalog
/// says 1.4 over a 1.3 header —, where pikepdf gives the header's alone (<see cref="PikepdfRefereeTests"/>); and both read
/// the 1.8 header that names no version as it is written. What either repairs to answer is recorded, not failed on.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class MutoolRefereeTests(RefereeContainer referee)
{
    private readonly MutoolReferee _mutool = new(referee);
    private readonly PopplerReferee _poppler = new(referee);

    [Theory]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", "1.4")]
    [InlineData("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf", "1.7")]
    [InlineData("vendor/opf-format-corpus/pdfmaker11-word-pdf17-header-says-18.pdf", "1.8")]
    [InlineData("vendor/verapdf/pdfa4-metadata-pass.pdf", "2.0")]
    [InlineData("vendor/verapdf/pdf20-version-mismatch.pdf", "2.0")]
    [InlineData("vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum-image.pdf", "1.4")]
    public async Task Mutool_and_pdfinfo_read_the_version_the_document_declares(string file, string version)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var mutool = await _mutool.VersionAsync(file);
        var poppler = await _poppler.VersionAsync(file);
        RefereeRepairs.Record("mutool", file, mutool.Repairs);
        RefereeRepairs.Record("pdfinfo", file, poppler.Repairs);

        mutool.Value.Should().Be(version);
        poppler.Value.Should().Be(version);
    }
}
