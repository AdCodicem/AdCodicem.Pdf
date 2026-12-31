using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The pages of a document as M02's page-tree walk counts them, one slot each, and, for each node the walk entered, which
/// node above or at it gives each of the four keys ISO 32000-1 marks inheritable (7.7.3.4): what
/// <see cref="PdfPageCollection"/> materializes.
/// </summary>
/// <remarks>
/// <para>
/// A slot names its page by number, or holds it when the page is written in its node's array rather than referred to, or
/// stands for a page with nothing on it: a kid that is null, names an object the file lacks, or is neither a page nor a node.
/// A page or a node the tree lists again is listed again, each page it holds taking one slot more, as the walk counts it.
/// </para>
/// <para>
/// A node is kept by number, and only the keys it gives are noted, their values only as the next paragraph says: a
/// page's attributes are read again when the page is asked for, so that the list holds a few bytes a page and a few a
/// node, whatever the nodes hold. Only a node written inside another object, which only the root written in the catalog
/// or a file that breaks ISO 32000-1 writes, is held whole.
/// </para>
/// <para>
/// For each of the four keys, the list keeps the values the nodes above the page made last gave, root first (#937):
/// pages made one after another — in the list's order, as every operation over the pages makes them — read each node
/// that gives a key once, however the pages below it and below the nodes it lists take turns, where reading it for each
/// page would read a node the reader's cache let go of again every few thousand pages, whose <c>/Kids</c> may hold all
/// of them, a time that grows with the square of the pages. What a node gave is let go of once a page takes the key
/// from a node not below it: the walk enters a node after the pages before it and leaves it before the pages after it,
/// which pages made in order never ask for again. A key keeps no more values than a quarter of the objects the reader's
/// cache holds, the four keys no more than the cache, each a part of a node: past them the values nearest the root are
/// let go of, half at a time, their nodes read again once at most for every quarter of the cache's nodes that give the
/// key on a path below them. Pages made in another order read a node again where an earlier page let it go, which the
/// reader's cache serves unless thousands of other objects were read since. Keeping every node's values instead would
/// keep, for a tree of many nodes each giving large values written in it, a part of the file that grows with it.
/// </para>
/// <para>
/// The slots a page or a node listed again adds are bounded by the number of objects the index holds: an internal bound,
/// no guard (ADR 34). A valid tree lists each page once (ISO 32000-1, 7.7.3.2), so lists none again; only a tree listing
/// nodes again reaches it, which may list 2^63 pages in a few hundred bytes. Past it the list stops, and the document
/// reports <see cref="Diagnostics.PdfDiagnosticCode.PagesRepeatsCut"/>.
/// </para>
/// </remarks>
internal sealed class PageList
{
    /// <summary>The bit that says a node gives <c>/MediaBox</c>.</summary>
    public const int GivesMediaBox = 1;

    /// <summary>The bit that says a node gives <c>/CropBox</c>.</summary>
    public const int GivesCropBox = 2;

    /// <summary>The bit that says a node gives <c>/Rotate</c>.</summary>
    public const int GivesRotate = 4;

    /// <summary>The bit that says a node gives <c>/Resources</c>.</summary>
    public const int GivesResources = 8;

    /// <summary>
    /// The fewest values the nodes gave that the list keeps for a key, whatever the reader's cache: what the paths of real
    /// trees, a few nodes deep, hold.
    /// </summary>
    private const int MinimumGivenRoom = 16;

    private readonly List<Slot> _slots = [];
    private readonly List<Node> _nodes = [];

    /// <summary>
    /// For each node, by index, the last node entered at or below it: <see cref="int.MaxValue"/> until the walk leaves it.
    /// </summary>
    private readonly List<int> _ends = [];
    private readonly List<PdfDictionary> _held = [];
    private readonly Dictionary<int, int> _firstSlot = new(SeededComparer.Instance);
    private readonly Dictionary<int, int> _firstArraySlot = new(SeededComparer.Instance);
    private readonly long _repeatRoom;
    private long _repeated;

    /// <summary>
    /// For each of the four inheritable keys, by <see cref="InheritableKey"/>, the nodes that gave it above the page made last
    /// and the value each gave, root first: in the order the walk entered them (#937).
    /// </summary>
    private readonly List<(int Node, PdfObject? Value)>[] _given = [[], [], [], []];

    /// <summary>How many values <see cref="_given"/> keeps for a key: a quarter of the objects the reader's cache holds.</summary>
    private readonly int _givenRoom;

    /// <summary>
    /// Initializes an empty list whose slots listed again are bounded by <paramref name="objects"/>, and whose values the nodes
    /// gave by <paramref name="cached"/>, the objects the reader's cache holds.
    /// </summary>
    public PageList(int objects, int cached)
    {
        _repeatRoom = Math.Max(objects, 1);
        _givenRoom = Math.Max(cached / 4, MinimumGivenRoom);
    }

