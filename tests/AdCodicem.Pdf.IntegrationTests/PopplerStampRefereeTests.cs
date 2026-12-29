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
