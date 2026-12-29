using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's third slice, then its acceptance through the assembly service, held to qpdf and poppler: each committed document's
/// pages, extracted in two halves, or one by one, and joined back into one document, give a file qpdf's <c>--check</c> finds no
/// more fault with than the original, whose text pdftotext extracts as it extracts the original's, page by page.
/// </summary>
/// <remarks>
/// The documents are written first, then judged in one run of the container — a script over the list of pairs —, not one
/// run each: the step's time bound is the project's CPU budget, and starting a referee costs more than judging a small file.
/// </remarks>
[Collection(RefereeCollection.Name)]
public class PageCopyRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    private const string Script = """
        while IFS='|' read -r name original joined; do
          qpdf --check "$original" > /dev/null 2>&1; oc=$?
          qpdf --check "$joined" > /dev/null 2>&1; jc=$?
          pdftotext -enc UTF-8 "$original" /tmp/original.txt 2> /tmp/original.err; ot=$?
          pdftotext -enc UTF-8 "$joined" /tmp/joined.txt 2> /dev/null; jt=$?
          same=0; cmp -s /tmp/original.txt /tmp/joined.txt && same=1
          quiet=1; test -s /tmp/original.err && quiet=0
          echo "$name|$oc|$jc|$ot|$jt|$same|$quiet"
        done < "$1"
        """;

    [Fact]
    public Task Pages_extracted_in_two_halves_and_joined_back_read_as_the_original() =>
        JudgeAsync("copy", JoinHalves);

    /// <summary>
    /// M06's acceptance through the assembly service: every page extracted alone, and the pages joined back, one part each
    /// (<see cref="AssemblyRoundTrips.ExtractAndRejoin"/>; <c>CorpusAssemblyTests.Extracting_and_rejoining_every_page_changes_nothing_visible</c>).
    /// </summary>
    [Fact]
    public Task Pages_extracted_one_by_one_and_joined_back_by_the_assembler_read_as_the_original() =>
        JudgeAsync("rejoin", AssemblyRoundTrips.ExtractAndRejoin);

    /// <summary>
    /// Writes each committed document's pages joined back by <paramref name="join"/>, then has qpdf and pdftotext judge them
    /// against the originals in one run of the container.
    /// </summary>
    private async Task JudgeAsync(string prefix, Func<string, PdfReaderOptions, CancellationToken, byte[]> join)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var list = new StringBuilder();

        foreach (var file in Corpus.PathsWhere(document =>
                     document.Origin != "remote" && document.Expect.Pages is > 0 && document.Expect.CatalogRecoverable && !document.Expect.Encrypted))
        {
            var options = CorpusOptions.For(Corpus.Get(file));
            var joined = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"{prefix}-{file.Replace('/', '_')}"));
            await File.WriteAllBytesAsync(joined, join(Corpus.PathOf(file), options, token), token);
            list.Append(file).Append('|').Append(RefereeContainer.PathInContainer(file)).Append('|').Append(referee.Map(joined)).Append('\n');
        }

        var listed = output.PathOf($"{prefix}-list.txt");
        await File.WriteAllTextAsync(listed, list.ToString(), token);
        var (exitCode, stdout, stderr) = await referee.RunAsync("sh", "-c", Script, "judge", referee.Map(listed));
        exitCode.Should().Be(0, stderr);

        var faults = new List<string>();
        var judged = 0;

        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split('|');
            var (name, originalCheck, joinedCheck, originalText, joinedText, same, quiet) =
                (fields[0], int.Parse(fields[1], CultureInfo.InvariantCulture), int.Parse(fields[2], CultureInfo.InvariantCulture), fields[3], fields[4], fields[5], fields[6]);
            judged++;

            if (Rank(joinedCheck) > Rank(originalCheck))
            {
                faults.Add($"{name}: qpdf --check exits {joinedCheck} on the pages joined back, {originalCheck} on the original");
            }

            // An original poppler complained of — a repair, a reconstruction — gives no text to hold the copy to.
            if (originalText == "0" && quiet == "1" && (joinedText != "0" || same != "1"))
            {
                faults.Add($"{name}: pdftotext extracts another text from the pages joined back");
            }
        }

        judged.Should().Be(list.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Length, "every document is judged");
        faults.Should().BeEmpty();
    }

    /// <summary>The document's pages extracted in two halves, then joined back by the assembly's core.</summary>
    private static byte[] JoinHalves(string path, PdfReaderOptions options, CancellationToken cancellationToken)
    {
        using var document = new PdfReader(options).Open(path, cancellationToken: cancellationToken);
        var count = document.Pages.Count;
        var half = count / 2;
        using var first = Extract(document, 0, half, options);
        using var second = Extract(document, half, count - half, options)!;
        var parts = new List<PageAssemblyWriter.Part>();

        if (first is not null)
        {
            parts.Add(new(first, [.. Enumerable.Range(0, half)]));
        }

        parts.Add(new(second, [.. Enumerable.Range(0, count - half)]));
        var written = new MemoryStream();
        _ = PageAssemblyWriter.Write(parts, written, null, default);
        return written.ToArray();
    }

    /// <summary>qpdf's exit codes, from the best: 0 for no fault, 3 for warnings, 2 for errors.</summary>
    private static int Rank(int exitCode) => exitCode switch
    {
        0 => 0,
        3 => 1,
        _ => 2,
    };

    private static PdfDocument? Extract(PdfDocument document, int start, int count, PdfReaderOptions options)
    {
        if (count == 0)
        {
            return null;
        }

        // The pages are compared, not the signatures: a certified document is extracted all the same.
        var written = new MemoryStream();
        _ = document.Pages.Extract(
            written, [.. Enumerable.Range(start, count).Select(index => (PdfPageIndex)index)], new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return new PdfReader(options).Open(written.ToArray());
    }
}
