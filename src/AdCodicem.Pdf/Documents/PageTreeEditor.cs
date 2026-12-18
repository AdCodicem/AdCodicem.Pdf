using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Changes a regular page tree in place (<see cref="PageList.Regular"/>), recording each node it changes in the document's
/// change set: a kid taken out of its node's <c>/Kids</c> or put in, and the <c>/Count</c> of the node and of each node
/// above it moved by one.
/// </summary>
/// <remarks>
/// The nodes above a page are those the list recorded when it walked down from the root, never those <c>/Parent</c> names:
/// on a damaged file a <c>/Parent</c> can point anywhere. A node's <c>/Kids</c> may be an array of its own, which is then
/// the object recorded. A <c>/Count</c> that is no integer is left as it is: a reader counts the kids again.
/// </remarks>
internal sealed class PageTreeEditor(PdfDocument document, PageList list)
{
    /// <summary>Checks that the node of <paramref name="slot"/> lists its page as a kid an edit can find, changing nothing.</summary>
    /// <exception cref="InvalidOperationException">The node does not: the page is reached another way.</exception>
    public void Check(PageList.Slot slot) => _ = Find(KidsAsRead(slot.Node), slot.Id.Number, slot.Node);

    /// <summary>
    /// Checks that the node of each of <paramref name="slots"/>, given in the order of their pages, lists its page as a kid an
    /// edit can find, changing nothing: refused as <see cref="Check(PageList.Slot)"/> refuses the first slot it refuses, each
    /// node's kids read once however many of its pages are given (#1017).
    /// </summary>
    /// <exception cref="InvalidOperationException">A node does not: its page is reached another way.</exception>
    public void Check(PageList.Slot[] slots)
    {
        var wanted = ByNode(slots);
        var found = new Dictionary<int, HashSet<int>>(wanted.Count, SeededComparer.Instance);

        foreach (var slot in slots)
        {
            if (!found.TryGetValue(slot.Node, out var listed))
            {
                // The kids of the node that hold one of its pages given, read when the first comes, as one at a time would.
                var kids = KidsAsRead(slot.Node);
                var numbers = wanted[slot.Node];
                listed = new HashSet<int>(numbers.Count, SeededComparer.Instance);

                for (var at = 0; at < kids.Count && listed.Count < numbers.Count; at++)
                {
                    if (kids[at] is PdfReference reference && numbers.Contains(reference.Id.Number))
                    {
                        _ = listed.Add(reference.Id.Number);
                    }
                }

                found[slot.Node] = listed;
            }

            if (!listed.Contains(slot.Id.Number))
            {
                throw NotListed(slot.Node, slot.Id.Number);
            }
        }
    }

    /// <summary>
    /// Takes the page of <paramref name="slot"/> out of its node's <c>/Kids</c>, and lowers the count of every node above it.
    /// </summary>
    /// <returns>The kid as the node listed it.</returns>
    /// <exception cref="InvalidOperationException">The node no longer lists the page.</exception>
    public PdfReference TakeOut(PageList.Slot slot)
    {
        var (kids, write) = Kids(slot.Node);
        var at = Find(kids, slot.Id.Number, slot.Node);
        var kid = (PdfReference)kids[at];
        kids.RemoveAt(at);
        write();
        Recount(slot.Node, -1);
        return kid;
    }

    /// <summary>
    /// Takes the pages of <paramref name="slots"/>, each listed once, out of their nodes' <c>/Kids</c>, and lowers the count
    /// of every node above them by the pages taken out below it: each node's kids copied, edited in one pass and recorded
    /// once, and each count changed once, however many of its pages go (#1017).
    /// </summary>
    /// <exception cref="InvalidOperationException">A node no longer lists its page.</exception>
    public void TakeOut(PageList.Slot[] slots)
    {
        var taken = new Dictionary<int, int>(SeededComparer.Instance);

        foreach (var (node, numbers) in ByNode(slots))
        {
            var (kids, write) = Kids(node);
            var count = numbers.Count;
            var kept = 0;

            for (var at = 0; at < kids.Count; at++)
            {
                if (kids[at] is not PdfReference reference || !numbers.Remove(reference.Id.Number))
                {
                    kids.Set(kept++, kids[at]);
                }
            }

            if (numbers.Count > 0)
            {
                // A page its node no longer lists, which Check refuses before any change: the first given, as one at a time.
                foreach (var slot in slots)
                {
                    if (slot.Node == node && numbers.Contains(slot.Id.Number))
                    {
                        throw NotListed(node, slot.Id.Number);
                    }
                }
            }

            // The kids that went were the last: taking them from the end moves none.
            for (var at = kids.Count - 1; at >= kept; at--)
            {
                kids.RemoveAt(at);
            }

            write();
            taken[node] = count;
        }

        Recount(taken);
    }

