using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's first slice: the pages of an assembly's parts listed in turn, or as the fronts and backs of sheets scanned one side at
/// a time, what the parts bring following each page to its place.
/// </summary>
public class PageOrderTests
{
    public static TheoryData<PdfPageOrder, int[], string> Orders => new()
    {
        { PdfPageOrder.Sequential, [2, 2], "a0 a1 b0 b1" },
        { PdfPageOrder.Collate(), [2, 2, 2], "a0 b0 c0 a1 b1 c1" },
        { PdfPageOrder.Collate(2), [4, 4], "a0 a1 b0 b1 a2 a3 b2 b3" },
        { PdfPageOrder.Collate(2), [3, 1, 5], "a0 a1 b0 c0 c1 a2 c2 c3 c4" },
        { PdfPageOrder.Collate(int.MaxValue), [2, 3], "a0 a1 b0 b1 b2" },
        { PdfPageOrder.Collate(), [3], "a0 a1 a2" },
        { PdfPageOrder.Duplex(), [3, 3], "a0 b2 a1 b1 a2 b0" },
        { PdfPageOrder.Duplex(reverseBacks: false), [3, 3], "a0 b0 a1 b1 a2 b2" },
        { PdfPageOrder.Duplex(), [3, 2], "a0 b1 a1 b0 a2" },
        { PdfPageOrder.Duplex(), [1, 3], "a0 b2 b1 b0" },
    };

    [Theory]
    [MemberData(nameof(Orders))]
    public async Task The_parts_pages_take_the_places_the_order_gives_them(PdfPageOrder order, int[] counts, string expected)
    {
        var files = counts.Select((count, part) => Bytes(count, (char)('a' + part))).ToArray();
        var assembler = new PdfAssembler(new PdfAssemblyOptions { PageOrder = order });
        var plan = assembler.Analyze([.. files.Select(bytes => PdfAssemblyPart.FromStream(() => new MemoryStream(bytes)))]);
        var output = new MemoryStream();
        var asynchronous = new MemoryStream();

        var report = assembler.Write(plan, output);
        await assembler.WriteAsync(plan, asynchronous, cancellationToken: TestContext.Current.CancellationToken);

        using var written = new PdfReader().Open(output.ToArray());
        string.Join(' ', Marks(written)).Should().Be(expected);
        asynchronous.ToArray().Should().Equal(output.ToArray());
        var uneven = order.Kind != PdfPageOrderKind.Sequential && counts.Distinct().Count() > 1;
        report.Count(PdfOperationCode.PageCountsUneven).Should().Be(uneven ? 1 : 0);

        if (uneven)
        {
            report.Entries[0].Message.Should().Contain($"({string.Join(", ", counts)})");
            report.Entries[0].Part.Should().BeNull();
        }
    }

