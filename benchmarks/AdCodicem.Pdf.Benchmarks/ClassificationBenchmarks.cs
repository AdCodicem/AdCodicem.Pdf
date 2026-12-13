using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures classifying the changes after each signature of a document (M04 slice 7, #734): opening the revision it closes and
/// the newest, comparing them, giving each change its class and searching what an object nothing structural names is
/// referred to by.
/// </summary>
/// <remarks>
/// The documents are the crafted variants of the signed contract whose later revision redefines objects no structure walk
/// gives a role — a font (<c>shadow-replace-font</c>), a page's content (<c>incremental-saving-attack</c>) —, where the search
/// for what refers to an added object once walked the whole newest revision, and EU DSS's sheet of 25 signatures, remote
/// (ADR 32), measured where <c>tests/corpus/build/fetch_remote.py</c> fetched it. Each run opens the document, so that no
/// classification a call kept is served.
/// </remarks>
[MemoryDiagnoser]
public class ClassificationBenchmarks
{
    private static readonly PdfReader Reader = new();

    private const string EuDssSheet = "remote/eu-dss/excel365-nowina-25-signatures-dss-vri.pdf";

    /// <summary>Gets the documents measured.</summary>
    public static IEnumerable<string> Documents
    {
        get
        {
            yield return "documents/signed/pyhanko-contract-shadow-replace-font.pdf";
            yield return "documents/signed/pyhanko-contract-incremental-saving-attack.pdf";

            if (File.Exists(Path.Combine(Corpus.Root, EuDssSheet)))
            {
                yield return EuDssSheet;
            }
        }
    }

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = "documents/signed/pyhanko-contract-shadow-replace-font.pdf";

    [Benchmark(Description = "Classify the changes after each signature")]
    public int ClassifyEach()
    {
        using var document = Reader.Open(Path.Combine(Corpus.Root, Document));
        var changes = 0;

        foreach (var signature in document.GetSignatures())
        {
            changes += document.ClassifyChanges(signature).Changes.Count;
        }

        return changes;
    }
}
