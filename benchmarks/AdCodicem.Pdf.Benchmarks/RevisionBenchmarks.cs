using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what a document's revisions cost (M04): enumerating them, opening the first, comparing the last two, and
/// classifying the changes after each signature, beside what opening the document costs alone.
/// </summary>
/// <remarks>
/// <para>
/// The documents are the milestone's: EU DSS's sheet of 25 signatures in 50 revisions and the 9,302-page United States Code
/// signed in an update, both remote (ADR 32), measured where <c>tests/corpus/build/fetch_remote.py</c> fetched them and left
/// out of the parameters otherwise, so that a run without them still measures the committed 1000-page journal after an
/// incremental update the setup writes. The figures the milestone's budgets hold are recorded in <c>docs/status.md</c> from a
/// run with the remote corpus fetched. The remote documents are read from their files, the journal from memory, whose
/// windows are lent rather than copied: figures compare across revisions of one document, not across documents.
/// </para>
/// <para>
/// Enumerating opens the document and reads its history, the history being kept once read: the difference from opening alone
/// is what enumerating costs. Opening a revision reads its own index and catalog, nothing past its end. Comparing opens both
/// revisions as views and reads only the objects whose entries differ. Classifying opens the document, lists its signatures
/// and classifies the changes after each — EU DSS's 25 and the United States Code's one, each compared with the newest
/// revision —, on a fresh document each
/// time, since a classification once made is kept: the difference from opening alone is what listing and classifying cost.
/// The journal holds no signature, and measures the listing alone.
/// </para>
/// </remarks>
[MemoryDiagnoser]
public class RevisionBenchmarks
{
    private static readonly PdfReader Reader = new();

    private const string EuDssSheet = "remote/eu-dss/excel365-nowina-25-signatures-dss-vri.pdf";
    private const string UnitedStatesCode = "remote/govinfo/us-code-2023-title42.pdf";
    private const string UpdatedJournal = "documents/stress/reportlab-journal-1000-pages.pdf";

    private byte[]? _updated;
    private PdfDocument? _document;
    private PdfRevisionHistory? _history;

    /// <summary>Gets the documents measured: the remote ones fetched for this run, and the updated journal.</summary>
    public static IEnumerable<string> Documents
    {
        get
        {
            foreach (var remote in new[] { EuDssSheet, UnitedStatesCode })
            {
                if (File.Exists(Path.Combine(Corpus.Root, remote)))
                {
                    yield return remote;
                }
            }

            yield return UpdatedJournal;
        }
    }

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = UpdatedJournal;

    [GlobalSetup]
    public void Setup()
    {
        _updated = Document == UpdatedJournal ? Update(Path.Combine(Corpus.Root, UpdatedJournal)) : null;
        _document = OpenDocument();
        _history = _document.GetRevisions();
    }

    [GlobalCleanup]
    public void Cleanup() => _document?.Dispose();

    [Benchmark(Baseline = true, Description = "Open the document")]
    public int Open()
    {
        using var document = OpenDocument();
        return document.ObjectCount;
    }

    [Benchmark(Description = "Open the document and enumerate its revisions")]
    public int Enumerate()
    {
        using var document = OpenDocument();
        return document.GetRevisions().Revisions.Count;
    }

    [Benchmark(Description = "Open revision 0")]
    public int OpenFirstRevision()
    {
        using var view = _history!.Revisions[0].Open();
        return view.ObjectCount;
    }

    [Benchmark(Description = "Compare the last two revisions")]
    public int CompareLastTwo()
    {
        var revisions = _history!.Revisions;
        var diff = _history.Compare(revisions[^2], revisions[^1]);
        return diff.Added.Count + diff.Changed.Count + diff.RewrittenUnchanged.Count + diff.Freed.Count;
    }

    [Benchmark(Description = "Open the document, list its signatures and classify the changes after each")]
    public int ClassifyEach()
    {
        using var document = OpenDocument();
        var changes = 0;

        foreach (var signature in document.GetSignatures())
        {
            changes += document.ClassifyChanges(signature).Changes.Count;
        }

        return changes;
    }

    private PdfDocument OpenDocument() =>
        _updated is { } bytes ? Reader.Open(bytes) : Reader.Open(Path.Combine(Corpus.Root, Document));

    /// <summary>Gives the document at <paramref name="path"/> after an incremental update that sets its information dictionary.</summary>
    private static byte[] Update(string path)
    {
        using var document = Reader.Open(path);
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), new PdfString("Updated"u8.ToArray()));
        document.SetInfo(info);
        using var output = new MemoryStream();
        document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        return output.ToArray();
    }
}
