using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The edits recorded on a document (ADR 59): each object number changed, added or removed, with its value, and the
/// trailer's new <c>/Info</c>. The writer reads it — a full rewrite through <see cref="PdfDocument.GetObject(PdfObjectId)"/>,
/// which serves it, an incremental update through <see cref="Changes"/>, which it writes exactly.
/// </summary>
/// <remarks>
/// It holds what the caller gave and nothing else, so that its memory follows the edits, not the document: a dictionary
/// keyed by object number, one entry per number edited, however many times. A number <see cref="PdfDocument.AddObject"/>
/// gave and <see cref="PdfDocument.RemoveObject"/> then removed stays recorded as removed, and is never given again
/// (<see cref="HighestNumber"/>). The pages a repair attaches again are held apart, as <see cref="PageReattachment"/> says
/// (<see cref="Reattachment"/>), and so are the objects a repair writes again as the file holds them, by number alone
/// (<see cref="Restated"/>), and those a repair's full rewrite writes without the references to nothing of their array of
/// content streams (<see cref="ContentsLeftOut"/>), and what is added to pages, whose objects no edit records for it
/// (<see cref="PageEdits"/>).
/// </remarks>
internal sealed class PdfChangeSet
{
    private static readonly Dictionary<int, PageEdit> s_noPageEdits = new(SeededComparer.Instance);

    private readonly Dictionary<int, PdfChange> _changes = new(SeededComparer.Instance);

    /// <summary>What the edits reported beyond what was asked of them, in the order they were made.</summary>
    private List<(PdfOperationEntry Entry, PageEdit.Carried? With)> _reported = [];

    /// <summary>What of it is said once, however many edits report it; null until an edit does.</summary>
    private HashSet<PdfOperationEntry>? _saidOnce;

    /// <summary>The documents whose stream data the edits hold, each once.</summary>
    private List<PdfDocument> _sources = [];

    /// <summary>What came with the pages of other documents and the images brought for marks, in the order they were.</summary>
    private List<PageEdit.Carried> _carried = [];

    /// <summary>What the catalog listed as its layers before those of the pages brought were listed there, null for none, and what it listed once they were; null where none was.</summary>
    private (PdfObject? Before, PdfObject Listed)? _layers;

    /// <summary>The version the objects the edits copied in need, and what needs it: the pages inserted from a document of a later version (#1038); null for none.</summary>
    private (int Version, string Cause)? _required;

    /// <summary>The numbers of the objects insertions of pages added (#1038), which a later one may leave unreached; null for none.</summary>
    private HashSet<int>? _copied;

    /// <summary>Those of <see cref="_copied"/> that an edit of the outline added, an item each.</summary>
    private HashSet<int>? _items;

    /// <summary>
    /// The forms that pages of other documents were brought as (<see cref="PageOverlay"/>), which the marks of pages draw and no object
    /// names until they are saved: never forgotten; null for none.
    /// </summary>
    private HashSet<int>? _forms;

    /// <summary>Gets what the pages brought from other documents have in common; null for none, or once an edit changed an object of theirs.</summary>
    public PageOverlay.Shared? Overlays { get; private set; }

    /// <summary>What an annotation of a list weighs, where a page is given a copy of its own.</summary>
    private const int AnnotationCost = 16;

    /// <summary>Gets what the lists of annotations that edits gave pages copies of weigh, those they named being objects that pages may share.</summary>
    public long CopiedLists { get; private set; }

    /// <summary>Gives what a copy of <paramref name="list"/>, a list of annotations, weighs.</summary>
    public static long WeightOfList(PdfArray? list) => (list?.Count ?? 0) * (long)AnnotationCost;

    /// <summary>Notes that a page is given a copy of <paramref name="list"/>, a list of annotations in an object of its own.</summary>
    internal void CopyList(PdfArray list) => CopiedLists += WeightOfList(list);

    /// <summary>Notes that a page names <paramref name="list"/> again, which it had a copy of.</summary>
    internal void GiveBackList(PdfArray list) => CopiedLists = Math.Max(0, CopiedLists - WeightOfList(list));

    /// <summary>The lists that order layers which adding a layer wrote, by number: no edit but another of those has changed them; null for none.</summary>
    private HashSet<int>? _orders;

    /// <summary>Notes that adding a layer wrote object <paramref name="number"/>, a list that orders layers, which the next may change where it is.</summary>
    internal void WroteOrder(int number) => _ = (_orders ??= new(SeededComparer.Instance)).Add(number);

    /// <summary>Whether adding a layer wrote object <paramref name="number"/>.</summary>
    internal bool HasWrittenOrder(int number) => _orders?.Contains(number) == true;

    /// <summary>What the marks that are annotations changed of the document's structure; null for nothing.</summary>
    private MarkedStructure? _markedStructure;

    /// <summary>The pages such marks gave the order of the structure to, by number, each with the order it had, null for none; null for no page.</summary>
    private Dictionary<int, PdfObject?>? _orderedByMarks;

