using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>The parent tree of a structure, looked into and added to where it is.</summary>
public sealed class ParentTreeTests
{
    [Fact]
    public void Entries_added_one_at_a_time_are_all_found_in_a_tree_whose_leaves_stay_small()
    {
        using var document = Open("<< /Nums [0 (first)] >>");

        for (var key = 1; key < 1_000; key++)
        {
            Add(document, key);
        }

        var tree = Tree(document);
        tree.Largest.Should().Be(999);
        Enumerable.Range(1, 999).Should().AllSatisfy(key => tree.Find(key)!.AsInteger().Should().Be(key));
        tree.Find(0)!.AsText().Should().Be("first");
        tree.Find(1_000).Should().BeNull();
        tree.Find(-1).Should().BeNull();
        AssertValid(document);
    }

    [Fact]
    public void The_entries_of_a_flat_root_stay_in_a_leaf_none_of_them_written_again()
    {
        var entries = string.Join(' ', Enumerable.Range(3, 200).Select(key => $"{key} {key}"));
        using var document = Open("41 0 R", (41, "<< /Nums 42 0 R >>"), (42, $"[{entries}]"));

        Add(document, 300);

        document.Changes!.TryGet(42, out _).Should().BeFalse();
        var root = (PdfDictionary)document.GetObject(new PdfObjectId(41, 0));
        root.Keys.Should().Equal(PdfName.Kids);
        Limits(root.GetArray(PdfName.Kids)![0].AsDictionary()!).Should().Equal(3, 202);
        Limits(root.GetArray(PdfName.Kids)![1].AsDictionary()!).Should().Equal(300, 300);
        Tree(document).Find(150)!.AsInteger().Should().Be(150);
        AssertValid(document);
    }

    [Fact]
    public void A_flat_root_of_more_entries_than_are_looked_through_is_read_whole()
    {
        const int entries = 70_000;
        using var document = Open($"<< /Nums [{string.Join(' ', Enumerable.Range(0, entries).Select(key => $"{key} {key}"))}] >>");
        Tree(document).Largest.Should().Be(entries - 1);

        Add(document, entries);

        Limits(document.Catalog.GetDictionary(PdfName.Get("Tree"))!.GetArray(PdfName.Kids)![0].AsDictionary()!).Should().Equal(0, entries - 1);
        Tree(document).Find(entries - 1)!.AsInteger().Should().Be(entries - 1);
        Tree(document).Find(entries)!.AsInteger().Should().Be(entries);
    }

    [Theory]
    [InlineData("99 0 R")]
    [InlineData("99 0 R 7 null")]
    public void A_last_node_the_file_lacks_hides_none_of_the_keys_before_it(string lost)
    {
        using var document = Open($"<< /Kids [41 0 R {lost}] >>", (41, "<< /Limits [0 5] /Nums [0 0 5 5] >>"));
        Tree(document).Largest.Should().Be(5);

        Add(document, 6);

        Tree(document).Find(5)!.AsInteger().Should().Be(5);
        Tree(document).Find(6)!.AsInteger().Should().Be(6);
    }

    [Fact]
    public void What_is_no_node_is_passed_over_as_far_as_a_bound_however_the_tree_loops()
    {
        using var document = Open("40 0 R", (40, "<< /Kids 41 0 R >>"), (41, $"[40 0 R {string.Join(' ', Enumerable.Repeat("99 0 R", 70_000))}]"));

        Tree(document).Largest.Should().Be(-1);
        Tree(document).Writes(new PdfObjectId(40, 0)).Should().BeTrue();
    }

    [Fact]
    public void The_objects_an_entry_added_is_written_in_are_known()
    {
        using var document = Open("40 0 R", (40, "<< /Kids [41 0 R 42 0 R] >>"), (41, "<< /Limits [0 5] /Nums [0 0 5 5] >>"), (42, "<< /Limits [6 7] /Nums [6 6 7 7] >>"));

        var tree = Tree(document);

        Enumerable.Range(39, 4).Where(number => tree.Writes(new PdfObjectId(number, 0))).Should().Equal(40, 42);
    }

