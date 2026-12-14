using System.Diagnostics;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Copies the closure of a source document's pages into the number space of a writer (M06, *Deep copy and deduplication*):
/// one remap table per source, the pages' target numbers reserved ahead in the page map, and the objects the copy may share
/// looked up in the output's deduplication index first.
/// </summary>
/// <remarks>
/// <para>
/// <b>What a copy never follows.</b> A reference to a page of the source resolves through the page map: to the page written
/// in its place, or to nothing when the page is not copied, which <see cref="DroppedPageReferences"/> counts and the
/// reference's owner reads as a reference to an object the file lacks. A reference to a node of the page tree or to the
/// catalog resolves to nothing, and <c>/Parent</c> is left out of every object copied — a field's, a popup's —, though not
/// of a dictionary written inside another: the structures it leads into belong to a document's catalog, which later slices
/// carry.
/// </para>
/// <para>
/// <b>How it walks.</b> Each object is read when the first reference to it is written, given a number then, and written when
/// its turn comes, from a queue: the walk is the writer's, depth first within an object and breadth first across objects,
/// never recursion, each object once. A reference to an object the source lacks is written as nothing (T27).
/// </para>
/// <para>
/// <b>Streams travel encoded</b>, through the save's copy (<see cref="StreamCopy"/>): never decoded, never held whole.
/// </para>
/// <para>
/// <b>What is shared.</b> The objects reached from a page's <c>/Resources</c> and from an annotation's <c>/AP</c>, and what
/// they lead to, are mapped in the shared context: an object there that has a structural key (<see cref="StructuralKeys"/>)
/// is written once for the whole output, the first occurrence keeping its number. Page objects, their content streams,
/// annotations, optional content groups and memberships, and anything carrying <c>/StructParent</c> or
/// <c>/StructParents</c> are never shared: a later edit of content must not change two pages at once, a layer is an
/// identity, and a structure key belongs to one part's parent tree.
/// </para>
/// <para>
/// <b>Structure keys.</b> The structure merge (<see cref="StructureMerge"/>) premaps the elements of a part's structure that
/// live to the numbers it reserved for them (<see cref="Premap"/>), and excludes those it pruned (<see cref="Exclude"/>), before
/// the first page: a reference copied to an element resolves to the element written, or to nothing. The keys a copied page,
/// annotation or XObject holds into the parent tree — <c>/StructParents</c>, <c>/StructParent</c> — are given anew through
/// its <see cref="IStructureKeys"/> (<see cref="UseStructureKeys"/>), or left out where it maps none; with none given, they
/// are copied as they are.
/// </para>
/// </remarks>
internal sealed class PdfObjectCopier : IPdfReferenceMap, IDisposable
{
    private static readonly PdfName B = PdfName.Get("B");
    private static readonly PdfName AP = PdfName.Get("AP");
    private static readonly PdfName StructParent = PdfName.Get("StructParent");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
    private static readonly PdfName Ocg = PdfName.Get("OCG");
    private static readonly PdfName Ocmd = PdfName.Get("OCMD");

    private readonly PdfDocument _document;
    private readonly PdfFileReader _reader;
    private readonly PdfFileReader _monitor;
    private readonly PdfWriter _writer;
    private readonly bool _objectStreams;
    private readonly int _cuts;

    /// <summary>The target of each page of the source that is copied.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _pages;

    /// <summary>Every page of the source, copied or not.</summary>
    private readonly HashSet<PdfObjectId> _allPages;

    /// <summary>The page tree's nodes and the catalog, which resolve to nothing.</summary>
    private readonly HashSet<PdfObjectId> _structural;

    /// <summary>The output's deduplication index: the target of each structural key written.</summary>
    private readonly Dictionary<ObjectKey, PdfObjectId> _index;

    /// <summary>The target of each object of the source given a number.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _targets = [];

    /// <summary>The objects found to be missing.</summary>
    private readonly HashSet<PdfObjectId> _nothing = [];

    /// <summary>The null objects written for references to nothing an array holds, one for each object named.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _nulls = [];

    private readonly Queue<Item> _queue = new();
    private readonly Stack<PdfObject> _walk = new();
    private readonly StructuralKeys _keys;

    /// <summary>Whether the references met now are mapped in the shared context.</summary>
    private bool _shared;

