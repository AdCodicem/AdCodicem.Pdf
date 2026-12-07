using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every corpus document the library rewrites to qpdf and poppler, running in a container, beside the document it was
/// rewritten from: the rewrite never reads worse than the original, its structure reads with no complaint, poppler counts
/// the same pages and extracts the same text, and its version is the one the library wrote (M03, slice 3).
/// </summary>
/// <remarks>
/// A rewrite keeps the content as it is: a content stream qpdf finds fault with in the original, it finds the same fault
/// with in the rewrite, so qpdf's verdict on the rewrite is held to its verdict on the original, never to a clean one. What
/// the rewrite owns — the table, the trailer, the offsets — must read with no warning about it.
/// </remarks>
[Collection(RefereeCollection.Name)]
public partial class RewriteRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> RewritableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.Unsupported is null && document.Expect.CatalogRecoverable)];

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public async Task A_rewritten_document_reads_no_worse_than_its_original_and_its_structure_with_no_complaint(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (written, result) = await RewriteAsync(file);
        var path = referee.Map(written);
        var original = RefereeContainer.PathInContainer(file);

        var (originalCheck, originalOut, originalErr) = await referee.RunAsync("qpdf", "--check", original);
        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", path);
        // The file's name, which qpdf repeats in its messages, is no complaint: a corpus name may hold "damaged".
        var said = string.Join('\n', (stdout + stderr).Split('\n').Where(line => !line.StartsWith("checking ", StringComparison.Ordinal))).Replace(path, "the file", StringComparison.Ordinal);

        Rank(check).Should().BeLessThanOrEqualTo(Rank(originalCheck), $"qpdf reads {file} rewritten no worse than the original:\n{said}");
        Warnings(said).Should().BeLessThanOrEqualTo(Warnings(originalOut + originalErr), $"qpdf finds no more fault with {file} rewritten:\n{said}");
        StructuralComplaint().IsMatch(said).Should().BeFalse($"qpdf reads the table and trailer of {file} rewritten as written:\n{said}");

        var (originalCount, originalPages, _) = await referee.RunAsync("qpdf", "--show-npages", original);

        if (originalCount is 0 or 3)
        {
            var (_, pages, _) = await referee.RunAsync("qpdf", "--show-npages", path);
            pages.Trim().Should().Be(originalPages.Trim(), $"{file} rewritten keeps its pages");
        }

        var poppler = new PopplerReferee(referee);

        if (await poppler.PageCountAsync(file) is { } originalPageCount)
        {
            (await poppler.PageCountAsync(written)).Should().Be(originalPageCount, $"poppler counts the pages of {file} rewritten as it counts the original's");
            (await poppler.TextAsync(written)).Should().Be(await poppler.TextAsync(file), $"poppler extracts the text of {file} rewritten as it extracts the original's");
        }

        var (info, infoOut, infoErr) = await referee.RunAsync("pdfinfo", path);
        var (originalInfo, _, _) = await referee.RunAsync("pdfinfo", original);

        if (originalInfo == 0)
        {
            info.Should().Be(0, $"poppler reads {file} rewritten as it reads the original: {infoErr}");
        }

        if (info == 0)
        {
            VersionLine().Match(infoOut).Groups[1].Value.Should().Be(result.Version, $"poppler reads the version {file} rewritten names");
        }
    }

    [Theory]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf")]
    [InlineData("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf")]
    [InlineData("vendor/opf-format-corpus/pdfmaker11-word-pdf17-header-says-18.pdf")]
    [InlineData("vendor/verapdf/pdfa4-metadata-pass.pdf")]
    [InlineData("vendor/verapdf/pdf20-version-mismatch.pdf")]
    [InlineData("vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum-image.pdf")]
    public async Task Mutool_and_pdfinfo_read_the_version_a_rewrite_names(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (written, result) = await RewriteAsync(file);

        (await new MutoolReferee(referee).VersionAsync(written)).Should().Be(result.Version, $"MuPDF reads the version {file} rewritten names");
        (await new PopplerReferee(referee).VersionAsync(written)).Should().Be(result.Version, $"poppler reads the version {file} rewritten names");
    }

    [Fact]
    public async Task A_catalog_version_lower_than_the_header_is_removed_and_the_header_read()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Version /1.4 >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildClassic(1);
        using var document = PdfDocument.Open(bytes, cancellationToken: TestContext.Current.CancellationToken);
        var written = output.PathOf("rewrite-catalog-version-lower.pdf");

        await using (var stream = File.Create(written))
        {
            document.Save(stream, cancellationToken: TestContext.Current.CancellationToken).Diagnostics.Contains(Diagnostics.PdfDiagnosticCodes.WriteCatalogVersionDropped).Should().BeTrue();
        }

        (await new MutoolReferee(referee).VersionAsync(written)).Should().Be("1.7");
        (await new PopplerReferee(referee).VersionAsync(written)).Should().Be("1.7");
    }

    private async Task<(string Written, PdfSaveResult Result)> RewriteAsync(string file)
    {
        var entry = Corpus.Get(file);
        using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(entry));
        var written = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"rewrite-{file.Replace('/', '_')}"));
        PdfSaveResult result;

        await using (var stream = File.Create(written))
        {
            result = document.Save(stream, new PdfSaveOptions { AllowInvalidatingSignatures = true });
        }

        return (written, result);
    }

    /// <summary>qpdf's exit codes in order of severity: 0 clean, 3 warnings, 2 errors.</summary>
    internal static int Rank(long? exitCode) => exitCode switch
    {
        0 => 0,
        3 => 1,
        _ => 2,
    };

    internal static int Warnings(string said) => WarningLine().Count(said);

    [GeneratedRegex("WARNING", RegexOptions.CultureInvariant)]
    private static partial Regex WarningLine();

    [GeneratedRegex("xref|reconstruct|damaged|startxref|trailer", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    internal static partial Regex StructuralComplaint();

    [GeneratedRegex(@"PDF version:\s+(\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionLine();
}
