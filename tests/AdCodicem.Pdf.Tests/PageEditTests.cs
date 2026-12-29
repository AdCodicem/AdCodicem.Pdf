using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's second slice: <see cref="PdfPageCollection"/> rotates, removes, moves and inserts pages in place, the edits waiting
/// in the change set for the save, and every owner of a reference to a page removed drops it, reported.
/// </summary>
public class PageEditTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>A root giving a media box and a rotation, with node 3 (pages 4 and 5) and page 6.</summary>
    private static readonly string[] Tree =
    [
        Catalog,
        "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 3 /MediaBox [0 0 600 800] /Rotate 90 /Resources << /Font << >> >> >>",
        "<< /Type /Pages /Parent 2 0 R /Kids [4 0 R 5 0 R] /Count 2 /MediaBox [0 0 300 400] >>",
        "<< /Type /Page /Parent 3 0 R >>",
        "<< /Type /Page /Parent 3 0 R /Rotate 0 >>",
        "<< /Type /Page /Parent 2 0 R >>",
    ];

    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_rotation_is_the_pages_own_and_leaves_its_siblings_as_they_were(PdfSaveMode mode)
    {
        using var document = Open(Tree);

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
        document.Pages.Rotate((PdfPageIndex)2, PdfPageRotation.Create(-90));

        document.Pages[(PdfPageIndex)0].Rotate.Should().Be(PdfPageRotation.Clockwise180, "page 4 inherits 90 from the root, and turns 90 more");
        document.Pages[(PdfPageIndex)1].Rotate.Should().Be(PdfPageRotation.None, "its sibling keeps its own rotation");
        document.Pages[(PdfPageIndex)2].Rotate.Should().Be(PdfPageRotation.None);
        ((PdfDictionary)document.GetObject(2)).GetInteger(PdfName.Rotate).Should().Be(90, "the inherited value is never changed");

        using var saved = Reopen(document, mode);
        Rotations(saved).Should().Equal(180, 0, 0);
    }

    [Fact]
    public void A_rotation_of_many_turns_does_not_overflow()
    {
        using var document = Open(Tree);

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Create(int.MaxValue - (int.MaxValue % 90)));

        document.Pages[(PdfPageIndex)0].Dictionary.GetInteger(PdfName.Rotate).Should().BeOneOf(0, 90, 180, 270);
    }

    [Fact]
    public void A_blank_page_takes_neither_the_rotation_nor_the_crop_box_of_its_node()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /Rotate 90 /CropBox [10 10 20 20] /MediaBox [0 0 600 800] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.AddBlank(new PdfRectangle(0, 0, 100, 200));

        var blank = document.Pages[(PdfPageIndex)1];
        blank.Rotate.Should().Be(PdfPageRotation.None);
        blank.CropBox.Should().Be(new PdfRectangle(0, 0, 100, 200));
    }

    [Fact]
    public void A_kid_reached_through_another_object_is_refused_before_any_change()
    {
        // Node 2 lists object 4, which holds a reference to page 3: the walk reaches the page, an edit cannot find it. Page 1
        // is found, and is the first a removal takes out: the check before it keeps it in.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [4 0 R 5 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "3 0 R",
            "<< /Type /Page /Parent 2 0 R >>");

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0, (PdfPageIndex)1)).Should().Throw<InvalidOperationException>().WithMessage("*PdfRepairer*");
        FluentActions.Invoking(() => document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)1)).Should().Throw<InvalidOperationException>();
        document.ChangeVersion.Should().Be(0);
    }

    [Fact]
    public void Lists_made_for_edits_a_restored_mark_took_back_are_not_served_when_as_many_other_edits_follow()
    {
        // A mark taken, as a repair takes one: a page removed, a file attached, the pages, their labels and the attachments
        // listed. The mark restored, as many edits of the catalog bring the count of edits back where the lists were made,
        // for a document that holds its three pages again and no attachment (#1000).
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /r >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        var mark = document.MarkChanges();

        document.Pages.RemoveAt((PdfPageIndex)0);
        _ = document.Attachments.Add(new PdfAttachmentSpec("a.txt", () => new MemoryStream([1])));
        document.Pages.Should().HaveCount(2);
        PageLabelTests.Labels(document.Pages.Labels, 2).Should().Equal("ii", "iii");
        document.Attachments.Should().ContainSingle();
        var edits = document.ChangeVersion;
        document.RestoreChanges(mark);

        for (var at = 0; at < edits; at++)
        {
            document.SetObject(new PdfObjectId(1), catalog);
        }

        document.ChangeVersion.Should().Be(edits);
        document.Pages.Should().HaveCount(3);
        PageLabelTests.Labels(document.Pages.Labels, 3).Should().Equal("i", "ii", "iii");
        document.Attachments.Should().BeEmpty();
    }

    [Fact]
    public void Lists_made_before_a_mark_serve_the_document_its_restore_leaves()
    {
        // The pages and their labels listed, a mark taken, the catalog edited, the mark restored: the document holds the edits
        // it held when they were listed, and the same lists serve it again, the tree not walked once more.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Nums [0 << /S /r >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        var list = document.Pages.Listed();
        var labels = document.Pages.Labels;
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        var mark = document.MarkChanges();

        document.SetObject(new PdfObjectId(1), catalog);
        document.RestoreChanges(mark);

        document.Pages.Listed().Should().BeSameAs(list);
        document.Pages.Labels.Should().BeSameAs(labels);
    }

    [Fact]
    public void A_mark_taken_after_another_was_restored_and_edits_followed_puts_back_the_state_it_took()
    {
        // A page removed under a first mark, its list made, the mark restored, and as many edits of the catalog: the count of
        // edits is where the list was made, the state is not. A second mark taken there and restored puts back that state, so
        // the list of the edits the first restore took back is still not served.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        var first = document.MarkChanges();
        document.Pages.RemoveAt((PdfPageIndex)0);
        var edits = document.ChangeVersion;
        document.RestoreChanges(first);

        for (var at = 0; at < edits; at++)
        {
            document.SetObject(new PdfObjectId(1), catalog);
        }

        var second = document.MarkChanges();
        document.SetObject(new PdfObjectId(1), catalog);
        document.RestoreChanges(second);

        document.ChangeVersion.Should().Be(edits);
        Ids(document).Should().Equal(3, 4, 5);
    }

    [Fact]
    public void Rotating_every_page_in_turn_reads_each_page_a_bounded_number_of_times()
    {
        // Two hundred pages, past the reader's cache of 64 objects, each turned in its turn: each edit keeps the list it made, so
        // that the next does not walk the tree, reading every page, again.
        const int Pages = 200;
        var objects = new Dictionary<int, string>
        {
            [1] = Catalog,
            [2] = $"<< /Type /Pages /Kids [{References(10, Pages)}] /Count {Pages} >>",
        };

        for (var at = 0; at < Pages; at++)
        {
            objects[10 + at] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            for (var at = 0; at < Pages; at++)
            {
                document.Pages.Rotate((PdfPageIndex)at, PdfPageRotation.Clockwise90);
            }

            Enumerable.Range(10, Pages).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeLessThanOrEqualTo(4, "the tree is walked once, and each page read when it is turned");
        }
    }

    [Fact]
    public void A_list_an_edit_changed_is_walked_again_once_a_restore_takes_the_edit_back()
    {
        // A page removed changes the list in place; the mark restored, the list is walked again and holds both pages.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        document.Pages.Should().HaveCount(2);
        var mark = document.MarkChanges();
        document.Pages.RemoveAt((PdfPageIndex)0);
        var cut = document.Pages.Listed();

        document.RestoreChanges(mark);

        document.Pages.Listed().Should().NotBeSameAs(cut);
        Ids(document).Should().Equal(3, 4);
    }

    [Fact]
    public void An_enumeration_across_a_restored_mark_and_as_many_edits_after_it_is_refused()
    {
        // The enumeration began on the pages a removal left; the mark restored and as many edits made, the count of edits is
        // where it began, but the document is another: the next page is refused, not read from the list of the edits taken back.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        var mark = document.MarkChanges();
        document.Pages.RemoveAt((PdfPageIndex)0);
        var edits = document.ChangeVersion;
        using var pages = document.Pages.GetEnumerator();
        pages.MoveNext().Should().BeTrue();

        document.RestoreChanges(mark);

        for (var at = 0; at < edits; at++)
        {
            document.SetObject(new PdfObjectId(1), catalog);
        }

        document.ChangeVersion.Should().Be(edits);
        FluentActions.Invoking(() => pages.MoveNext()).Should().Throw<InvalidOperationException>();
        document.Pages.Select(page => page.Id!.Value.Number).Should().Equal([3, 4, 5], "an enumeration begun on the document as it is goes through");
    }

    [Fact]
    public void A_node_an_edit_turned_into_no_dictionary_or_left_without_kids_is_refused_by_the_check()
    {
        // The list taken, node 3 is recorded as an integer, then as a node without kids: checking its pages refuses each.
        using var document = Open(Tree);
        var list = document.Pages.Listed();
        var editor = new PageTreeEditor(document, list);
        PageList.Slot[] slots = [list[0], list[1]];

        document.SetObject(new PdfObjectId(3), PdfInteger.Create(1));
        FluentActions.Invoking(() => editor.Check(slots)).Should().Throw<InvalidOperationException>().WithMessage("*is no dictionary an edit can change*");

        var node = new PdfDictionary(1);
        node.Set(PdfName.Type, PdfName.Pages);
        document.SetObject(new PdfObjectId(3), node);
        FluentActions.Invoking(() => editor.Check(slots)).Should().Throw<InvalidOperationException>().WithMessage("*has no kids an edit can change*");
    }

    [Fact]
    public void A_page_its_node_no_longer_lists_is_refused_by_the_take_out_the_first_given()
    {
        // The list taken, node 3 is recorded with no kids: taking out pages 4, 5 and 6 refuses page 4, the first node 3 lost.
        using var document = Open(Tree);
        var list = document.Pages.Listed();
        var editor = new PageTreeEditor(document, list);
        var node = ((PdfDictionary)document.GetObject(3)).Clone();
        node.Set(PdfName.Kids, new PdfArray());
        document.SetObject(new PdfObjectId(3), node);

        FluentActions.Invoking(() => editor.TakeOut([list[0], list[1], list[2]])).Should().Throw<InvalidOperationException>().WithMessage("*lists object 4 *");
    }

    [Fact]
    public void A_page_its_node_no_longer_lists_is_refused_by_the_take_out_after_pages_of_other_nodes_and_of_its_own()
    {
        // The root lists node 3 (pages 4 and 5), then pages 6 and 7; the list taken, the root is recorded without page 7: taking out
        // the four pages refuses page 7, given after node 3's pages and after page 6, which the root still lists.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 6 0 R 7 0 R] /Count 4 >>",
            "<< /Type /Pages /Parent 2 0 R /Kids [4 0 R 5 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 3 0 R >>",
            "<< /Type /Page /Parent 3 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        var list = document.Pages.Listed();
        var editor = new PageTreeEditor(document, list);
        var root = ((PdfDictionary)document.GetObject(2)).Clone();
        root.Set(PdfName.Kids, new PdfArray([new PdfReference(new PdfObjectId(3)), new PdfReference(new PdfObjectId(6))]));
        document.SetObject(new PdfObjectId(2), root);

        FluentActions.Invoking(() => editor.TakeOut([list[0], list[1], list[2], list[3]])).Should().Throw<InvalidOperationException>().WithMessage("*lists object 7 *");
    }

    [Theory]
    [InlineData("")]
    [InlineData("/Count (two) ")]
    public void Counts_above_a_node_whose_count_is_missing_or_no_integer_still_drop(string count)
    {
        // Node 3 holds both pages with no count, or one that is no integer: removing one leaves its count as it was, and the root
        // above it counts one page.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 2 >>",
            $"<< /Type /Pages /Parent 2 0 R /Kids [4 0 R 5 0 R] {count}>>",
            "<< /Type /Page /Parent 3 0 R >>",
            "<< /Type /Page /Parent 3 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        Root(document).GetInteger(PdfName.Count).Should().Be(1);
        var left = ((PdfDictionary)document.GetObject(3)).GetRaw(PdfName.Count);

        if (count.Length == 0)
        {
            left.Should().BeNull();
        }
        else
        {
            left.Should().BeOfType<PdfString>();
        }

        Ids(document).Should().Equal(5);
    }

    [Fact]
    public void Content_an_annotation_several_pages_removed_list_holds_is_reported_at_the_first_of_them()
    {
        // Pages 3 and 4 share one /Annots array, whose link a structure element's object reference names: both removed, the
        // reference goes, reported at page 0, the first page removed that lists the link.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 8 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "[7 0 R]",
            "<< /Subtype /Link /Rect [0 0 1 1] >>",
            "<< /Type /StructTreeRoot /K 9 0 R >>",
            "<< /Type /StructElem /S /Link /P 8 0 R /K << /Type /OBJR /Obj 7 0 R >> >>");

        document.Pages.RemoveAt((PdfPageIndex)1, (PdfPageIndex)0);

        Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
            .Which.PageIndex.Should().Be((PdfPageIndex)0);
    }

    [Fact]
    public void The_first_page_a_removal_cannot_find_in_its_node_is_the_one_refused()
    {
        // Node 3 lists page 5, node 4 and object 6, which holds a reference to page 7; node 4 lists object 8, which holds one to
        // page 9, and page 10. In page order, 5, 9, 10, 7: page 9 is the first its node cannot find, though node 3 came first.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 4 >>",
            "<< /Type /Pages /Parent 2 0 R /Kids [5 0 R 4 0 R 6 0 R] /Count 4 >>",
            "<< /Type /Pages /Parent 3 0 R /Kids [8 0 R 10 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 3 0 R >>",
            "7 0 R",
            "<< /Type /Page /Parent 3 0 R >>",
            "9 0 R",
            "<< /Type /Page /Parent 4 0 R >>",
            "<< /Type /Page /Parent 4 0 R >>");

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0, (PdfPageIndex)1, (PdfPageIndex)3))
            .Should().Throw<InvalidOperationException>().WithMessage("*lists object 9 *");
        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)3, (PdfPageIndex)2, (PdfPageIndex)0))
            .Should().Throw<InvalidOperationException>().WithMessage("*lists object 7 *");
        document.ChangeVersion.Should().Be(0);
    }

    [Fact]
    public void A_count_below_the_pages_removed_under_it_ends_at_zero()
    {
        // The root counts one page where it lists three: two removed leave a count of 0, not -1.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0, (PdfPageIndex)2);

        Root(document).GetInteger(PdfName.Count).Should().Be(0);
        Ids(document).Should().Equal(4);
    }

    [Fact]
    public void Pages_removed_together_leave_each_node_its_other_kids_and_every_count_lowered_by_the_pages_gone_below_it()
    {
        // Trees of up to six nodes and twenty pages, each node's kids in its /Kids or in an array of their own, and any pages
        // removed in one call: each node keeps its other kids in order, and its count drops by the pages that went below it.
        var scenario =
            from nodes in Gen.Choose(1, 6)
            from parents in Gen.ArrayOf(Gen.Choose(0, 1000), nodes)
            from pages in Gen.Choose(1, 20)
            from homes in Gen.ArrayOf(Gen.Choose(0, 1000), pages)
            from order in Gen.Shuffle(Enumerable.Range(0, nodes - 1 + pages).ToArray())
            from own in Gen.ArrayOf(Gen.Elements(false, true), nodes)
            from removed in Gen.SubListOf(Enumerable.Range(0, pages).ToArray())
            select (nodes, parents, pages, homes, order, own, removed);

        Check.One(Settings, Prop.ForAll(scenario.ToArbitrary(), test =>
        {
            // Node j is object 2 + j, below node parents[j] % j; page i is object 2 + nodes + i, below node homes[i] % nodes; node
            // j's own array of kids, when it has one, is object 2 + nodes + pages + j. Each node lists its kids in shuffled order.
            var (nodes, pages) = (test.nodes, test.pages);
            int Parent(int node) => node == 0 ? -1 : test.parents[node] % node;
            var kids = Enumerable.Range(0, nodes).Select(_ => new List<int>()).ToArray();
            var counts = new int[nodes];

            foreach (var item in test.order)
            {
                if (item < nodes - 1)
                {
                    kids[Parent(item + 1)].Add(2 + item + 1);
                }
                else
                {
                    var page = item - (nodes - 1);
                    kids[test.homes[page] % nodes].Add(2 + nodes + page);

                    for (var node = test.homes[page] % nodes; node >= 0; node = Parent(node))
                    {
                        counts[node]++;
                    }
                }
            }

            var bodies = new List<string> { Catalog };

            for (var node = 0; node < nodes; node++)
            {
                var list = string.Join(' ', kids[node].Select(number => $"{number} 0 R"));
                bodies.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"<< /Type /Pages {(node == 0 ? string.Empty : $"/Parent {2 + Parent(node)} 0 R ")}/Kids {(test.own[node] ? $"{2 + nodes + pages + node} 0 R" : $"[{list}]")} /Count {counts[node]} >>"));
            }

            for (var page = 0; page < pages; page++)
            {
                bodies.Add($"<< /Type /Page /Parent {2 + (test.homes[page] % nodes)} 0 R >>");
            }

            for (var node = 0; node < nodes; node++)
            {
                bodies.Add($"[{string.Join(' ', kids[node].Select(number => $"{number} 0 R"))}]");
            }

            // The pages in the tree's order, and the objects of those removed.
            var inOrder = new List<int>();
            Walk(0);
            var gone = test.removed.Select(index => inOrder[index]).ToHashSet();

            using var document = Open([.. bodies]);
            document.Pages.RemoveAt([.. test.removed.Select(index => (PdfPageIndex)index)]);

            if (!Ids(document).SequenceEqual(inOrder.Where(number => !gone.Contains(number))))
            {
                return false;
            }

            for (var node = 0; node < nodes; node++)
            {
                var dictionary = (PdfDictionary)document.GetObject(2 + node);
                var left = dictionary.GetRaw(PdfName.Kids)!.Resolve().AsArray()!.Select(kid => ((PdfReference)kid).Id.Number);

                if (!left.SequenceEqual(kids[node].Where(number => !gone.Contains(number))) ||
                    dictionary.GetInteger(PdfName.Count) != counts[node] - Below(node))
                {
                    return false;
                }
            }

            return true;

            void Walk(int node)
            {
                foreach (var number in kids[node])
                {
                    if (number < 2 + nodes)
                    {
                        Walk(number - 2);
                    }
                    else
                    {
                        inOrder.Add(number);
                    }
                }
            }

            int Below(int node) =>
                kids[node].Sum(number => number < 2 + nodes ? Below(number - 2) : gone.Contains(number) ? 1 : 0);
        }));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Removed_pages_leave_their_nodes_and_every_count_above(PdfSaveMode mode)
    {
        using var document = Open(Tree);

        document.Pages.RemoveAt((PdfPageIndex)2, (PdfPageIndex)0);

        document.Pages.Should().ContainSingle().Which.Id.Should().Be(new PdfObjectId(5));
        ((PdfDictionary)document.GetObject(2)).GetInteger(PdfName.Count).Should().Be(1);
        ((PdfDictionary)document.GetObject(3)).GetInteger(PdfName.Count).Should().Be(1);

        using var saved = Reopen(document, mode);
        saved.Pages.Should().ContainSingle();
        saved.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400));
        new PdfValidator().Validate(saved, cancellationToken: TestContext.Current.CancellationToken).Findings
            .Should().NotContain(finding => finding.RuleId.Value.StartsWith("page-tree.", StringComparison.Ordinal));
    }

    [Fact]
    public void A_removal_names_each_page_once_and_within_the_document()
    {
        using var document = Open(Tree);

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)1, (PdfPageIndex)1)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)3)).Should().Throw<ArgumentOutOfRangeException>();
        document.ChangeVersion.Should().Be(0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_moved_under_another_node_keeps_what_it_inherited(PdfSaveMode mode)
    {
        using var document = Open(Tree);

        document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)2);

        Ids(document).Should().Equal(5, 6, 4);
        var moved = document.Pages[(PdfPageIndex)2];
        moved.MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400), "node 3's media box became the page's own");
        moved.Rotate.Should().Be(PdfPageRotation.Clockwise90);
        moved.Resources.Should().NotBeNull();
        moved.Dictionary.GetRaw(PdfName.Parent).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(2));

        using var saved = Reopen(document, mode);
        Ids(saved).Should().HaveCount(3);
        saved.Pages[(PdfPageIndex)2].MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400));

        if (mode == PdfSaveMode.Incremental)
        {
            ((PdfDictionary)saved.GetObject(3)).GetInteger(PdfName.Count).Should().Be(1, "an update writes the nodes it changed");
        }
        else
        {
            Root(saved).GetArray(PdfName.Kids)!.Count.Should().Be(3, "a rewrite writes a fresh tree, its root holding the pages");
        }
    }

    [Fact]
    public void A_page_moved_within_its_node_changes_only_the_order()
    {
        using var document = Open(Tree);

        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)0);
        document.Pages.Move((PdfPageIndex)2, (PdfPageIndex)2);

        Ids(document).Should().Equal(5, 4, 6);
        document.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.MediaBox).Should().BeFalse("the page did not leave its node");
        FluentActions.Invoking(() => document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)3)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_blank_page_goes_where_it_is_asked(PdfSaveMode mode)
    {
        using var document = Open(Tree);

        document.Pages.InsertBlank((PdfPageIndex)0, new PdfRectangle(0, 0, 100, 200));
        document.Pages.InsertBlank((PdfPageIndex)2, PdfRectangle.Letter);
        document.Pages.AddBlank(new PdfRectangle(0, 0, 10.5, 20));

        document.Pages.Should().HaveCount(6);
        document.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 100, 200));
        document.Pages[(PdfPageIndex)1].Id.Should().Be(new PdfObjectId(4));
        document.Pages[(PdfPageIndex)2].MediaBox.Should().Be(PdfRectangle.Letter);
        document.Pages[(PdfPageIndex)5].MediaBox.Should().Be(new PdfRectangle(0, 0, 10.5, 20));
        document.Pages[(PdfPageIndex)5].Resources!.Count.Should().Be(0);

        using var saved = Reopen(document, mode);
        saved.Pages.Should().HaveCount(6);
        Root(saved).GetInteger(PdfName.Count).Should().Be(6);
        FluentActions.Invoking(() => document.Pages.InsertBlank((PdfPageIndex)7, PdfRectangle.Letter)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void A_tree_left_with_no_page_takes_a_blank_one_at_its_root()
    {
        using var document = Open(Tree);

        document.Pages.RemoveAt((PdfPageIndex)0, (PdfPageIndex)1, (PdfPageIndex)2);
        document.Pages.AddBlank(PdfRectangle.Letter);

        document.Pages.Should().ContainSingle();
        document.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Parent).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(2);
    }

    [Fact]
    public void Kids_written_as_an_array_of_their_own_are_edited_there()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids 3 0 R /Count 2 >>",
            "[4 0 R 5 0 R]",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.GetObject(3).Should().BeOfType<PdfArray>().Which.Count.Should().Be(1);
        document.Pages.Should().ContainSingle().Which.Id.Should().Be(new PdfObjectId(5));
    }

    [Theory]
    [InlineData("<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 >>", "<< /Type /Page /Parent 2 0 R >>")]
    [InlineData("<< /Type /Pages /Kids [3 0 R null] /Count 2 >>", "<< /Type /Page /Parent 2 0 R >>")]
    [InlineData("<< /Type /Pages /Kids [<< /Type /Page >>] /Count 1 >>", "null")]
    public void A_tree_an_edit_cannot_change_in_place_is_refused(string root, string page)
    {
        using var document = Open(Catalog, root, page);

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0)).Should().Throw<InvalidOperationException>().WithMessage("*PdfRepairer*");
        FluentActions.Invoking(() => document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)0)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => document.Pages.AddBlank(PdfRectangle.Letter)).Should().Throw<InvalidOperationException>();
        document.ChangeVersion.Should().Be(0);
    }

    [Fact]
    public void A_tree_a_guard_cut_is_not_edited()
    {
        // The root runs past MaxObjectLength after its /Kids: what the reader gives of it is not the whole node, and an edit
        // writing it back would drop what was cut.
        var builder = new TestPdfBuilder();
        builder.WithObject(1, Catalog);
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /Padding (" + new string('x', 2048) + ") >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        builder.WithObject(4, "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(
            builder.BuildClassic(rootNumber: 1));

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0)).Should().Throw<InvalidOperationException>();
        document.ChangeVersion.Should().Be(0);
    }

    [Fact]
    public void A_count_that_lies_stays_at_zero()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 0 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        ((PdfDictionary)document.GetObject(2)).GetInteger(PdfName.Count).Should().Be(0);
    }

    [Fact]
    public void A_node_written_inside_the_catalog_is_refused_as_such()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages << /Type /Pages /Kids [2 0 R] /Count 1 >> >>",
            "<< /Type /Page >>");

        FluentActions.Invoking(() => document.Pages.RemoveAt((PdfPageIndex)0)).Should().Throw<InvalidOperationException>().WithMessage("*inside another object*");
    }

    [Fact]
    public void Structures_that_loop_are_walked_once()
    {
        // The name tree's leaf lists the root again, the structure element lists itself, the field lists itself.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 5 0 R >> /StructTreeRoot 6 0 R /AcroForm << /Fields [8 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [9 0 R] >>",
            "<< /Kids [5 0 R 10 0 R] >>",
            "<< /Type /StructTreeRoot /K 7 0 R >>",
            "<< /Type /StructElem /S /P /Pg 4 0 R /K [0 7 0 R 6 0 R] >>",
            "<< /T (Loop) /Kids [9 0 R 8 0 R] >>",
            "<< /Subtype /Widget /Parent 8 0 R /P 4 0 R >>",
            "<< /Names [(a) [4 0 R /Fit]] /Kids [5 0 R] >>");

        document.Pages.RemoveAt((PdfPageIndex)1);

        var report = Report(document);
        report.Count(PdfOperationCode.NamedDestinationRemoved).Should().Be(1);
        report.Count(PdfOperationCode.StructureContentRemoved).Should().Be(1);
        report.Count(PdfOperationCode.WidgetRemoved).Should().Be(1);
    }

    [Fact]
    public void A_count_that_is_no_integer_is_left_as_it_is()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count (two) >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        ((PdfDictionary)document.GetObject(2)).GetRaw(PdfName.Count).Should().BeOfType<PdfString>();
    }

    [Fact]
    public void A_page_moved_keeps_its_own_entries_and_takes_a_default_its_new_node_would_override()
    {
        // The root gives nothing; node 3 gives a media box, a rotation and resources. Page 5, under the root, has its own
        // crop box and no media box anywhere: moved under node 3, it keeps its crop box and takes US Letter, no rotation
        // and empty resources rather than node 3's.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>",
            "<< /Type /Pages /Parent 2 0 R /Kids [4 0 R] /Count 1 /MediaBox [0 0 50 50] /Rotate 180 /Resources << /Font << >> >> >>",
            "<< /Type /Page /Parent 3 0 R >>",
            "<< /Type /Page /Parent 2 0 R /CropBox [0 0 100 100] >>");

        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)0);

        var moved = document.Pages[(PdfPageIndex)0];
        moved.Id.Should().Be(new PdfObjectId(5));
        moved.MediaBox.Should().Be(PdfRectangle.Letter);
        moved.CropBox.Should().Be(new PdfRectangle(0, 0, 100, 100));
        moved.Rotate.Should().Be(PdfPageRotation.None);
        moved.Resources!.Count.Should().Be(0);
    }

    [Fact]
    public void A_removal_of_no_page_changes_nothing()
    {
        using var document = Open(Tree);

        document.Pages.RemoveAt();

        document.Pages.Should().HaveCount(3);
    }

    [Fact]
    public void Structure_kids_in_an_array_of_their_own_and_a_name_tree_in_the_catalog_are_edited_there()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [(a) [4 0 R /Fit] (b) [3 0 R /Fit]] >> >> /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K 6 0 R >>",
            "<< /Type /StructElem /S /P /Pg 3 0 R /K 7 0 R >>",
            "[0 << /Type /MCR /Pg 4 0 R /MCID 1 >> /Junk]");

        document.Pages.RemoveAt((PdfPageIndex)1);

        document.GetObject(7).Should().BeOfType<PdfArray>().Which.Count.Should().Be(2);
        document.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests)!.GetArray(PdfName.Names)!.Count.Should().Be(2);
    }

    [Fact]
    public void A_document_with_no_tree_has_no_page_to_add_to()
    {
        using var document = Open("<< /Type /Catalog >>");

        FluentActions.Invoking(() => document.Pages.AddBlank(PdfRectangle.Letter)).Should().Throw<InvalidOperationException>().WithMessage("*no page tree*");
    }

    [Fact]
    public void A_page_written_in_its_nodes_array_cannot_be_turned()
    {
        using var document = Open(Catalog, "<< /Type /Pages /Kids [<< /Type /Page >>] /Count 1 >>");

        FluentActions.Invoking(() => document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_save_with_no_page_edit_reports_nothing()
    {
        using var document = Open(Tree);
        using var output = new MemoryStream();

        var result = document.Save(output, cancellationToken: TestContext.Current.CancellationToken);

        result.Report.IsEmpty.Should().BeTrue();
        result.Report.Should().BeSameAs(PdfOperationReport.Empty);
    }

    // ---- Owners of a reference to a page removed ----

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_link_to_a_page_removed_goes_and_others_stay(PdfSaveMode mode)
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R 7 0 R 8 0 R << /Subtype /Link /Dest [5 0 R /Fit] >>] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots 9 0 R >>",
            "<< /Type /Annot /Subtype /Link /Dest [4 0 R /Fit] >>",
            "<< /Type /Annot /Subtype /Link /A << /S /GoTo /D [4 0 R /XYZ 0 0 0] >> >>",
            "<< /Type /Annot /Subtype /Text /Contents (A note) >>",
            "[10 0 R]",
            "<< /Type /Annot /Subtype /Link /Dest [4 0 R /Fit] >>");

        document.Pages.RemoveAt((PdfPageIndex)1);

        ((PdfDictionary)document.GetObject(3)).GetArray(PdfName.Annots)!.Count.Should().Be(2, "the note and the link to page 5 stay");
        document.GetObject(9).Should().BeOfType<PdfArray>().Which.Count.Should().Be(0, "an annotation array of its own is edited there");

        var report = Saved(document, mode);
        report.Count(PdfOperationCode.LinkRemoved).Should().Be(3);
        report.Entries.Where(entry => entry.Code == PdfOperationCode.LinkRemoved).Select(entry => (int?)entry.PageIndex)
            .Should().BeEquivalentTo([0, 0, 2], "a link's page is named by its index before the removal");
        report.Entries.Should().Contain(entry => entry.ObjectId == new PdfObjectId(6));
    }

    [Fact]
    public void An_outline_item_keeps_its_title_and_children_without_its_destination()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 6 0 R /Last 7 0 R /Count 3 >>",
            "<< /Title (One) /Parent 5 0 R /Next 7 0 R /Dest [4 0 R /Fit] /First 8 0 R /Last 8 0 R /Count 1 >>",
            "<< /Title (Two) /Parent 5 0 R /Prev 6 0 R /A << /S /GoTo /D [3 0 R /Fit] >> >>",
            "<< /Title (Child) /Parent 6 0 R /A << /S /GoTo /D [4 0 R /Fit] >> /Next 6 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)1);

        var one = (PdfDictionary)document.GetObject(6);
        one.ContainsKey(PdfName.Get("Dest")).Should().BeFalse();
        one.ContainsKey(PdfName.First).Should().BeTrue();
        ((PdfDictionary)document.GetObject(8)).ContainsKey(PdfName.Get("A")).Should().BeFalse();
        ((PdfDictionary)document.GetObject(7)).ContainsKey(PdfName.Get("A")).Should().BeTrue();
        Report(document).Count(PdfOperationCode.OutlineDestinationRemoved).Should().Be(2, "the loop from the child back to its parent ends");
    }

    [Fact]
    public void Named_destinations_to_a_page_removed_go_from_the_dictionary_and_the_name_tree()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /Old [4 0 R /Fit] /Kept [3 0 R /Fit] /Wrapped << /D [4 0 R /Fit] >> >> /Names << /Dests 5 0 R >> /OpenAction << /S /GoTo /D (b) >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /Annots [] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Subtype /Link /Dest /Old >> << /Subtype /Link /Dest (c) >> << /Subtype /Link /Dest /Kept >>] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Kids [6 0 R 7 0 R 6 0 R] >>",
            "<< /Limits [(a) (b)] /Names [(a) [3 0 R /Fit] (b) 8 0 R] >>",
            "<< /Limits [(c) (d)] /Names [(c) << /D [4 0 R /Fit] >> (d) [4 0 R /Fit]] >>",
            "[4 0 R /Fit]");

        document.Pages.RemoveAt((PdfPageIndex)1);

        var dests = document.Catalog!.GetDictionary(PdfName.Dests)!;
        dests.Count.Should().Be(1);
        dests.ContainsKey(PdfName.Get("Kept")).Should().BeTrue();
        var first = (PdfDictionary)document.GetObject(6);
        first.GetArray(PdfName.Names)!.Count.Should().Be(2);
        first.GetArray(PdfName.Get("Limits"))![1].Should().BeOfType<PdfString>().Which.ToText().Should().Be("a");
        var emptied = (PdfDictionary)document.GetObject(7);
        emptied.GetArray(PdfName.Names)!.Count.Should().Be(0);
        emptied.ContainsKey(PdfName.Get("Limits")).Should().BeTrue("a reader's search reads the limits of every kid it probes");
        document.Catalog!.ContainsKey(PdfName.Get("OpenAction")).Should().BeFalse("the open action went to a name removed");
        ((PdfDictionary)document.GetObject(3)).GetArray(PdfName.Annots)!.Count.Should().Be(1, "links through a name removed go");

        var report = Report(document);
        report.Count(PdfOperationCode.NamedDestinationRemoved).Should().Be(5);
        report.Count(PdfOperationCode.OpenActionRemoved).Should().Be(1);
        report.Count(PdfOperationCode.LinkRemoved).Should().Be(2);
    }

    [Fact]
    public void An_open_action_to_a_page_removed_goes()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /OpenAction [4 0 R /Fit] >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);
        document.Catalog!.ContainsKey(PdfName.Get("OpenAction")).Should().BeTrue("it points at the page that stays");

        document.Pages.RemoveAt((PdfPageIndex)0);
        document.Catalog!.ContainsKey(PdfName.Get("OpenAction")).Should().BeFalse();
        Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OpenActionRemoved).Which.PageIndex.Should().Be((PdfPageIndex)0);
    }

    [Fact]
    public void Structure_content_on_a_page_removed_goes_with_one_entry_per_page()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K [6 0 R 7 0 R 8 0 R] >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K [0 1 << /Type /MCR /Pg 3 0 R /MCID 0 >>] >>",
            "<< /Type /StructElem /S /Figure /P 5 0 R /Pg 3 0 R /K [<< /Type /OBJR /Pg 4 0 R /Obj 9 0 R >> 2 << /S /Span /K 3 >>] >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K 5 >>",
            "<< /Subtype /Link >>");

        document.Pages.RemoveAt((PdfPageIndex)1);

        var paragraph = (PdfDictionary)document.GetObject(6);
        paragraph.ContainsKey(PdfName.Get("Pg")).Should().BeFalse();
        paragraph.GetArray(PdfName.Get("K"))!.Count.Should().Be(1, "the reference to content on the page that stays is kept");
        var figure = (PdfDictionary)document.GetObject(7);
        figure.GetArray(PdfName.Get("K"))!.Count.Should().Be(2);
        figure.ContainsKey(PdfName.Get("Pg")).Should().BeTrue();
        ((PdfDictionary)document.GetObject(8)).ContainsKey(PdfName.Get("K")).Should().BeFalse();

        Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
            .Which.Should().Match<PdfOperationEntry>(entry => entry.PageIndex == 1 && entry.Message.StartsWith("4 ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_link_removed_leaves_the_structure_too()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Dest [4 0 R /Fit] /StructParent 0 >>",
            "<< /Type /StructTreeRoot /K 7 0 R >>",
            "<< /Type /StructElem /S /Link /P 6 0 R /Pg 3 0 R /K [<< /Type /OBJR /Obj 5 0 R >> 0] >>");

        document.Pages.RemoveAt((PdfPageIndex)1);

        ((PdfDictionary)document.GetObject(7)).GetArray(PdfName.Get("K"))!.Count.Should().Be(1);
        Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
            .Which.PageIndex.Should().BeNull();
    }

    [Fact]
    public void Widgets_on_a_page_removed_leave_their_fields_and_an_emptied_field_goes()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R 7 0 R] /CO [7 0 R 6 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /Annots [9 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [8 0 R 7 0 R 10 0 R 12 0 R] >>",
            "<< /T (Both) /FT /Tx /Kids [8 0 R 9 0 R] >>",
            "<< /T (Gone) /FT /Tx /Kids [10 0 R] >>",
            "<< /T (Merged) /FT /Tx /Subtype /Widget /P 4 0 R >>",
            "<< /Subtype /Widget /Parent 5 0 R /P 4 0 R >>",
            "<< /Subtype /Widget /Parent 5 0 R /P 3 0 R >>",
            "<< /Subtype /Widget /Parent 6 0 R /P 4 0 R >>",
            "<< /T (Loose) >>",
            "<< /Subtype /Link >>");

        document.Pages.RemoveAt((PdfPageIndex)1);

        var form = document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!;
        form.GetArray(PdfName.Get("Fields"))!.Count.Should().Be(1);
        form.GetArray(PdfName.Get("CO"))!.Count.Should().Be(0);
        ((PdfDictionary)document.GetObject(5)).GetArray(PdfName.Kids)!.Count.Should().Be(1);

        var report = Report(document);
        report.Count(PdfOperationCode.WidgetRemoved).Should().Be(2);
        report.Count(PdfOperationCode.FieldRemoved).Should().Be(2, "the merged field, and the field whose only widget went");
    }

    [Fact]
    public void An_article_loses_its_beads_on_a_page_removed_and_goes_when_none_is_left()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Threads [5 0 R 6 0 R 6 0 R 5 0 R] >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Thread /F 7 0 R >>",
            "<< /Type /Thread /F 10 0 R >>",
            "<< /Type /Bead /T 5 0 R /P 4 0 R /N 8 0 R /V 9 0 R /R [0 0 1 1] >>",
            "<< /Type /Bead /P 3 0 R /N 9 0 R /V 7 0 R /R [0 0 1 1] >>",
            "<< /Type /Bead /P 3 0 R /N 7 0 R /V 8 0 R /R [0 0 1 1] >>",
            "<< /Type /Bead /T 6 0 R /P 4 0 R /N 10 0 R /V 10 0 R /R [0 0 1 1] >>");

        document.Pages.RemoveAt((PdfPageIndex)1);

        ((PdfDictionary)document.GetObject(5)).GetRaw(PdfName.Get("F")).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(8);
        var first = (PdfDictionary)document.GetObject(8);
        first.GetRaw(PdfName.N).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(9);
        first.GetRaw(PdfName.Get("V")).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(9);
        first.GetRaw(PdfName.Get("T")).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(5);
        document.Catalog!.GetArray(PdfName.Get("Threads"))!.Count.Should().Be(2, "the article left goes each time it is listed");
        Report(document).Count(PdfOperationCode.ThreadShortened).Should().Be(2, "an article listed twice is reported once");
    }

    [Fact]
    public void The_report_lists_entries_by_code()
    {
        var report = new PdfOperationReport([
            new PdfOperationEntry(PdfOperationCode.LinkRemoved, "one"),
            new PdfOperationEntry(PdfOperationCode.LinkRemoved, "two", (PdfPageIndex)3, new PdfObjectId(7)),
        ]);

        report.IsEmpty.Should().BeFalse();
        report.Count(PdfOperationCode.LinkRemoved).Should().Be(2);
        report.Contains(PdfOperationCode.LinkRemoved).Should().BeTrue();
        report.Contains(PdfOperationCode.FieldRemoved).Should().BeFalse();
        PdfOperationReport.Empty.Count(PdfOperationCode.LinkRemoved).Should().Be(0);
        FluentActions.Invoking(() => new PdfOperationReport(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfOperationReport([null!])).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void The_report_carries_its_diagnostics_and_writes_them_as_json()
    {
        var report = new PdfOperationReport(
            [
                new PdfOperationEntry(PdfOperationCode.LinkRemoved, "one"),
                new PdfOperationEntry(PdfOperationCode.LinkRemoved, "two \"é\"", (PdfPageIndex)3, new PdfObjectId(7, 1), 2),
            ],
            [
                new PdfOperationDiagnostic(new PdfDiagnostic(PdfDiagnosticSeverity.Repair, PdfDiagnosticCode.StreamLengthInvalid, "short", 12), 1),
                new PdfOperationDiagnostic(new PdfDiagnostic(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.WriteVersionRaised, "raised")),
                new PdfOperationDiagnostic(new PdfDiagnostic(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.StreamLengthInvalid, "w")),
                new PdfOperationDiagnostic(new PdfDiagnostic(PdfDiagnosticSeverity.ConformanceLoss, PdfDiagnosticCode.StreamLengthInvalid, "c", 0)),
            ]);

        report.Diagnostics.Should().HaveCount(4);
        report.ToJson().Should().Be(
            """{"entries":[{"code":"assembly.link-removed","message":"one"},{"code":"assembly.link-removed","part":2,"pageIndex":3,"object":{"number":7,"generation":1},"message":"two \u0022\u00E9\u0022"}],"diagnostics":[{"severity":"repair","code":"stream.length-invalid","part":1,"position":12,"message":"short"},{"severity":"information","code":"write.version-raised","message":"raised"},{"severity":"warning","code":"stream.length-invalid","message":"w"},{"severity":"conformanceLoss","code":"stream.length-invalid","position":0,"message":"c"}],"suppressed":0}""");
        PdfOperationReport.Empty.ToJson().Should().Be("""{"entries":[],"diagnostics":[],"suppressed":0}""");
        var counted = new PdfOperationReport([], [], 1_200);
        counted.SuppressedCount.Should().Be(1_200);
        counted.IsEmpty.Should().BeFalse("a diagnostic counted and not kept is something to say");
        counted.ToJson().Should().Be("""{"entries":[],"diagnostics":[],"suppressed":1200}""");
        FluentActions.Invoking(() => new PdfOperationReport([], [], -1)).Should().Throw<ArgumentOutOfRangeException>();
        new PdfOperationReport([], [new PdfOperationDiagnostic(default(PdfDiagnostic) with { Code = PdfDiagnosticCode.StreamLengthInvalid, Message = "m" })])
            .IsEmpty.Should().BeFalse("a diagnostic is something to say");
        PdfOperationReport.Empty.IsEmpty.Should().BeTrue();

        var unknown = new PdfOperationReport([], [new PdfOperationDiagnostic(new PdfDiagnostic((PdfDiagnosticSeverity)9, PdfDiagnosticCode.StreamLengthInvalid, "m"))]);
        unknown.Invoking(r => r.ToJson()).Should().Throw<ArgumentOutOfRangeException>();
        PdfOperationReport.Empty.Invoking(r => r.WriteTo(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfOperationReport([], null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfOperationReport([], [null!])).Should().Throw<ArgumentNullException>();
    }

    // ---- Signed documents ----

    [Fact]
    public void A_certified_document_refuses_a_rotation_unless_the_caller_insists()
    {
        var token = TestContext.Current.CancellationToken;
        using var document = new PdfReader().Open(Corpus.PathOf("vendor/us-federal/itext-govinfo-us-code-certified.pdf"), cancellationToken: token);
        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
        using var output = new MemoryStream();

        var refused = () => document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: token);

        refused.Should().Throw<PdfSignatureInvalidationException>();

        output.SetLength(0);
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: token);
        using var written = new PdfReader().Open(output.ToArray(), cancellationToken: token);
        written.Pages[(PdfPageIndex)0].Rotate.Should().Be(document.Pages[(PdfPageIndex)0].Rotate);
        written.GetSignatures().Should().NotBeEmpty("the certified revision is left as it was");
    }

    // ---- Helpers ----

    [Fact]
    public void A_full_rewrite_after_page_edits_writes_a_balanced_tree()
    {
        // A chain of 50 nodes, each holding four pages and the next node: the first gives the media box, the tenth a rotation.
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 27 0 R >>");
        var number = 2;

        for (var node = 0; node < 50; node++)
        {
            var children = $"{number + 1} 0 R {number + 2} 0 R {number + 3} 0 R {number + 4} 0 R" + (node < 49 ? $" {number + 5} 0 R" : string.Empty);
            var gives = node == 0 ? " /MediaBox [0 0 300 400]" : node == 10 ? " /Rotate 90" : string.Empty;
            var parent = node == 0 ? string.Empty : $" /Parent {number - 5} 0 R";
            builder.WithObject(number, $"<< /Type /Pages{parent} /Kids [{children}] /Count {(50 - node) * 4}{gives} >>");

            for (var page = 1; page <= 4; page++)
            {
                builder.WithObject(number + page, $"<< /Type /Page /Parent {number} 0 R /Mark {(node * 4) + page - 1} >>");
            }

            number += 5;
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)199);
        document.Pages.RemoveAt((PdfPageIndex)5);
        var expected = Marks(document);

        using var output = new MemoryStream();
        var result = document.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);

        Marks(saved).Should().Equal(expected);
        saved.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400));
        saved.Pages[(PdfPageIndex)37].Rotate.Should().Be(PdfPageRotation.None);
        saved.Pages[(PdfPageIndex)38].Rotate.Should().Be(PdfPageRotation.Clockwise90, "page 41 of the file, under node 10, inherited it");
        var root = Root(saved);
        root.GetInteger(PdfName.Count).Should().Be(199);
        var kids = root.GetArray(PdfName.Kids)!;
        kids.Count.Should().Be(7, "199 pages fill 7 nodes of 32 under the root");

        for (var i = 0; i < kids.Count; i++)
        {
            var node = (PdfDictionary)kids.Resolved(i);
            node.GetArray(PdfName.Kids)!.Count.Should().BeLessThanOrEqualTo(32);
            ((PdfDictionary)node.GetArray(PdfName.Kids)!.Resolved(0)).GetName(PdfName.Type).Should().Be(PdfName.Page, "every page lies at the same depth");
        }

        saved.Catalog!.Get(PdfName.Get("Extra")).Should().BeNull("a reference to a node of the tree replaced names nothing");
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteUnreferencedDropped).Should().BeFalse("the nodes replaced are not objects dropped");
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteDanglingReference).Should().BeFalse();
    }

    [Fact]
    public async Task A_fresh_tree_is_written_into_object_streams_by_an_asynchronous_save()
    {
        using var document = Open(Tree);
        document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)2);
        var expected = Ids(document).Length;

        using var output = new MemoryStream();
        _ = await document.SaveAsync(output, new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate }, cancellationToken: TestContext.Current.CancellationToken);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);

        saved.Pages.Should().HaveCount(expected);
        saved.Pages[(PdfPageIndex)2].MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400));
        Root(saved).GetArray(PdfName.Kids)!.Count.Should().Be(3);
    }

    [Fact]
    public void A_full_rewrite_with_no_page_moved_keeps_the_tree_as_it_is()
    {
        using var document = Open(Tree);

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        Root(saved).GetArray(PdfName.Kids)!.Count.Should().Be(2, "the root holds node 3 and page 6, as the file's did");
    }

    [Fact]
    public void A_tree_left_irregular_keeps_its_shape_through_a_full_rewrite()
    {
        using var document = Open(Tree);
        document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)2);

        // The root, set by hand after the move, names a kid the file lacks: a fresh tree would turn it into a page.
        var root = ((PdfDictionary)document.GetObject(2)).Clone();
        var kids = root.GetArray(PdfName.Kids)!.Clone();
        kids.Add(new PdfReference(new PdfObjectId(9), ((PdfReference)kids[0]).Source));
        root.Set(PdfName.Kids, kids);
        root.Set(PdfName.Count, PdfInteger.Create(4));
        document.SetObject(new PdfObjectId(2), root);

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        ((PdfDictionary)Root(saved).GetArray(PdfName.Kids)!.Resolved(0)).GetName(PdfName.Type).Should().Be(PdfName.Pages, "node 3 is written as it was");
    }

    [Fact]
    public void A_removal_checks_an_annotation_array_pages_share_once_and_each_annotation_once()
    {
        // Two hundred pages name one /Annots array, object 3, of two hundred text annotations, read through a cache of 64
        // objects, and half of them are removed. Reading the array for each page removed, to find its widgets, and for each
        // page that stays, to find its links, would read each annotation again once the cache let go of it, some two hundred
        // times; the removal reads the array once for each search, and each annotation once — and once more as the first
        // edit begins (#936). Counted, not timed, the measure does not depend on the machine.
        const int Pages = 200;
        const int Annotations = 200;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, $"<< /Type /Pages /Kids [{References(10, Pages)}] /Count {Pages} >>"),
            [3] = file.Object(3, $"[{References(1000, Annotations)}]"),
        };

        for (var page = 0; page < Pages; page++)
        {
            rows[10 + page] = file.Object(10 + page, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots 3 0 R >>");
        }

        for (var annotation = 0; annotation < Annotations; annotation++)
        {
            rows[1000 + annotation] = file.Object(1000 + annotation, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>");
        }

        file.Table(1000 + Annotations, rows, "/Root 1 0 R");
        using var source = new OffsetCountingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false, cancellationToken: TestContext.Current.CancellationToken);

        document.Pages.RemoveAt([.. Enumerable.Range(0, Pages / 2).Select(index => (PdfPageIndex)index)]);

        var loads = Enumerable.Range(1000, Annotations).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max();
        loads.Should().BeInRange(1, 3, "each annotation is read once for the widgets, once for the links");
        var arrayLoads = source.Reads.GetValueOrDefault(rows[3] - 1);
        arrayLoads.Should().BeInRange(1, 3, "the array is read once for each search, and once more as the first edit begins");
        document.Pages.Count.Should().Be(Pages / 2);
        document.GetObject(3).Should().BeOfType<PdfArray>().Which.Count.Should().Be(Annotations, "no link leads to the page removed");
    }

    [Fact]
    public void A_removal_judges_an_annotation_many_arrays_name_once()
    {
        // Two hundred pages each have an /Annots array of their own naming the same two hundred text annotations, read
        // through a cache of 64 objects, and half of them are removed: each annotation is judged once for the widgets of the
        // pages removed and once for the links of those that stay, however many arrays name it (#936).
        const int Pages = 200;
        const int Annotations = 200;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, $"<< /Type /Pages /Kids [{References(10, Pages)}] /Count {Pages} >>"),
        };

        for (var page = 0; page < Pages; page++)
        {
            rows[10 + page] = file.Object(10 + page, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(1000, Annotations)}] >>");
        }

        for (var annotation = 0; annotation < Annotations; annotation++)
        {
            rows[1000 + annotation] = file.Object(1000 + annotation, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>");
        }

        file.Table(1000 + Annotations, rows, "/Root 1 0 R");
        using var source = new OffsetCountingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false, cancellationToken: TestContext.Current.CancellationToken);

        document.Pages.RemoveAt([.. Enumerable.Range(0, Pages / 2).Select(index => (PdfPageIndex)index)]);

        var loads = Enumerable.Range(1000, Annotations).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max();
        loads.Should().BeInRange(1, 3, "each annotation is read once for the widgets, once for the links");
        document.Pages.Count.Should().Be(Pages / 2);
    }

    [Fact]
    public void A_link_in_an_array_two_pages_reach_through_a_chain_of_references_goes_once_where_the_chain_ends()
    {
        // Pages 5 and 6 name the array of object 7, one directly, the other through object 8, which refers to it: the link to
        // page 4 is taken out of object 7, reported once, and object 8 still refers to it.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [4 0 R 5 0 R 6 0 R] /Count 3 >>",
            "<< >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots 8 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots 7 0 R >>",
            "[9 0 R 10 0 R]",
            "7 0 R",
            "<< /Subtype /Link /Dest [4 0 R /Fit] >>",
            "<< /Subtype /Link /Dest [5 0 R /Fit] >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.GetObject(7).Should().BeOfType<PdfArray>().Which.Should().ContainSingle()
            .Which.Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(10);
        document.GetObject(8).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(7);
        Report(document).Count(PdfOperationCode.LinkRemoved).Should().Be(1, "the array is checked once");
    }

    [Fact]
    public void A_link_two_arrays_name_goes_from_each()
    {
        // Pages 5 and 6 each have an array of their own, and both name the link to page 4, object 9, which a valid file would
        // not: judged once, it goes from both, each reported.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [4 0 R 5 0 R 6 0 R] /Count 3 >>",
            "<< >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [9 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots 7 0 R >>",
            "[9 0 R 10 0 R]",
            "<< >>",
            "<< /Subtype /Link /Dest [4 0 R /Fit] >>",
            "<< /Subtype /Link /Dest [5 0 R /Fit] >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        ((PdfDictionary)document.GetObject(5)).GetArray(PdfName.Annots)!.Count.Should().Be(0);
        document.GetObject(7).Should().BeOfType<PdfArray>().Which.Should().ContainSingle();
        Report(document).Count(PdfOperationCode.LinkRemoved).Should().Be(2);
    }

    [Fact]
    public void A_widget_two_pages_removed_name_goes_once_and_annotations_that_are_no_array_are_passed_by()
    {
        // Pages 3 and 4, both removed, each name widget 8 in an array of their own, which a valid file would not, after naming
        // its number under another generation, which reads as null; page 5, removed, and page 6, which stays, have /Annots
        // that are no array.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [7 0 R 9 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R 6 0 R] /Count 4 >>",
            "<< /Type /Page /Parent 2 0 R /Annots [8 1 R 8 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [8 1 R 8 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots (none) >>",
            "<< /Type /Page /Parent 2 0 R /Annots 10 0 R >>",
            "<< /T (Gone) /FT /Tx /Kids [8 0 R] >>",
            "<< /Subtype /Widget /Parent 7 0 R /P 3 0 R >>",
            "<< /T (Kept) /FT /Tx /Subtype /Widget /P 6 0 R >>",
            "(none)");

        document.Pages.RemoveAt((PdfPageIndex)0, (PdfPageIndex)1, (PdfPageIndex)2);

        document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))!.Count.Should().Be(1);
        ((PdfDictionary)document.GetObject(6)).GetRaw(PdfName.Annots).Should().BeOfType<PdfReference>();
        var report = Report(document);
        report.Count(PdfOperationCode.WidgetRemoved).Should().Be(1);
        report.Count(PdfOperationCode.FieldRemoved).Should().Be(1);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_structure_element_written_in_a_kids_array_that_names_that_array_again_is_walked_once()
    {
        // Array 5, the root's kids, holds an element written directly whose kids are array 5 again, and content on page 3,
        // which goes (#1007).
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "[<< /S /P /K 5 0 R >> << /Type /MCR /Pg 3 0 R /MCID 0 >>]",
            "<< /Type /StructTreeRoot /K 5 0 R >>");

        await Task.Run(() => document.Pages.RemoveAt((PdfPageIndex)0), TestContext.Current.CancellationToken);

        document.GetObject(5).Should().BeOfType<PdfArray>().Which.Should().ContainSingle();
        Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
            .Which.Message.Should().StartWith("1 ");
    }

    [Fact(Timeout = 60_000)]
    public async Task Structure_arrays_each_of_whose_elements_names_the_next_are_each_read_once()
    {
        // Sixty-four arrays of two elements written directly, each element naming the next array: walked once per element
        // that names it, the last array would be walked 2^63 times; read through a cache of 64 objects, each is read once,
        // and once more at most (#1007).
        const int Arrays = 64;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = "<< /Type /StructTreeRoot /K 10 0 R >>",
        };

        for (var at = 0; at < Arrays; at++)
        {
            objects[10 + at] = at + 1 < Arrays
                ? $"[<< /S /Div /K {11 + at} 0 R >> << /S /Div /K {11 + at} 0 R >>]"
                : "[<< /S /P /Pg 3 0 R /K 0 >>]";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            await Task.Run(() => document.Pages.RemoveAt((PdfPageIndex)0), TestContext.Current.CancellationToken);

            Enumerable.Range(10, Arrays).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 2, "each array is entered once, however many elements name it");
            document.Pages.Count.Should().Be(1);
        }
    }

    [Fact]
    public void Structure_elements_that_share_one_kids_array_read_each_element_a_bounded_number_of_times()
    {
        // Two hundred elements, on the page removed, whose kids are all array 5 of the two hundred, which the root names too:
        // iterated once per element, the array would read each element again once the cache of 64 objects let it go, some two
        // hundred times; it is entered once, under the root, and each element loses its page once (#1008).
        const int Elements = 200;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"[{References(10, Elements)}]",
            [6] = "<< /Type /StructTreeRoot /K 5 0 R >>",
        };

        for (var at = 0; at < Elements; at++)
        {
            objects[10 + at] = "<< /Type /StructElem /S /P /P 6 0 R /Pg 3 0 R /K 5 0 R >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            Enumerable.Range(10, Elements).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 3, "each element is read as a kid of the array, entered, and edited");
            source.Reads.GetValueOrDefault(rows[5] - 1).Should().BeInRange(1, 2, "the array is entered once");
            ((PdfDictionary)document.GetObject(10)).ContainsKey(PdfName.Get("Pg")).Should().BeFalse();
            ((PdfDictionary)document.GetObject(10 + Elements - 1)).ContainsKey(PdfName.Get("Pg")).Should().BeFalse();
        }
    }

    [Fact]
    public void Fields_that_share_one_kids_array_read_it_a_bounded_number_of_times()
    {
        // A thousand fields name one /Kids array, object 5, of a thousand widgets, half of them on the page removed: walked
        // and judged once per field, the array would be read again each time the cache of 64 objects let it go; it is walked
        // once and judged once (#1008), and its widgets on the page removed go from it once.
        const int Fields = 1000;
        var objects = new Dictionary<int, string>
        {
            [1] = $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{References(10, Fields)}] >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(5000, Fields / 2)}] >>",
            [4] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(5000 + (Fields / 2), Fields / 2)}] >>",
            [5] = $"[{References(5000, Fields)}]",
        };

        for (var at = 0; at < Fields; at++)
        {
            objects[10 + at] = "<< /T (Shared) /FT /Tx /Kids 5 0 R >>";
            objects[5000 + at] = "<< /Subtype /Widget /Rect [0 0 1 1] >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[5] - 1).Should().BeInRange(1, 4, "the array is walked once, judged once and edited once");
            document.GetObject(5).Should().BeOfType<PdfArray>().Which.Count.Should().Be(Fields / 2);
            document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))!.Count.Should().Be(Fields);
        }
    }

    [Fact]
    public void Fields_that_share_one_kids_array_are_judged_once_what_went_below_them_is_known()
    {
        // Fields 5 and 6 share kids array 7, of fields 8, whose only widget lies on the page removed, and 9, whose widget stays.
        // Field 6 is met after field 8, which field 5 led to: judged then, the array would still hold field 8. Field 10 and 11
        // share array 12, whose only field, 13, goes: both go.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R 10 0 R 11 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /Annots [14 0 R 16 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [15 0 R] >>",
            "<< /T (A) /Kids 7 0 R >>",
            "<< /T (B) /Kids 7 0 R >>",
            "[8 0 R 9 0 R]",
            "<< /T (Gone) /Kids [14 0 R] >>",
            "<< /T (Kept) /Kids [15 0 R] >>",
            "<< /T (C) /Kids 12 0 R >>",
            "<< /T (D) /Kids 12 0 R >>",
            "[13 0 R]",
            "<< /T (AlsoGone) /Kids [16 0 R] >>",
            "<< /Subtype /Widget /Parent 8 0 R /P 3 0 R >>",
            "<< /Subtype /Widget /Parent 9 0 R /P 4 0 R >>",
            "<< /Subtype /Widget /Parent 13 0 R /P 3 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.GetObject(7).Should().BeOfType<PdfArray>().Which.Should().ContainSingle()
            .Which.Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(9);
        document.GetObject(12).Should().BeOfType<PdfArray>().Which.Should().ContainSingle("an array whose every kid went is left");
        document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))!.Should().HaveCount(2);
        var report = Report(document);
        report.Count(PdfOperationCode.WidgetRemoved).Should().Be(2);
        report.Count(PdfOperationCode.FieldRemoved).Should().Be(4, "fields 8 and 13, and fields 10 and 11, which share 13's array");
    }

    [Fact]
    public void Kids_arrays_reached_through_a_chain_of_references_are_edited_where_the_chain_ends()
    {
        // Element 6 names its kids through object 8, which refers to array 7; field 9 names its kids through object 11, which
        // refers to array 10: what lay on the page removed goes from arrays 7 and 10, and objects 8 and 11 still refer to them.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /AcroForm << /Fields [9 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /Annots [12 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [13 0 R] >>",
            "<< /Type /StructTreeRoot /K 6 0 R >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K 8 0 R >>",
            "[<< /Type /MCR /Pg 3 0 R /MCID 0 >> 0]",
            "7 0 R",
            "<< /T (Both) /FT /Tx /Kids 11 0 R >>",
            "[12 0 R 13 0 R]",
            "10 0 R",
            "<< /Subtype /Widget /Parent 9 0 R /P 3 0 R >>",
            "<< /Subtype /Widget /Parent 9 0 R /P 4 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.GetObject(7).Should().BeOfType<PdfArray>().Which.Should().ContainSingle().Which.Should().BeOfType<PdfInteger>();
        document.GetObject(8).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(7);
        document.GetObject(10).Should().BeOfType<PdfArray>().Which.Should().ContainSingle()
            .Which.Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(13);
        document.GetObject(11).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(10);
    }

    [Fact]
    public void Name_tree_nodes_that_share_one_kids_array_read_it_a_bounded_number_of_times()
    {
        // The root of the name tree names one /Kids array, object 5, of a thousand nodes, and each node but the first, a leaf,
        // names it again: pushed once per node, the array would be read again each time the cache of 64 objects let it go; it
        // is walked once (#1008), and the name to the page removed, in the leaf, goes.
        const int Nodes = 1000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 6 0 R >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"[{References(10, Nodes)}]",
            [6] = "<< /Kids 5 0 R >>",
            [10] = "<< /Names [(a) [3 0 R /Fit] (b) [4 0 R /Fit]] >>",
        };

        for (var at = 1; at < Nodes; at++)
        {
            objects[10 + at] = "<< /Kids 5 0 R >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[5] - 1).Should().BeInRange(1, 2, "the array is walked once");
            ((PdfDictionary)document.GetObject(10)).GetArray(PdfName.Names)!.Should().HaveCount(2);
            Report(document).Count(PdfOperationCode.NamedDestinationRemoved).Should().Be(1);
        }
    }

    [Fact]
    public void Name_tree_leaves_that_share_one_names_array_read_each_destination_a_bounded_number_of_times()
    {
        // A hundred leaves name one /Names array, object 5, of two hundred names, each to a destination of its own, and one
        // name to the page removed: judged once per leaf, each destination would be read again once the cache of 64 objects
        // let go of it; the array is judged once (#1008), by the leaf met first, which names it through object 7, and edited
        // where that chain of references ends.
        const int Leaves = 100;
        const int Names = 200;
        var pairs = string.Join(' ', Enumerable.Range(0, Names).Select(at => $"(n{at:D3}) {1000 + at} 0 R"));
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 6 0 R >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"[(gone) [3 0 R /Fit] {pairs}]",
            [6] = $"<< /Kids [{References(10, Leaves)}] >>",
            [7] = "5 0 R",
        };

        for (var at = 0; at < Leaves; at++)
        {
            objects[10 + at] = at == Leaves - 1 ? "<< /Names 7 0 R >>" : "<< /Names 5 0 R >>";
        }

        for (var at = 0; at < Names; at++)
        {
            objects[1000 + at] = "[4 0 R /Fit]";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            Enumerable.Range(1000, Names).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 2, "each destination is judged once");
            document.GetObject(5).Should().BeOfType<PdfArray>().Which.Should().HaveCount(2 * Names);
            Report(document).Count(PdfOperationCode.NamedDestinationRemoved).Should().Be(1);
        }
    }

    [Fact]
    public void Articles_whose_rings_meet_walk_each_bead_once()
    {
        // A hundred articles begin at the odd beads of one ring of two hundred, every fourth bead on the page removed: walked
        // once per article, the ring would be read again each time the cache of 64 objects let go of it; each bead is walked
        // once (#1008), and the articles that began at a bead that went begin at the first bead kept.
        const int Threads = 100;
        const int Beads = 200;
        var objects = new Dictionary<int, string>
        {
            [1] = $"<< /Type /Catalog /Pages 2 0 R /Threads [{References(10, Threads)}] >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
        };

        for (var at = 0; at < Threads; at++)
        {
            objects[10 + at] = $"<< /Type /Thread /F {1000 + (at * 2) + 1} 0 R >>";
        }

        for (var at = 0; at < Beads; at++)
        {
            var page = at % 4 == 1 ? 3 : 4;
            objects[1000 + at] = $"<< /Type /Bead /P {page} 0 R /N {1000 + ((at + 1) % Beads)} 0 R /V {1000 + ((at + Beads - 1) % Beads)} 0 R /R [0 0 1 1] >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            Enumerable.Range(1000, Beads).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 3, "each bead is walked once, and edited once");

            for (var at = 0; at < Threads; at++)
            {
                var first = ((PdfDictionary)document.GetObject(10 + at)).GetRaw(PdfName.Get("F")).Should().BeOfType<PdfReference>().Subject.Id.Number;
                (first % 4).Should().NotBe(1, $"article {at} begins at a bead that stays");
            }

            document.Catalog!.GetArray(PdfName.Get("Threads"))!.Should().HaveCount(Threads, "every article keeps beads");

            ((PdfDictionary)document.GetObject(1000)).GetRaw(PdfName.N).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(1002);
        }
    }

    [Fact]
    public void An_article_that_begins_in_a_ring_another_emptied_goes_too()
    {
        // Articles 5 and 6 begin at beads 7 and 8 of one ring, both on the page removed: the first walk empties the ring, and
        // article 6, which begins in it, goes too; article 9 begins at bead 10, which stays, in a ring of its own.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Threads [5 0 R 6 0 R 9 0 R] >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Thread /F 7 0 R >>",
            "<< /Type /Thread /F 8 0 R >>",
            "<< /Type /Bead /T 5 0 R /P 3 0 R /N 8 0 R /V 8 0 R /R [0 0 1 1] >>",
            "<< /Type /Bead /P 3 0 R /N 7 0 R /V 7 0 R /R [0 0 1 1] >>",
            "<< /Type /Thread /F 10 0 R >>",
            "<< /Type /Bead /T 9 0 R /P 4 0 R /N 10 0 R /V 10 0 R /R [0 0 1 1] >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.Catalog!.GetArray(PdfName.Get("Threads"))!.Should().ContainSingle()
            .Which.Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(9);
        Report(document).Count(PdfOperationCode.ThreadShortened).Should().Be(2);
    }

    [Fact]
    public void Elements_only_the_parent_tree_names_lose_what_lay_on_a_page_removed()
    {
        // The tree reaches element 7 alone. The parent tree names element 8, which lists a widget of the page removed by an
        // object reference that names no page — the page removed lists the widget —, and element 9, whose parent 10 the
        // tree does not reach either, under a root the catalog no longer names, 11, which also leads to element 12, with
        // content on the page removed. Element 9's parent does not list it. The tree's root and a page are named too, and
        // two keys share array 13 (#1009).
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /AcroForm << /Fields [6 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K 7 0 R /ParentTree << /Nums [0 13 0 R 1 13 0 R 2 8 0 R 3 [5 0 R 3 0 R 7 0 R]] >> >>",
            "<< /T (Gone) /FT /Tx /Subtype /Widget /P 3 0 R /StructParent 2 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [] >>",
            "<< /Type /StructElem /S /Form /K << /Type /OBJR /Obj 6 0 R >> >>",
            "<< /Type /StructElem /S /P /P 10 0 R /Pg 3 0 R /K [0 1] >>",
            "<< /Type /StructElem /S /Sect /P 11 0 R /K [] >>",
            "<< /Type /StructTreeRoot /K [10 0 R 12 0 R] >>",
            "<< /Type /StructElem /S /P /P 11 0 R /K [<< /Type /MCR /Pg 3 0 R /MCID 2 >> << /Type /MCR /Pg 4 0 R /MCID 0 >>] >>",
            "[9 0 R 4 0 R]");

        document.Pages.RemoveAt((PdfPageIndex)0);

        ((PdfDictionary)document.GetObject(8)).ContainsKey(PdfName.Get("K")).Should().BeFalse("the widget's object reference goes");
        var paragraph = (PdfDictionary)document.GetObject(9);
        paragraph.ContainsKey(PdfName.Get("Pg")).Should().BeFalse();
        paragraph.GetArray(PdfName.Get("K"))!.Should().BeEmpty();
        ((PdfDictionary)document.GetObject(12)).GetArray(PdfName.Get("K"))!.Should().ContainSingle();
        document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))!.Should().BeEmpty();
        Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
            .Which.Message.Should().StartWith("4 ", "the object reference, two marked-content identifiers and one marked-content reference");
    }

    [Fact]
    public void A_kids_array_a_field_below_names_again_in_a_loop_is_judged_by_the_field_that_walked_it()
    {
        // Field 20 walks array 25, whose field 21 leads to field 22, which names array 25 again and finishes before field 23,
        // whose only widget lies on the page removed: judged by field 22, the array would keep field 23; field 20 judges it.
        var (_, _, document) = Counted(new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [20 0 R] >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /Annots [30 0 R 32 0 R] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /Annots [33 0 R] >>",
            [20] = "<< /T (A) /Kids 25 0 R >>",
            [21] = "<< /T (B) /Kids [22 0 R] >>",
            [22] = "<< /T (C) /Kids 25 0 R >>",
            [23] = "<< /T (E) /Kids [30 0 R] >>",
            [24] = "<< /T (F) /Kids [32 0 R 33 0 R] >>",
            [25] = "[21 0 R 23 0 R 24 0 R]",
            [30] = "<< /Subtype /Widget /Parent 23 0 R /P 3 0 R >>",
            [32] = "<< /Subtype /Widget /Parent 24 0 R /P 3 0 R >>",
            [33] = "<< /Subtype /Widget /Parent 24 0 R /P 4 0 R >>",
        });

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            document.GetObject(25).Should().BeOfType<PdfArray>().Which.Select(item => ((PdfReference)item).Id.Number).Should().Equal(21, 24);
            ((PdfDictionary)document.GetObject(24)).GetArray(PdfName.Kids)!.Should().ContainSingle();
        }
    }

    [Fact]
    public void Fields_whose_array_is_also_the_form_s_list_lose_only_what_went()
    {
        // /Fields is array 5, which field 6 names as its kids too: its widget 7 on the page removed goes from it once, and
        // widget 8, on the page that stays, is kept.
        var (_, _, document) = Counted(new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields 5 0 R >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /Annots [8 0 R] >>",
            [5] = "[6 0 R 7 0 R 8 0 R]",
            [6] = "<< /T (A) /Kids 5 0 R >>",
            [7] = "<< /Subtype /Widget /Parent 6 0 R /P 3 0 R >>",
            [8] = "<< /Subtype /Widget /Parent 6 0 R /P 4 0 R >>",
        });

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            document.GetObject(5).Should().BeOfType<PdfArray>().Which.Select(item => ((PdfReference)item).Id.Number).Should().Equal(6, 8);
        }
    }

    [Fact]
    public void An_annotation_a_page_that_stays_lists_too_keeps_its_object_reference_and_its_field()
    {
        // Widget 7 is listed by page 3, removed, and by page 4, which stays, where it is still shown: element 6 keeps its
        // object reference, though it names page 3 as the widget does, and field 8 keeps the widget.
        var (_, _, document) = Counted(new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /AcroForm << /Fields [8 0 R] >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>",
            [5] = "<< /Type /StructTreeRoot /K [6 0 R] >>",
            [6] = "<< /Type /StructElem /S /Form /P 5 0 R /Pg 3 0 R /K << /Type /OBJR /Pg 3 0 R /Obj 7 0 R >> >>",
            [7] = "<< /Subtype /Widget /Parent 8 0 R /P 3 0 R >>",
            [8] = "<< /T (F) /FT /Tx /Kids [7 0 R] >>",
        });

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            ((PdfDictionary)document.GetObject(6)).ContainsKey(PdfName.Get("K")).Should().BeTrue();
            document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))!.Should().ContainSingle();
            Report(document).Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.StructureContentRemoved || entry.Code == PdfOperationCode.WidgetRemoved);
        }
    }

    [Fact]
    public void An_element_between_one_the_parent_tree_names_and_the_tree_loses_the_widget_of_a_page_removed()
    {
        // The parent tree names element 9; its parent 10 lists it and a widget of the page removed, whose field holds a value;
        // 10's parent 11 does not list 10, and 11's parent, the root's element 6, does not list 11. A rewrite keeps 10 through
        // 9's /P: its object reference goes, and the widget and its value with the field.
        var (_, _, document) = Counted(new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /AcroForm << /Fields [20 0 R] >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /Annots [30 0 R] /StructParents 0 >>",
            [4] = "<< /Type /Page /Parent 2 0 R >>",
            [5] = "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree << /Nums [0 [9 0 R]] >> >>",
            [6] = "<< /Type /StructElem /S /Document /P 5 0 R /K [] >>",
            [9] = "<< /S /Span /P 10 0 R /Pg 3 0 R /K 0 >>",
            [10] = "<< /S /Form /P 11 0 R /K [9 0 R << /Type /OBJR /Obj 30 0 R >>] >>",
            [11] = "<< /S /Sect /P 6 0 R /K [] >>",
            [20] = "<< /T (Name) /FT /Tx /V (secret) /Kids [30 0 R] >>",
            [30] = "<< /Subtype /Widget /Parent 20 0 R /P 3 0 R >>",
        });

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            ((PdfDictionary)document.GetObject(10)).GetArray(PdfName.Get("K"))!.Should().ContainSingle();
            using var output = new MemoryStream();
            _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite, ObjectStreams = PdfObjectStreamMode.Never }, cancellationToken: TestContext.Current.CancellationToken);
            System.Text.Encoding.Latin1.GetString(output.ToArray()).Should().NotContain("secret").And.NotContain("/Widget");
        }
    }

    [Fact]
    public void An_element_only_the_id_tree_names_loses_what_lay_on_a_page_removed()
    {
        // Element 8, named by the ID tree alone, lies on the page removed.
        var (_, _, document) = Counted(new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R >>",
            [4] = "<< /Type /Page /Parent 2 0 R >>",
            [5] = "<< /Type /StructTreeRoot /K [] /IDTree << /Names [(a) 8 0 R] >> >>",
            [8] = "<< /Type /StructElem /S /Figure /Pg 3 0 R /K 0 >>",
        });

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            var figure = (PdfDictionary)document.GetObject(8);
            figure.ContainsKey(PdfName.Get("Pg")).Should().BeFalse();
            figure.ContainsKey(PdfName.Get("K")).Should().BeFalse();
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task Elements_whose_parents_name_each_other_are_walked_once_and_what_is_no_element_is_left()
    {
        // The parent tree names element 6, whose parent 7 names 6 as its parent in turn; 6 also names 8, which is no element
        // though it holds a /K and a /Pg: 8 is left as it is.
        var (_, _, document) = Counted(new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R >>",
            [4] = "<< /Type /Page /Parent 2 0 R >>",
            [5] = "<< /Type /StructTreeRoot /K [] /ParentTree << /Nums [0 [6 0 R 9 0 R]] >> >>",
            [6] = "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K 0 >>",
            [7] = "<< /Type /StructElem /S /Sect /P 6 0 R /K [] >>",
            [8] = "<< /Pg 3 0 R /K 0 >>",
            [9] = "<< /Type /StructElem /S /P /P 8 0 R /K [] >>",
        });

        using (document)
        {
            await Task.Run(() => document.Pages.RemoveAt((PdfPageIndex)0), TestContext.Current.CancellationToken);

            ((PdfDictionary)document.GetObject(6)).ContainsKey(PdfName.Get("Pg")).Should().BeFalse();
            ((PdfDictionary)document.GetObject(8)).ContainsKey(PdfName.Get("Pg")).Should().BeTrue();
            ((PdfDictionary)document.GetObject(8)).ContainsKey(PdfName.Get("K")).Should().BeTrue();
        }
    }

    [Fact]
    public void Values_of_the_parent_tree_that_keys_share_are_each_read_a_bounded_number_of_times()
    {
        // Two thousand keys take turns through a hundred arrays of three elements: read once per key, each array would be read
        // again once the cache of 64 objects let it go; each is read once (#1009).
        const int Keys = 2000;
        const int Arrays = 100;
        var nums = string.Join(' ', Enumerable.Range(0, Keys).Select(key => $"{key} {1000 + (key % Arrays)} 0 R"));
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = "<< /Type /StructTreeRoot /K [] /ParentTree 6 0 R >>",
            [6] = $"<< /Nums [{nums}] >>",
        };

        for (var at = 0; at < Arrays; at++)
        {
            objects[1000 + at] = $"[{References(2000 + (3 * at), 3)}]";
        }

        for (var at = 0; at < 3 * Arrays; at++)
        {
            objects[2000 + at] = "<< /Type /StructElem /S /P /K [] >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            Enumerable.Range(1000, Arrays).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 2, "each array is read once");
        }
    }

    [Fact]
    public void Content_many_elements_list_is_read_a_bounded_number_of_times()
    {
        // A thousand elements on the page that stays each give marked-content reference 9, on the page removed and long, as
        // their kid: told once, it is not read again once the cache of 64 objects let it go, and each element loses it.
        const int Elements = 1000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"<< /Type /StructTreeRoot /K [{References(100, Elements)}] >>",
            [9] = $"<< /Type /MCR /Pg 3 0 R /MCID 0 /Junk [{string.Join(' ', Enumerable.Repeat('0', 4000))}] >>",
        };

        for (var at = 0; at < Elements; at++)
        {
            objects[100 + at] = at % 2 == 0
                ? "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K 9 0 R >>"
                : "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K [9 0 R 0] >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the reference is told once");
            ((PdfDictionary)document.GetObject(100)).ContainsKey(PdfName.Get("K")).Should().BeFalse();
            ((PdfDictionary)document.GetObject(101)).GetArray(PdfName.Get("K"))!.Should().ContainSingle();
            Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
                .Which.Message.Should().StartWith($"{Elements} ");
        }
    }

    [Fact]
    public void A_kids_array_whose_walker_went_is_judged_by_the_field_after_it()
    {
        // Field 5, a widget of the page removed, walks array 7, which field 6 names too: field 8 in it, whose only widget lay
        // on the page removed, goes from it as field 6 judges it.
        var (_, _, document) = Counted(new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 6 0 R] >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 9 0 R] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /Annots [10 0 R] >>",
            [5] = "<< /T (W) /FT /Tx /Subtype /Widget /P 3 0 R /Kids 7 0 R >>",
            [6] = "<< /T (B) /Kids 7 0 R >>",
            [7] = "[8 0 R 11 0 R]",
            [8] = "<< /T (Gone) /Kids [9 0 R] >>",
            [9] = "<< /Subtype /Widget /Parent 8 0 R /P 3 0 R >>",
            [10] = "<< /Subtype /Widget /Parent 11 0 R /P 4 0 R >>",
            [11] = "<< /T (Kept) /Kids [10 0 R] >>",
        });

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            document.GetObject(7).Should().BeOfType<PdfArray>().Which.Select(item => ((PdfReference)item).Id.Number).Should().Equal(11);
            document.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))!
                .Select(item => ((PdfReference)item).Id.Number).Should().Equal(6);
        }
    }

    [Fact]
    public void Objects_parents_and_trees_name_that_are_no_element_are_each_read_a_bounded_number_of_times()
    {
        // Two thousand elements take turns naming as their parent a hundred arrays, and the parent tree lists those arrays
        // twenty times: refused once each, they are not read again once the cache of 64 objects let them go.
        const int Elements = 2000;
        const int Arrays = 100;
        var listed = string.Join(' ', Enumerable.Repeat(References(1000, Arrays), 20));
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"<< /Type /StructTreeRoot /K [{References(2000, Elements)}] /ParentTree << /Nums [0 [{listed}]] >> >>",
        };

        for (var at = 0; at < Arrays; at++)
        {
            objects[1000 + at] = "[1 2 3]";
        }

        for (var at = 0; at < Elements; at++)
        {
            objects[2000 + at] = $"<< /Type /StructElem /S /P /P {1000 + (at % Arrays)} 0 R /Pg 4 0 R /K 0 >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            Enumerable.Range(1000, Arrays).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 2, "each array is refused once");
        }
    }

    [Fact]
    public void Elements_a_kids_array_lists_again_before_they_are_walked_are_each_read_a_bounded_number_of_times()
    {
        // The root's array lists a hundred elements twenty times over: each is read when first listed, walked and edited, once.
        const int Elements = 100;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = "<< /Type /StructTreeRoot /K 6 0 R >>",
            [6] = $"[{string.Join(' ', Enumerable.Repeat(References(1000, Elements), 20))}]",
        };

        for (var at = 0; at < Elements; at++)
        {
            objects[1000 + at] = "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            Enumerable.Range(1000, Elements).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 3, "each element is read when listed, when walked and when edited");
            Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
                .Which.Message.Should().StartWith($"{Elements} ");
        }
    }

    [Fact]
    public void Elements_kids_name_through_a_chain_are_walked_once_and_read_a_bounded_number_of_times()
    {
        // Two thousand elements take turns naming, through a chain of one link, a hundred elements whose content lay on the
        // page removed: each is walked, by the object the chain ends at, once.
        const int Owners = 2000;
        const int Elements = 100;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"<< /Type /StructTreeRoot /K [{References(3000, Owners)}] >>",
        };

        for (var at = 0; at < Elements; at++)
        {
            objects[1000 + at] = "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>";
            objects[2000 + at] = $"{1000 + at} 0 R";
        }

        for (var at = 0; at < Owners; at++)
        {
            objects[3000 + at] = $"<< /Type /StructElem /S /Sect /P 5 0 R /K {2000 + (at % Elements)} 0 R >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            Enumerable.Range(1000, Elements).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 2, "each element is read when first named, and when walked");
            ((PdfDictionary)document.GetObject(1000)).ContainsKey(PdfName.Get("K")).Should().BeFalse();
            Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
                .Which.Message.Should().StartWith($"{Elements} ");
        }
    }

    [Fact]
    public void An_array_a_kids_array_lists_is_walked_still_by_the_element_whose_kids_it_is()
    {
        // Element 6, walked first, lists array 7 as an item, which holds no content there; element 8, on the page removed,
        // names array 7 as its kids: its two identifiers go.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K [8 0 R 6 0 R] >>",
            "<< /Type /StructElem /S /Sect /P 5 0 R /K [7 0 R] >>",
            "[0 1]",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 7 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.GetObject(7).Should().BeOfType<PdfArray>().Which.Should().BeEmpty();
        Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureContentRemoved)
            .Which.Message.Should().StartWith("2 ");
    }

    [Fact]
    public void A_kids_array_whose_walker_went_is_judged_though_its_other_field_lies_below_it()
    {
        // Field 5, a widget of the page removed, walks array 7; field 8, in it, names it again and finishes first. Widget 9,
        // on the page removed, goes from array 7, which field 8 still lists through /Fields.
        var (_, _, document) = Counted(new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 8 0 R] >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 9 0 R] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /Annots [10 0 R] >>",
            [5] = "<< /T (W) /FT /Tx /Subtype /Widget /P 3 0 R /Kids 7 0 R >>",
            [7] = "[9 0 R 8 0 R 10 0 R]",
            [8] = "<< /T (D) /Kids 7 0 R >>",
            [9] = "<< /Subtype /Widget /Parent 8 0 R /P 3 0 R >>",
            [10] = "<< /Subtype /Widget /Parent 8 0 R /P 4 0 R >>",
        });

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            document.GetObject(7).Should().BeOfType<PdfArray>().Which.Select(item => ((PdfReference)item).Id.Number).Should().Equal(8, 10);
        }
    }

    [Fact]
    public void A_name_many_pairs_key_with_one_string_is_read_and_reported_once()
    {
        // The name tree's leaf holds two hundred pairs whose key is object 9, a string, each naming the page removed through a
        // destination of its own: the key is read once, though the cache of 64 objects let it go.
        const int Pairs = 200;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 5 0 R >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"<< /Names [{string.Join(' ', Enumerable.Range(1000, Pairs).Select(number => $"9 0 R {number} 0 R"))}] >>",
            [9] = "(chapter)",
        };

        for (var at = 0; at < Pairs; at++)
        {
            objects[1000 + at] = "[3 0 R /Fit]";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the key is read once");
            ((PdfDictionary)document.GetObject(5)).GetArray(PdfName.Names)!.Should().BeEmpty();
            Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.NamedDestinationRemoved);
        }
    }

    [Fact]
    public void A_destination_many_links_name_is_read_once()
    {
        // Two thousand links of the page that stays each name object 9, a string, as their destination: the name of a
        // destination to the page removed. Each link goes, and the string is read once.
        const int Links = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /Dests << /chapter [3 0 R /Fit] >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(1000, Links)}] >>",
            [9] = "/chapter",
        };

        for (var at = 0; at < Links; at++)
        {
            objects[1000 + at] = "<< /Subtype /Link /Rect [0 0 1 1] /Dest 9 0 R >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the destination is read once");
            ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Annots)!.Should().BeEmpty();
        }
    }

    [Fact]
    public void Elements_whose_parent_is_a_chain_that_loops_read_each_of_its_links_a_bounded_number_of_times()
    {
        // Two thousand elements name as their parent object 100, the first of forty links that loop: each link is read once
        // however many elements name the chain, once the cache of 64 objects let it go.
        const int Elements = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"<< /Type /StructTreeRoot /K [{References(1000, Elements)}] >>",
        };

        for (var at = 0; at < 40; at++)
        {
            objects[100 + at] = $"{100 + ((at + 1) % 40)} 0 R";
        }

        for (var at = 0; at < Elements; at++)
        {
            objects[1000 + at] = "<< /Type /StructElem /S /P /P 100 0 R /Pg 4 0 R /K 0 >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            Enumerable.Range(100, 40).Select(number => source.Reads.GetValueOrDefault(rows[number] - 1)).Max()
                .Should().BeInRange(1, 3, "each link is read once, and the chain resolved once");
        }
    }

    [Fact]
    public void A_name_many_pairs_key_through_chains_with_one_string_is_read_and_reported_once()
    {
        // The name tree's leaf holds two hundred pairs whose keys are each a link of its own to object 9, a string, each naming
        // the page removed: the string is read once, though the cache of 64 objects let it go.
        const int Pairs = 200;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 5 0 R >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"<< /Names [{string.Join(' ', Enumerable.Range(0, Pairs).Select(at => $"{2000 + at} 0 R {1000 + at} 0 R"))}] >>",
            [9] = "(chapter)",
        };

        for (var at = 0; at < Pairs; at++)
        {
            objects[1000 + at] = "[3 0 R /Fit]";
            objects[2000 + at] = "9 0 R";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the key is read once");
            ((PdfDictionary)document.GetObject(5)).GetArray(PdfName.Names)!.Should().BeEmpty();
            Report(document).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.NamedDestinationRemoved);
        }
    }

    [Theory]
    [InlineData("(chapter)")]
    [InlineData("[3 0 R /Fit]")]
    public void A_destination_many_links_name_through_chains_is_read_once(string destination)
    {
        // Two thousand links of the page that stays each name a link of its own to object 9 as their destination, the name of a
        // destination to the page removed or that destination itself: each link goes, and object 9 is read once.
        const int Links = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [(chapter) [3 0 R /Fit]] >> >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(1000, Links)}] >>",
            [9] = destination,
        };

        for (var at = 0; at < Links; at++)
        {
            objects[1000 + at] = $"<< /Subtype /Link /Rect [0 0 1 1] /Dest {3000 + at} 0 R >>";
            objects[3000 + at] = "9 0 R";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the destination is read once");
            ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Annots)!.Should().BeEmpty();
        }
    }

    [Fact]
    public void Destinations_that_share_one_explicit_destination_read_it_once()
    {
        // Two hundred named destinations are dictionaries whose /D is object 9, an explicit destination to the page removed:
        // each name goes, and object 9 is read once.
        const int Names = 200;
        var objects = new Dictionary<int, string>
        {
            [1] = $"<< /Type /Catalog /Pages 2 0 R /Dests << {string.Join(' ', Enumerable.Range(0, Names).Select(at => $"/d{at} {1000 + at} 0 R"))} >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [9] = "[3 0 R /Fit]",
        };

        for (var at = 0; at < Names; at++)
        {
            objects[1000 + at] = "<< /D 9 0 R >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the destination is read once");
            document.Catalog!.GetDictionary(PdfName.Dests)!.Count.Should().Be(0);
        }
    }

    [Fact]
    public void Links_that_share_one_action_read_it_once()
    {
        // Two thousand links of the page that stays share object 9, an action that goes to the page removed: each link goes,
        // and the action is read once.
        const int Links = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(1000, Links)}] >>",
            [9] = "<< /S /GoTo /D [3 0 R /Fit] >>",
        };

        for (var at = 0; at < Links; at++)
        {
            objects[1000 + at] = "<< /Subtype /Link /Rect [0 0 1 1] /A 9 0 R >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the action is read once");
            ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Annots)!.Should().BeEmpty();
        }
    }

    [Fact]
    public void An_annotation_a_page_removed_lists_through_many_chains_is_read_once()
    {
        // The page removed lists two thousand links of their own to object 9, a widget: it is read once.
        const int Links = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(3000, Links)}] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [9] = "<< /Subtype /Widget /Rect [0 0 1 1] >>",
        };

        for (var at = 0; at < Links; at++)
        {
            objects[3000 + at] = "9 0 R";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the widget is read once");
        }
    }

    [Fact]
    public void An_article_threads_list_through_many_chains_is_read_once_and_goes_from_each()
    {
        // The document's threads are two thousand links of their own to object 9, an article whose only bead lies on the page
        // removed: the article is read once, and every entry goes.
        const int Links = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = $"<< /Type /Catalog /Pages 2 0 R /Threads [{References(3000, Links)}] >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /B [10 0 R] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [9] = "<< /Type /Thread /F 10 0 R >>",
            [10] = "<< /Type /Bead /T 9 0 R /N 10 0 R /V 10 0 R /P 3 0 R /R [0 0 1 1] >>",
        };

        for (var at = 0; at < Links; at++)
        {
            objects[3000 + at] = "9 0 R";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the article is read once");
            document.Catalog!.GetArray(PdfName.Get("Threads"))!.Should().BeEmpty();
        }
    }

    [Fact]
    public void A_name_whose_value_is_the_name_of_a_destination_removed_after_it_stays_and_one_after_goes()
    {
        // /A and /C share object 10, the name /B, whose destination is to the page removed: /A comes before /B is known removed
        // and stays, /C after it and goes.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /A 10 0 R /B [3 0 R /Fit] /C 10 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            "null", "null", "null", "null", "null",
            "/B");

        document.Pages.RemoveAt((PdfPageIndex)0);

        var dests = document.Catalog!.GetDictionary(PdfName.Dests)!;
        dests.GetRaw(PdfName.Get("A")).Should().NotBeNull();
        dests.GetRaw(PdfName.Get("B")).Should().BeNull();
        dests.GetRaw(PdfName.Get("C")).Should().BeNull();
    }

    [Theory]
    [InlineData("<< /S /GoTo /D ({0}) >>", "/A", 0)]
    [InlineData("<< /S /GoTo /D /{0} >>", "/A", 0)]
    [InlineData("<< /D ({0}) >>", "/Dest", 2000)]
    public void Links_that_share_a_destination_that_holds_a_long_name_judge_the_name_once(string shared, string key, int stay)
    {
        // Two thousand links of the page that stays share object 9 — an action whose destination is a name of 64 KB, the
        // name of a destination to the page removed, or a destination dictionary whose /D is that name, which names no page —:
        // the name is encoded and looked up once, not once a link, which would allocate links times its length.
        const int Links = 2000;
        const int Length = 65_536;
        var name = new string('k', Length);
        var objects = new Dictionary<int, string>
        {
            [1] = $"<< /Type /Catalog /Pages 2 0 R /Dests << /{name} [3 0 R /Fit] >> /Names << /Dests << /Names [({name}) [3 0 R /Fit]] >> >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(1000, Links)}] >>",
            [9] = shared.Replace("{0}", name, StringComparison.Ordinal),
        };

        for (var at = 0; at < Links; at++)
        {
            objects[1000 + at] = $"<< /Subtype /Link /Rect [0 0 1 1] {key} 9 0 R >>";
        }

        var (_, _, document) = Counted(objects);

        using (document)
        {
            _ = document.Pages.Count;
            var before = GC.GetAllocatedBytesForCurrentThread();
            document.Pages.RemoveAt((PdfPageIndex)0);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            allocated.Should().BeLessThan(32_000_000, "the name is encoded once, not once for each of the links");
            ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Annots)!.Count.Should().Be(stay);
        }
    }

    [Fact]
    public void Names_links_share_as_objects_of_their_own_are_read_once()
    {
        // Two thousand links of the page that stays, each an object of its own, hold their /Subtype as object 98 and their
        // action's /S as object 99, each go-to action to the page removed: each link goes, and each name is read once.
        const int Links = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(1000, Links)}] >>",
            [98] = "/Link",
            [99] = "/GoTo",
        };

        for (var at = 0; at < Links; at++)
        {
            objects[1000 + at] = "<< /Subtype 98 0 R /Rect [0 0 1 1] /A << /S 99 0 R /D [3 0 R /Fit] >> >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[98] - 1).Should().BeInRange(1, 2, "the subtype is read once");
            source.Reads.GetValueOrDefault(rows[99] - 1).Should().BeInRange(1, 2, "the action's type is read once");
            ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Annots)!.Should().BeEmpty();
        }
    }

    [Fact]
    public void A_subtype_the_annotations_of_a_page_removed_share_as_an_object_of_its_own_is_read_once()
    {
        // The page removed lists two thousand annotations, each an object of its own, whose /Subtype is object 98: it is read
        // once.
        const int Annotations = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{References(1000, Annotations)}] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [98] = "/Widget",
        };

        for (var at = 0; at < Annotations; at++)
        {
            objects[1000 + at] = "<< /Subtype 98 0 R /Rect [0 0 1 1] >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[98] - 1).Should().BeInRange(1, 2, "the subtype is read once");
        }
    }

    [Fact]
    public void Types_structure_elements_and_their_content_share_as_objects_of_their_own_are_read_once()
    {
        // The parent tree names two thousand elements, each an object of its own whose /Type is object 98, each holding a
        // marked-content reference to the page removed whose /Type is object 99: each loses its content, and each type is read
        // once.
        const int Elements = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /StructParents 0 >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = "<< /Type /StructTreeRoot /ParentTree << /Nums [0 6 0 R] >> >>",
            [6] = $"[{References(1000, Elements)}]",
            [98] = "/StructElem",
            [99] = "/MCR",
        };

        for (var at = 0; at < Elements; at++)
        {
            objects[1000 + at] = "<< /Type 98 0 R /S /P /P 5 0 R /K [<< /Type 99 0 R /Pg 3 0 R /MCID 0 >>] >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[98] - 1).Should().BeInRange(1, 2, "the elements' type is read once");
            source.Reads.GetValueOrDefault(rows[99] - 1).Should().BeInRange(1, 2, "the references' type is read once");
            ((PdfDictionary)document.GetObject(1000)).GetArray(PdfName.Get("K"))!.Should().BeEmpty();
        }
    }

    [Fact]
    public void Name_tree_leaves_that_share_one_names_array_read_it_once()
    {
        // Two thousand leaves share object 9, an array of names that lose nothing: it is read once, not once a leaf.
        const int Leaves = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 5 0 R >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"<< /Kids [{References(1000, Leaves)}] >>",
            [9] = "[(chapter) [4 0 R /Fit]]",
        };

        for (var at = 0; at < Leaves; at++)
        {
            objects[1000 + at] = "<< /Names 9 0 R >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 3, "the array is read once");
        }
    }

    [Fact]
    public void Objects_the_parent_tree_names_again_and_again_are_each_read_a_bounded_number_of_times()
    {
        // The parent tree's one value lists, after each of two thousand elements, object 97, a string, object 98, an
        // annotation, and object 99, an element: each is read once or twice, not once each time it is named.
        const int Elements = 2000;
        var items = string.Join(' ', Enumerable.Range(1000, Elements).Select(number => $"{number} 0 R 97 0 R 98 0 R 99 0 R"));
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /StructParents 0 >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = "<< /Type /StructTreeRoot /ParentTree << /Nums [0 6 0 R] >> >>",
            [6] = $"[{items}]",
            [97] = "(no element)",
            [98] = "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] >>",
            [99] = "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K 1 >>",
        };

        for (var at = 0; at < Elements; at++)
        {
            objects[1000 + at] = "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            foreach (var number in (int[])[97, 98, 99])
            {
                source.Reads.GetValueOrDefault(rows[number] - 1).Should().BeInRange(1, 3, "object {0} is read once or twice", number);
            }
        }
    }

    [Fact]
    public void An_array_many_kids_arrays_list_as_an_item_is_read_a_bounded_number_of_times()
    {
        // Two thousand elements each list object 9, an array, as the one item of their /K: it is read once or twice.
        const int Elements = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = $"<< /Type /StructTreeRoot /K [{References(1000, Elements)}] >>",
            [9] = "[0 1]",
        };

        for (var at = 0; at < Elements; at++)
        {
            objects[1000 + at] = "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K [9 0 R] >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 3, "the array is read once or twice");
        }
    }

    [Fact]
    public void Content_another_element_holds_through_a_chain_cut_where_it_ends_is_not_resolved_again()
    {
        // Element 21 lists object 6 and element 22, whose /K is object 7. Objects 6 and 7 each name object 100, the first of
        // forty links that loop: the two chains end at one object, cut. The cut is reported for object 6, which the walk
        // resolved; element 22's content is known by that end, so object 7 is never resolved and no second cut is reported.
        var objects = new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [5] = "<< /Type /StructTreeRoot /K [21 0 R] >>",
            [6] = "100 0 R",
            [7] = "100 0 R",
            [21] = "<< /Type /StructElem /S /Document /P 5 0 R /K [6 0 R 22 0 R] >>",
            [22] = "<< /Type /StructElem /S /P /P 21 0 R /K 7 0 R >>",
        };

        for (var at = 0; at < 40; at++)
        {
            objects[100 + at] = $"{100 + ((at + 1) % 40)} 0 R";
        }

        var (_, _, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut)
                .Should().Be(1, "object 7 ends where object 6 did, which the walk already told");
        }
    }

    [Fact]
    public void Destination_dictionaries_whose_d_names_one_object_that_is_no_explicit_destination_read_it_once()
    {
        // Two thousand named destinations are dictionaries whose /D is object 9, a string, which names no page: each name
        // stays, and object 9 is read once.
        const int Names = 2000;
        var objects = new Dictionary<int, string>
        {
            [1] = $"<< /Type /Catalog /Pages 2 0 R /Dests << {string.Join(' ', Enumerable.Range(0, Names).Select(at => $"/d{at} {1000 + at} 0 R"))} >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [4] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            [9] = "(chapter)",
        };

        for (var at = 0; at < Names; at++)
        {
            objects[1000 + at] = "<< /D 9 0 R >>";
        }

        var (source, rows, document) = Counted(objects);

        using (document)
        {
            document.Pages.RemoveAt((PdfPageIndex)0);

            source.Reads.GetValueOrDefault(rows[9] - 1).Should().BeInRange(1, 2, "the string is read once");
            document.Catalog!.GetDictionary(PdfName.Dests)!.Count.Should().Be(Names);
        }
    }

    [Fact]
    public void A_dictionary_whose_d_is_a_destination_dictionary_names_no_page()
    {
        // /A is object 50, a destination dictionary to the page removed, and goes; /B is a dictionary whose /D is object 50,
        // which is no explicit destination: it names no page, and stays.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /A 5 0 R /B << /D 5 0 R >> >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            "<< /D [3 0 R /Fit] >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        var dests = document.Catalog!.GetDictionary(PdfName.Dests)!;
        dests.GetRaw(PdfName.Get("A")).Should().BeNull();
        dests.GetRaw(PdfName.Get("B")).Should().NotBeNull();
    }

    [Fact]
    public void A_link_whose_destination_names_only_the_page_removed_goes()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [<< /Subtype /Link /Rect [0 0 1 1] /Dest [3 0 R] >>] >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Annots)!.Should().BeEmpty();
    }

    [Theory]
    [InlineData("10 0 R 11 0 R")]
    [InlineData("11 0 R 10 0 R")]
    public void A_field_that_went_and_shares_the_kids_of_a_field_emptied_is_reported_once(string fields)
    {
        // Field 11, itself a widget of the page removed, shares its /Kids, object 20, with field 10, whose only widget lay on
        // that page: field 10 goes for its widgets, field 11 for itself, reported once.
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{fields}] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [11 0 R 12 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            "null", "null", "null", "null", "null",
            "<< /T (f1) /Kids 20 0 R >>",
            "<< /T (f2) /Kids 20 0 R /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R >>",
            "<< /Subtype /Widget /Rect [0 0 1 1] /Parent 10 0 R /P 3 0 R >>",
            "null", "null", "null", "null", "null", "null", "null",
            "[12 0 R]");

        document.Pages.RemoveAt((PdfPageIndex)0);

        Report(document).Entries.Where(entry => entry.ObjectId?.Number == 11).Should().ContainSingle();
    }

    [Fact]
    public void An_article_that_begins_in_a_ring_another_emptied_goes_wherever_threads_lists_it()
    {
        // Article 11 begins at the bead of article 10's ring, which lay on the page removed: it goes, from /Threads and from
        // object 30, a link of a chain of references to it that /Threads lists too.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Threads [10 0 R 11 0 R 30 0 R] >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /B [20 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
            "null", "null", "null", "null", "null",
            "<< /Type /Thread /F 20 0 R >>",
            "<< /Type /Thread /F 20 0 R >>",
            "null", "null", "null", "null", "null", "null", "null", "null",
            "<< /Type /Bead /T 10 0 R /N 20 0 R /V 20 0 R /P 3 0 R /R [0 0 1 1] >>",
            "null", "null", "null", "null", "null", "null", "null", "null", "null",
            "11 0 R");

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.Catalog!.GetArray(PdfName.Get("Threads"))!.Should().BeEmpty();
    }

    /// <summary>
    /// Many entries taken out of one long array, timed alone: taken out one by one, each would move the rest of the array, in
    /// time that follows its length times theirs.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class LongArrays
    {
        [Fact]
        public void Links_that_take_turns_with_annotations_that_stay_cost_what_links_at_the_end_do()
        {
            // A page that stays lists 200,000 annotations, half of them links to the page removed: taking turns with the others,
            // or all at the end of the array, where taking them out one by one from the end moves nothing.
            var turns = Measure(alternate: true);
            var tail = Measure(alternate: false);

            turns.Should().BeLessThan((3 * tail) + TimeSpan.FromMilliseconds(250));
        }

        [Fact]
        public void Links_to_pages_removed_cost_the_same_however_many_pages_went_before_their_page()
        {
            // Sixteen thousand pages go, before the one that lists 160,000 links to one of them; links to a page that stays,
            // which go nowhere, give the cost of the rest. Each link's page counted through the pages removed, they would
            // cost links times pages.
            var lost = Many(lostLinks: true);
            var kept = Many(lostLinks: false);

            lost.Should().BeLessThan((3 * kept) + TimeSpan.FromMilliseconds(250));
        }

        [Fact]
        public void A_name_many_links_share_costs_the_same_however_long_it_is()
        {
            // Eight thousand links of the page that stays name object 100, a string, as their destination, while a destination
            // to the page removed is known by another name: each link looks the string up among the names removed, which
            // would cost links times its length were it hashed again for each.
            var longName = Shared(262_144);
            var shortName = Shared(16);

            longName.Should().BeLessThan((3 * shortName) + TimeSpan.FromMilliseconds(250));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Pages_one_node_lists_cost_what_the_node_holds_to_remove(bool ownArray)
        {
            // One node lists every page, in its /Kids or in an array of kids of its own, and every other page goes: taken out one
            // by one, each found by a scan of the kids and the kids after it moved, eight times the pages would cost sixty-four
            // times. Each size is measured three times, the least kept, and the bound leaves the rest of the removal, whose cost
            // grows a little faster than the pages once the larger heap is collected, twice the room.
            var small = Flat(16_000, ownArray);
            var large = Flat(128_000, ownArray);

            large.Should().BeLessThan((16 * small) + TimeSpan.FromMilliseconds(250));
        }

        [Fact]
        public void Pages_a_deep_chain_of_nodes_lists_cost_what_the_chain_holds_to_remove()
        {
            // Each node lists a page and the next node, and every page but the last goes: each count above a page is lowered once,
            // the losses climbed from the deepest node, where climbing from each node to the root would cost the depth's square.
            var small = Chain(2_000);
            var large = Chain(16_000);

            large.Should().BeLessThan((16 * small) + TimeSpan.FromMilliseconds(250));
        }

        private static TimeSpan Chain(int depth)
        {
            var bodies = new Dictionary<int, string> { [1] = "<< /Type /Catalog /Pages 10 0 R >>" };

            for (var at = 0; at < depth; at++)
            {
                var parent = at == 0 ? string.Empty : $"/Parent {10 + at - 1} 0 R ";
                var next = at == depth - 1 ? string.Empty : $" {10 + at + 1} 0 R";
                bodies[10 + at] = $"<< /Type /Pages {parent}/Kids [{100_000 + at} 0 R{next}] /Count {depth - at} >>";
                bodies[100_000 + at] = $"<< /Type /Page /Parent {10 + at} 0 R /MediaBox [0 0 10 10] >>";
            }

            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>();

            foreach (var (number, body) in bodies)
            {
                rows[number] = file.Object(number, body);
            }

            file.Table(bodies.Keys.Max() + 1, rows, "/Root 1 0 R");
            var indexes = new PdfPageIndex[depth - 1];

            for (var at = 0; at < indexes.Length; at++)
            {
                indexes[at] = (PdfPageIndex)at;
            }

            var least = TimeSpan.MaxValue;

            for (var run = 0; run < 3; run++)
            {
                using var document = new PdfReader().Open(new MemoryStream(file.Bytes));
                _ = document.Pages.Count;

                var started = ThreadCpuTime.Used;
                document.Pages.RemoveAt(indexes);
                var used = ThreadCpuTime.Used - started;

                Ids(document).Should().Equal(100_000 + depth - 1);
                least = used < least ? used : least;
            }

            return least;
        }

        private static TimeSpan Flat(int pages, bool ownArray)
        {
            var kids = References(10, pages);
            var bodies = new Dictionary<int, string>
            {
                [1] = "<< /Type /Catalog /Pages 2 0 R >>",
                [2] = ownArray ? $"<< /Type /Pages /Kids 3 0 R /Count {pages} >>" : $"<< /Type /Pages /Kids [{kids}] /Count {pages} >>",
                [3] = $"[{kids}]",
            };

            for (var at = 0; at < pages; at++)
            {
                bodies[10 + at] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>";
            }

            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>();

            foreach (var (number, body) in bodies)
            {
                rows[number] = file.Object(number, body);
            }

            file.Table(bodies.Keys.Max() + 1, rows, "/Root 1 0 R");
            var indexes = new PdfPageIndex[pages / 2];

            for (var at = 0; at < indexes.Length; at++)
            {
                indexes[at] = (PdfPageIndex)(2 * at);
            }

            var least = TimeSpan.MaxValue;

            for (var run = 0; run < 3; run++)
            {
                using var document = new PdfReader().Open(new MemoryStream(file.Bytes));
                _ = document.Pages.Count;

                var started = ThreadCpuTime.Used;
                document.Pages.RemoveAt(indexes);
                var used = ThreadCpuTime.Used - started;

                document.Pages.Count.Should().Be(pages - indexes.Length);
                least = used < least ? used : least;
            }

            return least;
        }

        private static TimeSpan Shared(int length)
        {
            const int Links = 8_000;
            var bodies = new Dictionary<int, string>
            {
                [1] = "<< /Type /Catalog /Pages 2 0 R /Dests << /X [3 0 R /Fit] >> >>",
                [2] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
                [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>",
                [4] = $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /Link /Rect [0 0 1 1] /Dest 100 0 R >> ", Links))}] >>",
                [100] = $"({new string('k', length)})",
            };

            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>();

            foreach (var (number, body) in bodies)
            {
                rows[number] = file.Object(number, body);
            }

            file.Table(bodies.Keys.Max() + 1, rows, "/Root 1 0 R");
            using var document = new PdfReader().Open(new MemoryStream(file.Bytes));
            _ = document.Pages.Count;

            var started = ThreadCpuTime.Used;
            document.Pages.RemoveAt((PdfPageIndex)0);
            var used = ThreadCpuTime.Used - started;

            ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Annots)!.Count.Should().Be(Links);
            return used;
        }

        private static TimeSpan Many(bool lostLinks)
        {
            const int Removed = 16_000;
            const int Links = 160_000;
            const int Node = 10;
            var bodies = new Dictionary<int, string>
            {
                [1] = "<< /Type /Catalog /Pages 2 0 R >>",
                [2] = $"<< /Type /Pages /Kids [{References(10, Removed / Node)} 5 0 R] /Count {Removed + 1} >>",
                [3] = "<< /Subtype /Link /Dest [100000 0 R /Fit] >>",
                [4] = "<< /Subtype /Link /Dest [6 0 R /Fit] >>",
                [5] = "<< /Type /Pages /Parent 2 0 R /Kids [6 0 R] /Count 1 >>",
                [6] = $"<< /Type /Page /Parent 5 0 R /Annots [{string.Join(' ', Enumerable.Repeat(lostLinks ? "3 0 R" : "4 0 R", Links))}] >>",
            };

            for (var node = 0; node < Removed / Node; node++)
            {
                bodies[10 + node] = $"<< /Type /Pages /Parent 2 0 R /Kids [{References(100_000 + (node * Node), Node)}] /Count {Node} >>";

                for (var at = 0; at < Node; at++)
                {
                    bodies[100_000 + (node * Node) + at] = $"<< /Type /Page /Parent {10 + node} 0 R >>";
                }
            }

            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>();

            foreach (var (number, body) in bodies)
            {
                rows[number] = file.Object(number, body);
            }

            file.Table(bodies.Keys.Max() + 1, rows, "/Root 1 0 R");
            using var document = new PdfReader().Open(new MemoryStream(file.Bytes));
            _ = document.Pages.Count;
            var indexes = new PdfPageIndex[Removed];

            for (var at = 0; at < Removed; at++)
            {
                indexes[at] = (PdfPageIndex)at;
            }

            var started = ThreadCpuTime.Used;
            document.Pages.RemoveAt(indexes);
            var used = ThreadCpuTime.Used - started;

            document.Pages.Count.Should().Be(1);
            return used;
        }

        private static TimeSpan Measure(bool alternate)
        {
            const int Entries = 200_000;
            var annots = new System.Text.StringBuilder();

            for (var at = 0; at < Entries; at++)
            {
                var link = alternate ? at % 2 == 0 : at >= Entries / 2;
                annots.Append(link ? "5 0 R " : "6 0 R ");
            }

            using var document = Open(
                Catalog,
                "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
                "<< /Type /Page /Parent 2 0 R >>",
                $"<< /Type /Page /Parent 2 0 R /Annots [{annots}] >>",
                "<< /Subtype /Link /Dest [3 0 R /Fit] >>",
                "<< /Subtype /Square >>");
            _ = document.Pages.Count;

            var started = ThreadCpuTime.Used;
            document.Pages.RemoveAt((PdfPageIndex)0);
            var used = ThreadCpuTime.Used - started;

            ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Annots)!.Count.Should().Be(Entries / 2);
            return used;
        }
    }

    private static string References(int first, int count) =>
        string.Join(' ', Enumerable.Range(first, count).Select(number => $"{number} 0 R"));

    private static List<long> Marks(PdfDocument document)
    {
        var marks = new List<long>();

        foreach (var page in document.Pages)
        {
            marks.Add(page.Dictionary.GetInteger(PdfName.Get("Mark"))!.Value);
        }

        return marks;
    }

    private static PdfOperationReport Saved(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        using var written = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        written.Pages.Count.Should().Be(document.Pages.Count);
        return result.Report;
    }

    private static PdfOperationReport Report(PdfDocument document) => Saved(document, PdfSaveMode.FullRewrite);

    private static PdfDocument Reopen(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        return new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
    }

    private static int[] Rotations(PdfDocument document) => [.. document.Pages.Select(page => page.Rotate.Value)];

    private static PdfDictionary Root(PdfDocument document) => document.Catalog!.GetDictionary(PdfName.Pages)!;

    private static Config Settings =>
        Config.QuickThrowOnFailure.WithMaxTest(100).WithReplay(0x5EED_1017UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    private static int[] Ids(PdfDocument document) => [.. document.Pages.Select(page => page.Id!.Value.Number)];

    /// <summary>
    /// Opens a file of <paramref name="objects"/>, numbered as keyed, through a cache of 64 objects and a source that counts
    /// the reads that start at each object.
    /// </summary>
    private static (OffsetCountingSource Source, Dictionary<int, long> Rows, PdfDocument Document) Counted(Dictionary<int, string> objects)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>();

        foreach (var (number, body) in objects)
        {
            rows[number] = file.Object(number, body);
        }

        file.Table(objects.Keys.Max() + 1, rows, "/Root 1 0 R");
        var source = new OffsetCountingSource(file.Bytes);
        var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true, cancellationToken: TestContext.Current.CancellationToken);
        return (source, rows, document);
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