    /// <summary>Makes <paramref name="edit"/>, which gives <paramref name="mark"/>, an annotation, its place in the document's structure.</summary>
    internal void PutInStructure(PdfObjectId mark, Action edit) => (_markedStructure ??= new MarkedStructure()).Put(mark, edit);

    /// <summary>Has object <paramref name="root"/>, the root of the structure a mark was just put in, null where it is no object, followed with what the mark changed.</summary>
    /// <remarks>It is not written where it gives no next key: what replaces all it leads to, as an insertion does, is known by it alone.</remarks>
    internal void FollowStructure(int? root) => _markedStructure!.Under(root, root is { } number ? ChangeOf(number) : null);

    /// <summary>
    /// Takes <paramref name="marks"/>, annotations, out of the document's structure: by <paramref name="edit"/>, unless no other was put there since the document was opened
    /// and nothing else changed what they did, which is then put back.
    /// </summary>
    internal void TakeOutOfStructure(HashSet<PdfObjectId> marks, int? root, Action edit)
    {
        if (_markedStructure is not { } structure)
        {
            edit();
            return;
        }

        if (!structure.IsAllOf(marks, root))
        {
            structure.Take(marks, edit);
            return;
        }

        foreach (var (number, before) in structure.Release())
        {
            if (before is { } change)
            {
                _changes[number] = change;
            }
            else
            {
                _ = _changes.Remove(number);
            }
        }
    }

    /// <summary>Notes that a mark gave the page whose object <paramref name="page"/> numbers the order of the structure, in place of <paramref name="before"/>, null for none.</summary>
    internal void OrderByMark(int page, PdfObject? before) => (_orderedByMarks ??= new(SeededComparer.Instance))[page] = before;

    /// <summary>Whether a mark gave the page whose object <paramref name="page"/> numbers the order of the structure, which is to be taken back, and the one it had, null for none: that is said once.</summary>
    internal bool TakeOrderByMark(int page, out PdfObject? before)
    {
        before = null;
        return _orderedByMarks?.Remove(page, out before) == true;
    }

    /// <summary>Takes back what was reported of <paramref name="annotation"/>, which is gone.</summary>
    internal void Unreport(PdfObjectId annotation) => _ = _reported.RemoveAll(said => said.Entry.ObjectId == annotation);

    /// <summary>Notes that object <paramref name="number"/> is about to be recorded otherwise, or not at all.</summary>
    private void NoteStructure(int number) => _markedStructure?.Note(number, ChangeOf(number));

    private PdfChange? ChangeOf(int number) => _changes.TryGetValue(number, out var change) ? change : null;

    /// <summary>Whether marks put since the document was opened are all that <see cref="PageChanges"/> says of annotations.</summary>
    private bool _annotatedByMarks;

    /// <summary>The numbers an edit gave a value and a later one took it from (<see cref="Emptied"/>); null for none.</summary>
    private HashSet<int>? _emptied;

    /// <summary>The numbers of the outline's items recorded with the action their object held (<see cref="KeepAction"/>); null for none.</summary>
    private HashSet<int>? _keptActions;

    /// <summary>
    /// Gets the lowest number <see cref="Copied"/> was given; 0 for none. Numbers are given upwards and never twice, so that one
    /// above it that the change set lacks and the file does not name was forgotten.
    /// </summary>
    public int FirstCopied { get; private set; }

    /// <summary>The appearances of annotations the save draws, by the number of the object each is; null for none.</summary>
    private Dictionary<int, PendingAppearance>? _appearances;

    /// <summary>What the save adds to each page, by the number of its object; null for none.</summary>
    private Dictionary<int, PageEdit>? _pageEdits;

    /// <summary>
    /// Gets what the save adds to pages, by the number of each page's object: marks, and where its content goes, written as the writer comes to the page, which
    /// holds nothing of it until then. The number of a page no longer listed may still be there: the caller took it out by its objects, or removed it while the mark was put.
    /// </summary>
    public IReadOnlyDictionary<int, PageEdit> PageEdits => _pageEdits ?? s_noPageEdits;

    /// <summary>Gets a value indicating whether an appearance is to be drawn by the save.</summary>
    public bool HasAppearances => _appearances is not null;

    /// <summary>Gives the appearance the save draws in place of object <paramref name="number"/>, if any.</summary>
    public bool TryGetAppearance(int number, [NotNullWhen(true)] out PendingAppearance? appearance)
    {
        appearance = _appearances?.GetValueOrDefault(number);
        return appearance is not null;
    }

    /// <summary>Has the save draw <paramref name="appearance"/> in place of object <paramref name="number"/>, recorded already, until another edit records it.</summary>
    internal void Draw(int number, PendingAppearance appearance) =>
        (_appearances ??= new Dictionary<int, PendingAppearance>(SeededComparer.Instance))[number] = appearance;

