using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every corpus document the library rewrites to qpdf and poppler, running in a container, beside the document it was
/// rewritten from: the rewrite never reads worse than the original, its structure reads with no complaint, poppler counts
/// the same pages and extracts the same text with no more repair than in the original, and its version is the one the
/// library wrote (M03, slice 3).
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

        if (originalCount is 0 or 3 && !RefereeRepairs.QpdfReconstructed(originalOut + originalErr))
        {
            var (_, pages, _) = await referee.RunAsync("qpdf", "--show-npages", path);
            pages.Trim().Should().Be(originalPages.Trim(), $"{file} rewritten keeps its pages");
        }

        var poppler = new PopplerReferee(referee);

        var originalPageCount = await poppler.PageCountAsync(file);

        if (originalPageCount.Value is not null)
        {
            var pageCount = await poppler.PageCountAsync(written);
            var originalText = await poppler.TextAsync(file);
            var text = await poppler.TextAsync(written);

            // The pages and the text of an original poppler reconstructed are its recovery's, not the file's.
            if (!RefereeRepairs.PopplerReconstructed(originalPageCount.Repairs) && !RefereeRepairs.PopplerReconstructed(originalText.Repairs))
            {
                pageCount.Value.Should().Be(originalPageCount.Value, $"poppler counts the pages of {file} rewritten as it counts the original's");
                text.Value.Should().Be(originalText.Value, $"poppler extracts the text of {file} rewritten as it extracts the original's");
            }

            RepairsNoMoreThan(pageCount, originalPageCount, path, $"pdfinfo reads {file} rewritten");
            RepairsNoMoreThan(text, originalText, path, $"pdftotext reads {file} rewritten");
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

        var mutool = new MutoolReferee(referee);
        var poppler = new PopplerReferee(referee);
        var mutoolVersion = await mutool.VersionAsync(written);
        var popplerVersion = await poppler.VersionAsync(written);

        mutoolVersion.Value.Should().Be(result.Version, $"MuPDF reads the version {file} rewritten names");
        popplerVersion.Value.Should().Be(result.Version, $"poppler reads the version {file} rewritten names");
        RepairsNoMoreThan(mutoolVersion, await mutool.VersionAsync(file), referee.Map(written), $"mutool reads {file} rewritten");
        RepairsNoMoreThan(popplerVersion, await poppler.VersionAsync(file), referee.Map(written), $"pdfinfo reads {file} rewritten");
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

        var mutoolVersion = await new MutoolReferee(referee).VersionAsync(written);
        var popplerVersion = await new PopplerReferee(referee).VersionAsync(written);

        mutoolVersion.Value.Should().Be("1.7");
        mutoolVersion.Repairs.Should().BeEmpty("MuPDF reads the rewrite as written");
        popplerVersion.Value.Should().Be("1.7");
        popplerVersion.Repairs.Should().BeEmpty("poppler reads the rewrite as written");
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

    /// <summary>
    /// Holds what a referee repaired in a rewrite to what it repaired in the original: nothing where it read the original
    /// as written, and otherwise no more lines, none of them about the table, the trailer or the offsets the rewrite owns.
    /// </summary>
    /// <remarks>
    /// The rewrite copies content streams as they are, so a content stream poppler finds fault with in the original it finds
    /// the same fault with in the rewrite, at another offset: the lines are counted, not compared. The file's name, which
    /// MuPDF repeats in a message, is no complaint: a corpus name may hold "xref" or "trailer".
    /// </remarks>
    private static void RepairsNoMoreThan<T>(RefereeAnswer<T> rewrite, RefereeAnswer<T> original, string path, string reads)
    {
        var said = string.Join('\n', rewrite.Repairs);

        rewrite.Repairs.Count.Should().BeLessThanOrEqualTo(original.Repairs.Count, $"{reads} with no more repair than the original:\n{said}");
        rewrite.Repairs.Where(line => StructuralRepair().IsMatch(line.Replace(path, "the file", StringComparison.Ordinal))).Should().BeEmpty($"{reads} with nothing to repair in its table or trailer");
    }

    /// <summary>qpdf's exit codes in order of severity: 0 clean, 3 warnings, 2 errors.</summary>
    internal static int Rank(long? exitCode) => exitCode switch
    {
        0 => 0,
        3 => 1,
        _ => 2,
    };

    /// <summary>The faults qpdf reports, warnings and errors: a rewrite may say as a warning what the original said as an error.</summary>
    internal static int Warnings(string said) => FaultLine().Count(said);

    [GeneratedRegex("WARNING|ERROR:", RegexOptions.CultureInvariant)]
    private static partial Regex FaultLine();

    [GeneratedRegex("xref|reconstruct|damaged|startxref|trailer", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    internal static partial Regex StructuralComplaint();

    /// <summary>What poppler and MuPDF say when they rebuild a table or look for a trailer — <c>Couldn't read xref
    /// table</c>, <c>try to reconstruct</c>, <c>trying to repair broken xref</c>, <c>cannot find startxref</c>. poppler's
    /// <c>Invalid XRef entry</c> is not one: it names a reference into no object, which the rewrite copies from the
    /// content as it is.</summary>
    [GeneratedRegex("xref(?! entry)|reconstruct|repair|startxref|trailer", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StructuralRepair();

    [GeneratedRegex(@"PDF version:\s+(\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionLine();
}