    /// <summary>Gets how many slots the list holds.</summary>
    public int Count => _slots.Count;

    /// <summary>Gets a value indicating whether the list stopped at its bound on pages listed again.</summary>
    public bool Cut { get; private set; }

    /// <summary>Gets or sets a value indicating whether one of the reader's limits kept part of the tree, or of a page, from the walk that listed it.</summary>
    public bool CutByGuard { get; set; }

    /// <summary>
    /// Gets a value indicating whether the tree is one a page edit can change in place: every page and node an object of its
    /// own, each listed once, none standing for a kid that is no page, the list whole.
    /// </summary>
    public bool Regular { get; private set; } = true;

    /// <summary>Gets how many nodes the list holds.</summary>
    public int NodeCount => _nodes.Count;

    /// <summary>Gives slot <paramref name="index"/>.</summary>
    public Slot this[int index] => _slots[index];

    /// <summary>Gives node <paramref name="index"/>.</summary>
    public Node NodeAt(int index) => _nodes[index];

    /// <summary>Gives the dictionary held at <paramref name="index"/>.</summary>
    public PdfDictionary HeldAt(int index) => _held[index];

    /// <summary>
    /// Records a node entered below node <paramref name="parent"/> (-1 for the root), which gives the keys
    /// <paramref name="gives"/> says; <paramref name="written"/> is the node when it has no number of its own.
    /// </summary>
    /// <returns>The node's index, which the pages below it are recorded with.</returns>
    public int EnterNode(PdfObjectId id, PdfDictionary? written, int parent, int gives)
    {
        var above = parent >= 0 ? _nodes[parent] : Node.None;
        var self = _nodes.Count;
        Regular &= written is null && id.Number > 0;
        _ends.Add(int.MaxValue);
        _nodes.Add(new Node(
            id,
            parent,
            written is null ? -1 : Hold(written),
            (gives & GivesMediaBox) != 0 ? self : above.MediaBox,
            (gives & GivesCropBox) != 0 ? self : above.CropBox,
            (gives & GivesRotate) != 0 ? self : above.Rotate,
            (gives & GivesResources) != 0 ? self : above.Resources));
        return self;
    }

    /// <summary>
    /// Records the page counted at <paramref name="index"/> below node <paramref name="node"/>;
    /// <paramref name="written"/> is the page when it has no number of its own.
    /// </summary>
    public void Page(long index, PdfObjectId id, PdfDictionary? written, int node)
    {
        if (!Takes(index))
        {
            return;
        }

        if (id.Number > 0)
        {
            _firstSlot.TryAdd(id.Number, _slots.Count);
        }

        Regular &= written is null && id.Number > 0 && node >= 0;
        _slots.Add(new Slot(id, written is null ? -1 : Hold(written), node));
    }

    /// <summary>
    /// Gives the value of inheritable key <paramref name="key"/> (<see cref="InheritableKey"/>) that node
    /// <paramref name="node"/> gave, when the list keeps it, and lets go of what the nodes it does not lie at or below gave.
    /// </summary>
    public bool TryRecall(InheritableKey key, int node, out PdfObject? value)
    {
        var given = _given[(int)key];
        var kept = Below(given, node);

        if (kept > 0 && given[kept - 1].Node == node)
        {
            value = given[kept - 1].Value;
            return true;
        }

        value = null;
        return false;
    }

    /// <summary>
    /// Records that node <paramref name="node"/> gives <paramref name="value"/> for <paramref name="key"/>, letting go of what
    /// the nodes it does not lie below gave.
    /// </summary>
    public void Recall(InheritableKey key, int node, PdfObject? value)
    {
        var given = _given[(int)key];
        Below(given, node);

        if (given.Count >= _givenRoom)
        {
            given.RemoveRange(0, given.Count / 2);
        }

        given.Add((node, value));
    }

    /// <summary>Records that the walk left node <paramref name="node"/>: every node entered since lies below it.</summary>
    public void LeaveNode(int node) => _ends[node] = _nodes.Count - 1;

    /// <summary>Marks the tree as one no edit changes in place: the walk that listed it did not read it whole.</summary>
    public void MarkIrregular() => Regular = false;

    /// <summary>Takes slot <paramref name="index"/> out, as a page edit removes its page.</summary>
    public void RemoveSlot(int index) => _slots.RemoveAt(index);

    /// <summary>
    /// Takes out the slots <paramref name="indexes"/> names — at least one, in increasing order, distinct, each in the list —
    /// in one pass, as a page edit removes their pages: each slot after the first moved once, however many go (#1017).
    /// </summary>
    public void RemoveSlots(int[] indexes)
    {
        var kept = indexes[0];

        for (int at = kept, next = 0; at < _slots.Count; at++)
        {
            if (next < indexes.Length && indexes[next] == at)
            {
                next++;
            }
            else
            {
                _slots[kept++] = _slots[at];
            }
        }

        _slots.RemoveRange(kept, _slots.Count - kept);
    }

