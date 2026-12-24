using System.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's acceptance on the largest remote documents, split. In the <see cref="TimingCollection"/>: it measures the heap of the
/// whole process, which a test running beside it would move.
/// </summary>
[Collection(TimingCollection.Name)]
public sealed partial class CorpusSplitTests
{
    private const long Megabyte = 1024 * 1024;

    /// <summary>
    /// The most the retained heap may stand above what it was before the document was opened, once the parts are found and
    /// while they are written: about twice the 16.4 MB measured on 2026-12-24 on the United States Code, a file of 37.6 MB.
    /// </summary>
    private const long Ceiling = 32 * Megabyte;

    /// <summary>
    /// The largest remote documents once fetched, how long a part of each may be, or 0 where its bookmarks cut it, and the
    /// most a write may hold beyond the plan. The volume of 1902 is a file of 146.7 MB whose heaviest page, split alone, is
    /// one of 2,236,223 bytes: that is its bound, whether its parts are of 8 MB or of 128. A write held 0.9 MB of it on
    /// 2026-12-24. The pages of the United States Code are light, and a part has thousands: its bound is twice the 6.3 MB
    /// measured, a few numbers for each object copied. The guide to Kernel's is twice the 10.9 MB measured by hand on its 12
    /// parts, 7 MB by this test on 2026-12-24.
    /// </summary>
    public static TheoryData<string, long, long> Largest
    {
        get
        {
            const string scan = "remote/usgs/omnipage-usgs-professional-paper-1-1902.pdf";
            var fetched = Corpus.PathsWhere(static _ => true).ToHashSet();
            var data = new TheoryData<string, long, long>();

            foreach (var row in new[]
            {
                (File: "remote/govinfo/us-code-2023-title42.pdf", Most: 32 * Megabyte, Held: 12 * Megabyte),
                (File: scan, Most: 8 * Megabyte, Held: 2_236_223),
                (File: scan, Most: 128 * Megabyte, Held: 2_236_223),
                (File: "remote/opf-format-corpus/pdfmaker81-word-va-kernel-systems-guide.pdf", Most: 0, Held: 22 * Megabyte),
            })
            {
                if (fetched.Contains(row.File))
                {
                    data.Add(row.File, row.Most, row.Held);
                }
            }

            return data;
        }
    }

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(Largest))]
    public void Splitting_the_largest_documents_holds_its_budget(string file, long most, long held)
    {
        var token = TestContext.Current.CancellationToken;
        var before = CheckpointStream.Retained();
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));
        var splitter = new PdfSplitter(options => (most == 0 ? options.SplitByOutline() : options.SplitBySize(most)).TakeCertifiedParts());
        var clock = Stopwatch.StartNew();

        var plan = splitter.Analyze(document, cancellationToken: token);
        var written = splitter.Write(plan, PdfSplitOutput.To(_ => Stream.Null), cancellationToken: token);
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "the corpus's budget for one operation on a document (#193)");

        // Written again, the heap measured each twentieth of a part.
        var planned = CheckpointStream.Retained();
        var outputs = new List<CheckpointStream>();
        _ = splitter.Write(
            plan,
            PdfSplitOutput.To(part =>
            {
                outputs.Add(new CheckpointStream(written.Parts[part.Index].BytesWritten, [.. Enumerable.Range(1, 20).Select(static twentieth => twentieth * 5)]));
                return outputs[^1];
            }),
            cancellationToken: token);
        var peak = outputs.Max(output => output.Checkpoints.Max());

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{file}: {written.Parts.Count} parts, the longest of {written.Parts.Max(part => part.BytesWritten):N0} B; the retained heap {planned - before:N0} B over what it was, {peak - planned:N0} B more while writing.");
        written.Parts.Should().OnlyContain(part => most == 0 || part.BytesWritten <= most).And.HaveCountGreaterThan(1);
        plan.Parts.SelectMany(part => part.Pages.Select(page => (int)page)).Should().Equal(Enumerable.Range(0, document.Pages.Count));
        (peak - before).Should().BeLessThan(Ceiling, "a split holds the document's indexes, not its content");
        (peak - planned).Should().BeLessThan(held, "what a write holds follows the heaviest page, not the part nor the file");
    }
}