    /// <summary>
    /// Builds a copier of <paramref name="document"/>'s objects into <paramref name="writer"/>.
    /// </summary>
    /// <param name="document">The source, its index settled and a walk begun on its reader.</param>
    /// <param name="monitor">The reader whose operation the copy is: its monitor checks and reports.</param>
    /// <param name="writer">The writer.</param>
    /// <param name="objectStreams">Whether the objects but streams go into object streams.</param>
    /// <param name="pages">The target of each page of the source copied.</param>
    /// <param name="allPages">Every page of the source.</param>
    /// <param name="structural">The page tree's nodes and the catalog.</param>
    /// <param name="index">The output's deduplication index, shared by the copiers of every source.</param>
    public PdfObjectCopier(
        PdfDocument document,
        PdfFileReader monitor,
        PdfWriter writer,
        bool objectStreams,
        Dictionary<PdfObjectId, PdfObjectId> pages,
        HashSet<PdfObjectId> allPages,
        HashSet<PdfObjectId> structural,
        Dictionary<ObjectKey, PdfObjectId> index)
    {
        _document = document;
        _reader = document.Reader;
        _monitor = monitor;
        _writer = writer;
        _objectStreams = objectStreams;
        _cuts = _reader.WalkCuts;
        _pages = pages;
        _allPages = allPages;
        _structural = structural;
        _index = index;
        _keys = new StructuralKeys(this);
    }

    /// <summary>The pages of the source not copied that a value copied referred to.</summary>
    private readonly HashSet<PdfObjectId> _droppedPages = [];

    /// <summary>The entries a dictionary copied is written with in place of its own.</summary>
    private readonly KeyValuePair<PdfName, PdfObject?>[] _replaced = new KeyValuePair<PdfName, PdfObject?>[3];

    /// <summary>What gives the keys into the output's parent tree; null to copy them as they are.</summary>
    private IStructureKeys? _structureKeys;

    /// <summary>
    /// Gives each key into the source's parent tree that an object copied carries — a page's <c>/StructParents</c>, an
    /// annotation's or an XObject's <c>/StructParent</c> or <c>/StructParents</c> — the key the output's parent tree holds
    /// in its place (M06, slice 9).
    /// </summary>
    internal interface IStructureKeys
    {
        /// <summary>Gives the output's key for <paramref name="value"/>, the key as the source writes it.</summary>
        /// <returns>False to leave the key out of the object written.</returns>
        bool TryMapKey(PdfObject value, out int key);
    }

    /// <summary>Gets how many pages of the source that are not copied were referred to, each reference written as nothing.</summary>
    public int DroppedPageReferences => _droppedPages.Count;

    /// <summary>Gives a reference to object <paramref name="target"/> of the output, which the copier writes as it is.</summary>
    public static PdfReference Own(PdfObjectId target) => new(target, Written.Instance);

    /// <summary>
    /// Has the keys into the parent tree that the objects copied from now on carry given by <paramref name="keys"/>: mapped
    /// to the output's, or left out.
    /// </summary>
    public void UseStructureKeys(IStructureKeys keys) => _structureKeys = keys;

    /// <summary>
    /// Gives object <paramref name="source"/> of the source the number <paramref name="target"/>, which the caller writes:
    /// a reference to it is written as a reference to that number, and the copier never writes the object itself.
    /// </summary>
    /// <remarks>
    /// A structure element is mapped so before a page is copied (M06, slice 9): a value that points at one — a structure
    /// destination, a reference of another element — then never leads the copy up its <c>/P</c> into the tree. An object
    /// the copy gave a number already keeps it, and the copy writes it as it is: what the caller writes at
    /// <paramref name="target"/> is then a second object, never a second write of one number.
    /// </remarks>
    public void Premap(PdfObjectId source, PdfObjectId target) => _ = _targets.TryAdd(source, target);

    /// <summary>Throws when the operation was canceled: a walk of the source's objects outside the copy checks so too.</summary>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    public void Check() => _monitor.Monitor.Check();

    /// <summary>Gives the page of the output that page <paramref name="source"/> of the source is copied as, if it is.</summary>
    public bool TryGetPage(PdfObjectId source, out PdfObjectId target) => _pages.TryGetValue(source, out target);

    /// <summary>Gets a value indicating whether object <paramref name="source"/> is a page of the source, copied or not.</summary>
    public bool IsPage(PdfObjectId source) => _allPages.Contains(source);