    [Fact]
    public void Collating_many_pages_puts_each_under_its_node_of_the_tree()
    {
        // Past one node's 32 kids, each page's /Parent is the node of its place, not of its rank among the parts' pages.
        var assembler = new PdfAssembler(new PdfAssemblyOptions { PageOrder = PdfPageOrder.Collate() });
        byte[] first = Bytes(50, 'a'), second = Bytes(50, 'b');
        var output = new MemoryStream();

        _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(first)), PdfAssemblyPart.FromStream(() => new MemoryStream(second))]), output);

        using var written = new PdfReader().Open(output.ToArray());
        Marks(written).Should().Equal(Enumerable.Range(0, 100).Select(place => $"{(place % 2 == 0 ? 'a' : 'b')}{place / 2}"));
        var nodes = ((PdfArray)((PdfDictionary)written.Catalog!.Get(PdfName.Pages)!).Get(PdfName.Kids)!).Select(kid => kid.Resolve()).Cast<PdfDictionary>().ToList();
        nodes.Should().HaveCount(4);

        foreach (var node in nodes)
        {
            ((PdfArray)node.Get(PdfName.Kids)!).Select(kid => ((PdfDictionary)kid.Resolve()).Get(PdfName.Parent)).Should().OnlyContain(parent => ReferenceEquals(parent, node));
        }
    }

    [Fact]
    public void The_uneven_counts_of_many_parts_are_told_for_the_first_few()
    {
        var pages = Enumerable.Range(1, 12).Select(count => new int[count]).ToArray();

        PageOrdering.Uneven(pages)!.Message.Should().Contain("(1, 2, 3, 4, 5, 6, 7, 8, …)");
        PageOrdering.Uneven([new int[2], new int[2]]).Should().BeNull();
    }

    [Fact]
    public void Each_page_keeps_its_label_wherever_it_goes()
    {
        const string catalog = "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>";
        using var roman = PageLabelTests.Open(3, catalog, "<< /Nums [0 << /S /r >>] >>");
        using var plain = PageLabelTests.Open(3, "<< /Type /Catalog /Pages 2 0 R >>");
        var keep = new PdfAssemblyOptions { PageOrder = PdfPageOrder.Duplex() };

        Labels(keep, roman, plain).Should().Equal("i", "2", "ii", "4", "iii", "6");
        Labels(keep, plain, roman).Should().Equal("1", "iii", "3", "ii", "5", "i");
        Labels(keep, plain, plain).Should().Equal("1", "2", "3", "4", "5", "6");
        Labels(keep with { PageLabels = PdfPageLabelPlan.PerPart }, roman, plain).Should().Equal("A-1", "B-1", "A-2", "B-2", "A-3", "B-3");
        Labels(keep with { PageLabels = PdfPageLabelPlan.Continuous }, roman, plain).Should().Equal("1", "2", "3", "4", "5", "6");

        static string[] Labels(PdfAssemblyOptions options, PdfDocument first, PdfDocument second)
        {
            using var written = Write(options, [
                PdfAssemblyPart.FromDocument(first, new PdfAssemblyPartOptions { LabelPrefix = "A-" }),
                PdfAssemblyPart.FromDocument(second, new PdfAssemblyPartOptions { LabelPrefix = "B-" })]);
            return PageLabelTests.Labels(written.Pages.Labels, 6);
        }
    }

    [Fact]
    public void The_document_opens_at_the_page_of_the_document_written_and_a_part_s_bookmark_at_its_first()
    {
        byte[] fronts = Bytes(2, 'a'), backs = Bytes(2, 'b');
        var options = new PdfAssemblyOptions { PageOrder = PdfPageOrder.Duplex(), OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)2)) };

        using var written = Write(options, [
            PdfAssemblyPart.FromStream(() => new MemoryStream(fronts), new PdfAssemblyPartOptions { Title = "Fronts" }),
            PdfAssemblyPart.FromStream(() => new MemoryStream(backs), new PdfAssemblyPartOptions { Title = "Backs" })]);

        Marks(written).Should().Equal("a0", "b1", "a1", "b0");
        written.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)2);
        var last = (PdfDictionary)((PdfDictionary)written.Catalog!.Get(PdfName.Outlines)!).Get(PdfName.Get("Last"))!;
        ((PdfArray)last.Get(PdfName.Get("Dest"))!).Resolved(0).Should().BeSameAs(written.Pages[(PdfPageIndex)1].Dictionary, "the backs' first page is the last one scanned");
    }

    [Fact]
    public void A_page_the_file_lacks_is_reported_at_its_place()
    {
        using var lacking = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 9 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));
        using var whole = new PdfReader().Open(Bytes(2, 'b'));
        var assembler = new PdfAssembler(new PdfAssemblyOptions { PageOrder = PdfPageOrder.Collate() });

        var report = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromDocument(lacking), PdfAssemblyPart.FromDocument(whole)]), new MemoryStream());

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.BlankPageWritten)
            .Which.Should().Match<PdfOperationEntry>(entry => entry.PageIndex == (PdfPageIndex)2 && entry.Message.Contains("page 2 was written blank"));
    }

    [Fact]
    public void Fronts_and_backs_are_two_parts_and_a_group_holds_a_page()
    {
        using var document = new PdfReader().Open(Bytes(1, 'a'));
        var part = PdfAssemblyPart.FromDocument(document);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { PageOrder = PdfPageOrder.Duplex() });

        FluentActions.Invoking(() => assembler.Analyze([part])).Should().Throw<ArgumentException>().WithParameterName("parts").WithMessage("*Duplex, and 1 part is given*");
        FluentActions.Invoking(() => assembler.Analyze([part, part, part])).Should().Throw<ArgumentException>().WithMessage("*3 parts are given*");
        FluentActions.Invoking(() => PdfPageOrder.Collate(0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("groupSize");
        FluentActions.Invoking(() => new PdfAssemblyOptions { PageOrder = null! }).Should().Throw<ArgumentNullException>().WithParameterName("PageOrder");
        PdfAssemblyOptions.Default.PageOrder.Should().Be(PdfPageOrder.Sequential);
        PdfPageOrder.Collate().Should().NotBe(PdfPageOrder.Duplex(reverseBacks: false));
    }

    [Fact]
    public void Pages_inserted_are_found_by_their_place_as_by_their_rank()
    {
        using var document = new PdfReader().Open(Bytes(3, 'a'));
        PdfObjectId[] inserted = [new(90, 0), new(91, 0)];
        var pages = new PageInsertion.Pages(document.Pages.Listed(), inserted, 1);

        for (var rank = 0; rank < pages.Count; rank++)
        {
            pages.PageAt(pages.Position(rank)).Should().Be(pages.Page(rank));
        }
    }

    private static PdfDocument Write(PdfAssemblyOptions options, PdfAssemblyPart[] parts)
    {
        var assembler = new PdfAssembler(options);
        var output = new MemoryStream();
        _ = assembler.Write(assembler.Analyze(parts), output);
        return new PdfReader().Open(output.ToArray());
    }

    /// <summary>A document of <paramref name="count"/> pages, the content of page n, from 0, its mark and n.</summary>
    private static byte[] Bytes(int count, char mark)
    {
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder();

        for (var page = 0; page < count; page++)
        {
            _ = kids.Append(3 + (2 * page)).Append(" 0 R ");
            builder.WithObject(3 + (2 * page), $"<< /Type /Page /Parent 2 0 R /Contents {4 + (2 * page)} 0 R >>");
            builder.Stream(4 + (2 * page), string.Empty, $"{mark}{page}");
        }

        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {count} /MediaBox [0 0 10 10] >>");
        return builder.BuildClassic(rootNumber: 1);
    }

    private static List<string> Marks(PdfDocument document) =>
        [.. document.Pages.Select(page => Encoding.ASCII.GetString(((PdfStream)page.Dictionary.Get(PdfName.Contents)!).GetRawBytes().Span))];
}
