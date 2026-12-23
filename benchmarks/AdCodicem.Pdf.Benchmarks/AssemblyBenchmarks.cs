using System.Text.Json;
using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures M06's assembly (#890): merging committed documents given as files, each opened again for each pass and one at
/// a time, against the same documents held open by the caller; and extracting twenty pages of the corpus's largest
/// document. <c>CorpusAssemblyTests.Budgets</c> holds the retained heap of the merge to its budget; this measures its time
/// and what it allocates.
/// </summary>
/// <remarks>
/// A part given as a file costs one open more than a part held: three in all, one for the plan and one for each pass of
/// the write. That open is the price of holding one part at a time rather than every part the plan names.
/// </remarks>
[MemoryDiagnoser]
public class AssemblyBenchmarks
{
    private readonly PdfAssembler _assembler = new(new PdfAssemblyOptions { CertifiedParts = PdfCertifiedPartPolicy.Insist });
    private IPdfAssemblyPlan _fromFiles = null!;
    private IPdfAssemblyPlan _held = null!;
    private List<PdfDocument> _documents = null!;
    private PdfDocument _largest = null!;
    private PdfPageIndex[] _twenty = null!;

    [Params(10, 50)]
    public int Documents { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var files = Assembled(Documents);
        _fromFiles = _assembler.Analyze([.. files.Select(file => PdfAssemblyPart.FromFile(file))]);
        _documents = [.. files.Select(file => new PdfReader().Open(file))];
        _held = _assembler.Analyze([.. _documents.Select(document => PdfAssemblyPart.FromDocument(document))]);
        _largest = new PdfReader().Open(Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf"));
        _twenty = [.. Enumerable.Range(0, 20).Select(i => (PdfPageIndex)(i * 50))];
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (var document in _documents)
        {
            document.Dispose();
        }

        _largest.Dispose();
    }

    [Benchmark(Baseline = true)]
    public int MergeHeldDocuments() => _assembler.Write(_held, Stream.Null).Entries.Count;

    [Benchmark]
    public int MergeFilesOneAtATime() => _assembler.Write(_fromFiles, Stream.Null).Entries.Count;

    [Benchmark]
    public long ExtractTwentyPagesOfTheLargest() => _largest.Pages.Extract(Stream.Null, _twenty).BytesWritten;

    /// <summary>
    /// Gives the first <paramref name="count"/> committed documents the manifest lists that assemble with the default
    /// options: those <c>CorpusAssemblyTests.Budgets</c> merges, in the same order.
    /// </summary>
    private static List<string> Assembled(int count)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Root, "manifest.json")));
        var files = new List<string>();

        foreach (var document in manifest.RootElement.GetProperty("documents").EnumerateArray())
        {
            var expect = document.TryGetProperty("expect", out var found) ? found : default;

            if (files.Count == count
                || (document.TryGetProperty("format", out var format) && format.GetString() != "pdf")
                || (document.TryGetProperty("origin", out var origin) && origin.GetString() == "remote")
                || Is(expect, "clean", true) is false
                || Is(expect, "encrypted", false)
                || Is(expect, "catalogRecoverable", true) is false
                || (expect.ValueKind == JsonValueKind.Object && expect.TryGetProperty("unsupported", out var unsupported) && unsupported.ValueKind == JsonValueKind.String))
            {
                continue;
            }

            files.Add(Path.Combine(Corpus.Root, document.GetProperty("file").GetString()!));
        }

        return files;
    }

    private static bool Is(JsonElement expect, string name, bool absent) =>
        expect.ValueKind == JsonValueKind.Object && expect.TryGetProperty(name, out var value) ? value.GetBoolean() : absent;
}