    [Theory]
    [InlineData("50 0 R", "51 0 R")]
    [InlineData("<< /Limits [0 9] /Kids [51 0 R] >>", "51 0 R")]
    [InlineData("50 0 R", "<< /Limits [2 9] /Nums [2 2 9 9] >>")]
    [InlineData("<< /Limits [0 9] /Kids [<< /Limits [2 9] /Nums [2 2 9 9] >>] >>", "51 0 R")]
    public void An_entry_added_widens_every_node_above_it(string middle, string leaf)
    {
        using var document = Open(
            $"<< /Kids [49 0 R {middle}] >>", (49, "<< /Limits [0 1] /Nums [0 0 1 1] >>"), (50, $"<< /Limits [0 9] /Kids [{leaf}] >>"), (51, "<< /Limits [2 9] /Nums [2 2 9 9] >>"));

        Add(document, 12);

        var node = document.Catalog.GetDictionary(PdfName.Get("Tree"))!.GetArray(PdfName.Kids)![1].AsDictionary()!;
        Limits(node).Should().Equal(0, 12);
        Limits(node.GetArray(PdfName.Kids)![0].AsDictionary()!).Should().Equal(2, 12);
        Tree(document).Find(12)!.AsInteger().Should().Be(12);
        Tree(document).Find(1)!.AsInteger().Should().Be(1);
        Remove(document, 12);
        Tree(document).Find(12).Should().BeNull();
        Tree(document).Find(9)!.AsInteger().Should().Be(9);
        Remove(document, 77);
    }

    [Theory]
    [InlineData("<< /Kids [40 0 R] >>", 1)] // Its own kid.
    [InlineData("<< /Kids [(a)] >>", 1)]
    [InlineData("<< /Kids [] /Nums 3 >>", 1)]
    [InlineData("<< /Kids [<< /Limits [0 4] /Nums [0 0 7] >>] >>", 5)] // An odd number of entries.
    [InlineData("<< /Kids [<< /Limits [0 99999999999] >>] >>", 1)]
    [InlineData("<< /Kids [<< /Limits [0] /Nums [(a) 0 5 5] >>] >>", 6)]
    [InlineData("7", 1)]
    [InlineData("null", 1)]
    public void A_tree_written_wrong_takes_an_entry_all_the_same(string root, long key)
    {
        using var document = Open("40 0 R", (40, root));
        Tree(document).Largest.Should().BeLessThan(key);

        Add(document, key);

        Tree(document).Find(key)!.AsInteger().Should().Be(key);
    }

    [Theory]
    [InlineData("<< /Nums [5 5 3 3 9 9 1 1] >>")]
    [InlineData("<< /Kids [<< /Limits [7 8] /Nums [3 3] >> << /Limits [0 1] /Nums [9 9] >>] >>")]
    [InlineData("<< /Kids [<< /Nums [3 3] >> 4 << /Kids [<< /Nums [9 9] >>] >>] >>")]
    public void An_entry_that_is_not_where_the_tree_says_is_found(string root)
    {
        using var document = Open(root);

        Tree(document).Find(3)!.AsInteger().Should().Be(3);
        Tree(document).Find(9)!.AsInteger().Should().Be(9);
        Tree(document).Find(4).Should().BeNull();
    }

