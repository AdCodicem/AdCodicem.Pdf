using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's third slice on the corpus: every document's pages, extracted in two halves and joined back, give the document's pages
/// again, and each of M06's size sets merges to no more than its inputs less what deduplication saved, each font program
/// written once.
/// </summary>
/// <remarks>
/// What independent tools say of the documents written — qpdf's <c>--check</c>, pdftotext page by page — is the integration
/// suite's <c>PageCopyRefereeTests</c>.
/// </remarks>
public class CorpusPageCopyTests
{
    /// <summary>The documents whose pages are listed, encrypted ones excepted until M16.</summary>
    public static TheoryData<string> Paged => [.. Corpus.PathsWhere(document =>
        document.Expect.Pages is > 0 && document.Expect.CatalogRecoverable && !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Paged))]
    public void Pages_extracted_in_two_halves_and_joined_back_are_the_documents_pages(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Pages_extracted_in_two_halves_and_joined_back_are_the_documents_pages)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var options = CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false };
        using var document = new PdfReader(options).Open(Corpus.PathOf(file));
        var count = document.Pages.Count;
        var half = count / 2;

        using var first = Reopen(document, [.. Enumerable.Range(0, half)], options);
        using var second = Reopen(document, [.. Enumerable.Range(half, count - half)], options);
        var output = new MemoryStream();
        var parts = new List<PageAssemblyWriter.Part>();

        if (first is not null)
        {
            parts.Add(new(first, [.. Enumerable.Range(0, half)]));
        }

        parts.Add(new(second!, [.. Enumerable.Range(0, count - half)]));
        _ = PageAssemblyWriter.Write(parts, output, null, default);
        using var joined = new PdfReader(options).Open(output.ToArray());

        joined.Pages.Count.Should().Be(count, $"{entry.Name}: every page comes back");

        for (var i = 0; i < count; i++)
        {
            var (before, after) = (document.Pages[(PdfPageIndex)i], joined.Pages[(PdfPageIndex)i]);
            after.MediaBox.Should().Be(before.MediaBox, $"{entry.Name}, page {i}: the media box it inherited is its own");
            after.CropBox.Should().Be(before.CropBox, $"{entry.Name}, page {i}");
            after.Rotate.Should().Be(before.Rotate, $"{entry.Name}, page {i}");
        }
    }

    /// <summary>M06's three sets of size acceptance: documents that share their fonts and images.</summary>
    private static readonly Dictionary<string, string[]> Sets = new(StringComparer.Ordinal)
    {
        ["report"] = ["documents/report/chromium-report-fr.pdf", "documents/report/qpdf-objstm-report.pdf", "documents/archival/qpdf-linearized-report.pdf"],
        ["invoice"] = ["documents/invoice/chromium-invoice-fr.pdf", "documents/invoice/qpdf-invoice-with-facturx-xml.pdf"],
        ["journal"] = ["documents/stress/reportlab-journal-1000-pages.pdf", "documents/stress/reportlab-journal-1000-pages.pdf"],
    };

    [Theory]
    [InlineData("report")]
    [InlineData("invoice")]
    [InlineData("journal")]
    public void Merged_size_accounts_for_every_deduplicated_resource(string set)
    {
        var files = Sets[set];
        var documents = files.Select(file => new PdfReader().Open(Corpus.PathOf(file))).ToList();

        try
        {
            // The reports' logical structure, which no two parts share, is left out: what is measured is what they share.
            var output = new MemoryStream();
            _ = PageAssemblyWriter.Write(
                [.. documents.Select(document => new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)]))], output, null, default,
                new AssemblySettings { Structure = PdfStructurePolicy.Drop });
            using var merged = new PdfReader().Open(output.ToArray());
            var inputs = files.Sum(file => new FileInfo(Corpus.PathOf(file)).Length);
            var deduplicated = Deduplicated(documents);
            var overhead = Overhead(inputs);

            merged.Pages.Count.Should().Be(documents.Sum(document => document.Pages.Count));
            FontPrograms(merged).Should().Be(DistinctFontPrograms(documents), "each font program is written once");

            // The journal's pages name the standard fonts and no image: no stream to share, its row holds the overhead alone.
            if (set != "journal")
            {
                DistinctFontPrograms(documents).Should().BePositive();
                deduplicated.Should().BeGreaterThan(overhead, "what deduplication saves outweighs what the rebuilt trees may add");
            }

            output.Length.Should().BeLessThanOrEqualTo(
                inputs - deduplicated + overhead,
                $"the inputs weigh {inputs} bytes, the resources written again in them {deduplicated}, and the rebuilt trees may add {overhead}");
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }

    /// <summary>
    /// The overhead M06's size row allows the rebuilt trees — the page tree, the cross-reference table, and the objects a
    /// rewrite writes apart that an input kept in object streams —: 4 % of the inputs and 16 KB.
    /// </summary>
    private static long Overhead(long inputs) => (inputs / 25) + (16 * 1024);

    /// <summary>
    /// Gives the bytes of the streams the pages' resources lead to that an earlier part, or an earlier stream of the same
    /// part, holds already, encoded data alike: what a merge that writes each resource once does not write again.
    /// </summary>
    private static long Deduplicated(IEnumerable<PdfDocument> documents)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var saved = 0L;

        foreach (var document in documents)
        {
            foreach (var stream in ResourceStreams(document))
            {
                var bytes = stream.Data.GetBytes();

                if (!seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes.Span))))
                {
                    saved += bytes.Length;
                }
            }
        }

        return saved;
    }

    /// <summary>Gives each stream the pages' resources lead to once, through any reference but to a page or a parent.</summary>
    private static List<PdfStream> ResourceStreams(PdfDocument document)
    {
        var streams = new List<PdfStream>();
        var visited = new HashSet<PdfObjectId>();
        var pending = new Stack<PdfObject>();

        foreach (var page in document.Pages)
        {
            if (page.Resources is { } resources)
            {
                pending.Push(resources);
            }
        }

        while (pending.TryPop(out var value))
        {
            if (value is PdfReference reference)
            {
                if (!visited.Add(reference.Id) || document.GetObject(reference.Id) is not { } target)
                {
                    continue;
                }

                if (target is PdfDictionary { } dictionary && dictionary.GetName(PdfName.Type) == PdfName.Page)
                {
                    continue;
                }

                if (target is PdfStream stream)
                {
                    streams.Add(stream);
                    pending.Push(stream.Dictionary);
                    continue;
                }

                pending.Push(target);
                continue;
            }

            switch (value)
            {
                case PdfDictionary dictionary:
                    foreach (var (key, item) in dictionary)
                    {
                        if (key != PdfName.Parent && key != PdfName.Get("P"))
                        {
                            pending.Push(item);
                        }
                    }

                    break;
                case PdfArray array:
                    foreach (var item in array)
                    {
                        pending.Push(item);
                    }

                    break;
            }
        }

        return streams;
    }

    /// <summary>Counts the font programs of <paramref name="documents"/> whose encoded data differs.</summary>
    private static int DistinctFontPrograms(IEnumerable<PdfDocument> documents)
    {
        var distinct = new HashSet<string>(StringComparer.Ordinal);

        foreach (var document in documents)
        {
            foreach (var id in FontProgramIds(document))
            {
                var data = ((PdfStream)document.GetObject(id)!).Data.GetBytes();
                _ = distinct.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data.Span)));
            }
        }

        return distinct.Count;
    }

    /// <summary>Extracts <paramref name="pages"/> of <paramref name="document"/> and opens what was written; null for no page.</summary>
    private static PdfDocument? Reopen(PdfDocument document, int[] pages, PdfReaderOptions options)
    {
        if (pages.Length == 0)
        {
            return null;
        }

        // A certified document is extracted all the same: the pages are what is compared here, not the signatures.
        var output = new MemoryStream();
        _ = document.Pages.Extract(output, Array.ConvertAll(pages, page => (PdfPageIndex)page), new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return new PdfReader(options).Open(output.ToArray());
    }

    /// <summary>Counts the distinct font programs the pages' fonts lead to.</summary>
    private static int FontPrograms(PdfDocument document) => FontProgramIds(document).Count;

    /// <summary>Gives the font programs the pages' fonts lead to.</summary>
    private static HashSet<PdfObjectId> FontProgramIds(PdfDocument document)
    {
        var programs = new HashSet<PdfObjectId>();
        var keys = new[] { PdfName.Get("FontFile"), PdfName.Get("FontFile2"), PdfName.Get("FontFile3") };

        foreach (var page in document.Pages)
        {
            if (page.Resources?.GetDictionary(PdfName.Font) is not { } fonts)
            {
                continue;
            }

            foreach (var (_, value) in fonts)
            {
                if (value.Resolve() is not PdfDictionary font)
                {
                    continue;
                }

                var descriptor = font.GetDictionary(PdfName.Get("FontDescriptor"))
                    ?? (font.GetArray(PdfName.Get("DescendantFonts"))?.Resolved(0) as PdfDictionary)?.GetDictionary(PdfName.Get("FontDescriptor"));

                foreach (var key in keys)
                {
                    if (descriptor?.GetRaw(key) is PdfReference program)
                    {
                        _ = programs.Add(program.Id);
                    }
                }
            }
        }

        return programs;
    }
}