    /// <summary>Has a reference to object <paramref name="source"/> of the source written as a reference to nothing.</summary>
    public void Exclude(PdfObjectId source) => _ = _structural.Add(source);

    /// <summary>
    /// Writes page <paramref name="page"/> of the source as object <paramref name="target"/> under node
    /// <paramref name="parent"/>, its inherited attributes made its own, then every object it leads to.
    /// </summary>
    /// <param name="target">The page's number, reserved.</param>
    /// <param name="page">The page.</param>
    /// <param name="parent">The node of the output's tree that holds it.</param>
    /// <param name="buffer">The copy buffer.</param>
    public void WritePage(PdfObjectId target, PdfPage page, PdfObjectId parent, byte[] buffer)
    {
        var written = Flattened(page.Dictionary, page.Values, Own(parent), copy: true);
        MapStructureKey(written, StructParents);

        // A page is no content item, but one that says it is takes a key of the output's, never one another may hold.
        MapStructureKey(written, StructParent);

        if (written.GetRaw(PdfName.Resources) is { } resources)
        {
            MapShared(resources);
        }

        _shared = false;
        _writer.WriteObject(target, written, this, _objectStreams);
        Drain(buffer);
    }

    /// <summary>Writes a blank page of US Letter size with no resources as object <paramref name="target"/>.</summary>
    public void WriteBlank(PdfObjectId target, PdfObjectId parent)
    {
        var written = new PdfDictionary(4);
        written.Set(PdfName.Type, PdfName.Page);
        written.Set(PdfName.Parent, Own(parent));
        written.Set(PdfName.MediaBox, Letter());
        written.Set(PdfName.Resources, new PdfDictionary(0));
        _writer.WriteObject(target, written, this, _objectStreams);
    }

    /// <summary>
    /// Writes <paramref name="value"/>, a direct value of the source, as an object of its own, and every object it leads to.
    /// </summary>
    public PdfObjectId WriteDirect(PdfObject value, byte[] buffer)
    {
        var target = _writer.Reserve();
        WriteAt(target, value, buffer);
        return target;
    }

    /// <summary>
    /// Writes <paramref name="value"/>, a value of the caller's that holds references of the source or of the output, as
    /// object <paramref name="target"/>, reserved, and every object it leads to.
    /// </summary>
    public void WriteAt(PdfObjectId target, PdfObject value, byte[] buffer)
    {
        _queue.Enqueue(new Item(target, default, value, Shared: false));
        Drain(buffer);
    }

    /// <summary>
    /// Gives the structural key of <paramref name="value"/>, a direct value of the source, as <see cref="StructuralKeys"/>
    /// keys an object: what tells two values of two sources apart, or null when it holds what no key names.
    /// </summary>
    public ObjectKey? KeyOfValue(PdfObject value) => _keys.KeyOfValue(value);

    /// <summary>
    /// Gives <paramref name="value"/>, a value of the source, as the output holds it: each reference to an object of the
    /// source mapped to the object written in its place, a direct dictionary or array rebuilt around its mapped entries, a
    /// scalar as it is. Every object it leads to is written by the time this returns.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is how a structure of a part's catalog reaches the output's: the value given back holds only references to
    /// objects of the output, which the catalog, written last, takes as they are. A reference to nothing — a page not
    /// copied, the catalog, a node of the page tree, an object the source lacks — is left out of a dictionary and written as
    /// null elsewhere; a reference to a page copied is mapped to that page.
    /// </para>
    /// <para>
    /// The direct values are walked with a stack of their own, never recursion: their depth is what the parser read, under
    /// the reader's nesting guard.
    /// </para>
    /// </remarks>
    /// <param name="value">The value, as the source holds it.</param>
    /// <param name="buffer">The copy buffer.</param>
    /// <param name="shared">
    /// Whether the objects reached are mapped in the shared context: an object that has a structural key is written once for
    /// the whole output — an output intent's profile, a resource. False for an identity, such as a layer.
    /// </param>
    public PdfObject Carry(PdfObject value, byte[] buffer, bool shared = false)
    {
        _shared = shared;
        var carried = CarryValue(value);
        var pending = new Stack<(PdfObject Source, PdfObject Target)>();

        if (carried is PdfDictionary or PdfArray)
        {
            pending.Push((value, carried));
        }

        while (pending.Count > 0)
        {
            var (source, target) = pending.Pop();

            if (source is PdfDictionary dictionary)
            {
                var into = (PdfDictionary)target;

                foreach (var (key, entry) in dictionary)
                {
                    var mapped = CarryValue(entry);

                    // A reference to nothing reads as an absent entry: left out, as the writer leaves it.
                    if (mapped is not PdfNull)
                    {
                        into.Set(key, mapped);
                        Push(pending, entry, mapped);
                    }
                }
            }
            else
            {
                var array = (PdfArray)source;
                var into = (PdfArray)target;

                for (var i = 0; i < array.Count; i++)
                {
                    var mapped = CarryValue(array[i]);
                    into.Add(mapped);
                    Push(pending, array[i], mapped);
                }
            }
        }

        Drain(buffer);
        _shared = false;
        return carried;

        // Only a direct container is carried as a container to fill.
        static void Push(Stack<(PdfObject Source, PdfObject Target)> pending, PdfObject source, PdfObject target)
        {
            if (target is PdfDictionary or PdfArray)
            {
                pending.Push((source, target));
            }
        }
    }

