using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what a repair costs on the 1000-page journal (M05 slice 5): its analysis, then its application in each mode.</summary>
/// <remarks>
/// <see cref="Analyze"/> plans the repair of a document opened once in the setup, whose objects the reader has cached by
/// then: a structural validation, the revision history and the signatures, the last two kept by the document after the
/// first call. <see cref="ApplyConservatively"/> and <see cref="ApplyRebuilding"/> apply the plan made in the setup into a
/// stream that keeps nothing: the remedies recorded in the change set, the save, and the remedies taken back. Over the
/// journal as ReportLab wrote it, the plan is empty: a conservative repair copies the file, a rebuild writes it anew. Over
/// the journal whose <c>startxref</c> names its first byte, the reader rebuilds the index as the document opens and the
/// plan rebuilds it: a conservative repair copies the file and appends a section listing every object, a rebuild writes
/// the document anew.
/// </remarks>
[MemoryDiagnoser]
public class RepairBenchmarks
{
    private static readonly PdfReader Reader = new();

    private static readonly PdfRepairer Conservative = new();
    private static readonly PdfRepairer Rebuild = new(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
    private PdfDocument? _document;
    private PdfRepairPlan? _plan;

    [Params("intact", "startxref-wrong")]
    public string Damage { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        var bytes = File.ReadAllBytes(Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf"));
        _document = Reader.Open(Damage == "intact" ? bytes : StartXRefWrong(bytes));
        _plan = Conservative.Analyze(_document);
    }

    [GlobalCleanup]
    public void Cleanup() => _document?.Dispose();

    [Benchmark(Description = "Analyze the repair")]
    public int Analyze() => Conservative.Analyze(_document!).Remedies.Count;

    [Benchmark(Description = "Apply the plan conservatively")]
    public long ApplyConservatively() => Conservative.Apply(_plan!, Stream.Null).BytesWritten;

    [Benchmark(Description = "Apply the plan as a rebuild")]
    public long ApplyRebuilding() => Rebuild.Apply(_plan!, Stream.Null).BytesWritten;

    /// <summary>The file with the offset its last <c>startxref</c> gives written as zeros: no section is found there.</summary>
    internal static byte[] StartXRefWrong(byte[] bytes)
    {
        var damaged = (byte[])bytes.Clone();
        var keyword = Encoding.ASCII.GetBytes("startxref");
        var at = damaged.AsSpan().LastIndexOf(keyword) + keyword.Length;

        while (damaged[at] is (byte)'\r' or (byte)'\n' or (byte)' ')
        {
            at++;
        }

        for (; damaged[at] is >= (byte)'0' and <= (byte)'9'; at++)
        {
            damaged[at] = (byte)'0';
        }

        return damaged;
    }
}
