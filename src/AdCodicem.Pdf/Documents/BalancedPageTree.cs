using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A page tree built fresh over a count of pages (M06, *Catalog structures*): balanced, every node holding at most
/// <see cref="FanOut"/> kids, its numbers reserved ahead — the root first, then each level from the top, then the pages —, so
/// that a page written before its node knows its <c>/Parent</c>.
/// </summary>
internal sealed class BalancedPageTree : IOutputPages
{
    /// <summary>The most kids a node holds.</summary>
    public const int FanOut = 32;

    /// <summary>The count of items at each level: the pages first, the root last.</summary>
    private readonly int[] _levels;

    /// <summary>The numbers of the nodes at each level from 1, the pages' at level 0.</summary>
    private readonly PdfObjectId[][] _ids;

    /// <summary>The place of each page by its rank among the pages the parts give; empty where the two are one.</summary>
    private readonly int[] _places;

    private BalancedPageTree(int[] levels, PdfObjectId[][] ids, int[] places)
    {
        _levels = levels;
        _ids = ids;
        _places = places;
    }

    /// <summary>Gets the root node's number.</summary>
    public PdfObjectId Root => _ids[^1][0];

    /// <summary>Gets how many levels of nodes the tree has: 1 for a root that holds the pages.</summary>
    public int Depth => _levels.Length - 1;

    /// <inheritdoc/>
    public PdfObjectId Page(int written) => _ids[0][Position(written)];

    /// <inheritdoc/>
    public PdfObjectId PageAt(int position) => _ids[0][position];

    /// <summary>Gets how many pages the tree holds.</summary>
    public int Count => _ids[0].Length;

    /// <inheritdoc/>
    public int Position(int written) => _places.Length == 0 ? written : _places[written];

    /// <summary>Gets the node that holds the page the parts give <paramref name="written"/>th.</summary>
    public PdfObjectId ParentOf(int written) => _ids[1][Position(written) / FanOut];

    /// <summary>Reserves in <paramref name="writer"/> the numbers of a tree over <paramref name="pages"/> pages.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="pages">The count of pages, 1 at least.</param>
    /// <param name="places">
    /// The place of each page in the tree, by its rank among the pages the parts give: each from 0 to the count, once; null or empty
    /// where they are listed as they are given.
    /// </param>
    public static BalancedPageTree Reserve(PdfWriter writer, int pages, int[]? places = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pages, 1);
        var levels = new List<int> { pages };

        do
        {
            levels.Add((levels[^1] + FanOut - 1) / FanOut);
        }
        while (levels[^1] > 1);

        var ids = new PdfObjectId[levels.Count][];

        for (var level = levels.Count - 1; level >= 0; level--)
        {
            var reserved = new PdfObjectId[levels[level]];

            for (var i = 0; i < reserved.Length; i++)
            {
                reserved[i] = writer.Reserve();
            }

            ids[level] = reserved;
        }

        return new BalancedPageTree([.. levels], ids, places ?? []);
    }

    /// <summary>
    /// Writes the nodes of the tree into <paramref name="writer"/> one at a time, as the enumeration reaches each, giving its
    /// number once written: a save counts each, and gives the stream its bytes, between two.
    /// </summary>
    /// <param name="writer">The writer.</param>
    /// <param name="compressed">Whether the nodes go into object streams.</param>
    /// <returns>The number of each node written.</returns>
    public IEnumerable<PdfObjectId> Nodes(PdfWriter writer, bool compressed)
    {
        long span = 1;

        for (var level = 1; level < _levels.Length; level++)
        {
            span *= FanOut;
            var below = _ids[level - 1];
            var nodes = _ids[level];

            for (var j = 0; j < nodes.Length; j++)
            {
                var first = j * FanOut;
                var last = Math.Min(first + FanOut, below.Length);
                var kids = new PdfArray(last - first);

                for (var k = first; k < last; k++)
                {
                    kids.Add(PdfObjectCopier.Own(below[k]));
                }

                var node = new PdfDictionary(4);
                node.Set(PdfName.Type, PdfName.Pages);

                if (level < _levels.Length - 1)
                {
                    node.Set(PdfName.Parent, PdfObjectCopier.Own(_ids[level + 1][j / FanOut]));
                }

                node.Set(PdfName.Kids, kids);
                node.Set(PdfName.Count, PdfInteger.Create(Math.Min(_levels[0], (j + 1) * span) - j * span));
                writer.WriteObject(nodes[j], node, OwnNumbers.Instance, compressed);
                yield return nodes[j];
            }
        }
    }

    /// <summary>Maps every reference to its own number: those of the objects the output writes itself.</summary>
    internal sealed class OwnNumbers : IPdfReferenceMap
    {
        public static readonly OwnNumbers Instance = new();

        public bool TryMap(PdfReference reference, out PdfObjectId mapped)
        {
            mapped = reference.Id;
            return true;
        }

        public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
        {
            mapped = id;
            return true;
        }

        public PdfObjectId MapNothing(PdfObjectId id) => id;

        public PdfObjectId MapStream(PdfStream stream) =>
            throw new InvalidOperationException("The objects the output writes itself hold no stream.");
    }
}
