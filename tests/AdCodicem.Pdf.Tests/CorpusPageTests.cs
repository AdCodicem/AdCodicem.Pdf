using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's first slice on the corpus: every document lists the pages its manifest counts, each page's attributes resolve,
/// and listing the pages of the largest committed document reads each page once and keeps a few bytes a page.
/// </summary>
/// <remarks>
/// What each page inherits is held to pikepdf, which pushes inherited attributes down, by the integration suite's
/// <c>PageTreeRefereeTests</c>.
/// </remarks>
public class CorpusPageTests
{
    /// <summary>The documents with a page count to expect, encrypted ones excepted until M16 reads what their encryption hides.</summary>
    public static TheoryData<string> Counted => Theory(Corpus.PathsWhere(document =>
        document.Expect.Pages is not null && document.Expect.CatalogRecoverable && !document.Expect.Encrypted));

    [Theory]
    [MemberData(nameof(Counted))]
    public void Every_page_resolves_what_it_inherits(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_page_resolves_what_it_inherits)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

        var pages = document.Pages;

        pages.Count.Should().Be(entry.Expect.Pages!.Value, $"{entry.Name}: the manifest's page count");
        pages.Count.Should().Be(PageTreeWalk.Run(document).PageCount, $"{entry.Name}: the pages M02's walk counts");

        var index = 0;

        foreach (var page in pages)
        {
            page.Index.Should().Be((PdfPageIndex)(index++));
            page.MediaBox.IsEmpty.Should().BeFalse($"{entry.Name}, page {page.Index}: a media box covers an area");
            page.CropBox.IntersectionWith(page.MediaBox).Should().Be(page.CropBox, $"{entry.Name}, page {page.Index}: the crop box lies within the media box");
            page.Rotate.Value.Should().BeOneOf(0, 90, 180, 270);
        }
    }

    [Theory]
    [InlineData("remote/opf-format-corpus/jhove-hul-29-wpdf-book-chapter-scan.pdf", 30)]
    [InlineData("remote/opf-format-corpus/jhove-hul-35-atypon-pdfplus-journal-article.pdf", 13)]
    [InlineData("remote/opf-format-corpus/jhove-hul-35-pdfium-urban-planning-report.pdf", 65)]
    public void Missing_kids_are_blank_pages_as_qpdf_counts_them(string file, int expected)
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(file)), $"{file} is remote and was not fetched for this run");
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusReadingTests.OptionsFor(entry) with { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

        document.Pages.Count.Should().Be(expected);

        foreach (var page in document.Pages)
        {
            if (page.IsStandIn)
            {
                page.MediaBox.Should().Be(PdfRectangle.Letter, $"{file}, page {page.Index}: a kid that is no page is a blank US Letter page");
                page.Resources.Should().BeNull();
            }
        }
    }

    [Fact]
    public void Listing_the_pages_of_a_thousand_page_document_reads_each_page_once()
    {
        const string File = "documents/stress/reportlab-journal-1000-pages.pdf";
        var bytes = Corpus.Read(File);

        using (var warm = new PdfReader().Open(bytes))
        {
            _ = warm.Pages.Count;
        }

        using var document = new PdfReader().Open(bytes);
        _ = document.Catalog;

        // The index is read with the catalog; what is measured is the walk and the list.
        var before = GC.GetAllocatedBytesForCurrentThread();
        var count = document.Pages.Count;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        count.Should().Be(1000);

        // Measured on 2026-12-12 at 2,475,944 bytes, some 2.4 KB a page: the walk parses each page and node once, which is
        // nearly all of it, and the list keeps 16 bytes a page. The budget leaves headroom for a producer's variation and
        // fails loudly on a regression — a page read twice, or a list that keeps the pages.
        allocated.Should().BeLessThan(3_500_000, $"listing {File}'s pages allocated {allocated / 1024} KB");
    }

    [Fact]
    public void Removing_a_page_of_a_LiveCycle_form_takes_its_widgets_out_of_the_elements_only_the_parent_tree_names()
    {
        // LiveCycle names each widget's Form element in the parent tree alone, no element listing it (#1009). Page 0 carries
        // 83 widgets and page 1 53: once page 0 is removed, no Form element, and no field, still leads to the 83.
        using var form = new PdfReader().Open(Corpus.PathOf("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf"));
        Widgets(form).Should().Be(136);

        form.Pages.RemoveAt((PdfPageIndex)0);

        using var output = new MemoryStream();
        var result = form.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, ObjectStreams = PdfObjectStreamMode.Never, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);

        saved.Pages.Should().ContainSingle().Which.Dictionary.GetArray(PdfName.Annots)!.Count.Should().Be(53);
        Widgets(saved).Should().Be(53, "the widgets of the page removed lie on no page, and nothing leads to them");
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
            .Which.PageIndex.Should().Be((PdfPageIndex)0);
    }

    /// <summary>Counts the widget annotations among the objects of <paramref name="document"/>.</summary>
    private static int Widgets(PdfDocument document)
    {
        var widgets = 0;
        var size = document.Trailer.GetInteger(PdfName.Size)!.Value;

        for (var number = 1; number < size; number++)
        {
            if (document.GetObject((int)number) is PdfDictionary dictionary && dictionary.GetName(PdfName.Subtype)?.Value == "Widget")
            {
                widgets++;
            }
        }

        return widgets;
    }

    private static TheoryData<string> Theory(IReadOnlyList<string> paths)
    {
        var data = new TheoryData<string>();

        foreach (var path in paths)
        {
            data.Add(path);
        }

        return data;
    }
}
