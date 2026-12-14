using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fifth slice: a document made of parts is labeled by the page-label plan — each page's own label, one run, a run
/// for each part, or the caller's ranges —, written as the fewest ranges with a range at page 0, and its parts' trees never
/// reported dropped.
/// </summary>
public class PageLabelMergeTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>";

    [Fact]
    public void Keep_gives_each_page_its_own_label_and_an_unlabeled_part_its_number_in_the_document()
    {
        using var front = PageLabelTests.Open(4, Catalog, "<< /Nums [0 << /S /r >> 2 << /S /D /P (A-) >>] >>");
        using var plain = PageLabelTests.Open(3, "<< /Type /Catalog /Pages 2 0 R >>");

        var (result, labels) = Merge(AssemblySettings.Default, new(front, [3, 0, 1]), new(plain, [0, 1]), new(front, [2]));

        labels.Should().Equal("A-2", "i", "ii", "4", "5", "A-1");
        result.Report.Count(PdfOperationCode.CatalogEntryDropped).Should().Be(0, "the labels are the merge's");
    }

    [Fact]
    public void Keep_writes_no_labels_where_no_part_has_any()
    {
        using var plain = PageLabelTests.Open(3, "<< /Type /Catalog /Pages 2 0 R >>");

        var written = Write(AssemblySettings.Default, new PageAssemblyWriter.Part(plain, [2, 0]));

        using var document = new PdfReader().Open(written);
        document.Catalog!.ContainsKey(PageLabelReader.PageLabels).Should().BeFalse();
    }

    [Fact]
    public void Extraction_keeps_each_page_s_label()
    {
        using var document = PageLabelTests.Open(5, Catalog, "<< /Nums [0 << /S /R >> 3 << /S /a /St 26 >>] >>");
        using var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)4, (PdfPageIndex)1, (PdfPageIndex)3]);

        using var extracted = new PdfReader().Open(output.ToArray());
        PageLabelTests.Labels(extracted.Pages.Labels, 3).Should().Equal("aa", "II", "z");
    }

    [Fact]
    public void Extraction_carries_labels_past_the_guard_without_weighing_them()
    {
        // Two billion in letters is a label of 76,923,077 characters: the extraction carries the range, never its text.
        var options = PdfReaderOptions.Default with { ThrowOnLimit = true };
        using var document = PageLabelTests.Open(2, options, Catalog, "<< /Nums [0 << /S /A /St 2000000000 >>] >>");
        using var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)1]);

        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.LimitPageLabel);
        using var extracted = new PdfReader().Open(output.ToArray());
        extracted.Pages.Labels.Ranges.Should().ContainSingle().Which.FirstNumber.Should().Be(2_000_000_001);
    }

    [Fact]
    public void Continuous_numbers_every_page_in_one_run()
    {
        using var front = PageLabelTests.Open(4, Catalog, "<< /Nums [0 << /S /r >>] >>");
        using var plain = PageLabelTests.Open(2, "<< /Type /Catalog /Pages 2 0 R >>");

        var (_, labels) = Merge(AssemblySettings.Default with { PageLabels = PdfPageLabelPlan.Continuous }, new(front, [0, 1, 2, 3]), new(plain, [1, 0]));

        labels.Should().Equal("1", "2", "3", "4", "5", "6");
    }

    [Fact]
    public void Per_part_numbers_each_part_from_1_behind_its_prefix()
    {
        using var front = PageLabelTests.Open(3, Catalog, "<< /Nums [0 << /S /r >>] >>");
        using var plain = PageLabelTests.Open(2, "<< /Type /Catalog /Pages 2 0 R >>");
        var settings = AssemblySettings.Default with { PageLabels = PdfPageLabelPlan.PerPart, PageLabelPrefixes = ["A-", "Annexe 2-"] };

        var (_, labels) = Merge(settings, new(front, [0, 1, 2]), new(plain, [0, 1]), new(plain, [1]));

        labels.Should().Equal("A-1", "A-2", "A-3", "Annexe 2-1", "Annexe 2-2", "1");
    }

    [Fact]
    public void Explicit_ranges_label_the_document_written_an_empty_label_before_the_first()
    {
        using var front = PageLabelTests.Open(4, Catalog, "<< /Nums [0 << /S /r >>] >>");
        var plan = PdfPageLabelPlan.Explicit(new PdfPageLabels([new((PdfPageIndex)1, PdfPageLabelStyle.UpperLetters, "Annexe ", 3)]));

        var (_, labels) = Merge(AssemblySettings.Default with { PageLabels = plan }, new PageAssemblyWriter.Part(front, [0, 1, 2, 3]));

        labels.Should().Equal(string.Empty, "Annexe C", "Annexe D", "Annexe E");
    }

    [Fact]
    public void Explicit_ranges_from_the_first_page_are_written_as_given()
    {
        using var front = PageLabelTests.Open(3, Catalog, "<< /Nums [0 << /S /r >>] >>");
        var plan = PdfPageLabelPlan.Explicit(new PdfPageLabels([new((PdfPageIndex)0, PdfPageLabelStyle.LowerLetters), new((PdfPageIndex)2, PdfPageLabelStyle.Decimal, "p. ", 10)]));

        var (_, labels) = Merge(AssemblySettings.Default with { PageLabels = plan }, new PageAssemblyWriter.Part(front, [2, 1, 0]));

        labels.Should().Equal("a", "b", "p. 10");
    }

    [Fact]
    public void Explicit_ranges_past_the_last_page_are_refused_before_a_page_is_copied()
    {
        using var front = PageLabelTests.Open(2, Catalog, "<< /Nums [0 << /S /r >>] >>");
        var plan = PdfPageLabelPlan.Explicit(new PdfPageLabels([new((PdfPageIndex)0, PdfPageLabelStyle.Decimal), new((PdfPageIndex)2, PdfPageLabelStyle.Decimal)]));
        using var output = new MemoryStream();

        var write = () => PageAssemblyWriter.Write([new(front, [0, 1])], output, null, default, AssemblySettings.Default with { PageLabels = plan });

        write.Should().Throw<ArgumentException>().WithMessage("*range at page 2*last page written, page 1*");
    }

    [Fact]
    public void Explicit_without_ranges_writes_no_labels()
    {
        using var front = PageLabelTests.Open(2, Catalog, "<< /Nums [0 << /S /r >>] >>");

        var written = Write(AssemblySettings.Default with { PageLabels = PdfPageLabelPlan.Explicit(PdfPageLabels.None) }, new PageAssemblyWriter.Part(front, [0, 1]));

        using var document = new PdfReader().Open(written);
        document.Catalog!.ContainsKey(PageLabelReader.PageLabels).Should().BeFalse();
    }

    [Fact]
    public void Labels_past_a_leaf_are_written_as_a_balanced_tree_of_objects()
    {
        const int pages = 130;
        using var front = PageLabelTests.Open(pages, Catalog, "<< /Nums [0 << /S /D >>] >>");
        var reversed = Enumerable.Range(0, pages).Reverse().ToArray();

        var written = Write(AssemblySettings.Default, new PageAssemblyWriter.Part(front, reversed));

        using var document = new PdfReader().Open(written);
        var root = document.Catalog!.GetDictionary(PageLabelReader.PageLabels)!;
        root.GetArray(PdfName.Kids)!.Count.Should().Be(3, "130 ranges make three leaves of at most 64");
        PageLabelTests.Labels(document.Pages.Labels, pages).Should().Equal(reversed.Select(page => (page + 1).ToString(CultureInfo.InvariantCulture)));
    }

    private static (PdfSaveResult Result, string[] Labels) Merge(AssemblySettings settings, params PageAssemblyWriter.Part[] parts)
    {
        using var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default, settings);
        using var document = new PdfReader().Open(output.ToArray());
        return (result, PageLabelTests.Labels(document.Pages.Labels, document.Pages.Count));
    }

    private static byte[] Write(AssemblySettings settings, params PageAssemblyWriter.Part[] parts)
    {
        using var output = new MemoryStream();
        _ = PageAssemblyWriter.Write(parts, output, null, default, settings);
        return output.ToArray();
    }
}