    /// <summary>
    /// Gives the value <paramref name="value"/> is carried as: a reference mapped, an empty container to fill, a stream met
    /// as a direct value written as an object of its own, a scalar as it is.
    /// </summary>
    private PdfObject CarryValue(PdfObject value) => value switch
    {
        PdfReference reference => TryMap(reference, out var mapped) ? Own(mapped) : PdfNull.Instance,
        PdfDictionary dictionary => new PdfDictionary(dictionary.Count),
        PdfArray array => new PdfArray(array.Count),
        PdfStream stream => Own(MapStream(stream)),
        _ => value,
    };

    /// <summary>
    /// Reads object <paramref name="id"/> of the source, refusing the copy once the walks' guard cut a read: what it read as
    /// null in place of an object is not what the file holds.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The guard cut a read.</exception>
    public PdfObject Read(PdfObjectId id)
    {
        var value = _document.GetObject(id);
        DocumentRewriter.ThrowIfCut(_reader, _cuts);
        return value;
    }

    /// <summary>
    /// Whether object <paramref name="id"/>, whose value is <paramref name="value"/>, may be shared: no page, node of the
    /// page tree or catalog, and nothing that carries <c>/StructParent</c> or <c>/StructParents</c>.
    /// </summary>
    public bool Shareable(PdfObjectId id, PdfObject value)
    {
        if (_allPages.Contains(id) || _structural.Contains(id))
        {
            return false;
        }

        var dictionary = value switch
        {
            PdfDictionary direct => direct,
            PdfStream stream => stream.Dictionary,
            _ => null,
        };

        // An optional content group or membership is an identity: two layers named alike are two layers.
        return dictionary is null
            || !dictionary.ContainsKey(StructParent) && !dictionary.ContainsKey(StructParents)
               && !(dictionary.GetRaw(PdfName.Type) is PdfName type && (type == Ocg || type == Ocmd));
    }

    /// <summary>
    /// Gives the key of the color profile <paramref name="reference"/> names, on its decoded bytes alone
    /// (<see cref="StructuralKeys.ProfileKeyOf"/>), with which a merge tells two parts' profiles equal before carrying either;
    /// null where it has none, or names no object of the source.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">A read was cut by a guard.</exception>
    public ObjectKey? ProfileKeyOf(PdfReference reference) => OfSource(reference) ? _keys.ProfileKeyOf(reference.Id) : null;

    /// <summary>
    /// Gives the number in the output of the page <paramref name="reference"/> names, where that page is one this copier
    /// copies; false otherwise, without counting the reference as one dropped, as <see cref="TryMap(PdfReference, out PdfObjectId)"/>
    /// would.
    /// </summary>
    public bool TryMapPage(PdfReference reference, out PdfObjectId mapped)
    {
        mapped = default;
        return OfSource(reference) && _pages.TryGetValue(reference.Id, out mapped);
    }

    /// <summary>
    /// Whether <paramref name="reference"/> reads an object of the source: one a key can name. A reference of the caller's
    /// with no source names nothing, and one into another document is refused when it is written.
    /// </summary>
    public bool OfSource(PdfReference reference) => ReferenceEquals(reference.Source, _document.ObjectSource);

