using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every corpus document the library updates incrementally to qpdf and poppler, running in a container, beside the
/// document it was updated from: qpdf reports nothing on the update it did not report on the original, and counts the same
/// pages (M03, slice 6); poppler counts the same pages and extracts the same text, with no more repair (#669).
/// </summary>
/// <remarks>
/// An update leaves the original's bytes as they are, faults and all: qpdf's verdict on it is held to its verdict on the
/// original, never to a clean one, and a structural complaint is one only where the original drew none.
/// </remarks>
[Collection(RefereeCollection.Name)]
public partial class IncrementalRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> UpdatableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(UpdatableDocuments))]
    public async Task Qpdf_reports_nothing_on_an_update_it_did_not_report_on_the_original(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Qpdf_reports_nothing_on_an_update_it_did_not_report_on_the_original)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = IncrementalOutput.Write(output, file);
        var path = referee.Map(written);
        var original = RefereeContainer.PathInContainer(file);

        var (originalCheck, originalOut, originalErr) = await referee.RunAsync("qpdf", "--check", original);
        var (check, stdout, stderr) = await referee.RunAsync("qpdf", "--check", path);
        var said = Said(stdout + stderr, path);
        var saidBefore = Said(originalOut + originalErr, original);

        var reconstructed = RefereeRepairs.QpdfReconstructed(saidBefore);

        Rank(check).Should().BeLessThanOrEqualTo(Rank(originalCheck), $"qpdf reads {file} updated no worse than the original:\n{said}");

        if (!reconstructed)
        {
            WarningLine().Count(said).Should().BeLessThanOrEqualTo(WarningLine().Count(saidBefore), $"qpdf finds no more fault with {file} updated:\n{said}");
        }

        if (!StructuralComplaint().IsMatch(saidBefore))
        {
            StructuralComplaint().IsMatch(said).Should().BeFalse($"qpdf reads the section and trailer appended to {file} as written:\n{said}");
        }

        var (originalCount, originalPages, _) = await referee.RunAsync("qpdf", "--show-npages", original);

        if (originalCount is 0 or 3 && !reconstructed)
        {
            var (_, pages, _) = await referee.RunAsync("qpdf", "--show-npages", path);
            pages.Trim().Should().Be(originalPages.Trim(), $"{file} updated keeps its pages");
        }
    }

    [Theory]
    [MemberData(nameof(UpdatableDocuments))]
    public async Task Poppler_counts_the_pages_and_extracts_the_text_of_an_update_as_of_the_original(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Poppler_counts_the_pages_and_extracts_the_text_of_an_update_as_of_the_original)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = IncrementalOutput.Write(output, file, "poppler-update", out var result);

        if (entry.Expect.PagesLost)
        {
            await RewriteRefereeTests.PagesLostAsync(referee, file, written, result, "updated");
            return;
        }

        await RewriteRefereeTests.PopplerReadsAsItReadsTheOriginalAsync(referee, file, written, "updated", keepsTheOriginalsBytes: true);
    }

    /// <summary>What qpdf said, its file names — which a corpus name may make look like a complaint — and its progress lines left out.</summary>
    private static string Said(string text, string path) =>
        string.Join('\n', text.Split('\n').Where(line => !line.StartsWith("checking ", StringComparison.Ordinal))).Replace(path, "the file", StringComparison.Ordinal);

    /// <summary>qpdf's exit codes in order of severity: 0 clean, 3 warnings, 2 errors.</summary>
    private static int Rank(long? exitCode) => exitCode switch
    {
        0 => 0,
        3 => 1,
        _ => 2,
    };

    [GeneratedRegex("WARNING", RegexOptions.CultureInvariant)]
    private static partial Regex WarningLine();

    [GeneratedRegex("xref|reconstruct|damaged|startxref|trailer", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StructuralComplaint();
}