    /// <summary>Gets the number of object numbers changed, added or removed, but for the pages <see cref="Reattachment"/> holds.</summary>
    public int Count => _changes.Count;

    /// <summary>Gets a value indicating whether nothing is recorded: no object, no page attached again or added to, and no <c>/Info</c>.</summary>
    public bool IsEmpty => _changes.Count == 0 && Reattachment is null && Restated.Length == 0 && ContentsLeftOut is null && !InfoChanged && _pageEdits is null;

    /// <summary>
    /// Gets the highest object number the change set has recorded; 0 when
    /// none. A save's <c>/Size</c> counts from the higher of it and the highest number the file's sections define.
    /// </summary>
    public int HighestNumber { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a page was moved, removed or added through the document's pages: a full rewrite then
    /// writes a fresh balanced tree in place of the one the edits changed in place.
    /// </summary>
    public bool PagesMoved { get; private set; }

    /// <summary>Gets what the edits made of the document's pages: what a save says of a signed document.</summary>
    public PageChanges PageChanges { get; private set; }

    /// <summary>Gets a value indicating whether the trailer's <c>/Info</c> was set or removed (<see cref="PdfDocument.SetInfo"/>, <see cref="PdfDocument.RemoveInfo"/>).</summary>
    public bool InfoChanged { get; private set; }

    /// <summary>
    /// Gets the trailer's new <c>/Info</c>, when <see cref="InfoChanged"/>: a reference to the information dictionary, or
    /// null when it was removed.
    /// </summary>
    public PdfReference? Info { get; private set; }

    /// <summary>
    /// Gets the pages a repair attached again at the page tree root's end, which the save writes from the file as it comes to
    /// each; null for none. A number <see cref="TryGet"/> holds is written as recorded there, whatever it says.
    /// </summary>
    public PageReattachment? Reattachment { get; private set; }

    /// <summary>
    /// Gets the numbers of the objects a repair writes again as the file holds them, each under generation 0, ordered by
    /// number: the members it read of an object stream it could read only in part (#856), which a save reads from the file as
    /// it comes to each, holding no copy of any. None is a number <see cref="TryGet"/> or <see cref="Reattachment"/> holds: the
    /// repair restates only what the change set holds nothing of.
    /// </summary>
    public int[] Restated { get; private set; } = [];

    /// <summary>
    /// Gets the objects a repair's full rewrite writes from the file without the references to nothing of their array of content
    /// streams, as it comes to each (#859); null for none. Only a full rewrite reads it: a conservative repair records an edit
    /// of each object it writes again. A number <see cref="TryGet"/> holds is written as recorded there.
    /// </summary>
    public IContentsLeftOut? ContentsLeftOut { get; private set; }

    /// <summary>
    /// Gets the change recorded for <paramref name="number"/>, if any: not a page <see cref="Reattachment"/> alone writes again,
    /// which <see cref="Holds"/> counts.
    /// </summary>
    public bool TryGet(int number, out PdfChange change) => _changes.TryGetValue(number, out change);

    /// <summary>Tells whether an edit gave object <paramref name="number"/> a value that a later one took from it.</summary>
    public bool Emptied(int number) => _emptied?.Contains(number) == true;

    /// <summary>Notes that an edit gave object <paramref name="number"/> a value that a later one takes from it.</summary>
    internal void Empty(int number) => _ = (_emptied ??= new HashSet<int>(SeededComparer.Instance)).Add(number);

    /// <summary>Tells whether the change recorded for <paramref name="number"/>, an outline item, keeps the action its object held.</summary>
    public bool KeepsAction(int number) => _keptActions?.Contains(number) == true;

    /// <summary>Notes that the change recorded for <paramref name="number"/>, an outline item, keeps the action its object held.</summary>
    internal void KeepAction(int number) => _ = (_keptActions ??= new HashSet<int>(SeededComparer.Instance)).Add(number);

    /// <summary>Gets every change, in no order: what a walk of the values reads, where the order is not written.</summary>
    public Dictionary<int, PdfChange>.ValueCollection Recorded => _changes.Values;

    /// <summary>Whether the save writes object <paramref name="number"/> from the change set: a change recorded, or a page attached again.</summary>
    public bool Holds(int number) =>
        _changes.ContainsKey(number) || Reattachment?.Rewrites(number) == true || Array.BinarySearch(Restated, number) >= 0;

    /// <summary>
    /// Gives every change, ordered by object number, for the writer: a new array, as long as <see cref="Count"/>, so that what
    /// it writes does not depend on the order the caller made the changes in (invariant 6).
    /// </summary>
    public PdfChange[] Changes()
    {
        var changes = new PdfChange[_changes.Count];
        _changes.Values.CopyTo(changes, 0);
        Array.Sort(changes, static (left, right) => left.Id.Number.CompareTo(right.Id.Number));
        return changes;
    }

    /// <summary>Gives a change set that holds what this one holds, which neither shares an edit made after with the other.</summary>
    internal PdfChangeSet Clone()
    {
        var copy = new PdfChangeSet { HighestNumber = HighestNumber, FirstCopied = FirstCopied, PagesMoved = PagesMoved, PageChanges = PageChanges, InfoChanged = InfoChanged, Info = Info, Reattachment = Reattachment, Restated = Restated, ContentsLeftOut = ContentsLeftOut, _reported = [.. _reported], _saidOnce = _saidOnce is null ? null : new(_saidOnce, SeededComparer.Instance), _sources = [.. _sources], _copied = _copied is null ? null : new(_copied, SeededComparer.Instance), _items = _items is null ? null : new(_items, SeededComparer.Instance), _emptied = _emptied is null ? null : new(_emptied, SeededComparer.Instance), _keptActions = _keptActions is null ? null : new(_keptActions, SeededComparer.Instance), _required = _required, _annotatedByMarks = _annotatedByMarks, CopiedLists = CopiedLists, _orders = _orders is null ? null : new(_orders, SeededComparer.Instance), _markedStructure = _markedStructure?.Clone(), _orderedByMarks = _orderedByMarks is null ? null : new(_orderedByMarks, SeededComparer.Instance), _carried = [.. _carried], _layers = _layers, _pageEdits = _pageEdits is null ? null : new(_pageEdits, SeededComparer.Instance), _forms = _forms is null ? null : new(_forms, SeededComparer.Instance), _appearances = _appearances is null ? null : new(_appearances, SeededComparer.Instance) };

        foreach (var (number, change) in _changes)
        {
            copy._changes.Add(number, change);
        }

        return copy;
    }

    /// <summary>Gives what the edits reported, as a report.</summary>
    internal PdfOperationReport Report() => _reported.Count == 0 ? PdfOperationReport.Empty : new PdfOperationReport([.. _reported.Select(static said => said.Entry)]);

    /// <summary>Records what an edit reported beyond what was asked of it.</summary>
    internal void Report(PdfOperationEntry entry) => _reported.Add((entry, null));

    /// <summary>
    /// Records what an edit reported, unless one before reported the same: pages changed one by one report what is left on every page each time.
    /// </summary>
    internal void ReportOnce(PdfOperationEntry entry)
    {
        if ((_saidOnce ??= new(SeededComparer.Instance)).Add(entry))
        {
            Report(entry);
        }
    }

    /// <summary>Records what came with a page of another document, or an image, brought for a mark, once however many bring it, until the last mark that has it is taken back or its page removed (<see cref="LetGoCarried"/>).</summary>
    internal void Carry(PageEdit.Carried carried)
    {
        if (_carried.Contains(carried))
        {
            return;
        }

        _carried.Add(carried);
        _reported.AddRange(carried.Entries.Select(entry => (entry, (PageEdit.Carried?)carried)));
    }

    /// <summary>
    /// Gives the documents whose stream data the edits hold, read when the document is saved: the sources of the pages
    /// inserted into it (#1038), those their own edits read from, and those of the pages its marks draw, which must stay open while the document is used.
    /// </summary>
    internal PdfDocument[] Sources() =>
        [.. new HashSet<PdfDocument>(_sources.Concat(_carried.SelectMany(static carried => carried.Sources)), ReferenceEqualityComparer.Instance)];

    /// <summary>Gives the version what the edits hold needs, and what needs it, which the save raises the version it writes to; null for none.</summary>
    internal (int Version, string Cause)? Required()
    {
        var most = _required;

        foreach (var carried in _carried)
        {
            Raise(carried.Need);
        }

        if (PlacedMarks().Any(static placed => placed.Mark.Opacity != PdfOpacity.Opaque))
        {
            Raise((14, "a mark that lets what is behind it show,"));
        }

        return most;

        void Raise((int Version, string Cause)? need)
        {
            if (need is { } asked && asked.Version > (most?.Version ?? 0))
            {
                most = asked;
            }
        }
    }

    /// <summary>Gets the layers of the pages brought for marks.</summary>
    internal IEnumerable<PdfObjectId> Layers => _carried.SelectMany(static carried => carried.Layers);

    /// <summary>Takes out of <paramref name="layers"/> those a mark put on a page is written in.</summary>
    internal void LeaveMarked(HashSet<PdfObjectId> layers)
    {
        foreach (var placed in PlacedMarks())
        {
            if (layers.Count == 0)
            {
                return;
            }

            layers.ExceptWith(placed.Forms.Groups);
        }
    }

    /// <summary>Records that the layers of a page brought were listed, the catalog's <c>/OCProperties</c> going from <paramref name="before"/> to <paramref name="listed"/>.</summary>
    internal void ListLayers(PdfObject? before, PdfObject? listed)
    {
        if (listed is not null)
        {
            _layers = (_layers is { } known && ReferenceEquals(known.Listed, before) ? known.Before : before, listed);
        }
    }

    /// <summary>
    /// Gives what the catalog listed as its layers before those of any page brought, where no mark has one left and <paramref name="listed"/>,
    /// what it lists, is what listing them left.
    /// </summary>
    internal bool TryGetLayersBefore(PdfObject listed, out PdfObject? before)
    {
        before = _layers?.Before;
        return ReferenceEquals(_layers?.Listed, listed) && !Layers.Any();
    }

    /// <summary>Lets go of what came with the pages and the images no mark of the pages <paramref name="listed"/> holds draws any longer, and gives the layers that leaves to no mark.</summary>
    internal HashSet<PdfObjectId> LetGoCarried(HashSet<int> listed)
    {
        var kept = new HashSet<PageEdit.Carried>();

        foreach (var placed in PlacedMarks(listed))
        {
            kept.UnionWith(placed.Forms.Carried);
        }

        var dropped = _carried.FindAll(carried => !kept.Contains(carried));

        if (dropped.Count == 0)
        {
            return [];
        }

        _ = _carried.RemoveAll(carried => !kept.Contains(carried));

        if (dropped.Exists(static carried => carried.Sources.Length > 0))
        {
            // Brought again, a page would be known already, and what comes with it not recorded.
            ReleaseOverlays();
        }

        var gone = new HashSet<PageEdit.Carried>(dropped);
        _ = _reported.RemoveAll(said => said.With is { } with && gone.Contains(with));
        var layers = new HashSet<PdfObjectId>(dropped.SelectMany(static carried => carried.Layers));
        layers.ExceptWith(Layers);
        return layers;
    }

    /// <summary>Gets the marks the appearances of annotations are: a save writes those of a page removed since as well, and what they draw with them.</summary>
    internal IEnumerable<PageEdit.PlacedMark> MarksOfAnnotations => _appearances?.Values.Select(static PageEdit.PlacedMark? (appearance) => appearance switch
    {
        PendingAppearance.OfMark mark => mark.Placed,
        PendingAppearance.OfPageMark mark => mark.Placed,
        PendingAppearance.Drawing => null,
    }).OfType<PageEdit.PlacedMark>() ?? [];

    /// <summary>
    /// Gives the marks put on the pages <paramref name="listed"/> holds, or on every one, those of pages marked alike once, then those annotations are.
    /// </summary>
    private IEnumerable<PageEdit.PlacedMark> PlacedMarks(HashSet<int>? listed = null)
    {
        PageEdit? last = null;

        foreach (var (page, edit) in PageEdits)
        {
            if (ReferenceEquals(edit, last) || listed?.Contains(page) == false)
            {
                continue;
            }

            last = edit;

            foreach (var placed in edit.InOrder().OfType<PageEdit.PlacedMark>())
            {
                yield return placed;
            }
        }

        foreach (var placed in MarksOfAnnotations)
        {
            yield return placed;
        }
    }

    /// <summary>Records that the edits hold stream data of <paramref name="source"/>.</summary>
    internal void ReadFrom(PdfDocument source)
    {
        if (!_sources.Contains(source))
        {
            _sources.Add(source);
        }
    }

    /// <summary>Records that what the edits copied in needs <paramref name="version"/>, for <paramref name="cause"/> (<see cref="Required"/>).</summary>
    internal void Require(int version, string cause)
    {
        if (_required is not { } required || version > required.Version)
        {
            _required = (version, cause);
        }
    }

    /// <summary>Records that an insertion of pages added object <paramref name="number"/> (<see cref="ForgetUnreached"/>).</summary>
    internal void Copied(int number)
    {
        _ = (_copied ??= new HashSet<int>(SeededComparer.Instance)).Add(number);
        FirstCopied = FirstCopied == 0 ? number : Math.Min(FirstCopied, number);
    }

    /// <summary>Lets go of what the pages brought share (<see cref="Overlays"/>): the next is brought with copies of its own.</summary>
    internal void ReleaseOverlays() => Overlays = null;

    /// <summary>Records form <paramref name="form"/>, brought from a page of another document, and what the next page brought shares with it.</summary>
    internal void Overlay(int? form, PageOverlay.Shared shared)
    {
        if (form is { } number)
        {
            _ = (_forms ??= new HashSet<int>(SeededComparer.Instance)).Add(number);
        }

        Overlays = shared;
    }

    /// <summary>Records that an edit of the outline added object <paramref name="number"/>, recorded as copied already.</summary>
    internal void AddedItem(int number) => _ = (_items ??= new HashSet<int>(SeededComparer.Instance)).Add(number);

    /// <summary>
    /// Forgets the objects insertions of pages added that nothing the change set holds reaches any longer: each insertion
    /// writes the document's outline and its name and number trees anew, under numbers of its own, and what an earlier one
    /// wrote, held and saved for every later one, would make the edits grow as the square of the insertions (#1038).
    /// </summary>
    /// <remarks>
    /// The values recorded for any other number, and the trailer's new <c>/Info</c>, are walked, and every object added by an
    /// insertion that they reach, through each other or not; a file's object names no number above the file's, and none of
    /// them. Each object and each direct container is walked once: a value of the caller's that holds itself, or one held
    /// many times, ends the walk in what the change set holds.
    /// </remarks>
    /// <param name="itemsOnly">
    /// Whether to forget what edits of the outline added alone: an outline read before the edit holds actions an insertion
    /// added, and may be put back.
    /// </param>
    internal void ForgetUnreached(bool itemsOnly = false) => Forget(itemsOnly ? _items ?? new HashSet<int>(SeededComparer.Instance) : null);

    /// <summary>Forgets the objects added that nothing reaches (<see cref="ForgetUnreached"/>), those of <paramref name="among"/> alone where it is given.</summary>
    private void Forget(HashSet<int>? among)
    {
        if (_copied is not { } copied)
        {
            return;
        }

        var reached = Reached(_forms);

        // Each number an insertion gave that nothing reached is forgotten, and no other.
        _ = copied.RemoveWhere(number =>
        {
            var isForgotten = !reached.Contains(number) && among?.Contains(number) != false && _changes.ContainsKey(number);

            if (isForgotten)
            {
                Forget(number);
            }

            return isForgotten;
        });
        _ = _items?.RemoveWhere(number => !copied.Contains(number));
    }

    /// <summary>Gives the numbers of the objects the change set holds that were not added, of <paramref name="drawn"/>, the forms marks draw, and of what either lead to.</summary>
    private HashSet<int> Reached(HashSet<int>? drawn)
    {
        var reached = new HashSet<int>(SeededComparer.Instance);
        var pending = new Stack<PdfObject>();

        foreach (var (number, change) in _changes)
        {
            if (change.Value is { } value && (_copied?.Contains(number) != true || drawn?.Contains(number) == true))
            {
                pending.Push(value);
                _ = reached.Add(number);
            }
        }

        if (InfoChanged && Info is { } info)
        {
            pending.Push(info);
        }

        // Annotations drawn into pages, which name them once saved.
        foreach (var placed in PageEdits.Values.SelectMany(static edit => edit.Drawn))
        {
            pending.Push(placed.Form);

            if (placed.Layer is { } layer)
            {
                pending.Push(layer);
            }
        }

        Reach(pending, reached);
        return reached;
    }

    /// <summary>Adds to <paramref name="reached"/> the objects added that the values of <paramref name="pending"/> lead to.</summary>
    private void Reach(Stack<PdfObject> pending, HashSet<int> reached)
    {
        var walked = new HashSet<PdfObject>(ReferenceEqualityComparer.Instance);

        while (pending.TryPop(out var item))
        {
            switch (item)
            {
                case PdfReference reference:
                    var target = reference.Id.Number;

                    if (_copied?.Contains(target) == true && reached.Add(target) && _changes.TryGetValue(target, out var held) && held.Value is { } value)
                    {
                        pending.Push(value);
                    }

                    break;
                case PdfStream stream when walked.Add(stream):
                    pending.Push(stream.Dictionary);
                    break;
                case PdfDictionary dictionary when walked.Add(dictionary):
                    foreach (var (_, entry) in dictionary)
                    {
                        pending.Push(entry);
                    }

                    break;
                case PdfArray array when walked.Add(array):
                    for (var i = 0; i < array.Count; i++)
                    {
                        pending.Push(array[i]);
                    }

                    break;
            }
        }
    }

    /// <summary>Records <paramref name="change"/> in place of what its number held.</summary>
    internal void Record(PdfChange change)
    {
        if (change.Value is null or PdfNull && _changes.TryGetValue(change.Id.Number, out var before) && before.Value is not (null or PdfNull))
        {
            Empty(change.Id.Number);
        }

        if (Overlays is not null && _changes.ContainsKey(change.Id.Number) && _copied?.Contains(change.Id.Number) == true)
        {
            // It may be one a page was brought with, and is no longer what the page's document holds.
            ReleaseOverlays();
        }

        _ = _keptActions?.Remove(change.Id.Number);

        if (_appearances?.Remove(change.Id.Number) == true && _appearances.Count == 0)
        {
            _appearances = null;
        }

        NoteStructure(change.Id.Number);
        _changes[change.Id.Number] = change;
        HighestNumber = Math.Max(HighestNumber, change.Id.Number);
    }

    /// <summary>Forgets the change recorded for object <paramref name="number"/>, whose value is what the file holds again.</summary>
    internal void Forget(int number)
    {
        NoteStructure(number);
        _ = _changes.Remove(number);
    }

    /// <summary>Records the pages <paramref name="reattachment"/> attaches again, in place of any recorded before.</summary>
    internal void Reattach(PageReattachment reattachment)
    {
        Reattachment = reattachment;
        HighestNumber = Math.Max(HighestNumber, reattachment.HighestNumber);
    }

    /// <summary>
    /// Records the objects of <paramref name="numbers"/>, ordered and distinct, none held otherwise, as written again as the file
    /// holds them.
    /// </summary>
    internal void Restate(int[] numbers)
    {
        Restated = numbers;
        HighestNumber = Math.Max(HighestNumber, numbers.Length == 0 ? 0 : numbers[^1]);
    }

    /// <summary>Puts a mark on the pages whose objects <paramref name="pages"/> numbers, each once, after those put on them before.</summary>
    internal void Mark(ReadOnlySpan<int> pages, Func<PageEdit.PlacedMarks, PageEdit.PlacedMarks> put)
    {
        _pageEdits ??= new Dictionary<int, PageEdit>(SeededComparer.Instance);
        PageEdit? before = null;
        PageEdit? after = null;

        foreach (var page in pages)
        {
            // Pages that had the same marks have the same after: one record for them, most often one for the call.
            var held = _pageEdits.GetValueOrDefault(page);

            if (after is null || !ReferenceEquals(held, before))
            {
                var edit = held ?? PageEdit.None;
                (before, after) = (held, edit with { Marks = put(edit.Marks) });

                if (after.Marks is PageEdit.PlacedMark placed && placed.Annotations != MarkAnnotations.None)
                {
                    var isByMarks = _annotatedByMarks || !PageChanges.HasFlag(PageChanges.Annotations);
                    Note(PageChanges.Annotations);
                    _annotatedByMarks = isByMarks;
                }
                else
                {
                    Note(PageChanges.Marks);
                }
            }

            _pageEdits[page] = after;
        }
    }

    /// <summary>Removes the mark known as <paramref name="id"/> from the page whose object <paramref name="page"/> numbers.</summary>
    /// <param name="page">The number of the page's object.</param>
    /// <param name="id">The identifier.</param>
    /// <param name="isInFile">Whether the page has the mark in the file, beside the one put on it since or without.</param>
    internal void Unmark(int page, PdfMarkId id, bool isInFile)
    {
        _pageEdits ??= new Dictionary<int, PageEdit>(SeededComparer.Instance);

        if (_pageEdits.GetValueOrDefault(page, PageEdit.None).Without(id, isInFile) is { } edit)
        {
            Note(isInFile ? PageChanges.Marks : PageChanges.None);
            _pageEdits[page] = edit;
        }
        else if (_pageEdits.Remove(page) && _pageEdits.Count == 0)
        {
            _pageEdits = null;
        }
    }

    /// <summary>Has the save add <paramref name="edit"/> to the page whose object <paramref name="page"/> numbers, which another edit is put in the place of; nothing for null.</summary>
    internal void Replace(int page, PageEdit? edit)
    {
        if (edit is not null)
        {
            _pageEdits![page] = edit;
        }
        else if (_pageEdits!.Remove(page) && _pageEdits.Count == 0)
        {
            _pageEdits = null;
        }
    }

    /// <summary>Forgets what was put on the pages whose objects are <paramref name="removed"/>, and says whether a mark among it brought anything.</summary>
    internal bool ForgetEdits(ReadOnlySpan<PdfObjectId> removed)
    {
        var hasBrought = false;

        foreach (var page in removed)
        {
            if (_pageEdits?.Remove(page.Number, out var edit) == true)
            {
                hasBrought |= edit.InOrder().OfType<PageEdit.PlacedMark>().Any(static placed => placed.Forms.Carried.Length > 0);
            }
        }

        if (_pageEdits is { Count: 0 })
        {
            _pageEdits = null;
        }

        SettleMarks();
        return hasBrought;
    }

    /// <summary>Has the marks put on pages say no more that they are in the layers <paramref name="decided"/> holds; pages marked alike share one record still.</summary>
    internal void Ungroup(Dictionary<PdfObjectId, bool> decided)
    {
        var forms = new Dictionary<PageEdit.BroughtForms, PageEdit.BroughtForms>();
        PageEdit? last = null;
        PageEdit? left = null;

        foreach (var (page, edit) in PageEdits.ToArray())
        {
            if (left is null || !ReferenceEquals(edit, last))
            {
                last = edit;
                left = edit.InOrder().OfType<PageEdit.PlacedMark>().Any(placed => Array.Exists(placed.Forms.Groups, decided.ContainsKey))
                    ? edit.WithForms(Without)
                    : edit;
            }

            _pageEdits![page] = left;
        }

        // What one call brought stays one, by which a save knows it.
        PageEdit.BroughtForms Without(PageEdit.BroughtForms brought)
        {
            if (!Array.Exists(brought.Groups, decided.ContainsKey))
            {
                return brought;
            }

            if (!forms.TryGetValue(brought, out var fewer))
            {
                forms[brought] = fewer = new PageEdit.BroughtForms(brought.Forms, brought.Carried, Array.FindAll(brought.Groups, layer => !decided.ContainsKey(layer)));
            }

            return fewer;
        }
    }

    /// <summary>Says no more that marks changed where those taken back were never saved, and nothing else was done to any.</summary>
    internal void SettleMarks()
    {
        if (PageEdits.Values.All(static edit => !edit.ChangesContent))
        {
            PageChanges &= ~PageChanges.Marks;
        }

        if (_annotatedByMarks && !PlacedMarks().Any(static placed => placed.Annotations != MarkAnnotations.None))
        {
            PageChanges &= ~PageChanges.Annotations;
            _annotatedByMarks = false;
        }
    }

    /// <summary>Whether <paramref name="form"/> is still held, as it was brought.</summary>
    internal bool HoldsForm(PageForm form) => form.Target is not { } target || _forms?.Contains(target.Reference.Id.Number) == true;

    /// <summary>Forgets the pages and the images brought for marks taken back before a save, or whose pages were removed, which nothing draws any longer, and <paramref name="layers"/>, which came with them.</summary>
    /// <param name="layers">The layers no mark has any longer.</param>
    /// <param name="unlisted">What the catalog listed them in, before they were taken out; null where there are none.</param>
    internal void ForgetForms(HashSet<PdfObjectId> layers, PdfObject? unlisted)
    {
        var drawn = DrawnForms();
        var dropped = _forms?.Where(form => !drawn.Contains(form)).ToList() ?? [];

        if (dropped.Count == 0 && layers.Count == 0)
        {
            return;
        }

        // What the next page brought would share may be forgotten with them. Nothing else that no object reaches is: an outline read before
        // may hold it, and be put back.
        ReleaseOverlays();
        var among = new HashSet<int>([.. dropped, .. layers.Select(static layer => layer.Number)], SeededComparer.Instance);
        Reach(new Stack<PdfObject>(among.Select(number => _changes.GetValueOrDefault(number).Value).Append(unlisted).OfType<PdfObject>()), among);
        _forms?.ExceptWith(dropped);
        Forget(among);
    }

    /// <summary>Gives the forms the marks of the pages <paramref name="listed"/> holds draw, or those of every page.</summary>
    private HashSet<int> DrawnForms(HashSet<int>? listed = null)
    {
        var drawn = new HashSet<int>(SeededComparer.Instance);

        foreach (var form in PlacedMarks(listed).SelectMany(static placed => placed.Forms.Forms))
        {
            _ = drawn.Add(form.Target?.Reference.Id.Number ?? 0);
        }

        return drawn;
    }

    /// <summary>
    /// Gives the changes a save writes, ordered by object number: every one, but for the objects copied in that nothing it writes reaches, where pages were
    /// brought for marks. The marks of a page removed since may have drawn them.
    /// </summary>
    /// <param name="listed">The pages the document lists, by the number of each one's object.</param>
    internal PdfChange[] Written(HashSet<int> listed)
    {
        if (_forms is null)
        {
            return Changes();
        }

        var reached = Reached(DrawnForms(listed));
        return Array.FindAll(Changes(), change => _copied?.Contains(change.Id.Number) != true || reached.Contains(change.Id.Number));
    }

    /// <summary>Gets whether pages were brought for marks, whose forms <see cref="Written"/> may leave out.</summary>
    internal bool HasForms => _forms is not null;

    /// <summary>
    /// Records where the content of the page whose object <paramref name="page"/> numbers goes, and what of it was <paramref name="seen"/>
    /// (<see cref="PageEdit.Seen"/>), in place of what was recorded before.
    /// </summary>
    internal void Transform(int page, PageTransform transform, PdfRectangle? seen)
    {
        _pageEdits ??= new Dictionary<int, PageEdit>(SeededComparer.Instance);
        _pageEdits[page] = _pageEdits.GetValueOrDefault(page, PageEdit.None) with { Transform = transform, Seen = seen };
    }

    /// <summary>Notes that a page was moved, removed or added (<see cref="PagesMoved"/>).</summary>
    internal void MovePages()
    {
        PagesMoved = true;
        Note(PageChanges.Pages);
    }

    /// <summary>Notes that an edit made <paramref name="change"/> of the pages.</summary>
    internal void Note(PageChanges change)
    {
        PageChanges |= change;
        _annotatedByMarks &= !change.HasFlag(PageChanges.Annotations);
    }

    /// <summary>Records the objects <paramref name="leftOut"/> holds as written without the references to nothing of their content array.</summary>
    internal void LeaveOutOfContents(IContentsLeftOut leftOut) => ContentsLeftOut = leftOut;

    /// <summary>Records the trailer's new <c>/Info</c>, or its removal for null.</summary>
    internal void SetInfo(PdfReference? info)
    {
        InfoChanged = true;
        Info = info;
    }
}