    /// <inheritdoc/>
    public bool TryMap(PdfReference reference, out PdfObjectId mapped)
    {
        if (ReferenceEquals(reference.Source, Written.Instance))
        {
            mapped = reference.Id;
            return true;
        }

        if (reference.Source is null)
        {
            // A reference with no source reads as null: it names nothing.
            mapped = default;
            return false;
        }

        if (!ReferenceEquals(reference.Source, _document.ObjectSource))
        {
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The reference {reference.Id.Number} {reference.Id.Generation} R resolves through another source than the document its page is copied from: the object it reads is not that document's."));
        }

        return TryMap(reference.Id, out mapped);
    }

    /// <inheritdoc/>
    public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
    {
        if (_pages.TryGetValue(id, out mapped))
        {
            return true;
        }

        if (_allPages.Contains(id))
        {
            _ = _droppedPages.Add(id);
            return false;
        }

        if (_structural.Contains(id) || _nothing.Contains(id))
        {
            return false;
        }

        if (_targets.TryGetValue(id, out mapped))
        {
            return true;
        }

        if (Read(id) is PdfNull)
        {
            _ = _nothing.Add(id);
            return false;
        }

        if (_shared && _keys.KeyOf(id) is { } key)
        {
            if (_index.TryGetValue(key, out mapped))
            {
                _targets.Add(id, mapped);
                return true;
            }

            mapped = _writer.Reserve();
            _index.Add(key, mapped);
        }
        else
        {
            mapped = _writer.Reserve();
        }

        _targets.Add(id, mapped);
        _queue.Enqueue(new Item(mapped, id, null, _shared));
        return true;
    }

    /// <inheritdoc/>
    public PdfObjectId MapNothing(PdfObjectId id)
    {
        if (!_nulls.TryGetValue(id, out var mapped))
        {
            mapped = _writer.Reserve();
            _nulls.Add(id, mapped);
            _queue.Enqueue(new Item(mapped, default, PdfNull.Instance, Shared: false));
        }

        return mapped;
    }

    /// <inheritdoc/>
    public PdfObjectId MapStream(PdfStream stream)
    {
        var mapped = _writer.Reserve();
        _queue.Enqueue(new Item(mapped, default, stream, _shared));
        return mapped;
    }

    /// <inheritdoc/>
    public void Dispose() => _keys.Dispose();

    /// <summary>Writes the objects given a number and not yet written, those they lead to included, in the order they were met.</summary>
    private void Drain(byte[] buffer)
    {
        while (_queue.TryDequeue(out var item))
        {
            _monitor.Monitor.Check();
            _shared = item.Shared;
            var value = item.Direct ?? Read(item.Source);

            switch (value)
            {
                case PdfStream stream:
                    if (_structureKeys is not null &&
                        (stream.Dictionary.ContainsKey(StructParent) || stream.Dictionary.ContainsKey(StructParents)))
                    {
                        // An XObject's keys into the parent tree: written with the output's, on a dictionary of its own.
                        var dictionary = new PdfDictionary(stream.Dictionary.Count);

                        foreach (var (key, entry) in stream.Dictionary)
                        {
                            dictionary.Set(key, entry);
                        }

                        MapStructureKey(dictionary, StructParent);
                        MapStructureKey(dictionary, StructParents);
                        stream = new PdfStream(dictionary, stream.Data);
                    }

                    var copy = StreamCopy.Write(_writer, _monitor, item.Target, stream, buffer, this, flush: false, default);
                    Debug.Assert(copy.IsCompleted, "A copy that does not flush awaits nothing.");
                    copy.GetAwaiter().GetResult();
                    break;
                case PdfDictionary dictionary:
                    if (!item.Shared && dictionary.GetRaw(AP) is { } appearances)
                    {
                        // An annotation's appearances are resources of a kind: shared, where the annotation is not.
                        MapShared(appearances);
                        _shared = false;
                    }

                    var replaced = Replaced(dictionary);

                    if (replaced > 0)
                    {
                        _writer.WriteDictionary(item.Target, dictionary, _replaced.AsSpan(0, replaced), this, _objectStreams);
                    }
                    else
                    {
                        _writer.WriteObject(item.Target, dictionary, this, _objectStreams);
                    }

                    break;
                default:
                    _writer.WriteObject(item.Target, value, this, _objectStreams);
                    break;
            }
        }
    }