    /// <summary>
    /// Puts <paramref name="kid"/> in the tree, so that it is the page at <paramref name="index"/>, and raises the count of
    /// every node above it.
    /// </summary>
    /// <returns>The index of the node that lists it.</returns>
    public int PutIn(int index, PdfReference kid)
    {
        var (node, beside, after) = Place(index);
        var (kids, write) = Kids(node);
        var at = beside == 0 ? kids.Count : Find(kids, beside, node) + (after ? 1 : 0);
        kids.Insert(at, kid);
        write();
        Recount(node, 1);
        return node;
    }

    /// <summary>
    /// Puts <paramref name="kids"/>, pages added, in the tree at <paramref name="index"/>, in their order: in the node
    /// <see cref="Target"/> names, beside the page they go before — or after the last page —, the node and every node above it
    /// counting them. The kids are moved up once, however many come.
    /// </summary>
    /// <returns>The node, by its place in the list.</returns>
    /// <exception cref="InvalidOperationException">The node no longer lists the page the kids go beside.</exception>
    public int PutIn(int index, ReadOnlySpan<PdfReference> kids)
    {
        var (node, beside, after) = Place(index);
        var (array, write) = Kids(node);
        var at = beside == 0 ? array.Count : Find(array, beside, node) + (after ? 1 : 0);
        var count = array.Count;

        for (var k = 0; k < kids.Length; k++)
        {
            array.Add(PdfNull.Instance);
        }

        for (var from = count - 1; from >= at; from--)
        {
            array.Set(from + kids.Length, array[from]);
        }

        for (var k = 0; k < kids.Length; k++)
        {
            array.Set(at + k, kids[k]);
        }

        write();
        Recount(node, kids.Length);
        return node;
    }

    /// <summary>Gives the index of the node that lists the page put in at <paramref name="index"/>.</summary>
    public int Target(int index) => Place(index).Node;

    /// <summary>
    /// Records page <paramref name="id"/> as a kid of node <paramref name="node"/>: its <c>/Parent</c> names the node, and each
    /// inheritable key it took from its former ancestors becomes an entry of its own, so that the page keeps its boxes, its
    /// rotation and its resources whatever its new ancestors give.
    /// </summary>
    public void Adopt(PdfObjectId id, int node, PdfPage page)
    {
        if (document.GetObject(id) is not PdfDictionary read)
        {
            return;
        }

        var target = list.NodeAt(node);
        var adopted = read.Clone();
        adopted.Set(PdfName.Parent, document.ReferenceTo(target.Id));
        var values = page.Values;
        Own(adopted, PdfName.MediaBox, values.MediaBox, target.MediaBox >= 0, Letter);
        Own(adopted, PdfName.CropBox, values.CropBox, target.CropBox >= 0, () => values.MediaBox ?? Letter());
        Own(adopted, PdfName.Rotate, values.Rotate, target.Rotate >= 0, static () => PdfInteger.Zero);
        Own(adopted, PdfName.Resources, values.Resources, target.Resources >= 0, static () => new PdfDictionary(0));
        document.SetObject(id, adopted);
    }

    private static PdfArray Letter() => new([PdfInteger.Zero, PdfInteger.Zero, PdfInteger.Create(612), PdfInteger.Create(792)]);

    /// <summary>
    /// Writes <paramref name="value"/>, the page's value of <paramref name="key"/>, as the page's own entry when it is
    /// inherited, or the default a reader applies when the page has none and its new ancestors give one.
    /// </summary>
    private static void Own(PdfDictionary page, PdfName key, PdfObject? value, bool given, Func<PdfObject> fallback)
    {
        if (PdfPage.Present(page.GetRaw(key)) is not null)
        {
            return;
        }

        if (value is not null)
        {
            page.Set(key, value switch
            {
                PdfDictionary dictionary => dictionary.Clone(),
                PdfArray array => array.Clone(),
                _ => value,
            });
        }
        else if (given)
        {
            page.Set(key, fallback());
        }
    }

    /// <summary>
    /// Gives the node the page put in at <paramref name="index"/> goes into, and the kid it goes beside — before it, or after it
    /// when the third value says so —, or 0 to go last.
    /// </summary>
    private (int Node, int Beside, bool After) Place(int index)
    {
        if (index < list.Count)
        {
            var slot = list[index];
            return (slot.Node, slot.Id.Number, false);
        }

        if (list.Count > 0)
        {
            var last = list[list.Count - 1];
            return (last.Node, last.Id.Number, true);
        }

        // No page left: the root takes it, the first node the walk entered.
        return (0, 0, false);
    }

    /// <summary>Finds the kid that names object <paramref name="number"/> in the kids of node <paramref name="node"/>.</summary>
    private int Find(PdfArray kids, int number, int node)
    {
        for (var at = 0; at < kids.Count; at++)
        {
            if (kids[at] is PdfReference reference && reference.Id.Number == number)
            {
                return at;
            }
        }

        throw NotListed(node, number);
    }

    /// <summary>The refusal of a page that node <paramref name="node"/> does not list as a kid an edit can find.</summary>
    private InvalidOperationException NotListed(int node, int number) =>
        new(string.Create(
            CultureInfo.InvariantCulture,
            $"Page tree node {list.NodeAt(node).Id} lists object {number} through another object, or no longer lists it: repair the document first (PdfRepairer)."));