    /// <summary>Puts <paramref name="slot"/> at <paramref name="index"/>, as a page edit inserts its page.</summary>
    public void InsertSlot(int index, Slot slot) => _slots.Insert(index, slot);

    /// <summary>Puts <paramref name="slots"/> at <paramref name="index"/>, in their order, as an insertion of pages puts them (#1038).</summary>
    public void InsertSlots(int index, Slot[] slots) => _slots.InsertRange(index, slots);

    /// <summary>Records a page with nothing on it, counted at <paramref name="index"/>.</summary>
    public void Blank(long index)
    {
        if (Takes(index))
        {
            Regular = false;
            _slots.Add(Slot.Blank);
        }
    }

    /// <summary>Notes where the pages below node <paramref name="number"/>, counted from <paramref name="first"/>, start.</summary>
    public void NodeLeft(int number, long first, bool array)
    {
        if (number > 0 && first < _slots.Count)
        {
            (array ? _firstArraySlot : _firstSlot).TryAdd(number, (int)first);
        }
    }

    /// <summary>
    /// Lists again, at <paramref name="index"/>, the <paramref name="pages"/> pages that lie below object
    /// <paramref name="number"/> — a page, a node, or with <paramref name="array"/> an array of kids — the tree listed before.
    /// </summary>
    public void Repeat(long index, int number, long pages, bool array)
    {
        if (pages <= 0 || Cut)
        {
            return;
        }

        if (index != _slots.Count || !(array ? _firstArraySlot : _firstSlot).TryGetValue(number, out var first))
        {
            // The pages it lists again were not listed where the walk counted them: what follows would be listed at the
            // wrong place.
            Cut = true;
            Regular = false;
            return;
        }

        if (pages > _repeatRoom - _repeated || pages > _slots.Count - first)
        {
            Cut = true;
            Regular = false;
            return;
        }

        _repeated += pages;
        Regular = false;

        for (var slot = 0; slot < pages; slot++)
        {
            _slots.Add(_slots[first + slot]);
        }
    }

    /// <summary>Determines whether the slot counted at <paramref name="index"/> is listed: the list has not stopped.</summary>
    private bool Takes(long index)
    {
        if (Cut)
        {
            return false;
        }

        if (index != _slots.Count)
        {
            Regular = false;
            // A count the list did not follow — a node listed again whose pages it could not list —: what follows would be
            // listed at the wrong place.
            Cut = true;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Lets go of what the nodes that node <paramref name="node"/> does not lie at or below gave: entered after it, or left
    /// before it was entered, their pages lie before the page asked for, so that pages made in order ask for none of them
    /// again. What is kept lies above the page made last, each node below the one before, so that those it lies below are
    /// the first.
    /// </summary>
    /// <returns>How many values are kept.</returns>
    private int Below(List<(int Node, PdfObject? Value)> given, int node)
    {
        var kept = given.Count;

        while (kept > 0 && (given[kept - 1].Node > node || _ends[given[kept - 1].Node] < node))
        {
            kept--;
        }

        given.RemoveRange(kept, given.Count - kept);
        return kept;
    }

    private int Hold(PdfDictionary dictionary)
    {
        _held.Add(dictionary);
        return _held.Count - 1;
    }

    /// <summary>One of the four keys ISO 32000-1 marks inheritable (7.7.3.4).</summary>
    internal enum InheritableKey
    {
        /// <summary><c>/MediaBox</c>.</summary>
        MediaBox,

        /// <summary><c>/CropBox</c>.</summary>
        CropBox,

        /// <summary><c>/Rotate</c>.</summary>
        Rotate,

        /// <summary><c>/Resources</c>.</summary>
        Resources,
    }

    /// <summary>One page of the list.</summary>
    /// <param name="Id">The page's object, or a number 0 when it is written in its node's array or stands for nothing.</param>
    /// <param name="Held">The index of the page in the held dictionaries when it is written in its node's array, or -1.</param>
    /// <param name="Node">The index of the node it lies below, or -1.</param>
    internal readonly record struct Slot(PdfObjectId Id, int Held, int Node)
    {
        /// <summary>A page with nothing on it.</summary>
        public static readonly Slot Blank = new(default, -1, -1);

        /// <summary>Gets a value indicating whether the slot stands for a page with nothing on it.</summary>
        public bool IsBlank => Id.Number <= 0 && Held < 0;
    }

    /// <summary>
    /// A node of the tree, the node that lists it (-1 for the root), and the node at or above it that gives each inheritable
    /// key, by index, -1 where none does.
    /// </summary>
    internal readonly record struct Node(PdfObjectId Id, int Parent, int Held, int MediaBox, int CropBox, int Rotate, int Resources)
    {
        /// <summary>No node: what the root lies below.</summary>
        public static readonly Node None = new(default, -1, -1, -1, -1, -1, -1);
    }
}
