using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Every committed document with a line stamped on every page, put to poppler and to qpdf (M09, slice 1): <c>pdftotext</c> finds
/// the words each page had and the stamp's, and <c>qpdf --check</c> has no complaint it did not have of the original.
/// </summary>
[Collection(RefereeCollection.Name)]
public class PopplerStampRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    /// <summary>What poppler cannot open as it came, and so has nothing to compare with (<see cref="PopplerRefereeTests"/>).</summary>
    private const string Unopenable = "poppler cannot open the original";

    private readonly PopplerReferee _poppler = new(referee);

    public static TheoryData<string> Documents => StampedOutput.Documents;

    public static TheoryData<string> DocumentsWithText => StampedOutput.DocumentsWithText;

    [Theory]
    [MemberData(nameof(DocumentsWithText))]
    public async Task A_stamped_page_says_its_words_and_the_stamp(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(A_stamped_page_says_its_words_and_the_stamp)), $"{file}: {entry.Expect.Unsupported}");
        var (path, unverified) = StampedOutput.Write(output, file, "stamp-poppler", PdfSaveMode.FullRewrite);

        var before = await WordsAsync(file);
        var after = await WordsAsync(path);
        after.Should().NotBeNull($"poppler opens {file} stamped");

        foreach (var text in (entry.Expect.TextContains ?? []).Select(text => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))))
        {
            // The manifest says what our own extraction finds; poppler may break or order the original's words otherwise.
            if (before is null || Said(before).Contains(text, StringComparison.Ordinal))
            {
                Said(after!).Should().Contain(text);
            }
        }

        Assert.SkipWhen(before is null, Unopenable);

        // Where the table of a file is lost, poppler may take an object as it was before an update: what it reads of our own rewrite is then
        // what the stamp was added to.
        if (before!.Zip(after!).Any(static page => page.First.Except(page.Second).Any()) && StampedOutput.RewriteRepaired(output, file) is { } rewritten)
        {
            before = await WordsAsync(rewritten);
        }

        StampedOutput.ShouldSayTheirWordsAndTheStamp(file, before!, after!, unverified);
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task Qpdf_finds_no_more_fault_with_a_stamped_document(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (rewritten, _) = StampedOutput.Write(output, file, "stamp-qpdf-full", PdfSaveMode.FullRewrite);
        var (updated, _) = StampedOutput.Write(output, file, "stamp-qpdf-update", PdfSaveMode.Incremental);
        var original = await CheckAsync(file);

        foreach (var path in new[] { rewritten, updated })
        {
            var (rank, said) = await CheckAsync(path);
            rank.Should().BeLessThanOrEqualTo(original.Rank, $"qpdf reads {file} stamped no worse than the original:\n{said}");
        }
    }

    public static TheoryData<string> DocumentsToUpdate => StampedOutput.DocumentsToUpdate;

    [Theory]
    [MemberData(nameof(DocumentsToUpdate))]
    public async Task A_stamp_put_again_is_said_once_with_its_new_words(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            var path = StampedOutput.WriteUpdated(output, file, "stamp-again", "CHANGED 43", mode);
            var pages = await WordsAsync(path);
            pages.Should().NotBeNull().And.AllSatisfy(words =>
            {
                words.Should().NotContain("MARKED");
                words.Where(word => word == "CHANGED").Should().ContainSingle();
            }, $"{file}, {mode}");
            (await CheckAsync(path)).Rank.Should().BeLessThanOrEqualTo((await CheckAsync(file)).Rank);
        }
    }

    [Theory]
    [MemberData(nameof(DocumentsToUpdate))]
    public async Task A_document_whose_marks_were_removed_says_and_shows_what_it_did(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var before = (await WordsAsync(file))!;
        var shown = await ShownAsync(file, $"original-{file.Replace('/', '_')}");

        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            var path = StampedOutput.WriteUpdated(output, file, "stamp-removed", other: null, mode);
            (await WordsAsync(path)).Should().BeEquivalentTo(before, options => options.WithStrictOrdering(), $"{file}, {mode}");
            (await ShownAsync(path, Path.GetFileNameWithoutExtension(path))).AsSpan().SequenceEqual(shown).Should().BeTrue($"poppler draws the first page of {file} as it did, {mode}");
            (await CheckAsync(path)).Rank.Should().BeLessThanOrEqualTo((await CheckAsync(file)).Rank);
        }

        async Task<byte[]> ShownAsync(string path, string name)
        {
            var (exitCode, _, stderr) = await referee.RunAsync("pdftoppm", "-r", "36", "-singlefile", "-f", "1", "-l", "1", referee.Map(path), $"{RefereeOutput.MountPoint}/{name}");
            exitCode.Should().Be(0, stderr);
            return await File.ReadAllBytesAsync(output.PathOf($"{name}.ppm"), TestContext.Current.CancellationToken);
        }
    }

    public static TheoryData<string> DamagedDocuments => StampedOutput.DamagedDocuments;

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public async Task Poppler_shows_a_mark_on_the_pages_whose_content_is_damaged(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (path, under) = StampedOutput.WriteSquared(output, file, "stamp-damaged-poppler");

        foreach (var page in under)
        {
            var name = $"{Path.GetFileNameWithoutExtension(path)}-{page}";
            var number = $"{page + 1}";
            var (exitCode, _, stderr) = await referee.RunAsync("pdftoppm", "-r", "72", "-cropbox", "-singlefile", "-f", number, "-l", number, referee.Map(path), $"{RefereeOutput.MountPoint}/{name}");
            exitCode.Should().Be(0, $"poppler draws page {page} of {file} stamped: {stderr}");
            PaintedOf(await File.ReadAllBytesAsync(output.PathOf($"{name}.ppm"), TestContext.Current.CancellationToken))
                .Should().BeGreaterThanOrEqualTo(StampedOutput.ShownAtLeast, $"poppler shows the mark on page {page} of {file}");
        }
    }

    public static TheoryData<string> LabeledDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect.PageLabels is not null && !document.Expect.Encrypted && document.Expect.CatalogRecoverable && !document.Expect.PagesLost)];

    /// <summary>The labels are the manifest's, which <see cref="PageLabelPdfJsRefereeTests"/> holds pdf.js to.</summary>
    [Theory]
    [MemberData(nameof(LabeledDocuments))]
    public async Task Pdftotext_finds_on_each_page_the_footer_pdf_js_labels_predict(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = StampedOutput.WriteFooter(output, file);
        var labels = Corpus.Get(file).Expect.PageLabels!;
        var pages = await WordsAsync(path);
        pages.Should().NotBeNull($"poppler opens {file} with a footer").And.HaveCount(labels.Length);

        for (var i = 0; i < labels.Length; i++)
        {
            string.Join(' ', pages![i]).Should().Contain($"{labels[i]} — {i + 1}/{labels.Length}".TrimStart(), $"page {i} of {file} says its label");
        }
    }

    /// <summary>Gives the share of the square of 40 points in the lower left corner of a page drawn at a pixel a point that is magenta, its blended edges left out.</summary>
    private static double PaintedOf(byte[] ppm)
    {
        // "P6", the width and the height, 255, each followed by one white space, then three bytes a pixel.
        var fields = Encoding.ASCII.GetString(ppm, 0, Math.Min(ppm.Length, 40)).Split((char[]?)null, 5);
        var (width, height) = (int.Parse(fields[1], CultureInfo.InvariantCulture), int.Parse(fields[2], CultureInfo.InvariantCulture));
        var start = ppm.Length - (width * height * 3);
        var painted = 0;

        for (var y = height - 39; y < height - 1; y++)
        {
            for (var x = 1; x < 39; x++)
            {
                var pixel = start + (((y * width) + x) * 3);
                painted += ppm[pixel] > 200 && ppm[pixel + 1] < 60 && ppm[pixel + 2] > 200 ? 1 : 0;
            }
        }

        return painted / (38.0 * 38);
    }

    private static string Said(IReadOnlyList<string[]> pages) => string.Join(' ', pages.SelectMany(words => words));

    /// <summary>Gives what <c>qpdf --check</c> concludes, from no fault to errors, and what it said.</summary>
    private async Task<(int Rank, string Said)> CheckAsync(string path)
    {
        var (exitCode, stdout, stderr) = await referee.RunAsync("qpdf", "--check", referee.Map(path));
        return (RewriteRefereeTests.Rank(exitCode), stdout + stderr);
    }

    /// <summary>Gives the words of each page, in the order of its content, or null where poppler cannot open the document.</summary>
    private async Task<IReadOnlyList<string[]>?> WordsAsync(string path)
    {
        var (exitCode, text, _) = await referee.RunAsync("pdftotext", "-raw", "-enc", "UTF-8", referee.Map(path), "-");

        // Each page ends in a form feed.
        return exitCode == 0 ? [.. text.Split('\f')[..^1].Select(page => page.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))] : null;
    }
}
