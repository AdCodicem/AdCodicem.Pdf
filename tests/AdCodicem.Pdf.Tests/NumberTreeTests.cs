using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fifth slice: a number tree is read in work and memory that follow the file's size, whatever a hostile file shares
/// among its nodes, and built balanced.
/// </summary>
public class NumberTreeTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>";

    private static readonly PdfName PageLabels = PdfName.Get("PageLabels");

    [Fact]
    public void Nodes_that_share_one_array_of_kids_are_read_in_the_file_s_size()
    {
        // The root's kids, object 5, are 4,000 nodes whose kids are that same array: read node by node, the walk would
        // stack 16 million kids.
        const int nodes = 4000;
        var bodies = new List<string> { Catalog, "<< /Kids 5 0 R /Nums [0 << /S /D >>] >>", Kids(6, nodes) };

        for (var at = 0; at < nodes; at++)
        {
            bodies.Add("<< /Kids 5 0 R >>");
        }

        Read(bodies).Should().Be(1);
    }

    [Fact]
    public void Kids_that_lead_back_to_one_node_through_other_objects_enter_it_once()
    {
        // Each of the 4,000 kids is an object whose value is a reference to the root: one node, met through 4,000 objects.
        const int nodes = 4000;
        var bodies = new List<string> { Catalog, "<< /Kids 5 0 R /Nums [0 << /S /D >>] >>", Kids(6, nodes) };

        for (var at = 0; at < nodes; at++)
        {
            bodies.Add("4 0 R");
        }

        Read(bodies).Should().Be(1);
    }

    [Fact]
    public void A_node_its_parent_lists_again_is_read_once()
    {
        // The root lists node 5 a thousand times, and object 6, a link to it, a thousand times more: each listing met again is
        // known by its number before it is read, whatever the reader's cache let go.
        var source = new CountingSource();
        source.Values[5] = Node(PdfName.Get("Nums"), new PdfArray([PdfInteger.Create(0), PdfInteger.Create(1)]));
        source.Values[6] = new PdfReference(new(5), source);
        var kids = new PdfArray();

        for (var at = 0; at < 1000; at++)
        {
            kids.Add(new PdfReference(new(5), source));
            kids.Add(new PdfReference(new(6), source));
        }

        var counter = new Counter();
        NumberTree.Read(Node(PdfName.Kids, kids), ref counter);

        counter.Count.Should().Be(1);
        source.Reads[5].Should().BeLessThanOrEqualTo(2, "met once, and resolved once");
        source.Reads[6].Should().Be(1);
    }

    [Fact]
    public void A_kid_whose_chain_runs_through_one_cut_before_it_is_entered()
    {
        // Objects 100 to 138 each name the next, 139 is a node: 39 links from 100, past the 31 a resolution follows, 31 from
        // 108. The root lists 100 first: cut, it reads as nothing, and 108 reaches the node all the same.
        var source = new CountingSource();

        for (var number = 100; number < 139; number++)
        {
            source.Values[number] = new PdfReference(new(number + 1), source);
        }

        source.Values[139] = Node(PdfName.Get("Nums"), new PdfArray([PdfInteger.Create(0), PdfInteger.Create(1)]));
        var counter = new Counter();

        NumberTree.Read(Node(PdfName.Kids, new PdfArray([new PdfReference(new(100), source), new PdfReference(new(108), source)])), ref counter);

        counter.Count.Should().Be(1);
    }

    [Fact]
    public void A_key_many_entries_name_is_read_once()
    {
        // A thousand entries name object 5 as their key, through itself and through object 6, a link to it.
        var source = new CountingSource();
        source.Values[5] = PdfInteger.Create(3);
        source.Values[6] = new PdfReference(new(5), source);
        var nums = new PdfArray();

        for (var at = 0; at < 1000; at++)
        {
            nums.Add(new PdfReference(new(at % 2 == 0 ? 5 : 6), source));
            nums.Add(PdfInteger.Create(at));
        }

        var counter = new Counter();
        NumberTree.Read(Node(PdfName.Get("Nums"), nums), ref counter);

        counter.Count.Should().Be(1000);
        source.Reads[5].Should().BeLessThanOrEqualTo(2, "followed once, and read as a key once");
        source.Reads[6].Should().Be(1);
    }

    [Fact]
    public void A_kid_whose_chain_loops_is_reported_once()
    {
        // Kid 5 names 6, which names 5 again: read as nothing, and told once.
        using var document = PageLabelTests.Open(1, Catalog, "<< /Kids [5 0 R 5 0 R 7 0 R] >>", "6 0 R", "5 0 R", "<< /Nums [0 << /S /D >>] >>");
        var counter = new Counter();

        NumberTree.Read(document.Catalog!.GetRaw(PageLabels), ref counter);

        counter.Count.Should().Be(1);
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut).Should().ContainSingle();
    }

    [Fact]
    public void Nodes_that_share_one_array_of_entries_give_its_entries_once()
    {
        // Fifty nodes, each naming the same fifty entries, object 56: fifty entries, not 2,500.
        const int nodes = 50;
        var entries = new StringBuilder();

        for (var key = 0; key < 50; key++)
        {
            entries.Append(key).Append(" << /S /D >> ");
        }

        var bodies = new List<string> { Catalog, "<< /Kids 5 0 R >>", Kids(6, nodes) };

        for (var at = 0; at < nodes; at++)
        {
            bodies.Add($"<< /Nums {6 + nodes} 0 R >>");
        }

        bodies.Add($"[{entries}]");

        Read(bodies, pages: 50).Should().Be(50);
    }

    [Fact]
    public void A_tree_past_what_one_node_holds_is_built_with_a_level_between_the_root_and_the_leaves()
    {
        // 65 leaves, one past what a node holds: two nodes between the root and the leaves, the second holding one leaf.
        const int count = (NumberTree.LeafSize * NumberTree.FanOut) + 1;
        using var document = PageLabelTests.Open(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var entries = new NumberTree.Entry[count];

        for (var at = 0; at < count; at++)
        {
            entries[at] = new NumberTree.Entry(at * 2L, PdfInteger.Create(at));
        }

        var root = NumberTree.Build(entries, new DocumentSink(document));

        root.GetRaw(PdfName.Get("Limits")).Should().BeNull("the root carries no /Limits");
        var nodes = root.GetArray(PdfName.Kids)!;
        nodes.Count.Should().Be(2);
        Limits(nodes[0]).Should().Equal(0L, ((NumberTree.LeafSize * NumberTree.FanOut) - 1) * 2L);
        Limits(nodes[1]).Should().Equal((count - 1) * 2L, (count - 1) * 2L);
        nodes[0].AsDictionary().GetArray(PdfName.Kids)!.Count.Should().Be(NumberTree.FanOut);
        nodes[1].AsDictionary().GetArray(PdfName.Kids)!.Count.Should().Be(1);

        var collector = new Collector([]);
        NumberTree.Read(root, ref collector);
        collector.Entries.Should().Equal(entries, "the tree gives back every entry, in key order");
    }

    [Fact]
    public void No_tree_gives_no_entry()
    {
        var counter = new Counter();
        NumberTree.Read(null, ref counter);
        counter.Count.Should().Be(0);
    }

    [Fact]
    public void A_visitor_that_stops_ends_the_walk_at_once()
    {
        // The root's own entries, then a kid's: the visitor stops at the first, and neither the second nor the kid is read.
        using var document = PageLabelTests.Open(
            3, Catalog, "<< /Nums [0 << /S /D >> 1 << /S /r >>] /Kids [5 0 R] >>", "<< /Nums [2 << /S /A >>] >>");
        var collector = new Collector([], Stop: 1);
        NumberTree.Read(document.Catalog!.GetRaw(PageLabels), ref collector);
        collector.Entries.Select(entry => entry.Key).Should().Equal(0L);
    }

    private static long[] Limits(PdfObject node) =>
        [.. node.AsDictionary().GetArray(PdfName.Get("Limits"))!.Select(limit => limit.AsInteger()!.Value)];

    /// <summary>Reads the label tree of the document <paramref name="bodies"/> make, within a memory budget.</summary>
    /// <returns>How many entries the walk gave.</returns>
    private static int Read(List<string> bodies, int pages = 1)
    {
        using var document = PageLabelTests.Open(pages, [.. bodies]);
        var root = document.Catalog!.GetRaw(PageLabels);
        var counter = new Counter();
        var before = GC.GetAllocatedBytesForCurrentThread();

        NumberTree.Read(root, ref counter);

        // Linear, the walk allocates a few megabytes reading the objects; quadratic, it took over a hundred.
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(16L * 1024 * 1024);
        return counter.Count;
    }

    private static string Kids(int first, int count)
    {
        var kids = new StringBuilder("[");

        for (var at = 0; at < count; at++)
        {
            kids.Append(first + at).Append(" 0 R ");
        }

        return kids.Append(']').ToString();
    }

    private static PdfDictionary Node(PdfName key, PdfObject value)
    {
        var node = new PdfDictionary(1);
        node.Set(key, value);
        return node;
    }

    /// <summary>Gives the objects a test writes, counting how many times each is read.</summary>
    private sealed class CountingSource : IPdfObjectSource
    {
        public Dictionary<int, PdfObject> Values { get; } = [];

        public Dictionary<int, int> Reads { get; } = [];

        public PdfObject GetObject(PdfObjectId id)
        {
            Reads[id.Number] = Reads.GetValueOrDefault(id.Number) + 1;
            return Values.GetValueOrDefault(id.Number) ?? PdfNull.Instance;
        }
    }

    private sealed class DocumentSink(PdfDocument document) : NumberTree.ISink
    {
        public PdfReference Add(PdfObject value) => document.AddObject(value);
    }

    /// <summary>Collects the entries a walk gives, and stops it once it holds <see cref="Stop"/>, where it is not 0.</summary>
    private readonly record struct Collector(List<NumberTree.Entry> Entries, int Stop = 0) : NumberTree.IVisitor
    {
        public bool Visit(long key, PdfObject value)
        {
            Entries.Add(new NumberTree.Entry(key, value));
            return Entries.Count != Stop;
        }
    }

    private struct Counter : NumberTree.IVisitor
    {
        public int Count { get; private set; }

        public bool Visit(long key, PdfObject value)
        {
            Count++;
            return true;
        }
    }
}
