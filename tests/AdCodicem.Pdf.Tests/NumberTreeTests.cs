using System.Text;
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