    [Fact]
    public void A_look_through_a_tree_that_shares_its_entries_ends()
    {
        // 65,000 leaves of one array of 20,000 entries.
        var pairs = string.Join(' ', Enumerable.Range(0, 20_000).Select(at => $"{at % 7} 0"));
        using var document = Open(
            $"<< /Kids [{string.Concat(Enumerable.Repeat("41 0 R ", 65_000))}] >>", (41, "<< /Nums 42 0 R >>"), (42, $"[{pairs}]"));
        var tree = Tree(document);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        tree.Find(500).Should().BeNull();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20));
    }

    [Theory]
    [InlineData(64, 7)]
    [InlineData(65, -1)]
    public void The_last_leaf_is_reached_through_as_many_nodes_as_a_bound(int depth, long largest)
    {
        using var document = Open("100 0 R", [.. Enumerable.Range(0, depth).Select(at => (100 + at, $"<< /Kids [{101 + at} 0 R] >>")), (100 + depth, "<< /Nums [7 7] >>")]);

        Tree(document).Largest.Should().Be(largest);
    }

    [Theory]
    [InlineData(65_535, 5)]
    [InlineData(65_536, -1)]
    public void What_is_no_node_after_the_last_is_passed_over_up_to_a_bound(int passed, long largest)
    {
        using var document = Open($"<< /Kids [<< /Nums [5 5] >> {string.Join(' ', Enumerable.Repeat("0", passed))}] >>");

        Tree(document).Largest.Should().Be(largest);
    }

    [Theory]
    [InlineData("2147483646", 2_147_483_646)]
    [InlineData("2147483647", 3)]
    public void A_limit_that_is_the_largest_integer_there_is_says_nothing(string limit, long largest)
    {
        using var document = Open($"<< /Kids [<< /Limits [3 {limit}] /Nums [3 3] >>] >>");

        Tree(document).Largest.Should().Be(largest);
    }

    [Fact]
    public void A_node_that_is_its_own_kid_is_gone_down_no_further_than_a_bound()
    {
        using var document = Open("40 0 R", (40, "<< /Limits [0 9] /Kids [40 0 R] >>"));

        Tree(document).Find(5).Should().BeNull();
    }

    [Theory]
    [InlineData(65_536, true)]
    [InlineData(65_537, false)]
    public void An_entry_out_of_order_is_looked_for_among_as_many_as_a_bound(int entries, bool isFound)
    {
        using var document = Open($"<< /Nums [{string.Join(' ', Enumerable.Range(1, entries).Select(at => $"{entries - at} 1"))}] >>");

        (Tree(document).Find(0) is not null).Should().Be(isFound);
    }

    [Theory]
    [InlineData(65_535, true)]
    [InlineData(65_536, false)]
    public void An_entry_is_looked_for_in_as_many_nodes_without_limits_as_a_bound(int nodes, bool isFound)
    {
        using var document = Open($"<< /Kids [{string.Join(' ', Enumerable.Repeat("<<>>", nodes - 1))} << /Nums [5 5] >>] >>");

        (Tree(document).Find(5) is not null).Should().Be(isFound);
    }

    private static void Add(PdfDocument document, long key) => Write(document, tree => tree.Append(key, PdfInteger.Create(key)));

    private static void Remove(PdfDocument document, long key) => Write(document, tree => tree.Remove(key));

    private static void Write(PdfDocument document, Func<ParentTree, PdfDictionary?> edit)
    {
        if (edit(Tree(document)) is { } root)
        {
            var catalog = document.Catalog!.Clone();
            catalog.Set(PdfName.Get("Tree"), root);
            document.SetObject(new PdfObjectId(1, 0), catalog);
        }
    }

    private static ParentTree Tree(PdfDocument document) => new(document, document.Catalog.GetRaw(PdfName.Get("Tree")));

    private static List<long?> Limits(PdfDictionary node) => [.. node.GetArray(PdfName.Get("Limits"))!.Select(limit => limit.AsInteger())];

    /// <summary>Checks that the root has no limits, and that those of every node are its least and largest keys, in order.</summary>
    private static void AssertValid(PdfDocument document)
    {
        var root = document.Catalog.GetDictionary(PdfName.Get("Tree"))!;
        root.ContainsKey(PdfName.Get("Limits")).Should().BeFalse();
        var last = -1L;
        Walk(root);

        void Walk(PdfDictionary node)
        {
            foreach (var kid in node.GetArray(PdfName.Kids) ?? [])
            {
                var limits = Limits(kid.AsDictionary()!);
                limits[0].Should().BeGreaterThan(last);
                Walk(kid.AsDictionary()!);
                last.Should().Be(limits[1], string.Create(CultureInfo.InvariantCulture, $"the limit of the node that starts at {limits[0]}"));
            }

            if (node.GetArray(PdfName.Get("Nums")) is { } pairs)
            {
                pairs.Count.Should().BeLessThanOrEqualTo(400);

                for (var at = 0; at < pairs.Count; at += 2)
                {
                    pairs[at].AsInteger().Should().BeGreaterThan(last);
                    last = pairs[at].AsInteger()!.Value;
                }
            }
        }
    }

    private static PdfDocument Open(string tree, params (int Number, string Body)[] objects) =>
        (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""], $"/Tree {tree}", file =>
        {
            foreach (var (number, body) in objects)
            {
                _ = file.WithObject(number, body);
            }
        }));
}
