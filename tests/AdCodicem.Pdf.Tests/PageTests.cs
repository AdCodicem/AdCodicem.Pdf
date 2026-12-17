using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's first slice: <see cref="PdfDocument.Pages"/> lists the pages M02 counts, each with the attributes it inherits
/// resolved from the nodes its path from the root went through, and its boxes, rotation and user unit made effective.
/// </summary>
public class PageTests
{
    [Fact]
    public void Each_inheritable_key_comes_from_the_nearest_node_on_the_path_down()
    {
        // The root gives all four; node 3 overrides the rotation and the crop box; page 5 gives its own media box.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 3 /MediaBox [0 0 600 800] /CropBox [10 10 590 790] /Rotate 90 /Resources << /Font << /F1 7 0 R >> >> >>",
            "<< /Type /Pages /Parent 2 0 R /Kids [4 0 R 5 0 R] /Count 2 /Rotate 180 /CropBox [20 20 580 780] >>",
            "<< /Type /Page /Parent 3 0 R >>",
            "<< /Type /Page /Parent 3 0 R /MediaBox [0 0 300 400] /Resources << >> >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        var pages = document.Pages;

        pages.Should().HaveCount(3);

        pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 600, 800));
        pages[(PdfPageIndex)0].CropBox.Should().Be(new PdfRectangle(20, 20, 580, 780));
        pages[(PdfPageIndex)0].Rotate.Should().Be(PdfPageRotation.Clockwise180);
        pages[(PdfPageIndex)0].Resources!.GetDictionary(PdfName.Font).Should().NotBeNull("the root's resources are inherited");
        pages[(PdfPageIndex)0].Id.Should().Be(new PdfObjectId(4));
        pages[(PdfPageIndex)0].Index.Should().Be((PdfPageIndex)0);

        pages[(PdfPageIndex)1].MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400));
        pages[(PdfPageIndex)1].CropBox.Should().Be(new PdfRectangle(20, 20, 300, 400), "the inherited crop box is cut to the page's own media box");
        pages[(PdfPageIndex)1].Resources!.Count.Should().Be(0, "the page's own resources override the root's");

        pages[(PdfPageIndex)2].CropBox.Should().Be(new PdfRectangle(10, 10, 590, 790));
        pages[(PdfPageIndex)2].Rotate.Should().Be(PdfPageRotation.Clockwise90);
    }

    [Fact]
    public void A_parent_that_points_elsewhere_is_not_followed()
    {
        // Page 4 is listed by node 2, whose media box it inherits; its /Parent names node 3, which is listed nowhere.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [4 0 R] /Count 1 /MediaBox [0 0 595 842] >>",
            "<< /Type /Pages /Kids [] /Count 0 /MediaBox [0 0 100 100] /Rotate 90 >>",
            "<< /Type /Page /Parent 3 0 R >>");

        var page = document.Pages.Single();

        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 595, 842));
        page.Rotate.Should().Be(PdfPageRotation.None);
    }

    [Fact]
    public void A_page_with_no_media_box_on_its_path_is_us_letter()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox null >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var page = document.Pages[(PdfPageIndex)0];

        page.MediaBox.Should().Be(PdfRectangle.Letter);
        page.CropBox.Should().Be(PdfRectangle.Letter);
        page.ArtBox.Should().Be(PdfRectangle.Letter);
        page.Resources.Should().BeNull();
    }

    [Theory]
    [InlineData("[0 0 612]")]
    [InlineData("[0 0 612 /Top]")]
    [InlineData("[10 10 10 500]")]
    [InlineData("42")]
    public void A_media_box_that_is_no_rectangle_is_us_letter(string box)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox {box} >>");

        document.Pages[(PdfPageIndex)0].MediaBox.Should().Be(PdfRectangle.Letter);
    }

    [Fact]
    public void Boxes_are_normalized_and_kept_within_the_boxes_that_bound_them()
    {
        // Corners given upper-right first; a crop box wholly outside the media box; a bleed box partly outside the crop box.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [500 700 0 0] /CropBox [600 800 900 900] /BleedBox [-10 -10 100 100] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 500 700] /CropBox [50 50 450 650] /TrimBox [0 0 1000 1000] /ArtBox [60 60 70 70] >>");

        var first = document.Pages[(PdfPageIndex)0];
        first.MediaBox.Should().Be(new PdfRectangle(0, 0, 500, 700));
        first.CropBox.Should().Be(first.MediaBox, "a crop box outside the media box falls back to it");
        first.BleedBox.Should().Be(new PdfRectangle(0, 0, 100, 100));
        first.TrimBox.Should().Be(first.CropBox);

        var second = document.Pages[(PdfPageIndex)1];
        second.TrimBox.Should().Be(second.CropBox);
        second.ArtBox.Should().Be(new PdfRectangle(60, 60, 70, 70));
        second.BleedBox.Should().Be(new PdfRectangle(50, 50, 450, 650));
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("90", 90)]
    [InlineData("-90", 270)]
    [InlineData("450", 90)]
    [InlineData("-540", 180)]
    [InlineData("45", 0)]
    [InlineData("90.0", 0)]
    [InlineData("/Ninety", 0)]
    public void A_rotation_is_normalized_and_one_that_is_no_quarter_turn_reads_as_none(string rotate, int expected)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [3 0 R] /Count 1 /Rotate {rotate} >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>");

        document.Pages[(PdfPageIndex)0].Rotate.Value.Should().Be(expected);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("/UserUnit 2", 2)]
    [InlineData("/UserUnit 0.5", 0.5)]
    [InlineData("/UserUnit 0", 1)]
    [InlineData("/UserUnit -3", 1)]
    [InlineData("/UserUnit /Big", 1)]
    public void The_user_unit_is_the_pages_own_positive_number(string entry, double expected)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /UserUnit 7 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] {entry} >>");

        document.Pages[(PdfPageIndex)0].UserUnit.Should().Be(expected, "a node's /UserUnit is not inherited");
    }

    [Fact]
    public void Kids_that_are_no_page_stand_for_blank_pages_as_m02_counts_them()
    {
        // A null kid, a kid naming an object the file lacks, and a kid that is an integer: three blank pages beside two.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R null 40 0 R 7 4 0 R] /Count 5 /MediaBox [0 0 595 842] /Resources << >> >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var pages = document.Pages;

        pages.Count.Should().Be(PageTreeWalk.Run(document).PageCount).And.Be(5);
        pages.Select(page => page.IsStandIn).Should().Equal(false, true, true, true, false);

        var standIn = pages[(PdfPageIndex)1];
        standIn.Id.Should().BeNull();
        standIn.Dictionary.Count.Should().Be(0);
        standIn.MediaBox.Should().Be(PdfRectangle.Letter, "a stand-in inherits nothing");
        standIn.Resources.Should().BeNull();
        standIn.Index.Should().Be((PdfPageIndex)1);
        standIn.Dictionary.IsReadOnly.Should().BeTrue("every stand-in page holds the one dictionary, which no caller may change");
        FluentActions.Invoking(() => standIn.Dictionary.Set(PdfName.Type, PdfName.Get("Page"))).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_page_written_in_its_nodes_array_is_listed_and_inherits()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [<< /Type /Page /Rotate 270 >>] /Count 1 /MediaBox [0 0 200 300] >>");

        var page = document.Pages[(PdfPageIndex)0];

        page.IsStandIn.Should().BeFalse();
        page.Id.Should().BeNull();
        page.Rotate.Should().Be(PdfPageRotation.Clockwise270);
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 200, 300));
    }

    [Fact]
    public void A_root_written_in_the_catalog_gives_what_it_holds()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages << /Type /Pages /Kids [2 0 R] /Count 1 /MediaBox [0 0 50 60] >> >>",
            "<< /Type /Page >>");

        document.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 50, 60));
    }

    [Fact]
    public void A_catalog_whose_pages_is_a_page_has_that_page()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Page /MediaBox [0 0 10 20] >>");

        document.Pages.Single().MediaBox.Should().Be(new PdfRectangle(0, 0, 10, 20));
    }

    [Fact]
    public void A_catalog_without_a_page_tree_has_no_page()
    {
        using var document = Open("<< /Type /Catalog >>");

        document.Pages.Should().BeEmpty();
    }

    [Fact]
    public void Pages_and_nodes_listed_again_are_listed_again_and_a_loop_lists_nothing()
    {
        // Node 3, with pages 4 and 5, is listed twice; page 4 once more on its own; the root lists itself.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 3 0 R 4 0 R 2 0 R] /Count 5 /MediaBox [0 0 595 842] >>",
            "<< /Type /Pages /Parent 2 0 R /Kids [4 0 R 5 0 R] /Count 2 /Rotate 90 >>",
            "<< /Type /Page /Parent 3 0 R >>",
            "<< /Type /Page /Parent 3 0 R >>");

        var pages = document.Pages;

        pages.Select(page => page.Id!.Value.Number).Should().Equal(4, 5, 4, 5, 4);
        pages.Count.Should().Be(PageTreeWalk.Run(document).PageCount);
        pages[(PdfPageIndex)3].Rotate.Should().Be(PdfPageRotation.Clockwise90);
        document.Diagnostics.Contains(PdfDiagnosticCode.PagesRepeatsCut).Should().BeFalse();
    }

    [Fact]
    public void A_tree_listing_nodes_again_past_the_objects_the_file_holds_is_cut_and_reported()
    {
        // Sixty nodes, each listing the next twice: 2^60 pages in a few kilobytes.
        const int Levels = 60;
        var bodies = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>" };

        for (var level = 0; level < Levels; level++)
        {
            var next = level + 3;
            bodies.Add($"<< /Type /Pages /Kids [{next} 0 R {next} 0 R] /MediaBox [0 0 10 10] >>");
        }

        bodies.Add("<< /Type /Page >>");
        using var document = Open([.. bodies]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var count = document.Pages.Count;
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        count.Should().BeInRange(1, document.ObjectCount + 1);
        document.Diagnostics.Contains(PdfDiagnosticCode.PagesRepeatsCut).Should().BeTrue();
        allocated.Should().BeLessThan(256 * 1024);
        document.Pages[(PdfPageIndex)(count - 1)].MediaBox.Should().Be(new PdfRectangle(0, 0, 10, 10));
    }

    [Fact]
    public void Pages_the_tree_lists_after_a_cut_are_left_out_with_it()
    {
        // The root lists a bomb of sixty levels, then a page: the list stops at the bomb's cut, the page after it too.
        const int Levels = 60;
        var bodies = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>", $"<< /Type /Pages /Kids [3 0 R {Levels + 4} 0 R] >>" };

        for (var level = 0; level < Levels; level++)
        {
            var next = level + 4;
            bodies.Add($"<< /Type /Pages /Kids [{next} 0 R {next} 0 R] >>");
        }

        bodies.Add("<< /Type /Page >>");
        bodies.Add("<< /Type /Page /Rotate 90 >>");
        using var document = Open([.. bodies]);

        document.Pages.Count.Should().BeLessThanOrEqualTo(document.ObjectCount + 1);
        document.Pages.Should().NotContain(page => page.Rotate == PdfPageRotation.Clockwise90);
        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void The_pages_enumerate_through_the_non_generic_interface()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /Resources 4 0 R >>",
            "<< /Length 0 >>\nstream\n\nendstream");

        var enumerator = ((System.Collections.IEnumerable)document.Pages).GetEnumerator();

        enumerator.MoveNext().Should().BeTrue();
        enumerator.Current.Should().BeOfType<PdfPage>().Which.Resources.Should().NotBeNull("a stream's dictionary stands for resources");
    }

    [Fact]
    public void A_tree_deeper_than_any_stack_resolves_what_its_root_gives()
    {
        const int Depth = 20_000;
        var bodies = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>" };

        for (var level = 0; level < Depth; level++)
        {
            var given = level == 0 ? "/MediaBox [0 0 1 2] /Rotate 90" : string.Empty;
            bodies.Add($"<< /Type /Pages /Kids [{level + 3} 0 R] /Count 1 {given} >>");
        }

        bodies.Add("<< /Type /Page >>");
        using var document = Open([.. bodies]);

        var page = document.Pages.Single();

        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 1, 2));
        page.Rotate.Should().Be(PdfPageRotation.Clockwise90);
    }

    [Fact]
    public void The_pages_follow_a_change_to_the_document()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 595 842] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var pages = document.Pages;
        pages.Count.Should().Be(1);

        // The kid is the reference read from the file, which resolves through the document.
        var node = document.GetObject(2).AsDictionary()!.Clone();
        var page = node.GetArray(PdfName.Kids)![0];
        node.Set(PdfName.Kids, new PdfArray([page, page]));
        node.Set(PdfName.MediaBox, new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), PdfInteger.Create(10), PdfInteger.Create(10)]));

        using var enumerator = pages.GetEnumerator();
        enumerator.MoveNext().Should().BeTrue();

        document.SetObject(new PdfObjectId(2), node);

        document.Pages.Should().BeSameAs(pages);
        pages.Count.Should().Be(2);
        pages[(PdfPageIndex)1].MediaBox.Should().Be(new PdfRectangle(0, 0, 10, 10));
        var moving = () => enumerator.MoveNext();
        moving.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Pages_are_refused_once_the_document_is_disposed()
    {
        var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [] /Count 0 >>");
        document.Dispose();

        var reading = () => document.Pages;

        reading.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void An_index_past_the_last_page_is_refused()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var past = () => document.Pages[(PdfPageIndex)1];

        past.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_rectangle_is_normalized_compared_and_written_as_an_array()
    {
        var box = new PdfRectangle(10, 20, -5, 2.5);

        box.Left.Should().Be(-5);
        box.Bottom.Should().Be(2.5);
        box.Width.Should().Be(15);
        box.Height.Should().Be(17.5);
        box.ToString().Should().Be("[-5 2.5 10 20]");
        (box == new PdfRectangle(-5, 2.5, 10, 20)).Should().BeTrue();
        (box != PdfRectangle.Letter).Should().BeTrue();
        box.Equals((object)new PdfRectangle(-5, 2.5, 10, 20)).Should().BeTrue();
        box.GetHashCode().Should().Be(new PdfRectangle(-5, 2.5, 10, 20).GetHashCode());
        box.IntersectionWith(new PdfRectangle(100, 100, 200, 200)).Should().BeNull();
        new PdfRectangle(0, 0, 0, 5).IsEmpty.Should().BeTrue();

        var infinite = () => new PdfRectangle(0, 0, double.PositiveInfinity, 1);
        infinite.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Pages_made_in_order_below_one_node_read_what_it_gives_once()
    {
        // A thousand pages, each an object of its own that gives nothing, below one node, object 2, whose /Kids names them
        // all and which gives their media box and resources, read through a cache of 64 objects. Making each page read the
        // node again each time the cache let go of it, every 64 pages or so: a node that names every page read again in
        // proportion to the pages, a time that grows with their square. The list keeps what the node gave, so that the pages
        // made in order, enumerated or extracted, read it once (#937). Counted, not timed, the measure does not depend on the
        // machine.
        const int Pages = 1000;
        var file = new HandWrittenFile();
        var kids = string.Join(' ', Enumerable.Range(10, Pages).Select(number => $"{number} 0 R"));
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, $"<< /Type /Pages /Kids [{kids}] /Count {Pages} /MediaBox [0 0 300 400] /Resources << /ProcSet [/PDF] >> >>"),
        };

        for (var page = 0; page < Pages; page++)
        {
            rows[10 + page] = file.Object(10 + page, "<< /Type /Page /Parent 2 0 R >>");
        }

        file.Table(10 + Pages, rows, "/Root 1 0 R");
        using var source = new OffsetCountingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false, cancellationToken: TestContext.Current.CancellationToken);
        var count = document.Pages.Count;
        var listed = Loads();
        listed.Should().BePositive("the walk lists the node");

        foreach (var page in document.Pages)
        {
            page.MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400));
            page.Resources!.ContainsKey(PdfName.Get("ProcSet")).Should().BeTrue();
        }

        Loads().Should().BeLessThanOrEqualTo(listed + 1, "the enumeration reads the node once at most");

        using var output = new MemoryStream();
        document.Pages.Extract(output, [.. Enumerable.Range(0, count).Select(index => (PdfPageIndex)index)], cancellationToken: TestContext.Current.CancellationToken);
        Loads().Should().BeLessThanOrEqualTo(listed + 3, "the extraction, which lists the tree's nodes, reads it once to make the pages");

        int Loads() => source.Reads.GetValueOrDefault(rows[2] - 1);
    }

    [Fact]
    public void Pages_made_in_order_read_each_node_that_gives_once_however_its_pages_and_its_nodes_take_turns()
    {
        // Below the root, object 2, which gives the media box and resources, a page that takes them from it, then a node that
        // gives resources of its own to the page below it, five hundred times over, read through a cache of 64 objects. A
        // list that kept one value a key would read the root again for every page below it, after the node before: the root,
        // whose /Kids names every page and node, read again each time the cache let go of it (#937).
        const int Pairs = 500;
        var file = new HandWrittenFile();
        var kids = string.Join(' ', Enumerable.Range(0, Pairs).Select(pair => $"{10 + (3 * pair)} 0 R {11 + (3 * pair)} 0 R"));
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, $"<< /Type /Pages /Kids [{kids}] /Count {2 * Pairs} /MediaBox [0 0 300 400] /Resources << /ProcSet [/PDF] >> >>"),
        };

        for (var pair = 0; pair < Pairs; pair++)
        {
            var first = 10 + (3 * pair);
            rows[first] = file.Object(first, "<< /Type /Page /Parent 2 0 R >>");
            rows[first + 1] = file.Object(first + 1, $"<< /Type /Pages /Parent 2 0 R /Kids [{first + 2} 0 R] /Count 1 /Resources << /Font << >> >> >>");
            rows[first + 2] = file.Object(first + 2, $"<< /Type /Page /Parent {first + 1} 0 R >>");
        }

        file.Table(10 + (3 * Pairs), rows, "/Root 1 0 R");
        using var source = new OffsetCountingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false, cancellationToken: TestContext.Current.CancellationToken);
        var count = document.Pages.Count;
        var listed = Loads();
        listed.Should().BePositive("the walk lists the root");

        for (var index = 0; index < count; index++)
        {
            var page = document.Pages[(PdfPageIndex)index];
            page.MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400));
            page.Resources!.ContainsKey(PdfName.Get(index % 2 == 0 ? "ProcSet" : "Font")).Should().BeTrue();
        }

        Loads().Should().BeLessThanOrEqualTo(listed + 1, "the pages made in order read the root once at most");

        using var output = new MemoryStream();
        document.Pages.Extract(output, [.. Enumerable.Range(0, count).Select(index => (PdfPageIndex)index)], cancellationToken: TestContext.Current.CancellationToken);
        Loads().Should().BeLessThanOrEqualTo(listed + 3, "the extraction, which lists the tree's nodes, reads it once to make the pages");

        int Loads() => source.Reads.GetValueOrDefault(rows[2] - 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void Pages_made_in_order_keep_what_the_root_gave_past_many_nodes_that_each_give_their_own(int levels)
    {
        // Below the root, object 2, which gives resources, thirty times over a page that takes them from it, then forty
        // paths of one or two nodes, each node giving resources of its own, the last listing one page. The values kept are
        // those of the nodes above the page made last: each node's let go of past its page, so that the root's stays however
        // many pass, rather than being let go of with the oldest once a quarter of the cache's count of values piles up, and
        // read again (#937).
        const int Groups = 30;
        const int Nodes = 40;
        var file = new HandWrittenFile();
        var kids = new StringBuilder();
        var rows = new Dictionary<int, long> { [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>") };
        var number = 10;

        for (var group = 0; group < Groups; group++)
        {
            kids.Append(number).Append(" 0 R ");
            rows[number] = file.Object(number, "<< /Type /Page /Parent 2 0 R >>");
            number++;

            for (var node = 0; node < Nodes; node++, number += levels + 1)
            {
                kids.Append(number).Append(" 0 R ");

                for (var level = 0; level < levels; level++)
                {
                    var parent = level == 0 ? 2 : number + level - 1;
                    rows[number + level] = file.Object(number + level, $"<< /Type /Pages /Parent {parent} 0 R /Kids [{number + level + 1} 0 R] /Count 1 /Resources << /Font << >> >> >>");
                }

                rows[number + levels] = file.Object(number + levels, $"<< /Type /Page /Parent {number + levels - 1} 0 R >>");
            }
        }

        rows[2] = file.Object(2, $"<< /Type /Pages /Kids [{kids}] /Count {Groups * (Nodes + 1)} /Resources << /ProcSet [/PDF] >> >>");
        file.Table(number, rows, "/Root 1 0 R");
        using var source = new OffsetCountingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false, cancellationToken: TestContext.Current.CancellationToken);
        var count = document.Pages.Count;
        var listed = Loads();
        listed.Should().BePositive("the walk lists the root");

        for (var index = 0; index < count; index++)
        {
            var fromRoot = index % (Nodes + 1) == 0;
            document.Pages[(PdfPageIndex)index].Resources!.ContainsKey(PdfName.Get(fromRoot ? "ProcSet" : "Font")).Should().BeTrue();
        }

        Loads().Should().BeLessThanOrEqualTo(listed + 1, "the pages made in order read the root once at most");

        int Loads() => source.Reads.GetValueOrDefault(rows[2] - 1);
    }

    [Theory]
    [InlineData("MediaBox", "[0 0 300 400]", "[0 0 100 100]")]
    [InlineData("CropBox", "[0 0 300 400]", "[0 0 100 100]")]
    [InlineData("Rotate", "90", "180")]
    public void Pages_made_in_order_read_each_node_that_gives_a_key_once_below_a_node_that_gives_another(string key, string node, string below)
    {
        // The root, object 2, gives resources; below it node 3 gives the key and lists, five hundred times over, a page that
        // takes the key from it, then a node that gives the key to the page below it. Read through a cache of 64 objects, the
        // pages made in order read node 3 once: what a node gave is let go of as the nodes that give the same key pass, the
        // node that gives the resources aside (#937).
        const int Pairs = 500;
        var file = new HandWrittenFile();
        var kids = string.Join(' ', Enumerable.Range(0, Pairs).Select(pair => $"{10 + (3 * pair)} 0 R {11 + (3 * pair)} 0 R"));
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, $"<< /Type /Pages /Kids [3 0 R] /Count {2 * Pairs} /Resources << /ProcSet [/PDF] >> >>"),
            [3] = file.Object(3, $"<< /Type /Pages /Parent 2 0 R /Kids [{kids}] /Count {2 * Pairs} /{key} {node} >>"),
        };

        for (var pair = 0; pair < Pairs; pair++)
        {
            var first = 10 + (3 * pair);
            rows[first] = file.Object(first, "<< /Type /Page /Parent 3 0 R >>");
            rows[first + 1] = file.Object(first + 1, $"<< /Type /Pages /Parent 3 0 R /Kids [{first + 2} 0 R] /Count 1 /{key} {below} >>");
            rows[first + 2] = file.Object(first + 2, $"<< /Type /Page /Parent {first + 1} 0 R >>");
        }

        file.Table(10 + (3 * Pairs), rows, "/Root 1 0 R");
        using var source = new OffsetCountingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false, cancellationToken: TestContext.Current.CancellationToken);
        var count = document.Pages.Count;
        var listed = Loads();
        listed.Should().BePositive("the walk lists node 3");

        for (var index = 0; index < count; index++)
        {
            var page = document.Pages[(PdfPageIndex)index];
            var fromNode = index % 2 == 0;
            var box = fromNode ? new PdfRectangle(0, 0, 300, 400) : new PdfRectangle(0, 0, 100, 100);

            switch (key)
            {
                case "MediaBox":
                    page.MediaBox.Should().Be(box);
                    break;
                case "CropBox":
                    page.CropBox.Should().Be(box);
                    break;
                default:
                    page.Rotate.Should().Be(fromNode ? PdfPageRotation.Clockwise90 : PdfPageRotation.Clockwise180);
                    break;
            }

            page.Resources!.ContainsKey(PdfName.Get("ProcSet")).Should().BeTrue();
        }

        Loads().Should().BeLessThanOrEqualTo(listed + 1, "the pages made in order read node 3 once at most");

        int Loads() => source.Reads.GetValueOrDefault(rows[3] - 1);
    }

    [Theory]
    [InlineData(64, 16)]
    [InlineData(400, 100)]
    public void A_key_keeps_the_values_of_a_quarter_of_the_objects_the_reader_s_cache_holds_at_most(int cached, int room)
    {
        // A path of nodes each below the one before, each giving resources, the pages below each made in order: past the
        // room, the values nearest the root are let go of, half at a time, the deepest kept.
        var list = new PageList(1000, cached);
        var node = -1;

        for (var depth = 0; depth <= room; depth++)
        {
            node = list.EnterNode(new PdfObjectId(10 + depth), null, node, PageList.GivesResources);
            list.TryRecall(PageList.InheritableKey.Resources, node, out _).Should().BeFalse();
            list.Recall(PageList.InheritableKey.Resources, node, PdfInteger.Create(depth));
        }

        list.TryRecall(PageList.InheritableKey.Resources, room, out var deepest).Should().BeTrue();
        deepest.Should().Be(PdfInteger.Create(room));
        list.TryRecall(PageList.InheritableKey.Resources, room / 2, out var kept).Should().BeTrue("the newer half is kept");
        kept.Should().Be(PdfInteger.Create(room / 2));
        list.TryRecall(PageList.InheritableKey.Resources, (room / 2) - 1, out _).Should().BeFalse("the older half is let go of");
    }

    [Fact]
    public void What_a_node_gave_through_the_walks_guard_s_cut_is_not_kept_past_the_walk()
    {
        // The page tree's root, object 21, lies in object stream 11 with objects 22 and 24, and objects 23 and 25 lie
        // in stream 10, of 17 MB each, which the reader cannot keep together. The pages are listed outside any walk,
        // object 23 read, then the cache of 64 objects lets go of both, for the 70 objects 30 to 99 read after them.
        // Within a walk of one pass, reading 22 to 25 decodes each stream again once, all the guard allows, and the
        // root then reads as null, the guard's cut: the page made has US Letter's box, which the walk that met the cut
        // refuses. Once the walk ends, the page has the root's box (#937).
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 21 0 R >>");
        var page = file.Object(3, "<< /Type /Page /Parent 21 0 R >>");
        var fillers = Enumerable.Range(30, 70).ToDictionary(number => number, number => file.Object(number, "(f)"));
        var ten = file.PaddedObjectStream(10, [(23, "(x)"), (25, "(x)")], Decoded);
        var eleven = file.PaddedObjectStream(11, [(21, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>"), (22, "(x)"), (24, "(x)")], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            100,
            number => number switch
            {
                1 => (1, catalog, 0),
                3 => (1, page, 0),
                >= 30 => (1, fillers[number], 0),
                10 => (1, ten, 0),
                11 => (1, eleven, 0),
                21 or 22 or 24 => (2, 11, number == 21 ? 0 : number / 2 - 10),
                23 or 25 => (2, 10, (number - 23) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        document.Pages.Count.Should().Be(1);
        _ = document.GetObject(23);

        foreach (var number in fillers.Keys)
        {
            _ = document.GetObject(number);
        }

        PdfRectangle within;
        int cuts;
        document.Reader.BeginWalk("test");

        try
        {
            for (var number = 22; number < 26; number++)
            {
                document.GetObject(number).Should().BeOfType<PdfString>();
            }

            cuts = document.Reader.WalkCuts;
            within = document.Pages[(PdfPageIndex)0].MediaBox;
        }
        finally
        {
            document.Reader.EndWalk();
        }

        document.Reader.WalkCuts.Should().BeGreaterThan(cuts, "the guard cut the root's read");
        within.Should().Be(PdfRectangle.Letter);
        document.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 10, 10));
    }

    private static PdfDocument Open(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }
}
