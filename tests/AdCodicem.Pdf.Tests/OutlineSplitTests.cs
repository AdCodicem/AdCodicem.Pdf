using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>M07's split by bookmark (#1113): where the items of an outline cut a document (<see cref="OutlineSplit"/>).</summary>
public class OutlineSplitTests
{
    [Fact]
    public void Each_item_of_the_level_opens_a_part_and_the_pages_before_the_first_are_one()
    {
        var outline = new PdfOutline([Item("A", 2), Item("B", 5)]);

        Shown(outline, 1, 8).Should().Equal("0-2", "2-5 A", "5-8 B");
        Shown(outline, 1, 6).Should().Equal("0-2", "2-5 A", "5-6 B");
        Shown(new PdfOutline([Item("A", 0), Item("B", 1)]), 1, 2).Should().Equal("0-1 A", "1-2 B");
    }

    [Fact]
    public void Items_on_one_page_open_one_part_in_the_outline_s_order()
    {
        var outline = new PdfOutline([Item("A", 1), Item("B", 1), Item("C", 0), Item("D", 1)]);

        Shown(outline, 1, 3).Should().Equal("0-1 C", "1-3 A B D");
    }

    [Fact]
    public void Items_out_of_page_order_open_parts_in_page_order()
    {
        Shown(new PdfOutline([Item("A", 4), Item("B", 0), Item("C", 2)]), 1, 6).Should().Equal("0-2 B", "2-4 C", "4-6 A");
    }

    [Fact]
    public void An_item_that_lands_nowhere_marks_nothing_and_follows_the_first_below_it_that_lands()
    {
        var outline = new PdfOutline(
        [
            Item("A", 0),
            new PdfOutlineItem("Follows") { Children = [new PdfOutlineItem("None"), new PdfOutlineItem("Deep") { Children = [Item("Lands", 3)] }, Item("Later", 0)] },
            Item("B", 2),
            new PdfOutlineItem("Lost") { Children = [Item("Past the end", 9)] },
            Item("Past the end", 5),
        ]);

        Shown(outline, 1, 5).Should().Equal("0-2 A", "2-5 B (Follows)");
    }

    [Fact]
    public void A_deeper_level_is_marked_by_its_own_items_alone()
    {
        var outline = new PdfOutline(
        [
            new PdfOutlineItem("One", PdfOutlineTarget.ToPage((PdfPageIndex)0)) { Children = [Item("1.1", 1), Item("1.2", 3)] },
            new PdfOutlineItem("Two", PdfOutlineTarget.ToPage((PdfPageIndex)4)) { Children = [new PdfOutlineItem("2.1", PdfOutlineTarget.ToPage((PdfPageIndex)5)) { Children = [Item("2.1.1", 6)] }] },
        ]);

        Shown(outline, 2, 8).Should().Equal("0-1", "1-3 1.1", "3-5 1.2", "5-8 2.1");
        Shown(outline, 3, 8).Should().Equal("0-6", "6-8 2.1.1");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void An_outline_that_marks_nothing_leaves_the_document_whole(int level)
    {
        var outline = new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToUri("https://example.org/")), new PdfOutlineItem("B", PdfOutlineTarget.ToRemote("f.pdf", new PdfDestination((PdfPageIndex)1)))]);

        Shown(outline, level, 3).Should().Equal("0-3");
        Shown(PdfOutline.Empty, level, 3).Should().Equal("0-3");
    }

    [Fact]
    public void A_named_destination_marks_where_the_document_has_it()
    {
        var outline = new PdfOutline([new PdfOutlineItem("A", new PdfNamedDestinationTarget("a") { Destination = new PdfDestination((PdfPageIndex)1) }), new PdfOutlineItem("B", new PdfNamedDestinationTarget("lacking"))]);

        Shown(outline, 1, 3).Should().Equal("0-1", "1-3 A");
    }

    [Fact]
    public void A_deep_outline_is_walked_without_recursion()
    {
        var item = Item("Deepest", 1);

        for (var level = 1; level < 100_000; level++)
        {
            item = new PdfOutlineItem("L") { Children = [item] };
        }

        Shown(new PdfOutline([item]), 100_000, 2).Should().Equal("0-1", "1-2 Deepest");
        Shown(new PdfOutline([item]), 1, 2).Should().Equal("0-2 (L)");
    }

    private static PdfOutlineItem Item(string title, int page) => new(title, PdfOutlineTarget.ToPage((PdfPageIndex)page));

    /// <summary>Each part as its pages, the titles of the items that open it, then in parentheses of the others it has.</summary>
    private static IEnumerable<string> Shown(PdfOutline outline, int level, int pages, bool joined = false) => OutlineSplit.Find(outline, level, pages, joined).Parts
        .Select(part => string.Join(' ', [$"{part.First}-{part.End}", .. part.Openers.Select(item => item.Title), .. part.Outline().Except(part.Openers).Select(item => $"({item.Title})")]));
}
