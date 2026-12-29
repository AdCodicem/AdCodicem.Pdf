using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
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
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable)];

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public async Task A_rewritten_document_reads_no_worse_than_its_original_and_its_structure_with_no_complaint(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_rewritten_document_reads_no_worse_than_its_original_and_its_structure_with_no_complaint)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (written, result) = await RewriteAsync(file);

        if (entry.Expect.PagesLost)
        {
            await PagesLostAsync(referee, file, written, result, "rewritten");
            return;
        }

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

        await PopplerReadsAsItReadsTheOriginalAsync(referee, file, written, "rewritten");

        var (info, infoOut, infoErr) = await referee.RunAsync("pdfinfo", path);
        var (originalInfo, _, _) = await referee.RunAsync("pdfinfo", original);

        if (originalInfo == 0)
        {
            info.Should().Be(0, $"poppler reads {file} rewritten as it reads the original: {infoErr}");
        }

        if (info == 0)
        {
            VersionLine().Match(infoOut).Groups[1].Value.Should().Be(result.Version.Value, $"poppler reads the version {file} rewritten names");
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

        mutoolVersion.Value.Should().Be(result.Version.Value, $"MuPDF reads the version {file} rewritten names");
        popplerVersion.Value.Should().Be(result.Version.Value, $"poppler reads the version {file} rewritten names");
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
        using var document = new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken);
        var written = output.PathOf("rewrite-catalog-version-lower.pdf");

        await using (var stream = File.Create(written))
        {
            document.Save(stream, cancellationToken: TestContext.Current.CancellationToken).Diagnostics.Contains(Diagnostics.PdfDiagnosticCode.WriteCatalogVersionDropped).Should().BeTrue();
        }

        var mutoolVersion = await new MutoolReferee(referee).VersionAsync(written);
        var popplerVersion = await new PopplerReferee(referee).VersionAsync(written);

        mutoolVersion.Value.Should().Be("1.7");
        mutoolVersion.Repairs.Should().BeEmpty("MuPDF reads the rewrite as written");
        popplerVersion.Value.Should().Be("1.7");
        popplerVersion.Repairs.Should().BeEmpty("poppler reads the rewrite as written");
    }

    /// <summary>
    /// Holds a save of a document whose page tree the index lost (<see cref="CorpusExpectation.PagesLost"/>) to what it
    /// says: the save reports the loss, and the file written has no page poppler finds, where it scans the original for its
    /// pages (#869).
    /// </summary>
    internal static async Task PagesLostAsync(RefereeContainer referee, string file, string written, PdfSaveResult result, string how)
    {
        result.Diagnostics.Contains(PdfDiagnosticCode.WritePagesLost).Should().BeTrue($"the save of {file} {how} says the file written has no page");
        var pageCount = await new PopplerReferee(referee).PageCountAsync(written);
        (pageCount.Value ?? 0).Should().Be(0, $"poppler finds no page in {file} {how}, a save writing what the reader reads");
    }

    /// <summary>
    /// Holds poppler's reading of <paramref name="written"/>, made from <paramref name="file"/>, to its reading of the
    /// original: the same pages and the same text, where it read the original without reconstructing it, and no more repair.
    /// </summary>
    /// <param name="referee">The container poppler runs in.</param>
    /// <param name="file">The corpus document written from.</param>
    /// <param name="written">The output, a file of the output directory.</param>
    /// <param name="how">What the save did, for the messages: <c>rewritten</c>, <c>rewritten in 2.0</c>, <c>updated</c>.</param>
    /// <param name="keepsTheOriginalsBytes">
    /// Whether the output keeps the original's bytes, as an update does: a fault poppler finds in them — a stream's lying
    /// length, an entry it cannot parse — it finds again in the output, as often and in the words its reading of the
    /// revision makes it, and a stream that runs to the end of the file runs into the bytes appended. So an original
    /// poppler read with no repair is held to an update read with none; one it repaired, to no structural repair where it
    /// made none; one whose index the library rebuilt, to its pages and its text alone.
    /// </param>
    internal static async Task PopplerReadsAsItReadsTheOriginalAsync(RefereeContainer referee, string file, string written, string how, bool keepsTheOriginalsBytes = false)
    {
        var poppler = new PopplerReferee(referee);
        var path = referee.Map(written);
        var originalPageCount = await poppler.PageCountAsync(file);

        if (originalPageCount.Value is null)
        {
            return;
        }

        var pageCount = await poppler.PageCountAsync(written);
        var originalText = await poppler.TextAsync(file);
        var text = await poppler.TextAsync(written);

        // The pages and the text of an original poppler reconstructed are its recovery's, not the file's.
        if (!RefereeRepairs.PopplerReconstructed(originalPageCount.Repairs) && !RefereeRepairs.PopplerReconstructed(originalText.Repairs))
        {
            pageCount.Value.Should().Be(originalPageCount.Value, $"poppler counts the pages of {file} {how} as it counts the original's");
            text.Value.Should().Be(originalText.Value, $"poppler extracts the text of {file} {how} as it extracts the original's");
        }

        // An update of a file whose index the library rebuilt appends a table of its recovery, whole: poppler, which
        // recovered the original in silence, then trusts the lying lengths it had scanned past, and reads the original's
        // streams into the appended bytes. Its pages and its text, above, are what the update is held to: of a rebuilt file,
        // poppler either repaired the original's structure, which leaves its repairs unchecked anyway, or recovered it in
        // silence, which gives no baseline to hold the update's to — so every rebuilt file is left out, on purpose.
        if (keepsTheOriginalsBytes && Corpus.Get(file).Expect.IndexRebuilt)
        {
            return;
        }

        RepairsNoMoreThan(pageCount, originalPageCount, path, $"pdfinfo reads {file} {how}", keepsTheOriginalsBytes);
        RepairsNoMoreThan(text, originalText, path, $"pdftotext reads {file} {how}", keepsTheOriginalsBytes);
    }

    private async Task<(string Written, PdfSaveResult Result)> RewriteAsync(string file)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file));
        var written = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"rewrite-{file.Replace('/', '_')}"));
        PdfSaveResult result;

        await using (var stream = File.Create(written))
        {
            result = document.Save(stream, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        }

        return (written, result);
    }

    /// <summary>
    /// Holds what a referee repaired in a rewrite to what it repaired in the original: nothing where it read the original
    /// as written, and otherwise no more lines, none of them about the table, the trailer or the offsets the rewrite owns.
    /// An update, which keeps the original's faults, is held to nothing where the referee read the original with no repair,
    /// and otherwise to no structural repair where the original drew none.
    /// </summary>
    /// <remarks>
    /// The rewrite copies content streams as they are, so a content stream poppler finds fault with in the original it finds
    /// the same fault with in the rewrite, at another offset: the lines are counted, not compared. The file's name, which
    /// MuPDF repeats in a message, is no complaint: a corpus name may hold "xref" or "trailer".
    /// </remarks>
    internal static void RepairsNoMoreThan<T>(RefereeAnswer<T> rewrite, RefereeAnswer<T> original, string path, string reads, bool keepsTheOriginalsBytes = false)
    {
        var said = string.Join('\n', rewrite.Repairs);

        if (!keepsTheOriginalsBytes)
        {
            rewrite.Repairs.Count.Should().BeLessThanOrEqualTo(original.Repairs.Count, $"{reads} with no more repair than the original:\n{said}");
        }
        else if (original.Repairs.Count == 0)
        {
            rewrite.Repairs.Should().BeEmpty($"{reads} with nothing to repair, as in the original:\n{said}");
        }
        else if (original.Repairs.Any(line => StructuralRepair().IsMatch(line)))
        {
            return;
        }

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
