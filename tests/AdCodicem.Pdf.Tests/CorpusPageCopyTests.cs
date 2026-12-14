using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's third slice on the corpus: every document's pages, extracted in two halves and joined back, give the document's pages
/// again, and merging the Chromium report with its two qpdf rewrites writes each font program once.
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

    [Fact]
    public void Merged_size_accounts_for_every_deduplicated_resource()
    {
        string[] files = ["documents/report/chromium-report-fr.pdf", "documents/report/qpdf-objstm-report.pdf", "documents/archival/qpdf-linearized-report.pdf"];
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

            merged.Pages.Count.Should().Be(documents.Sum(document => document.Pages.Count));
            FontPrograms(merged).Should().Be(FontPrograms(documents[0]), "each font program is written once");
            output.Length.Should().BeLessThan(inputs / 2, "the three inputs share their fonts and images");
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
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
        _ = document.Pages.Extract(output, Array.ConvertAll(pages, page => (PdfPageIndex)page), new PdfSaveOptions { AllowInvalidatingSignatures = true });
        return new PdfReader(options).Open(output.ToArray());
    }

    /// <summary>Counts the distinct font programs the pages' fonts lead to.</summary>
    private static int FontPrograms(PdfDocument document)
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

        return programs.Count;
    }
}
