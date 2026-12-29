using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>What an imposition holds follows the heaviest page. In the <see cref="TimingCollection"/>: it measures the heap of the whole process.</summary>
[Collection(TimingCollection.Name)]
public sealed class ImpositionMemoryTests
{
    /// <summary>What the write may hold at its end over what it held after a tenth of it, on the journal's 1,000 pages: some numbers for each page.</summary>
    private const long Held = 1024 * 1024;

    [Fact]
    public void Imposing_a_thousand_pages_holds_memory_flat()
    {
        var token = TestContext.Current.CancellationToken;
        using var document = new PdfReader().Open(Corpus.PathOf("documents/stress/reportlab-journal-1000-pages.pdf"));
        var imposer = new PdfImposer(options => options.AsGrid(2, 2));
        var plan = imposer.Analyze(document, cancellationToken: token);
        using var measured = new CheckpointStream(long.MaxValue, []);
        _ = imposer.Write(plan, measured, cancellationToken: token);
        var length = measured.Length;
        using var output = new CheckpointStream(length, [10, 25, 50, 75, 90]);

        _ = imposer.Write(plan, output, cancellationToken: token);

        TestContext.Current.TestOutputHelper?.WriteLine($"{length:N0} B written; the retained heap at each checkpoint: {string.Join(", ", output.Checkpoints.Select(held => $"{held:N0}"))}.");
        (output.Checkpoints.Max() - output.Checkpoints[0]).Should().BeLessThan(Held);
    }
}