    /// <summary>
    /// Fills <see cref="_replaced"/> with what <paramref name="dictionary"/> is written with in place of its own entries:
    /// no <c>/Parent</c>, and its keys into the parent tree mapped or left out.
    /// </summary>
    /// <returns>How many entries are replaced.</returns>
    private int Replaced(PdfDictionary dictionary)
    {
        var count = 0;

        if (dictionary.ContainsKey(PdfName.Parent))
        {
            _replaced[count++] = new(PdfName.Parent, null);
        }

        if (_structureKeys is not null)
        {
            if (dictionary.GetRaw(StructParent) is { } single)
            {
                _replaced[count++] = new(StructParent, _structureKeys.TryMapKey(single, out var key) ? PdfInteger.Create(key) : null);
            }

            if (dictionary.GetRaw(StructParents) is { } several)
            {
                _replaced[count++] = new(StructParents, _structureKeys.TryMapKey(several, out var key) ? PdfInteger.Create(key) : null);
            }
        }

        return count;
    }

    /// <summary>Writes in <paramref name="dictionary"/>, its own, the output's key in place of its <paramref name="name"/>, or none.</summary>
    private void MapStructureKey(PdfDictionary dictionary, PdfName name)
    {
        if (_structureKeys is null || dictionary.GetRaw(name) is not { } value)
        {
            return;
        }

        if (_structureKeys.TryMapKey(value, out var key))
        {
            dictionary.Set(name, PdfInteger.Create(key));
        }
        else
        {
            _ = dictionary.Remove(name);
        }
    }

    /// <summary>Gives a number, in the shared context, to every object <paramref name="value"/> refers to, direct values walked.</summary>
    private void MapShared(PdfObject value)
    {
        _shared = true;
        _walk.Clear();
        _walk.Push(value);

        while (_walk.Count > 0)
        {
            switch (_walk.Pop())
            {
                case PdfReference reference:
                    _ = TryMap(reference, out _);
                    break;
                case PdfArray array:
                    for (var i = array.Count - 1; i >= 0; i--)
                    {
                        _walk.Push(array[i]);
                    }

                    break;
                case PdfDictionary dictionary:
                    foreach (var (_, entry) in dictionary)
                    {
                        _walk.Push(entry);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Gives page <paramref name="source"/> as it is written under the node <paramref name="parent"/> names: with what
    /// <paramref name="values"/> say it inherited made its own. A copy into a new document also leaves out its article bead,
    /// which belongs to a thread the catalog holds, calls it a page whatever the kid the reader took for one called itself,
    /// and gives it the default box and empty resources it would otherwise lack.
    /// </summary>
    internal static PdfDictionary Flattened(PdfDictionary source, PdfPage.Inherited values, PdfReference parent, bool copy)
    {
        var written = new PdfDictionary(source.Count + 5);

        foreach (var (key, value) in source)
        {
            if (key != PdfName.Parent && !(copy && key == B))
            {
                written.Set(key, value);
            }
        }

        if (copy)
        {
            written.Set(PdfName.Type, PdfName.Page);
        }

        Inherit(written, PdfName.MediaBox, values.MediaBox ?? (copy ? Letter() : null));
        Inherit(written, PdfName.CropBox, values.CropBox);
        Inherit(written, PdfName.Rotate, values.Rotate);
        Inherit(written, PdfName.Resources, values.Resources ?? (copy ? new PdfDictionary(0) : null));
        written.Set(PdfName.Parent, parent);
        return written;
    }

    /// <summary>Gives <paramref name="page"/> the value <paramref name="inherited"/> where it has none of its own.</summary>
    private static void Inherit(PdfDictionary page, PdfName key, PdfObject? inherited)
    {
        if (inherited is not null && PdfPage.Present(page.GetRaw(key)) is null)
        {
            page.Set(key, inherited);
        }
    }

    private static PdfArray Letter() => new([PdfInteger.Zero, PdfInteger.Zero, PdfInteger.Create(612), PdfInteger.Create(792)]);

    /// <summary>An object to write: its target, and the object of the source or the direct value it is written from.</summary>
    private readonly record struct Item(PdfObjectId Target, PdfObjectId Source, PdfObject? Direct, bool Shared);

    /// <summary>The source of the references the copier builds to objects of the output itself.</summary>
    internal sealed class Written : IPdfObjectSource
    {
        public static readonly Written Instance = new();

        public PdfObject GetObject(PdfObjectId id) => PdfNull.Instance;
    }
}