    /// <summary>Gives the numbers of the pages of <paramref name="slots"/>, by the node that lists each.</summary>
    private static Dictionary<int, HashSet<int>> ByNode(PageList.Slot[] slots)
    {
        var byNode = new Dictionary<int, HashSet<int>>(SeededComparer.Instance);

        foreach (var slot in slots)
        {
            if (!byNode.TryGetValue(slot.Node, out var numbers))
            {
                byNode[slot.Node] = numbers = new HashSet<int>(SeededComparer.Instance);
            }

            _ = numbers.Add(slot.Id.Number);
        }

        return byNode;
    }

    /// <summary>Gives the kids of node <paramref name="node"/> as read, refusing a node an edit cannot change.</summary>
    private PdfArray KidsAsRead(int node)
    {
        var id = list.NodeAt(node).Id;

        var dictionary = document.GetObject(id) switch
        {
            PdfDictionary read => read,
            _ => throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"Page tree node {id} is no dictionary an edit can change: repair the document first (PdfRepairer).")),
        };

        return dictionary.GetRaw(PdfName.Kids).AsArray() ?? throw new InvalidOperationException(string.Create(
            CultureInfo.InvariantCulture,
            $"Page tree node {id} has no kids an edit can change: repair the document first (PdfRepairer)."));
    }

    /// <summary>
    /// Gives a writable copy of the kids of node <paramref name="node"/>, and what records it: the node, or the array when it
    /// is an object of its own.
    /// </summary>
    private (PdfArray Kids, Action Write) Kids(int node)
    {
        var id = list.NodeAt(node).Id;
        var dictionary = Writable(id);

        if (dictionary.GetRaw(PdfName.Kids) is PdfReference { Id: var arrayId } && document.GetObject(arrayId) is PdfArray own)
        {
            var copy = own.Clone();
            return (copy, () => document.SetObject(arrayId, copy));
        }

        if (dictionary.GetRaw(PdfName.Kids) is not PdfArray kids)
        {
            kids = new PdfArray();
            dictionary.Set(PdfName.Kids, kids);
        }

        return (kids, () => document.SetObject(id, dictionary));
    }

    /// <summary>Moves the <c>/Count</c> of node <paramref name="node"/> and of every node above it by <paramref name="delta"/>.</summary>
    private void Recount(int node, int delta)
    {
        // The list's nodes each name the node that listed it, the root naming none: the chain is as long as the tree is
        // deep, and the walk entered no node twice on one path.
        for (var at = node; at >= 0; at = list.NodeAt(at).Parent)
        {
            var id = list.NodeAt(at).Id;
            var dictionary = Writable(id);

            if (dictionary.GetRaw(PdfName.Count)?.Resolve() is PdfInteger { Value: var count })
            {
                dictionary.Set(PdfName.Count, PdfInteger.Create(Math.Max(count + delta, 0)));
                document.SetObject(id, dictionary);
            }
        }
    }

    /// <summary>
    /// Lowers the <c>/Count</c> of each node of <paramref name="taken"/> and of every node above it by the pages taken out at or
    /// below it, each node recorded once.
    /// </summary>
    private void Recount(Dictionary<int, int> taken)
    {
        // Every node above one that lost pages joins in, each path climbed until it meets a node already in: a node in has
        // every node above it in. A node's parent was entered before it, so has a lower index: going down the indexes gives
        // each node all it lost below it before its parent takes it.
        var lost = new Dictionary<int, int>(taken.Count, SeededComparer.Instance);

        foreach (var (node, count) in taken)
        {
            var at = node;

            while (at >= 0 && lost.TryAdd(at, 0))
            {
                at = list.NodeAt(at).Parent;
            }

            lost[node] += count;
        }

        var nodes = new int[lost.Count];
        lost.Keys.CopyTo(nodes, 0);
        Array.Sort(nodes);

        for (var at = nodes.Length - 1; at >= 0; at--)
        {
            var node = nodes[at];
            var below = lost[node];

            if (list.NodeAt(node).Parent is var parent and >= 0)
            {
                lost[parent] += below;
            }

            var id = list.NodeAt(node).Id;
            var dictionary = Writable(id);

            if (dictionary.GetRaw(PdfName.Count)?.Resolve() is PdfInteger { Value: var count })
            {
                dictionary.Set(PdfName.Count, PdfInteger.Create(Math.Max(count - below, 0)));
                document.SetObject(id, dictionary);
            }
        }
    }

    /// <summary>
    /// Gives node <paramref name="id"/> as recorded when an edit already copied it, or a writable copy of it as read.
    /// </summary>
    private PdfDictionary Writable(PdfObjectId id) =>
        document.GetObject(id) is PdfDictionary dictionary
            ? dictionary.IsReadOnly ? dictionary.Clone() : dictionary
            : throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"Page tree node {id} is no longer a dictionary: read the pages again."));
}
