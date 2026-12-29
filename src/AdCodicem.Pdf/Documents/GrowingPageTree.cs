using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The page tree of a document whose pages are not counted ahead: every node holds <see cref="BalancedPageTree.FanOut"/> kids but the last
/// of each level, and is written once the next one begins, so that what is held is one node a level, whatever the number of pages.
/// </summary>
internal sealed class GrowingPageTree(PdfWriter writer, bool compressed)
{
    private readonly PdfWriter _writer = writer;
    private readonly bool _compressed = compressed;

    /// <summary>The node under way at each level, those that hold the pages first.</summary>
    private readonly List<Node> _levels = [];

    /// <summary>Gets how many pages were added.</summary>
    public int Count { get; private set; }

    /// <summary>Adds a page, and gives the node that holds it, its <c>/Parent</c>.</summary>
    public PdfObjectId Add(PdfObjectId page)
    {
        Count++;
        return Add(0, page, 1);
    }

    /// <summary>Writes the nodes under way, and gives the root.</summary>
    public PdfObjectId Finish()
    {
        // The level above the last grows as nodes below are written, up to one that holds them all.
        for (var level = 0; ; level++)
        {
            var node = _levels[level];

            if (level == _levels.Count - 1)
            {
                Write(node);
                return node.Id;
            }

            Write(node, Add(level + 1, node.Id, node.Count));
        }
    }

    private PdfObjectId Add(int level, PdfObjectId kid, int pages)
    {
        if (level == _levels.Count)
        {
            _levels.Add(new Node(_writer.Reserve()));
        }

        var node = _levels[level];

        if (node.Kids.Count == BalancedPageTree.FanOut)
        {
            Write(node, Add(level + 1, node.Id, node.Count));
            _levels[level] = node = new Node(_writer.Reserve());
        }

        node.Kids.Add(new PdfReference(kid));
        node.Count += pages;
        return node.Id;
    }

    /// <summary>Writes a node under <paramref name="parent"/>; the root has none.</summary>
    private void Write(Node node, PdfObjectId? parent = null)
    {
        var dictionary = new PdfDictionary(4);
        dictionary.Set(PdfName.Type, PdfName.Pages);

        if (parent is { } id)
        {
            dictionary.Set(PdfName.Parent, new PdfReference(id));
        }

        dictionary.Set(PdfName.Kids, node.Kids);
        dictionary.Set(PdfName.Count, PdfInteger.Create(node.Count));
        _writer.WriteObject(node.Id, dictionary, BalancedPageTree.OwnNumbers.Instance, _compressed);
    }

    private sealed class Node(PdfObjectId id)
    {
        public PdfObjectId Id { get; } = id;

        public PdfArray Kids { get; } = new(BalancedPageTree.FanOut);

        public int Count { get; set; }
    }
}
