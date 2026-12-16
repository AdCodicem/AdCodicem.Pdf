using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fifth slice: an edit that moves pages keeps each page's label with it, the fewest ranges written back with a key 0,
/// and the labels compress into the fewest ranges that give them, for every sequence of labels and of edits.
/// </summary>
public class PageLabelEditTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>";

    /// <summary>Eight pages: i to iii, then 1 to 4, then a cover.</summary>
    private const string Tree = "<< /Nums [0 << /S /r >> 3 << /S /D >> 7 << /P (Cover) >>] >>";

    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    [Theory]
    [MemberData(nameof(Modes))]
    public void Removed_pages_take_their_labels_and_the_others_keep_theirs(PdfSaveMode mode)
    {
        using var document = PageLabelTests.Open(8, Catalog, Tree);

        document.Pages.RemoveAt((PdfPageIndex)1, (PdfPageIndex)4);

        var expected = new[] { "i", "iii", "1", "3", "4", "Cover" };
        PageLabelTests.Labels(document.Pages.Labels, 6).Should().Equal(expected);
        Ranges(document).Should().Equal("0 r 1", "1 r 3", "2 D 1", "3 D 3", "5 none Cover");

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, 6).Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_moved_takes_its_label_along(PdfSaveMode mode)
    {
        using var document = PageLabelTests.Open(8, Catalog, Tree);

        document.Pages.Move((PdfPageIndex)7, (PdfPageIndex)0);
        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)4);

        var expected = new[] { "Cover", "ii", "iii", "1", "i", "2", "3", "4" };
        PageLabelTests.Labels(document.Pages.Labels, 8).Should().Equal(expected);

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, 8).Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_inserted_continues_the_label_before_it_or_has_none_first(PdfSaveMode mode)
    {
        using var document = PageLabelTests.Open(8, Catalog, Tree);

        document.Pages.InsertBlank((PdfPageIndex)3, PdfRectangle.Letter);
        document.Pages.AddBlank(PdfRectangle.Letter);
        document.Pages.InsertBlank((PdfPageIndex)0, PdfRectangle.Letter);

        var expected = new[] { "", "i", "ii", "iii", "iv", "1", "2", "3", "4", "Cover", "Cover" };
        PageLabelTests.Labels(document.Pages.Labels, 11).Should().Equal(expected);
        Ranges(document)[0].Should().Be("0 none", "the empty label of the page inserted first is a range at key 0");

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, 11).Should().Equal(expected);
    }

    [Fact]
    public void A_rotation_leaves_the_labels_alone()
    {
        using var document = PageLabelTests.Open(8, Catalog, Tree);
        var before = document.Pages.Labels;

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);

        document.Pages.Labels.Ranges.Should().Equal(before.Ranges);
        ((PdfDictionary)document.GetObject(1)).GetRaw(PdfName.Get("PageLabels")).Should().BeOfType<PdfReference>("the catalog was not touched");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_document_without_labels_keeps_none(PdfSaveMode mode)
    {
        using var document = PageLabelTests.Open(4, "<< /Type /Catalog /Pages 2 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);
        document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)2);
        document.Pages.InsertBlank((PdfPageIndex)1, PdfRectangle.Letter);

        using var saved = Reopen(document, mode);
        saved.Catalog!.ContainsKey(PdfName.Get("PageLabels")).Should().BeFalse();
        PageLabelTests.Labels(saved.Pages.Labels, 4).Should().Equal("1", "2", "3", "4");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_tree_that_gives_no_page_a_label_is_removed_so_that_no_page_added_takes_one(PdfSaveMode mode)
    {
        // Its only key, 5, is past the last page: three pages added would reach it.
        using var document = PageLabelTests.Open(3, Catalog, "<< /Nums [5 << /S /A >>] >>");

        document.Pages.AddBlank(PdfRectangle.Letter);
        document.Pages.AddBlank(PdfRectangle.Letter);
        document.Pages.AddBlank(PdfRectangle.Letter);

        ((PdfDictionary)document.GetObject(1)).ContainsKey(PdfName.Get("PageLabels")).Should().BeFalse();

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, 6).Should().Equal("1", "2", "3", "4", "5", "6");
    }

    [Fact]
    public void A_removal_or_a_move_also_removes_a_tree_that_gives_no_page_a_label()
    {
        using var removed = PageLabelTests.Open(3, Catalog, "<< /Nums [5 << /S /A >>] >>");
        using var moved = PageLabelTests.Open(3, Catalog, "<< /Nums [5 << /S /A >>] >>");

        removed.Pages.RemoveAt((PdfPageIndex)0);
        moved.Pages.Move((PdfPageIndex)0, (PdfPageIndex)2);

        ((PdfDictionary)removed.GetObject(1)).ContainsKey(PdfName.Get("PageLabels")).Should().BeFalse();
        ((PdfDictionary)moved.GetObject(1)).ContainsKey(PdfName.Get("PageLabels")).Should().BeFalse();
    }

    [Theory]
    [InlineData(65, 1, false)]
    [InlineData(65, 2, true)]
    [InlineData(64, 2, false)]
    public void A_prefix_is_shared_only_past_64_characters_and_by_more_than_one_range(int length, int ranges, bool shared)
    {
        // Each range numbered 1, behind a prefix of its own string, equal to the others'.
        var builder = new PageLabelBuilder();

        for (var range = 0; range < ranges; range++)
        {
            builder.Add(new PageLabel(PdfPageLabelStyle.Decimal, new string('p', length), 1));
        }

        var sink = new ListSink();
        var root = PageLabelBuilder.Tree(builder.ToLabels().Ranges, sink);
        var pairs = root.GetArray(PdfName.Get("Nums"))!;

        sink.Added.Should().HaveCount(shared ? 1 : 0);

        for (var at = 1; at < pairs.Count; at += 2)
        {
            ((PdfDictionary)pairs[at]).GetRaw(PdfName.Get("P")).Should().BeOfType(shared ? typeof(PdfReference) : typeof(PdfString));
        }
    }

    [Fact]
    public void An_edit_reuses_no_object_of_the_file_a_tree_written_in_the_catalog_names()
    {
        // The catalog writes its tree's root itself, and the caller changed the node it names, object 4.
        using var document = PageLabelTests.Open(3, "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Kids [4 0 R] >> >>", "<< /Nums [0 << /S /A >>] >>");
        var label = new PdfDictionary(1);
        label.Set(PdfName.Get("S"), PdfName.Get("r"));
        var node = new PdfDictionary(1);
        node.Set(PdfName.Get("Nums"), new PdfArray([PdfInteger.Zero, label]));
        document.SetObject(new PdfObjectId(4), node);

        document.Pages.RemoveAt((PdfPageIndex)0);

        PageLabelTests.Labels(document.Pages.Labels, 2).Should().Equal("ii", "iii");
        document.GetObject(4).Should().BeOfType<PdfDictionary>("the caller's object stays, though no tree names it now");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_edit_reuses_no_object_its_tree_names_under_another_generation(bool kid)
    {
        // The caller's own object, added under generation 0, which the catalog's tree names under generation 1: as a kid,
        // or as a label's prefix.
        using var document = PageLabelTests.Open(3, Catalog, "<< /Nums [0 << /S /A >>] >>");
        var added = document.AddObject(kid ? new PdfDictionary() : PdfString.FromText("p-"));
        var other = new PdfReference(new PdfObjectId(added.Id.Number, 1));
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        var root = new PdfDictionary(1);

        if (kid)
        {
            root.Set(PdfName.Kids, new PdfArray([other]));
        }
        else
        {
            var label = new PdfDictionary(2);
            label.Set(PdfName.Get("S"), PdfName.Get("A"));
            label.Set(PdfName.Get("P"), other);
            root.Set(PdfName.Get("Nums"), new PdfArray([PdfInteger.Zero, label]));
        }

        catalog.Set(PdfName.Get("PageLabels"), root);
        document.SetObject(new PdfObjectId(1), catalog);

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.GetObject(added.Id).Should().NotBeNull().And.NotBeOfType<PdfNull>();
    }

    [Theory]
    [InlineData("move")]
    [InlineData("remove")]
    [InlineData("insert")]
    public void An_edit_whose_labels_need_a_number_none_is_left_for_changes_nothing(string edit)
    {
        // Seventy pages, a range each behind a prefix of its own: the tree written back has more ranges than a leaf holds, and
        // needs nodes of their own. The caller took the last object number but one, so that none is left for them, an inserted
        // page taking the one left: the edit is refused before it moves a page, and each page keeps its label (#935).
        const int Pages = 70;
        var keys = new StringBuilder();

        for (var key = 0; key < Pages; key++)
        {
            keys.Append(CultureInfo.InvariantCulture, $"{key} << /P (p{key}-) >> ");
        }

        using var document = PageLabelTests.Open(Pages, Catalog, $"<< /Nums [{keys}] >>");
        document.SetObject(new PdfObjectId(int.MaxValue - 1), PdfNull.Instance);
        var pages = Ids(document);
        var labels = PageLabelTests.Labels(document.Pages.Labels, Pages);

        Action act = edit switch
        {
            "move" => () => document.Pages.Move((PdfPageIndex)69, (PdfPageIndex)0),
            "remove" => () => document.Pages.RemoveAt((PdfPageIndex)0),
            _ => () => document.Pages.InsertBlank((PdfPageIndex)0, PdfRectangle.Letter),
        };

        FluentActions.Invoking(act).Should().Throw<InvalidOperationException>().WithMessage("*No object number is left*");
        Ids(document).Should().Equal(pages);
        PageLabelTests.Labels(document.Pages.Labels, Pages).Should().Equal(labels);
        document.Changes!.TryGet(1, out _).Should().BeFalse("the catalog is left as it was");
        document.Changes.TryGet(2, out _).Should().BeFalse("the page tree's root is left as it was");
    }

    [Fact]
    public void An_edit_takes_new_numbers_for_the_objects_its_labels_need_past_those_an_earlier_edit_wrote()
    {
        // Seventy pages, a range each: the first edit writes a tree of two leaves under its root; removing six pages leaves
        // 64 ranges, which the root holds, and lets go of the leaves; a page inserted first, a range of its own, then needs
        // two leaves again, numbered anew with the page.
        const int Pages = 70;
        var keys = new StringBuilder();

        for (var key = 0; key < Pages; key++)
        {
            keys.Append(CultureInfo.InvariantCulture, $"{key} << /P (p{key}-) >> ");
        }

        using var document = PageLabelTests.Open(Pages, Catalog, $"<< /Nums [{keys}] >>");
        var labels = PageLabelTests.Labels(document.Pages.Labels, Pages);

        document.Pages.Move((PdfPageIndex)69, (PdfPageIndex)0);
        Added(document).Should().Be(2);
        document.Pages.RemoveAt([.. Enumerable.Range(1, 6).Select(index => (PdfPageIndex)index)]);
        Added(document).Should().Be(0);
        document.Pages.InsertBlank((PdfPageIndex)0, PdfRectangle.Letter);
        Added(document).Should().Be(3, "the page inserted, and two leaves");

        string[] expected = ["", labels[69], .. labels[6..69]];
        PageLabelTests.Labels(document.Pages.Labels, 65).Should().Equal(expected);
    }

    [Fact]
    public void Removing_every_page_removes_the_labels_and_the_nodes_an_earlier_edit_added()
    {
        const int pages = 70;
        using var document = PageLabelTests.Open(pages, Catalog, "<< /Nums [0 << /S /D >>] >>");

        for (var turn = 1; turn < pages; turn++)
        {
            document.Pages.Move((PdfPageIndex)(pages - 1), (PdfPageIndex)(turn - 1));
        }

        Added(document).Should().Be(2);

        document.Pages.RemoveAt([.. Enumerable.Range(0, pages).Select(index => (PdfPageIndex)index)]);

        ((PdfDictionary)document.GetObject(1)).ContainsKey(PdfName.Get("PageLabels")).Should().BeFalse("no tree has a key 0 for no page");
        Added(document).Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_long_prefix_many_ranges_give_is_written_once(PdfSaveMode mode)
    {
        // A hundred pages, each its own range — every one numbered 1 — behind one prefix of 64 KiB, object 5.
        var text = new string('p', 64 * 1024);
        var keys = new StringBuilder();

        for (var key = 0; key < 100; key++)
        {
            keys.Append(key).Append(" << /S /D /P 5 0 R >> ");
        }

        using var document = PageLabelTests.Open(100, Catalog, $"<< /Nums [{keys}] >>", $"({text})");

        document.Pages.RemoveAt((PdfPageIndex)0);

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);

        // Once, the prefix is 64 KiB of the output; in each range, it was 6.4 MB.
        output.Length.Should().BeLessThan(512 * 1024);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        saved.Pages.Labels.Ranges.Should().HaveCount(99).And.OnlyContain(range => range.Prefix == text && range.FirstNumber == 1);
    }

    [Fact]
    public void A_reorder_behind_a_long_prefix_reuses_the_one_object_it_shares()
    {
        // Fifty pages behind one direct prefix of 1 KiB, run backward: each page a range, the prefix shared by all.
        const int pages = 50;
        var text = new string('p', 1024);
        using var document = PageLabelTests.Open(pages, Catalog, $"<< /Nums [0 << /S /D /P ({text}) >>] >>");

        for (var turn = 1; turn < pages; turn++)
        {
            document.Pages.Move((PdfPageIndex)(pages - 1), (PdfPageIndex)(turn - 1));
        }

        Added(document).Should().Be(1, "every edit wrote the shared prefix in the number the edit before it gave it");
        var tree = (PdfDictionary)((PdfDictionary)document.GetObject(1)).GetRaw(PdfName.Get("PageLabels"))!;
        tree.GetArray(PdfName.Get("Nums"))!.Count.Should().Be(2 * pages);

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        PageLabelTests.Labels(saved.Pages.Labels, pages).Should().Equal(
            Enumerable.Range(1, pages).Reverse().Select(n => text + n.ToString(CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Equal_prefixes_from_other_strings_share_a_range()
    {
        var builder = new PageLabelBuilder();

        builder.Add(new PageLabel(PdfPageLabelStyle.Decimal, new string('x', 100), 1));
        builder.Add(new PageLabel(PdfPageLabelStyle.Decimal, new string('x', 100), 2));
        builder.Add(new PageLabel(PdfPageLabelStyle.Decimal, new string('y', 100), 3));
        builder.Add(new PageLabel(PdfPageLabelStyle.Decimal, new string('y', 100), 4));

        var ranges = builder.ToLabels().Ranges;
        ranges.Should().HaveCount(2);
        ranges[1].StartIndex.Should().Be((PdfPageIndex)2);
    }

    [Fact]
    public void Removing_no_page_leaves_a_labeled_document_as_it_is()
    {
        using var document = PageLabelTests.Open(3, Catalog, "<< /Nums [0 << /S /D >> 7 << /S /A >>] >>");
        var version = document.ChangeVersion;

        document.Pages.RemoveAt();

        document.ChangeVersion.Should().Be(version);
    }

    [Fact]
    public void Removing_a_catalog_its_page_tree_lists_as_a_page_writes_no_labels()
    {
        // The page tree lists the catalog, object 1, as its first page: removing it leaves nothing to label.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [1 0 R 3 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /Nums [0 << /S /A >>] >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken);

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0)).Should().NotThrow();
    }

    [Fact]
    public void Removing_a_catalog_its_page_tree_lists_as_a_page_leaves_no_number_taken_for_its_labels()
    {
        // The page tree lists the catalog, object 1, as its first page, then seventy pages, each a range behind a prefix of its
        // own: the labels left need nodes of their own, numbered before the catalog goes with its page, then let go.
        const int Pages = 70;
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder("1 0 R ");
        var keys = new StringBuilder("0 << /P (catalog-) >> ");

        for (var page = 0; page < Pages; page++)
        {
            kids.Append(CultureInfo.InvariantCulture, $"{5 + page} 0 R ");
            keys.Append(CultureInfo.InvariantCulture, $"{page + 1} << /P (p{page}-) >> ");
            builder.WithObject(5 + page, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");
        }

        var bytes = builder
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {Pages + 1} >>")
            .WithObject(3, "<< >>")
            .WithObject(4, $"<< /Nums [{keys}] >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken);

        document.Pages.RemoveAt((PdfPageIndex)0);

        Added(document).Should().Be(0);
    }

    [Fact]
    public void A_removal_a_guard_stops_while_the_references_to_its_page_go_still_removes_the_page_with_its_label()
    {
        // The outline's item, object 6, nests deeper than the guard allows, and the document throws on a guard: the removal
        // throws as it reads the item, once the page is out of the tree. The page goes, its label with it; the item keeps its
        // destination, which reads as null.
        var options = PdfReaderOptions.Default with { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxNestingDepth = 4 } };
        using var document = PageLabelTests.Open(
            3,
            options,
            "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R /Outlines 5 0 R >>",
            "<< /Nums [0 << /P (a-) >> 1 << /P (b-) >> 2 << /P (c-) >>] >>",
            "<< /First 6 0 R /Last 6 0 R /Count 1 >>",
            "<< /Title (x) /Parent 5 0 R /Dest [7 0 R /Fit] /X [[[[[[1]]]]]] >>");

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0)).Should().Throw<PdfLimitExceededException>();

        Ids(document).Should().Equal(new PdfObjectId(8), new PdfObjectId(9));
        document.GetObject(7).Should().BeOfType<PdfNull>();
        PageLabelTests.Labels(document.Pages.Labels, 2).Should().Equal("b-", "c-");
    }

    [Fact]
    public void An_edit_carries_labels_past_the_guard_without_weighing_them()
    {
        // Two billion in letters is a label of 76,923,077 characters: the edit moves the ranges, never their text.
        var options = PdfReaderOptions.Default with { ThrowOnLimit = true };
        using var document = PageLabelTests.Open(3, options, Catalog, "<< /Nums [0 << /S /A /St 2000000000 >>] >>");

        document.Pages.RemoveAt((PdfPageIndex)1);
        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)0);
        document.Pages.InsertBlank((PdfPageIndex)0, PdfRectangle.Letter);

        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.LimitPageLabel);
        Ranges(document).Should().Equal("0 none", "1 A 2000000002", "2 A 2000000000");
    }

    [Fact]
    public void Labels_that_threw_are_read_again_rather_than_served_as_they_were_before_the_edit()
    {
        // 98, 99, then I: the blank page inserted before I continues 99 as 100, past a guard of two characters.
        var options = PdfReaderOptions.Default with { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxPageLabelLength = 2 } };
        using var document = PageLabelTests.Open(3, options, Catalog, "<< /Nums [0 << /S /D /St 98 >> 2 << /S /R >>] >>");
        _ = document.Pages.Labels;

        document.Pages.InsertBlank((PdfPageIndex)2, PdfRectangle.Letter);

        FluentActions.Invoking(() => document.Pages.Labels).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => document.Pages.Labels).Should().Throw<PdfLimitExceededException>("a read that threw leaves no labels to serve");

        document.Pages.RemoveAt((PdfPageIndex)0);
        Ranges(document).Should().Equal("0 D 99", "2 R 1");
    }

    [Fact]
    public void An_edit_writes_the_labels_in_the_catalog_a_chain_of_references_leads_to()
    {
        // Object 1, the trailer's /Root, holds a reference to the catalog, object 5.
        using var document = PageLabelTests.Open(3, "5 0 R", "<< /Nums [0 << /S /A >>] >>", Catalog);

        document.Pages.RemoveAt((PdfPageIndex)0);

        PageLabelTests.Labels(document.Pages.Labels, 2).Should().Equal("B", "C");
        ((PdfDictionary)document.GetObject(5)).GetRaw(PdfName.Get("PageLabels")).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void An_edit_refuses_labels_it_could_not_write_back_and_changes_nothing()
    {
        // The catalog is written as a stream: read as the catalog, it is no dictionary an edit can set.
        using var document = PageLabelTests.Open(
            3,
            "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R /Length 0 >>\nstream\n\nendstream",
            "<< /Nums [0 << /S /A >>] >>");
        var version = document.ChangeVersion;

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0)).Should().Throw<InvalidOperationException>()
            .WithMessage("*trailer's /Root is no reference to a catalog dictionary*");
        FluentActions.Invoking(() => document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)1)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => document.Pages.AddBlank(PdfRectangle.Letter)).Should().Throw<InvalidOperationException>();

        document.ChangeVersion.Should().Be(version);
        PageLabelTests.Labels(document.Pages.Labels, 3).Should().Equal("A", "B", "C");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_reorder_that_runs_numbers_down_costs_a_range_a_page_in_a_balanced_tree(PdfSaveMode mode)
    {
        const int pages = 100;
        using var document = PageLabelTests.Open(pages, Catalog, "<< /Nums [0 << /S /D >>] >>");

        // The last page moved first, a hundred times: the order runs backward.
        for (var turn = 1; turn < pages; turn++)
        {
            document.Pages.Move((PdfPageIndex)(pages - 1), (PdfPageIndex)(turn - 1));
        }

        var expected = Enumerable.Range(1, pages).Reverse().Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray();
        PageLabelTests.Labels(document.Pages.Labels, pages).Should().Equal(expected);
        document.Pages.Labels.Ranges.Should().HaveCount(pages, "no number follows the one before it");

        var root = (PdfDictionary)((PdfDictionary)document.GetObject(1)).GetRaw(PdfName.Get("PageLabels"))!;
        root.ContainsKey(PdfName.Get("Nums")).Should().BeFalse();
        root.GetArray(PdfName.Kids)!.Count.Should().Be(2, "a hundred ranges make two leaves of at most 64");
        Added(document).Should().Be(2, "each edit's tree took the numbers the one before it held");

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, pages).Should().Equal(expected);
        // The pages this test builds carry no resources; the validator finds nothing else, the label tree's nodes included.
        new PdfValidator().Validate(saved, cancellationToken: TestContext.Current.CancellationToken).Findings
            .Should().OnlyContain(finding => finding.RuleId.Value == "page-tree.resources-missing");
    }

    [Fact]
    public void A_tree_that_shrinks_removes_the_nodes_an_earlier_edit_added()
    {
        const int pages = 70;
        using var document = PageLabelTests.Open(pages, Catalog, "<< /Nums [0 << /S /D >>] >>");

        for (var turn = 1; turn < pages; turn++)
        {
            document.Pages.Move((PdfPageIndex)(pages - 1), (PdfPageIndex)(turn - 1));
        }

        Added(document).Should().Be(2);

        // Every page but the first five removed: five ranges fit in the root.
        document.Pages.RemoveAt([.. Enumerable.Range(5, pages - 5).Select(index => (PdfPageIndex)index)]);

        Added(document).Should().Be(0);
        PageLabelTests.Labels(document.Pages.Labels, 5).Should().Equal("70", "69", "68", "67", "66");
    }

    [Fact]
    public void Labels_compress_into_the_fewest_ranges_that_give_them()
    {
        var styles = Gen.Elements(PdfPageLabelStyle.None, PdfPageLabelStyle.Decimal, PdfPageLabelStyle.LowerRoman, PdfPageLabelStyle.UpperLetters);
        var label =
            from style in styles
            from prefix in Gen.Elements(string.Empty, "A-", "B-")
            from number in Gen.Elements(1L, 2L, 3L, 4L, long.MaxValue - 1, long.MaxValue)
            select style == PdfPageLabelStyle.None ? new PageLabel(style, prefix, 1) : new PageLabel(style, prefix, number);

        // A label more often continues the one before it, so that runs form.
        var sequence =
            from count in Gen.Choose(1, 40)
            from labels in Gen.ArrayOf(label, count)
            from continues in Gen.ArrayOf(Gen.Elements(true, true, false), count)
            select Runs(labels, continues);

        Check.One(Settings, Prop.ForAll(sequence.ToArbitrary(), labels =>
        {
            var builder = new PageLabelBuilder();

            foreach (var each in labels)
            {
                builder.Add(each);
            }

            var compressed = builder.ToLabels();
            var ranges = compressed.Ranges;

            for (var index = 0; index < labels.Length; index++)
            {
                if (compressed.LabelAt(index) != labels[index])
                {
                    return false;
                }
            }

            // Fewest: no range's first page continues the page before it.
            for (var at = 1; at < ranges.Count; at++)
            {
                if (Continues(labels[(int)ranges[at].StartIndex], labels[(int)ranges[at].StartIndex - 1]))
                {
                    return false;
                }
            }

            return ranges[0].StartIndex == (PdfPageIndex)0;
        }));
    }

    [Fact]
    public void Every_sequence_of_edits_keeps_each_page_s_label_with_it()
    {
        var range =
            from style in Gen.Elements(PdfPageLabelStyle.None, PdfPageLabelStyle.Decimal, PdfPageLabelStyle.UpperRoman, PdfPageLabelStyle.LowerLetters)
            from prefix in Gen.Elements(string.Empty, "A-", "Annexe ")
            from first in Gen.Choose(1, 30)
            select (style, prefix, first);
        var edit =
            from kind in Gen.Choose(0, 2)
            from a in Gen.Choose(0, 1000)
            from b in Gen.Choose(0, 1000)
            select (kind, a, b);
        var scenario =
            from pages in Gen.Choose(1, 30)
            from starts in Gen.SubListOf(Enumerable.Range(1, 29).ToArray())
            from ranges in Gen.ArrayOf(range, starts.Count + 1)
            from edits in Gen.ArrayOf(edit, 6)
            select (pages, starts: (int[])[0, .. starts.Where(start => start < pages).Order()], ranges, edits);

        Check.One(Settings, Prop.ForAll(scenario.ToArbitrary(), test =>
        {
            var tree = new StringBuilder("<< /Nums [");

            for (var at = 0; at < test.starts.Length; at++)
            {
                var (style, prefix, first) = test.ranges[at];
                tree.Append(test.starts[at]).Append(" << ");
                tree.Append(style switch
                {
                    PdfPageLabelStyle.Decimal => "/S /D ",
                    PdfPageLabelStyle.UpperRoman => "/S /R ",
                    PdfPageLabelStyle.LowerLetters => "/S /a ",
                    _ => string.Empty,
                });
                tree.Append(prefix.Length > 0 ? $"/P ({prefix}) " : string.Empty).Append("/St ").Append(first).Append(" >> ");
            }

            using var document = PageLabelTests.Open(test.pages, Catalog, tree.Append("] >>").ToString());

            // The model: each page's label from the range it falls in, as the tree above writes it.
            var model = new List<PageLabel>(test.pages);

            for (var page = 0; page < test.pages; page++)
            {
                var at = test.starts.Length - 1;

                while (test.starts[at] > page)
                {
                    at--;
                }

                var (style, prefix, first) = test.ranges[at];
                model.Add(new PageLabel(style, prefix, first).After(page - test.starts[at]));
            }

            foreach (var (kind, a, b) in test.edits)
            {
                var count = model.Count;

                if (kind == 0 && count > 1)
                {
                    document.Pages.RemoveAt((PdfPageIndex)(a % count));
                    model.RemoveAt(a % count);
                }
                else if (kind == 1)
                {
                    var (from, to) = (a % count, b % count);
                    document.Pages.Move((PdfPageIndex)from, (PdfPageIndex)to);
                    var moved = model[from];
                    model.RemoveAt(from);
                    model.Insert(to, moved);
                }
                else
                {
                    var at = a % (count + 1);
                    document.Pages.InsertBlank((PdfPageIndex)at, PdfRectangle.Letter);
                    model.Insert(at, at == 0 ? PageLabel.Empty : model[at - 1].After(1));
                }

                if (!PageLabelTests.Labels(document.Pages.Labels, model.Count).SequenceEqual(Format(model)))
                {
                    return false;
                }
            }

            using var saved = Reopen(document, PdfSaveMode.Incremental);
            return PageLabelTests.Labels(saved.Pages.Labels, model.Count).SequenceEqual(Format(model));
        }));

        static IEnumerable<string> Format(List<PageLabel> model) =>
            model.Select(label => PdfPageLabels.Format(label, PdfReaderLimits.Default.MaxPageLabelLength));
    }

    private static Config Settings =>
        Config.QuickThrowOnFailure.WithMaxTest(100).WithReplay(0x5EED_0884UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    private static PageLabel[] Runs(PageLabel[] labels, bool[] continues)
    {
        for (var at = 1; at < labels.Length; at++)
        {
            if (continues[at])
            {
                labels[at] = labels[at - 1].After(1);
            }
        }

        return labels;
    }

    /// <summary>Places each object in a list, under numbers of its own.</summary>
    /// <summary>Whether a range whose last page is labeled <paramref name="previous"/> labels the page after it
    /// <paramref name="label"/>: the same style and prefix, and the next number where the style writes one.</summary>
    private static bool Continues(PageLabel label, PageLabel previous) =>
        label.Style == previous.Style
        && string.Equals(label.Prefix, previous.Prefix, StringComparison.Ordinal)
        && (label.Style == PdfPageLabelStyle.None || (previous.Number < long.MaxValue && label.Number == previous.Number + 1));

    private sealed class ListSink : NumberTree.ISink
    {
        public List<PdfObject> Added { get; } = [];

        public PdfReference Add(PdfObject value)
        {
            Added.Add(value);
            return new PdfReference(new PdfObjectId(1000 + Added.Count));
        }
    }

    /// <summary>Gives the object of each page, in order.</summary>
    private static PdfObjectId?[] Ids(PdfDocument document) => [.. document.Pages.Select(page => page.Id)];

    /// <summary>Counts the objects the change set added: the label tree's nodes, where no page was added.</summary>
    private static int Added(PdfDocument document)
    {
        var count = 0;

        for (var number = 1; number <= document.Changes!.HighestNumber; number++)
        {
            if (document.Changes.TryGet(number, out var change) && change.Kind == PdfChangeKind.Added)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Each range as its start, its style, its first number where it has a style, and its prefix where it has one.</summary>
    /// <remarks>The ranges are read as an edit reads them, unweighed against the guard.</remarks>
    private static string[] Ranges(PdfDocument document) =>
    [
        .. PageLabelReader.Read(document, document.Pages.Count, weigh: false).Ranges.Select(range =>
        {
            var code = range.Style switch
            {
                PdfPageLabelStyle.LowerRoman => "r",
                PdfPageLabelStyle.UpperRoman => "R",
                PdfPageLabelStyle.UpperLetters => "A",
                PdfPageLabelStyle.Decimal => "D",
                PdfPageLabelStyle.None => "none",
                _ => "?",
            };
            var number = range.Style == PdfPageLabelStyle.None ? string.Empty : " " + range.FirstNumber.ToString(CultureInfo.InvariantCulture);
            var prefix = range.Prefix.Length > 0 ? " " + range.Prefix : string.Empty;
            return string.Create(CultureInfo.InvariantCulture, $"{(int)range.StartIndex} {code}{number}{prefix}");
        }),
    ];

    private static PdfDocument Reopen(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        return new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
    }
}
