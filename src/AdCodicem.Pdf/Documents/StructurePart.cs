using System.Globalization;
using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Copies the logical structure of one tagged part into the structure of a document made of parts (M06, slice 9): its
/// elements pruned of what lay only on pages the part does not give, its keys into the parent tree given anew, its types,
/// classes and identifiers renamed where an earlier part means another thing by them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two walks.</b> Before a page is copied (<see cref="Prepare"/>), the tree is walked down from the root, each element
/// once, its liveness worked out on the way up: an element lives when it holds content on a page the part gives, or on no
/// page the copy can name, or an element that lives, or when it holds nothing and names no page left out. Each element that
/// lives is given its number then, which the copier maps references to it to (<see cref="PdfObjectCopier.Premap"/>), and
/// each that does not, and the root, map to nothing: a value of a page that points into the tree never leads the copy up
/// its <c>/P</c>. Once the pages are copied (<see cref="Collect"/>), the tree is walked down again in the same order, each
/// element that lives written under the parent that met it first, its <c>/P</c>, <c>/K</c> and <c>/Pg</c> rewritten; the
/// parent tree's entries the copy met keys for are written last, each element pruned in them read as null. An element the
/// parent tree names that the tree does not reach — as LiveCycle writes a widget's <c>Form</c> element — is walked by
/// both, after the tree, from its topmost ancestor the tree does not reach either, and written as the source holds it,
/// outside the tree, so that the content and the annotations it holds keep their element.
/// </para>
/// <para>
/// <b>Bounds.</b> Each walk enters an indirect element once, by number — a tree that loops, or lists an element under two
/// parents, ends after as many elements as the file has objects —, and takes the kids of an array that is an object of its
/// own once, under the element that names it first; an array met again is told by its number, unread. An element written
/// directly in another, or in such an array, is numbered by its slot: the object its parent stands in, its parent's
/// ordinal there and its place among the kids, so that what the walks keep follows the elements, not their depth. A page,
/// a node of a tree, the catalog or a root listed as a kid is no element, and is never copied as one. The stacks are
/// explicit, never recursion, and hold an indirect element by its number, read when it is entered, so that they follow the
/// tree's depth and the widths along one path; each step checks the operation's cancellation.
/// </para>
/// <para>
/// <b>Shared values.</b> A value elements share as an object of its own — classes, attributes, headers, a header's string,
/// references, an identifier, an array of the parent tree, a language under <see cref="PdfStructurePolicy.Keep"/> — is
/// read, rewritten and written once, by the object a chain of references ends at, and a name, interned, is looked up by
/// instance, so that neither the time nor the output grows with the elements or items that share one, however long it is;
/// a second element holding one identifier loses it rather than taking a copy. Renaming searches each name's suffixes from
/// the last one it took, so that n collisions cost n tries; a message prints 64 characters of a name or an identifier at
/// most, its first 48 and its last 16.
/// </para>
/// </remarks>
internal sealed class StructurePart : PdfObjectCopier.IStructureKeys
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName C = PdfName.Get("C");
    private static readonly PdfName ClassMap = PdfName.Get("ClassMap");
    private static readonly PdfName Headers = PdfName.Get("Headers");
    private static readonly PdfName ID = PdfName.Get("ID");
    private static readonly PdfName Title = PdfName.Get("T");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName MarkedContentReference = PdfName.Get("MCR");
    private static readonly PdfName Namespaces = PdfName.Get("Namespaces");
    private static readonly PdfName NS = PdfName.Get("NS");
    private static readonly PdfName O = PdfName.Get("O");
    private static readonly PdfName Obj = PdfName.Get("Obj");
    private static readonly PdfName ObjectReference = PdfName.Get("OBJR");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName PartType = PdfName.Get("Part");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName PronunciationLexicon = PdfName.Get("PronunciationLexicon");
    private static readonly PdfName Ref = PdfName.Get("Ref");
    private static readonly PdfName RoleMap = PdfName.Get("RoleMap");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName StructElem = PdfName.Get("StructElem");
    private static readonly PdfName Table = PdfName.Get("Table");

    /// <summary>
    /// The standard structure types of ISO 32000-1 (14.8.4) — the namespace of an element that names none (ISO 32000-2,
    /// 14.8.6), PDF 2.0's own types being standard only under its namespace. A part that means one of them as itself keeps
    /// it, though an earlier part maps it, as no conforming file maps one (PDF/UA-1, 7.1); a part that maps one, in a
    /// document of several parts, has it renamed, so that its mapping holds for it alone.
    /// </summary>
    private static readonly HashSet<string> StandardTypes = new(StringComparer.Ordinal)
    {
        "Document", "Part", "Art", "Sect", "Div", "BlockQuote", "Caption", "TOC", "TOCI", "Index", "NonStruct", "Private", "P",
        "H", "H1", "H2", "H3", "H4", "H5", "H6", "L", "LI", "Lbl", "LBody", "Table", "TR", "TH", "TD", "THead", "TBody", "TFoot",
        "Span", "Quote", "Note", "Reference", "BibEntry", "Code", "Link", "Annot", "Ruby", "RB", "RT", "RP", "Warichu", "WT",
        "WP", "Figure", "Formula", "Form",
    };

    /// <summary>The most characters of a name or an identifier a message prints, and how many of them are its last.</summary>
    private const int PrintedLength = 64;
    private const int PrintedEnd = 16;

    private readonly StructureMerge _merge;
    private readonly CatalogSource _source;
    private readonly PdfObjectCopier _copier;
    private readonly CatalogOutput _output;
    private readonly byte[] _buffer;
    private readonly PdfDictionary _root;
    private readonly PdfObjectId _rootId;

    /// <summary>The number given to each indirect element that lives.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _elements = [];

    /// <summary>
    /// The number given to each element written directly inside another that lives, by where it stands (<see cref="Slot"/>),
    /// with the ordinal the first walk gave it, which its own kids' slots name.
    /// </summary>
    private readonly Dictionary<(long, int), (int Ordinal, PdfObjectId Target)> _directs = new(SeededComparer.Instance);

    /// <summary>The output's key for each key into the parent tree the copy met.</summary>
    private readonly Dictionary<long, int> _keys = new(SeededComparer.Instance);

    /// <summary>The structure types of the elements that live and name no namespace, the classes they name, their identifiers.</summary>
    private readonly HashSet<string> _types = new(StringComparer.Ordinal);
    private readonly HashSet<string> _classes = new(StringComparer.Ordinal);
    private readonly List<string> _identifiers = [];
    private readonly HashSet<string> _ownIdentifiers = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> _typeRenames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _classRenames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _idRenames = new(StringComparer.Ordinal);
    private readonly HashSet<string> _chosenTypes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _chosenClasses = new(StringComparer.Ordinal);
    private readonly HashSet<string> _chosenIdentifiers = new(StringComparer.Ordinal);

    /// <summary>
    /// Each class the part defines, as written — its table headers renamed and pruned as the part's —, with the structural
    /// key it is compared by: none where writing changed it, as an object of the output has none.
    /// </summary>
    private readonly Dictionary<string, (ObjectKey? Key, PdfObject Written)> _classesDefined = new(StringComparer.Ordinal);
    private readonly HashSet<PdfObjectId> _written = [];

    /// <summary>
    /// The elements the parent tree names that the tree does not reach, as roots of their own, in the order the first walk
    /// entered them: written outside the tree, as the source holds them, so that the content and annotations they hold keep
    /// their element.
    /// </summary>
    private readonly List<PdfObjectId> _detached = [];

    /// <summary>The elements, by holder and ordinal (<see cref="Slot.Place"/>), whose array of kids the first walk met under another element first.</summary>
    private readonly HashSet<long> _refused = new(SeededComparer.Instance);

    /// <summary>What each object of the part an element names is written as, by what it is rewritten for (<see cref="Rewrite"/>).</summary>
    private readonly Dictionary<PdfObjectId, PdfObject>[] _rewritten = [[], [], [], [], []];

    /// <summary>
    /// The objects of the part an element names as its classes, or as its identifier, noted or given already: by the object a
    /// chain of references ends at.
    /// </summary>
    private readonly HashSet<PdfObjectId> _notedClasses = [];
    private readonly HashSet<PdfObjectId> _notedIdentifiers = [];
    private readonly HashSet<PdfObjectId> _identifierObjects = [];

    /// <summary>What each object of the part a table header names is written as: itself, renamed, or left out (null).</summary>
    private readonly Dictionary<PdfObjectId, PdfObject?> _headerItems = [];

    /// <summary>
    /// The names noted as types and as classes, and what each is written as — renamed, or null for itself —, by instance: a
    /// name is interned, so that elements naming one, however long, cost a lookup each rather than a reading of its text.
    /// </summary>
    private readonly HashSet<PdfName> _typeNames = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PdfName> _classNames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfName, PdfName?> _typesWritten = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PdfName, PdfName?> _classesWritten = new(ReferenceEqualityComparer.Instance);

    /// <summary>The array of the output each array of the part's parent tree that is an object of its own is written as.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _parentArrays = [];
    private readonly List<PdfObject> _scratch = [];
    private readonly Func<string, bool> _typeTaken;
    private readonly Func<string, bool> _classTaken;
    private readonly Func<string, bool> _identifierTaken;

    private Dictionary<string, string>? _roleMap;
    private Dictionary<string, PdfObject>? _classMap;
    private PdfObject? _language;
    private PdfObjectId _part;
    private int _prunedElements;
    private int _prunedItems;
    private int _repaired;
    private int _lostIdentifiers;
    private int _ordinals;

    /// <summary>Builds the copy of <paramref name="part"/>'s structure into <paramref name="merge"/>'s.</summary>
    public StructurePart(StructureMerge merge, in CatalogPart part, CatalogOutput output)
    {
        _merge = merge;
        _source = part.Source;
        _copier = part.Copier;
        _buffer = part.Buffer;
        _output = output;
        var raw = _source.Catalog.GetRaw(PdfName.StructTreeRoot);
        _rootId = raw is PdfReference reference ? reference.Target() : default;
        _root = raw.AsDictionary()!;
        _typeTaken = TypeTaken;
        _classTaken = ClassTaken;
        _identifierTaken = IdentifierTaken;
    }

    /// <summary>Where a structure element names its content: a page the part gives, one it leaves out, or none the copy names.</summary>
    private enum Place
    {
        None,
        Kept,
        Excluded,
        Unknown,
    }

    /// <inheritdoc/>
    public bool Writes(PdfObjectId source) => _elements.ContainsKey(source);

    /// <inheritdoc/>
    public bool TryMapKey(PdfObject value, out int key)
    {
        key = 0;

        if (value.AsInteger() is not { } source)
        {
            return false;
        }

        if (!_keys.TryGetValue(source, out key))
        {
            key = _merge.TakeKey();
            _keys.Add(source, key);
        }

        return true;
    }

    /// <summary>
    /// Walks the tree before the part's pages are copied: works out which elements live, gives them their numbers, and the
    /// renames the part's types and identifiers take.
    /// </summary>
    public void Prepare()
    {
        if (_rootId != default)
        {
            _copier.Exclude(_rootId);
        }

        Liveness();
        RenameTypes();
        RenameIdentifiers();
    }

    /// <summary>
    /// Gets a value indicating whether the part's language, where it differs from the output's, is carried by an element
    /// written — its <c>Part</c> element, or its top-level elements.
    /// </summary>
    public bool LanguageCarried { get; private set; }

    /// <summary>
    /// Writes the part's structure once its pages are copied, its classes renamed where they collide, and reports what it
    /// left out or renamed.
    /// </summary>
    /// <returns>
    /// A step after each element written, and one before the parent tree is read, where the caller settles the copier's
    /// streams and flushes the writer.
    /// </returns>
    public IEnumerable<bool> Collect()
    {
        _language = Language();

        // Once the pages are copied, as a class is compared as written, which may write a value it names.
        RenameClasses();

        foreach (var step in WriteElements())
        {
            yield return step;
        }

        CarryRoot();

        // The streams the elements and the root lead to settled, each object they lead to has its key: the parent tree is
        // read for those the copy met.
        yield return true;

        foreach (var step in WriteParentTree())
        {
            yield return step;
        }

        Report();
    }

    // ---- The first walk: liveness ----

    private void Liveness()
    {
        var visited = new HashSet<PdfObjectId>();
        var arrays = new HashSet<PdfObjectId>();

        if (_rootId != default)
        {
            _ = visited.Add(_rootId);
        }

        var frames = new List<Frame>();
        var pending = new Stack<Pending>();
        _ = PushKids(_root, new Frame(default, default, 0, default, Place.None, -1, null), root: true, -1, visited, arrays, pending);
        Drain(frames, pending, visited, arrays);

        // Then the elements the parent tree names that the tree does not reach, each from its topmost ancestor the tree does
        // not reach either, once the tree has claimed its own.
        var candidates = new List<PdfObjectId>();
        var finder = new DetachedFinder(this, candidates, visited, [], []);
        NumberTree.Read(_root.GetRaw(ParentTree), ref finder);
        var climbed = new HashSet<PdfObjectId>();
        var stale = new HashSet<PdfObjectId>();
        var chain = new List<PdfObjectId>();

        foreach (var candidate in candidates)
        {
            if (!visited.Contains(candidate) && IsElement(candidate) && Topmost(candidate, visited, climbed, stale, chain) is var top && top != default)
            {
                Detach(top, frames, pending, visited, arrays);
                Detach(candidate, frames, pending, visited, arrays);
            }
        }
    }

    /// <summary>Walks <paramref name="id"/>, an element no walk entered yet, as a root of its own, held outside the tree.</summary>
    private void Detach(PdfObjectId id, List<Frame> frames, Stack<Pending> pending, HashSet<PdfObjectId> visited, HashSet<PdfObjectId> arrays)
    {
        if (!visited.Add(id))
        {
            return;
        }

        _detached.Add(id);
        pending.Push(new Pending(null, id, default, -1, Exit: false));
        Drain(frames, pending, visited, arrays);
    }

    /// <summary>
    /// Gives the topmost element above <paramref name="id"/>, through <c>/P</c>, that no walk entered: each element is climbed
    /// through once in the whole part, so that the climbs cost the elements, not the elements times their depth. Default
    /// where the climb ends at a structure root other than the part's, or at an element an earlier climb found ends there:
    /// the element is taken for one of a tree the catalog no longer names, which an earlier save left behind — whose keys no
    /// page holds, in the files that have one —, and left out; a key the copy keeps that names it holds null there.
    /// <paramref name="stale"/> keeps those elements, and the root, for the climbs after.
    /// </summary>
    private PdfObjectId Topmost(PdfObjectId id, HashSet<PdfObjectId> visited, HashSet<PdfObjectId> climbed, HashSet<PdfObjectId> stale, List<PdfObjectId> chain)
    {
        if (stale.Contains(id))
        {
            return default;
        }

        var top = id;
        var foreign = false;
        chain.Clear();
        chain.Add(id);
        _ = climbed.Add(id);

        while (((PdfDictionary)_copier.Read(top)).GetRaw(P) is PdfReference parent)
        {
            _copier.Check();
            var above = parent.Id;

            if (visited.Contains(above))
            {
                break;
            }

            if (stale.Contains(above))
            {
                foreign = true;
                break;
            }

            if (!climbed.Add(above))
            {
                break;
            }

            if (!IsElement(above))
            {
                foreign = _copier.Read(above) is PdfDictionary other && other.GetName(PdfName.Type) == PdfName.StructTreeRoot;
                chain.Add(above);
                break;
            }

            chain.Add(above);
            top = above;
        }

        if (!foreign)
        {
            return top;
        }

        foreach (var climbedThrough in chain)
        {
            _ = stale.Add(climbedThrough);
        }

        return default;
    }

    /// <summary>Tells whether object <paramref name="id"/> of the part is a structure element, as a kid is told one.</summary>
    private bool IsElement(PdfObjectId id) => _copier.Read(id) is PdfDictionary element && Structural(element) && !_copier.IsPage(id);

    /// <summary>Takes the elements on <paramref name="pending"/> and those below them, each through its liveness.</summary>
    private void Drain(List<Frame> frames, Stack<Pending> pending, HashSet<PdfObjectId> visited, HashSet<PdfObjectId> arrays)
    {
        while (pending.TryPop(out var item))
        {
            _copier.Check();

            if (item.Exit)
            {
                Leave(frames, item.Frame);
                continue;
            }

            // The stack holds an indirect element by its number, read again here, so that what it holds follows the tree's
            // depth rather than its width.
            var element = item.Direct ?? (PdfDictionary)_copier.Read(item.Id);
            var place = PlaceOf(element.GetRaw(Pg), out _);
            var frame = item.Direct is null
                ? new Frame(item.Id, item.Id, 0, default, place, item.Frame, element)
                : new Frame(default, item.Slot.Holder, ++_ordinals, item.Slot, place, item.Frame, element);
            frames.Add(frame);
            var index = frames.Count - 1;
            pending.Push(new Pending(null, default, default, index, Exit: true));
            var (hasKids, lives) = PushKids(element, frame, root: false, index, visited, arrays, pending);

            // An element whose kids are all broken is one with no kids: it lives as one does.
            frames[index] = frame with { Lives = lives, Empty = !hasKids };
        }
    }

    /// <summary>
    /// Classifies the kids of <paramref name="element"/>: content that stays makes it live, content left out is counted, an
    /// element is pushed to be entered — an indirect one only the first time it is met, and by its number.
    /// </summary>
    private (bool HasKids, bool Lives) PushKids(PdfDictionary element, in Frame frame, bool root, int index, HashSet<PdfObjectId> visited, HashSet<PdfObjectId> arrays, Stack<Pending> pending)
    {
        // An array of kids another element names already, or this one above itself: the element has none. It is told by
        // its number before it is read, as only arrays are noted.
        if (element.GetRaw(K) is PdfReference { Id: var named } && arrays.Contains(named))
        {
            _repaired++;
            _ = _refused.Add(Slot.Place(frame.Holder, frame.Ordinal));
            return (false, false);
        }

        var kids = Kids(element, out var container);

        if (container != default)
        {
            _ = arrays.Add(container);
        }

        var start = pending.Count;
        var hasKids = false;
        var lives = false;

        for (var at = 0; at < kids.Count; at++)
        {
            var kid = kids[at];

            switch (Classify(kid, frame.Place, root, out var dictionary))
            {
                case Kind.Content:
                    hasKids = true;
                    lives = true;
                    break;
                case Kind.ContentLeftOut:
                    hasKids = true;
                    _prunedItems++;
                    break;
                case Kind.Element when kid is PdfReference { Id: var id }:
                    if (!visited.Add(id))
                    {
                        _repaired++;
                        break;
                    }

                    hasKids = true;
                    pending.Push(new Pending(null, id, default, index, Exit: false));
                    break;
                case Kind.Element:
                    hasKids = true;
                    pending.Push(new Pending(dictionary, default, new Slot(frame.Holder, frame.Ordinal, at), index, Exit: false));
                    break;
                default:
                    _repaired++;
                    break;
            }
        }

        // Pushed in the order met, entered from the last: reversed, the first kid is entered first.
        Reverse(pending, start);
        return (hasKids, lives);
    }

    /// <summary>Leaves the frame at the top: gives the element its number when it lives, and tells its parent.</summary>
    private void Leave(List<Frame> frames, int index)
    {
        var frame = frames[index];
        frames.RemoveAt(index);
        var lives = frame.Lives || (frame.Empty && frame.Place != Place.Excluded);

        if (!lives)
        {
            _prunedElements++;

            if (frame.Id != default)
            {
                _copier.Exclude(frame.Id);
            }

            return;
        }

        var target = _output.Writer.Reserve();

        if (frame.Id != default)
        {
            _elements.Add(frame.Id, target);
            _copier.Premap(frame.Id, target);
        }
        else
        {
            _directs.Add(frame.Slot.Key, (frame.Ordinal, target));
        }

        Note(frame.Element!);

        if (frame.Parent >= 0)
        {
            frames[frame.Parent] = frames[frame.Parent] with { Lives = true };
        }
    }

    /// <summary>Notes the type, classes and identifier an element that lives names.</summary>
    private void Note(PdfDictionary element)
    {
        if (element.GetName(S) is { } type && !element.ContainsKey(NS) && _typeNames.Add(type))
        {
            _ = _types.Add(type.Value);
        }

        // An object of classes, or an identifier object, that elements share is read once.
        var classes = element.GetRaw(C);

        if (classes is not PdfReference classesReference || _notedClasses.Add(classesReference.Target()))
        {
            foreach (var name in ClassNames(classes))
            {
                if (_classNames.Add(name))
                {
                    _ = _classes.Add(name.Value);
                }
            }
        }

        var raw = element.GetRaw(ID);

        if ((raw is not PdfReference identifierReference || _notedIdentifiers.Add(identifierReference.Target())) && raw.AsString() is { } identifier)
        {
            var text = Encoding.Latin1.GetString(identifier.Bytes.Span);

            if (_ownIdentifiers.Add(text))
            {
                _identifiers.Add(text);
            }
        }
    }

    // ---- Renames ----

    /// <summary>
    /// Works out which of the part's structure types the output means another thing by, and renames them: a type the part
    /// maps to another value than an earlier part, or than itself where an earlier part means it plainly; a standard type the
    /// part maps, in a document of several parts; a custom type the part means plainly — used as it is, or the end of a
    /// mapping — that an earlier part maps. A rename changes the value the part's other types map to, which may make them
    /// collide in turn: they are looked at again, each type renamed once at most. A type mapped to itself, and a standard
    /// type whose mappings lead back to it, mean themselves: their entries are left out.
    /// </summary>
    private void RenameTypes()
    {
        var map = _root.GetDictionary(RoleMap);
        _roleMap = new Dictionary<string, string>(StringComparer.Ordinal);

        if (map is not null)
        {
            foreach (var (key, value) in map)
            {
                _copier.Check();

                // A type mapped to itself means itself: the entry says nothing, and renamed would map the new name to itself.
                if (value.AsName() is { } name && name.Value != key.Value)
                {
                    _roleMap[key.Value] = name.Value;
                }
            }

            // A standard type whose mappings lead back to it means itself too, rather than a loop with no standard type in it.
            foreach (var type in StandardTypes)
            {
                if (_roleMap.ContainsKey(type) && Loops(type))
                {
                    _ = _roleMap.Remove(type);
                }
            }
        }

        // The types whose mapping names a type, for the collisions a rename of it makes.
        var mappedTo = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var (type, value) in _roleMap)
        {
            if (!mappedTo.TryGetValue(value, out var types))
            {
                mappedTo[value] = types = [];
            }

            types.Add(type);
        }

        var work = new Queue<string>(_roleMap.Keys);

        // A custom type the part means plainly — used as it is, or the end of a mapping — that an earlier part maps.
        foreach (var type in _types)
        {
            RenamePlain(type);
        }

        foreach (var (_, value) in _roleMap)
        {
            RenamePlain(value);
        }

        while (work.TryDequeue(out var type))
        {
            if (_typeRenames.ContainsKey(type))
            {
                continue;
            }

            var value = Renamed(_roleMap[type], _typeRenames);

            // A standard type mapped in the role map of a document of several parts would change it for every part.
            var collides = _merge.RoleMapWritten.TryGetValue(type, out var written)
                ? written != value
                : _merge.PlainTypes.Contains(type) || (!_merge.Single && StandardTypes.Contains(type));

            if (collides)
            {
                Rename(type);

                foreach (var mapping in mappedTo.GetValueOrDefault(type) ?? [])
                {
                    work.Enqueue(mapping);
                }
            }
        }

        // The union: the part's mappings under their names, then what the part means plainly.
        foreach (var (type, value) in _roleMap)
        {
            _ = _merge.RoleMapWritten.TryAdd(Renamed(type, _typeRenames), Renamed(value, _typeRenames));
        }

        foreach (var (_, value) in _roleMap)
        {
            Plain(Renamed(value, _typeRenames));
        }

        foreach (var type in _types)
        {
            Plain(Renamed(type, _typeRenames));
        }

        void RenamePlain(string type)
        {
            if (!_roleMap.ContainsKey(type) && !StandardTypes.Contains(type) && !_typeRenames.ContainsKey(type) && _merge.RoleMapWritten.ContainsKey(type))
            {
                Rename(type);
            }
        }

        void Rename(string type)
        {
            var fresh = StructureMerge.Fresh(type, _merge.TypeSuffixes, _typeTaken);
            _ = _chosenTypes.Add(fresh);
            _typeRenames[type] = fresh;
            var why = StandardTypes.Contains(type) ? "is standard, and the part maps it otherwise" : "means another thing in an earlier part";
            _output.Report(
                PdfOperationCode.StructureTypeRenamed,
                $"The structure type /{Printable(type)} {why}: it was renamed /{Printable(fresh)}, in the role map and in the part's elements.",
                _source.Reported);
        }

        void Plain(string type)
        {
            if (!_merge.RoleMapWritten.ContainsKey(type))
            {
                _ = _merge.PlainTypes.Add(type);
            }
        }
    }

    /// <summary>
    /// Tells whether the mappings from <paramref name="type"/> lead back to it: followed as many steps as the role map has
    /// entries at most, which a chain that does not loop never exceeds.
    /// </summary>
    private bool Loops(string type)
    {
        var steps = _roleMap!.Count;
        var at = type;

        while (steps-- > 0 && _roleMap.TryGetValue(at, out var next))
        {
            _copier.Check();

            if (next == type)
            {
                return true;
            }

            at = next;
        }

        return false;
    }

    private bool TypeTaken(string candidate) =>
        _merge.RoleMapWritten.ContainsKey(candidate) || _merge.PlainTypes.Contains(candidate) || _roleMap!.ContainsKey(candidate) ||
        _types.Contains(candidate) || StandardTypes.Contains(candidate) || _chosenTypes.Contains(candidate);

    /// <summary>
    /// Works out which of the part's classes the output means another thing by, and renames them: a class the part defines
    /// otherwise than an earlier part, or that an earlier part names undefined; a class the part names undefined that an
    /// earlier part defines.
    /// </summary>
    private void RenameClasses()
    {
        _classMap = new Dictionary<string, PdfObject>(StringComparer.Ordinal);

        if (_root.GetDictionary(ClassMap) is { } map)
        {
            foreach (var (key, value) in map)
            {
                _classMap[key.Value] = value;
            }
        }

        foreach (var (name, value) in _classMap)
        {
            _copier.Check();

            // A class is compared as the part writes it: one whose headers the part renamed or pruned means another thing
            // than the same value another part writes as it is.
            var defined = Rewrite(value, Rewriting.Attributes);
            var key = ReferenceEquals(defined, value) ? _copier.KeyOfValue(value) : null;
            _classesDefined[name] = (key, defined);
            var collides = _merge.ClassMapWritten.TryGetValue(name, out var written)
                ? written.Key is not { } known || key is not { } own || known != own
                : _merge.PlainClasses.Contains(name);

            if (collides)
            {
                RenameClass(name);
            }
        }

        foreach (var name in _classes)
        {
            if (!_classMap.ContainsKey(name) && _merge.ClassMapWritten.ContainsKey(name))
            {
                RenameClass(name);
            }
        }
    }

    private void RenameClass(string name)
    {
        var fresh = StructureMerge.Fresh(name, _merge.ClassSuffixes, _classTaken);
        _ = _chosenClasses.Add(fresh);
        _classRenames[name] = fresh;
        _output.Report(
            PdfOperationCode.StructureClassRenamed,
            $"The attribute class /{Printable(name)} means another thing in an earlier part: it was renamed /{Printable(fresh)}, in the class map and in the part's elements.",
            _source.Reported);
    }

    private bool ClassTaken(string candidate) =>
        _merge.ClassMapWritten.ContainsKey(candidate) || _merge.PlainClasses.Contains(candidate) || _classMap!.ContainsKey(candidate) ||
        _classes.Contains(candidate) || _chosenClasses.Contains(candidate);

    /// <summary>Renames each identifier of the part an earlier part's element holds already.</summary>
    private void RenameIdentifiers()
    {
        foreach (var identifier in _identifiers)
        {
            if (_merge.Identifiers.ContainsKey(identifier))
            {
                var fresh = StructureMerge.Fresh(identifier, _merge.IdentifierSuffixes, _identifierTaken);
                _ = _chosenIdentifiers.Add(fresh);
                _idRenames[identifier] = fresh;
                ReportIdentifier(identifier, fresh, "an earlier part's element holds it");
            }
        }
    }

    private bool IdentifierTaken(string candidate) =>
        _merge.Identifiers.ContainsKey(candidate) || _ownIdentifiers.Contains(candidate) || _chosenIdentifiers.Contains(candidate);

    private void ReportIdentifier(string identifier, string fresh, string why) =>
        _output.Report(
            PdfOperationCode.StructureIdRenamed,
            $"The structure element identifier ({Printable(identifier)}) was renamed ({Printable(fresh)}): {why}.",
            _source.Reported);

    // ---- The second walk: writing ----

    /// <summary>The element the part's top-level elements go under, and the language they take where they name none.</summary>
    private PdfObjectId Parent(out PdfObject? language)
    {
        language = null;

        if (_merge.Single)
        {
            return _merge.Root;
        }

        if (_merge.Policy == PdfStructurePolicy.Keep)
        {
            language = SharedLanguage();
            return _merge.DocumentElement;
        }

        return _part = _output.Writer.Reserve();
    }

    /// <summary>
    /// Gives the part's language as the elements that take it share it — each top-level element under
    /// <see cref="PdfStructurePolicy.Keep"/>, each element held outside the tree —: a direct value written once, as an
    /// object of its own, and referred to.
    /// </summary>
    private PdfObject? SharedLanguage()
    {
        if (_language is not null and not PdfReference)
        {
            _language = PdfObjectCopier.Own(_copier.WriteDirect(_language, _buffer));
        }

        return _language;
    }

    private IEnumerable<bool> WriteElements()
    {
        var visited = new HashSet<PdfObjectId>();

        if (_rootId != default)
        {
            _ = visited.Add(_rootId);
        }

        var tops = new List<Writing>();
        var kids = Kids(_root, out _);

        for (var at = 0; at < kids.Count; at++)
        {
            if (Living(kids[at], default, 0, at, visited) is { } top)
            {
                tops.Add(top);
            }
        }

        var pending = new Stack<Writing>();
        var parent = default(PdfObjectId);

        if (tops.Count > 0)
        {
            parent = Parent(out var language);
            LanguageCarried = _language is not null && !_merge.Single;

            for (var i = tops.Count - 1; i >= 0; i--)
            {
                pending.Push(tops[i] with { Parent = parent, Top = true });
            }

            if (_part != default)
            {
                _merge.TopElements.Add(_part);
            }
            else
            {
                foreach (var top in tops)
                {
                    _merge.TopElements.Add(top.Target);
                }
            }

            foreach (var step in WriteFrom(pending, visited, language))
            {
                yield return step;
            }

            if (_part != default)
            {
                WritePart(tops, parent);
            }
        }

        // An element outside the tree that names the root as its parent names where the part's top-level elements go.
        foreach (var step in WriteDetached(pending, visited, parent != default ? parent : _merge.Single ? _merge.Root : _merge.DocumentElement))
        {
            yield return step;
        }

        WriteLeftOver();
    }

    /// <summary>Writes the elements on <paramref name="pending"/> and those below them; a top-level one takes <paramref name="language"/>.</summary>
    private IEnumerable<bool> WriteFrom(Stack<Writing> pending, HashSet<PdfObjectId> visited, PdfObject? language)
    {
        while (pending.TryPop(out var item))
        {
            _copier.Check();
            WriteElement(item, item.Top ? language : null, visited, pending);
            yield return true;
        }
    }

    /// <summary>
    /// Writes the elements the parent tree alone names, that live, outside the tree as the source holds them — no parent
    /// lists them —: each with its <c>/P</c> where it names an element written, or <paramref name="top"/> where it names the
    /// root, and the part's language where it differs from the output's.
    /// </summary>
    private IEnumerable<bool> WriteDetached(Stack<Writing> pending, HashSet<PdfObjectId> visited, PdfObjectId top)
    {
        foreach (var id in _detached)
        {
            if (!_elements.TryGetValue(id, out var target) || !visited.Add(id))
            {
                continue;
            }

            var parent = ((PdfDictionary)_copier.Read(id)).GetRaw(P) is PdfReference { Id: var above }
                ? above == _rootId ? top : _elements.GetValueOrDefault(above)
                : default;
            LanguageCarried |= _language is not null && !_merge.Single;
            pending.Push(new Writing(null, target, id, 0, parent, Top: true));

            foreach (var step in WriteFrom(pending, visited, _merge.Single ? null : SharedLanguage()))
            {
                yield return step;
            }
        }
    }

    /// <summary>
    /// Writes as null each element given a number that the second walk did not reach — which no tree reaches, as both walks
    /// meet each element first under the same parent —, so that no number reserved stays unwritten.
    /// </summary>
    private void WriteLeftOver()
    {
        foreach (var (_, target) in _elements)
        {
            if (!_written.Contains(target))
            {
                _output.Writer.WriteObject(target, PdfNull.Instance, null, _output.ObjectStreams);
            }
        }

        foreach (var (_, (_, target)) in _directs)
        {
            if (!_written.Contains(target))
            {
                _output.Writer.WriteObject(target, PdfNull.Instance, null, _output.ObjectStreams);
            }
        }
    }

    private void WritePart(List<Writing> tops, PdfObjectId part)
    {
        var element = new PdfDictionary(6);
        element.Set(PdfName.Type, StructElem);
        element.Set(S, PartType);
        element.Set(P, PdfObjectCopier.Own(_merge.DocumentElement));

        if (_source.Title is { Length: > 0 } title)
        {
            element.Set(Title, PdfString.FromText(title));
        }

        if (_language is not null)
        {
            element.Set(PdfName.Lang, _language);
        }

        var kids = new PdfArray(tops.Count);

        foreach (var top in tops)
        {
            kids.Add(PdfObjectCopier.Own(top.Target));
        }

        element.Set(K, kids);
        _copier.WriteAt(part, element, _buffer);
    }

    /// <summary>
    /// Writes one element: its kids that stay, under it; its page through the page map; its type, classes and identifier
    /// renamed; the elements below pushed to be written.
    /// </summary>
    private void WriteElement(Writing item, PdfObject? language, HashSet<PdfObjectId> visited, Stack<Writing> pending)
    {
        var element = item.Direct ?? (PdfDictionary)_copier.Read(item.Holder);
        var place = PlaceOf(element.GetRaw(Pg), out var page);
        var kidsRaw = element.GetRaw(K);
        var kept = new PdfArray();
        var start = pending.Count;
        var kids = _scratch;
        kids.Clear();

        if (!_refused.Contains(Slot.Place(item.Holder, item.Ordinal)))
        {
            kids = Kids(element, out _);
        }

        for (var at = 0; at < kids.Count; at++)
        {
            var kid = kids[at];

            if (Living(kid, item.Holder, item.Ordinal, at, visited) is { } child)
            {
                kept.Add(PdfObjectCopier.Own(child.Target));
                pending.Push(child with { Parent = item.Target });
            }
            else if (Classify(kid, place, root: false, out _) == Kind.Content)
            {
                kept.Add(kid);
            }
        }

        Reverse(pending, start);
        var written = new PdfDictionary(element.Count + 2);

        foreach (var (key, value) in element)
        {
            written.Set(key, value);
        }

        if (item.Parent == default)
        {
            _ = written.Remove(P);
        }
        else
        {
            written.Set(P, PdfObjectCopier.Own(item.Parent));
        }

        if (kept.Count == 0)
        {
            _ = written.Remove(K);
        }
        else
        {
            written.Set(K, kept.Count == 1 && kidsRaw.Resolved() is not PdfArray ? kept[0] : kept);
        }

        if (place == Place.Kept)
        {
            written.Set(Pg, PdfObjectCopier.Own(page));
        }
        else
        {
            _ = written.Remove(Pg);
        }

        if (!element.ContainsKey(NS) && element.GetName(S) is { } type && WrittenName(type, _typeRenames, _typesWritten) is { } renamed)
        {
            written.Set(S, renamed);
        }

        if (_classRenames.Count > 0 && element.GetRaw(C) is { } classes)
        {
            written.Set(C, Rewrite(classes, Rewriting.Classes));
        }

        Identify(written, element, item.Target);

        if (element.GetRaw(A) is { } attributes)
        {
            written.Set(A, Rewrite(attributes, Rewriting.Attributes));
        }

        if (element.GetRaw(Ref) is { } references)
        {
            written.Set(Ref, Rewrite(references, Rewriting.References));
        }

        if (language is not null && !element.ContainsKey(PdfName.Lang))
        {
            written.Set(PdfName.Lang, language);
        }

        _ = _written.Add(item.Target);
        _copier.WriteAt(item.Target, written, _buffer);
    }

    /// <summary>
    /// Gives the element its identifier, renamed where an earlier part holds it; an element that holds one an earlier element
    /// of the part holds loses it, the identifier naming one element (ISO 32000-1, 14.7.2).
    /// </summary>
    private void Identify(PdfDictionary written, PdfDictionary element, PdfObjectId target)
    {
        var raw = element.GetRaw(ID);

        // An identifier object an earlier element holds is told by its number, never decoded again.
        if (raw is PdfReference reference && !_identifierObjects.Add(reference.Target()))
        {
            LoseIdentifier(written);
            return;
        }

        if (raw.AsString() is not { } text)
        {
            return;
        }

        var identifier = Encoding.Latin1.GetString(text.Bytes.Span);
        var renamed = _idRenames.TryGetValue(identifier, out var final);
        final ??= identifier;

        if (!_merge.Identifiers.TryAdd(final, target))
        {
            LoseIdentifier(written);
            return;
        }

        if (renamed)
        {
            written.Set(ID, new PdfString(Encoding.Latin1.GetBytes(final)));
        }
    }

    private void LoseIdentifier(PdfDictionary written)
    {
        _ = written.Remove(ID);
        _lostIdentifiers++;
    }

    /// <summary>What a value of an element is rewritten for.</summary>
    private enum Rewriting
    {
        /// <summary><c>/C</c>: the classes the part renamed under their new names.</summary>
        Classes,

        /// <summary><c>/A</c>: an attribute object, or an array of them.</summary>
        Attributes,

        /// <summary>One attribute object: its table headers.</summary>
        Attribute,

        /// <summary>A table attribute's <c>/Headers</c>.</summary>
        Headers,

        /// <summary><c>/Ref</c>: the elements that live.</summary>
        References,
    }

    /// <summary>
    /// Gives <paramref name="raw"/>, a value of an element, as the part writes it. An object of its own is rewritten once,
    /// whatever the number of elements that name it — written as an object of the output when it changes, carried as it is
    /// otherwise —, so that elements sharing one value cost it once, in time and in bytes.
    /// </summary>
    private PdfObject Rewrite(PdfObject raw, Rewriting kind)
    {
        if (raw is not PdfReference reference)
        {
            return RewriteValue(raw, kind);
        }

        var id = reference.Target();
        var done = _rewritten[(int)kind];

        if (done.TryGetValue(id, out var result))
        {
            return result;
        }

        var value = _copier.Read(id);
        var rewritten = RewriteValue(value, kind);
        result = raw;

        if (!ReferenceEquals(rewritten, value))
        {
            var target = _output.Writer.Reserve();
            _copier.WriteAt(target, rewritten, _buffer);
            result = PdfObjectCopier.Own(target);
        }

        done.Add(id, result);
        return result;
    }

    /// <summary>Rewrites <paramref name="value"/>, read, for <paramref name="kind"/>: itself when nothing changes.</summary>
    private PdfObject RewriteValue(PdfObject value, Rewriting kind) => kind switch
    {
        Rewriting.Classes => RenameClasses(value),
        Rewriting.Attributes => value is PdfArray array ? RewriteItems(array, Rewriting.Attribute) : RenameHeaders(value),
        Rewriting.Attribute => RenameHeaders(value),
        Rewriting.Headers => value is PdfArray headers ? KeepHeaders(headers) : value,
        _ => value is PdfArray references ? KeepLiving(references) : value,
    };

    /// <summary>Gives <c>/C</c> with each class the part renamed under its new name.</summary>
    private PdfObject RenameClasses(PdfObject classes)
    {
        switch (classes)
        {
            case PdfName name:
                return WrittenName(name, _classRenames, _classesWritten) ?? name;
            case PdfArray array:
                PdfArray? written = null;

                for (var i = 0; i < array.Count; i++)
                {
                    var item = array[i];
                    written = Changed(written, array, i, item.Resolved() is PdfName each && WrittenName(each, _classRenames, _classesWritten) is { } renamed ? renamed : item);
                }

                return written ?? array;
            default:
                return classes;
        }
    }

    /// <summary>Rewrites each item of <paramref name="array"/> for <paramref name="kind"/>: the array itself when none changes.</summary>
    private PdfArray RewriteItems(PdfArray array, Rewriting kind)
    {
        PdfArray? written = null;

        for (var i = 0; i < array.Count; i++)
        {
            written = Changed(written, array, i, Rewrite(array[i], kind));
        }

        return written ?? array;
    }

    /// <summary>
    /// Gives a table attribute object with its <c>/Headers</c> rewritten (<see cref="KeepHeaders"/>): an attribute object that
    /// changes is written directly where it stood.
    /// </summary>
    private PdfObject RenameHeaders(PdfObject value)
    {
        if (value is not PdfDictionary attribute || attribute.GetName(O) != Table || attribute.GetRaw(Headers) is not { } raw)
        {
            return value;
        }

        var headers = Rewrite(raw, Rewriting.Headers);

        if (ReferenceEquals(headers, raw))
        {
            return attribute;
        }

        var written = new PdfDictionary(attribute.Count);

        foreach (var (key, item) in attribute)
        {
            written.Set(key, item);
        }

        written.Set(Headers, headers);
        return written;
    }

    /// <summary>
    /// Gives <c>/Headers</c> with the identifiers the part renamed under their new names, and without those no element of the
    /// part that lives holds — which would otherwise name another part's element, or none.
    /// </summary>
    private PdfArray KeepHeaders(PdfArray headers)
    {
        PdfArray? written = null;

        for (var i = 0; i < headers.Count; i++)
        {
            var item = headers[i];
            PdfObject? header;

            // A header object that items share is read, and written renamed, once.
            if (item is PdfReference reference)
            {
                var id = reference.Target();

                if (!_headerItems.TryGetValue(id, out header))
                {
                    header = Header(item, item.Resolve(), shared: true);
                    _headerItems.Add(id, header);
                }
            }
            else
            {
                header = Header(item, item, shared: false);
            }

            written = Changed(written, headers, i, header);
        }

        return written ?? headers;
    }

    /// <summary>
    /// Gives a header, <paramref name="item"/> whose value is <paramref name="value"/>, as the part writes it: renamed — as an
    /// object of its own where it was <paramref name="shared"/> —, as it is, or null where no element of the part that lives
    /// holds it. What is no string is no identifier, and stays.
    /// </summary>
    private PdfObject? Header(PdfObject item, PdfObject? value, bool shared)
    {
        if (value is not PdfString text)
        {
            return item;
        }

        var identifier = Encoding.Latin1.GetString(text.Bytes.Span);

        if (_idRenames.TryGetValue(identifier, out var fresh))
        {
            var renamed = new PdfString(Encoding.Latin1.GetBytes(fresh));
            return shared ? PdfObjectCopier.Own(_copier.WriteDirect(renamed, _buffer)) : renamed;
        }

        return _ownIdentifiers.Contains(identifier) ? item : null;
    }

    /// <summary>
    /// Gives what <paramref name="name"/> is written as — its rename in <paramref name="renames"/>, or null for itself —,
    /// worked out once for each name, by instance.
    /// </summary>
    private static PdfName? WrittenName(PdfName name, Dictionary<string, string> renames, Dictionary<PdfName, PdfName?> written)
    {
        if (!written.TryGetValue(name, out var renamed))
        {
            renamed = renames.TryGetValue(name.Value, out var fresh) ? PdfName.Get(fresh) : null;
            written.Add(name, renamed);
        }

        return renamed;
    }

    /// <summary>Gives <c>/Ref</c> with the elements that live alone, which the copy writes as references to their numbers.</summary>
    private PdfArray KeepLiving(PdfArray references)
    {
        PdfArray? written = null;

        for (var i = 0; i < references.Count; i++)
        {
            var item = references[i];
            written = Changed(written, references, i, item is PdfReference { Id: var id } && _elements.ContainsKey(id) ? item : null);
        }

        return written ?? references;
    }

    /// <summary>
    /// Takes item <paramref name="at"/> of <paramref name="array"/> as <paramref name="replacement"/>, left out where null:
    /// the array is copied at its first change, and the copy, if any, given back.
    /// </summary>
    private static PdfArray? Changed(PdfArray? written, PdfArray array, int at, PdfObject? replacement)
    {
        if (written is null && !ReferenceEquals(replacement, array[at]))
        {
            written = new PdfArray(array.Count);

            for (var i = 0; i < at; i++)
            {
                written.Add(array[i]);
            }
        }

        if (written is not null && replacement is not null)
        {
            written.Add(replacement);
        }

        return written;
    }

    /// <summary>
    /// Gives the element <paramref name="kid"/> names, to write, when it lives and is met here first: an indirect one by its
    /// own number, claimed so that no other parent writes it, one written directly by its slot.
    /// </summary>
    private Writing? Living(PdfObject kid, PdfObjectId holder, int ordinal, int at, HashSet<PdfObjectId> visited)
    {
        if (kid is PdfReference { Id: var id })
        {
            return _elements.TryGetValue(id, out var target) && visited.Add(id) ? new Writing(null, target, id, 0, default, Top: false) : null;
        }

        if (kid is not PdfDictionary direct)
        {
            return null;
        }

        var slot = new Slot(holder, ordinal, at);
        return _directs.TryGetValue(slot.Key, out var written) ? new Writing(direct, written.Target, slot.Holder, written.Ordinal, default, Top: false) : null;
    }

    // ---- The rest of the root, and the parent tree ----

    /// <summary>Carries the classes the part defines, and its root's namespaces, lexicons and associated files.</summary>
    private void CarryRoot()
    {
        foreach (var (name, (key, defined)) in _classesDefined)
        {
            var renamed = _classRenames.GetValueOrDefault(name, name);

            if (!_merge.ClassMapWritten.ContainsKey(renamed))
            {
                _merge.ClassMapWritten.Add(renamed, (key, _copier.Carry(defined, _buffer)));
            }
        }

        foreach (var name in _classes)
        {
            var renamed = _classRenames.GetValueOrDefault(name, name);

            if (!_merge.ClassMapWritten.ContainsKey(renamed))
            {
                _ = _merge.PlainClasses.Add(renamed);
            }
        }

        Concatenate(Namespaces, _merge.NamespacesWritten);
        Concatenate(PronunciationLexicon, _merge.Lexicons);
        Concatenate(AF, _merge.AssociatedFiles);
    }

    private void Concatenate(PdfName key, PdfArray into)
    {
        if (_root.GetArray(key) is not { } items)
        {
            return;
        }

        foreach (var item in items)
        {
            var carried = _copier.Carry(item, _buffer);

            if (carried is not PdfNull)
            {
                into.Add(carried);
            }
        }
    }

    /// <summary>
    /// Writes the entries of the part's parent tree whose keys the copy met, under the output's keys: an element that lives
    /// as its number, one pruned as null; an entry whose element is pruned is left out.
    /// </summary>
    /// <returns>A step after each entry, whose array of elements may be written.</returns>
    private IEnumerable<bool> WriteParentTree()
    {
        // The entries the copy met are taken first, as the tree gives them, then written one a step.
        var read = new List<NumberTree.Entry>();
        var visitor = new ParentTreeVisitor(this, read);
        NumberTree.Read(_root.GetRaw(ParentTree), ref visitor);
        var entries = new List<NumberTree.Entry>();
        var written = new HashSet<int>(SeededComparer.Instance);

        foreach (var (key, raw) in read)
        {
            ParentEntry(key, raw, entries, written);
            yield return true;
        }

        entries.Sort(static (left, right) => left.Key.CompareTo(right.Key));
        _merge.ParentTreeEntries.AddRange(entries);
    }

    private void ParentEntry(long key, PdfObject raw, List<NumberTree.Entry> entries, HashSet<int> written)
    {
        // Each entry, kept or not, checks cancellation: the tree holds every page's of the document, not the part's alone.
        _copier.Check();

        if (!_keys.TryGetValue(key, out var mapped) || !written.Add(mapped))
        {
            return;
        }

        // An array of elements that keys share, as annotations of one element may, is written once.
        if (raw is PdfReference { Id: var shared } && _parentArrays.TryGetValue(shared, out var sharedArray))
        {
            entries.Add(new NumberTree.Entry(mapped, PdfObjectCopier.Own(sharedArray)));
            return;
        }

        var value = raw is PdfReference reference ? _copier.Read(reference.Id) : raw;

        if (value is PdfArray items)
        {
            var array = new PdfArray(items.Count);

            foreach (var item in items)
            {
                array.Add(item is PdfReference { Id: var id } && _elements.TryGetValue(id, out var target) ? PdfObjectCopier.Own(target) : PdfNull.Instance);
            }

            var arrayId = _output.Writer.Reserve();
            _output.Writer.WriteObject(arrayId, array, BalancedPageTree.OwnNumbers.Instance, _output.ObjectStreams);
            entries.Add(new NumberTree.Entry(mapped, PdfObjectCopier.Own(arrayId)));

            if (raw is PdfReference { Id: var source })
            {
                _parentArrays.Add(source, arrayId);
            }
        }
        else if (raw is PdfReference { Id: var elementId } && _elements.TryGetValue(elementId, out var element))
        {
            entries.Add(new NumberTree.Entry(mapped, PdfObjectCopier.Own(element)));
        }
    }

    // ---- Language and the report ----

    /// <summary>
    /// Gives the language the part's top-level elements take: its own where it differs from the output's, the empty string
    /// — an unknown language — where it has none and the output has one; null where they agree.
    /// </summary>
    private PdfObject? Language()
    {
        var raw = _source.Catalog.GetRaw(PdfName.Lang);
        var own = raw.AsText();

        if (string.Equals(own, _merge.Language, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return raw is null ? new PdfString(ReadOnlyMemory<byte>.Empty) : _copier.Carry(raw, _buffer);
    }

    private void Report()
    {
        if (_prunedElements > 0 || _prunedItems > 0)
        {
            _output.Report(
                PdfOperationCode.StructurePruned,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{_prunedElements} structure element(s) and {_prunedItems} content item(s) of the part lay only on pages it does not give: they were left out of the structure written."),
                _source.Reported);
        }

        if (_repaired > 0 || _lostIdentifiers > 0)
        {
            var kids = _repaired == 0 ? string.Empty : string.Create(
                CultureInfo.InvariantCulture,
                $" It listed {_repaired} kid(s), or arrays of kids, met already — under another parent, or above itself — or that were neither an element nor content: each was left out, an element written once, under the parent met first.");
            var identifiers = _lostIdentifiers == 0 ? string.Empty : string.Create(
                CultureInfo.InvariantCulture,
                $" {_lostIdentifiers} element(s) held an identifier an earlier element of the part holds: each lost it.");
            _output.Report(PdfOperationCode.StructureRepaired, $"The part's structure tree was repaired.{kids}{identifiers}", _source.Reported);
        }
    }

    // ---- Shared by both walks ----

    private enum Kind
    {
        Content,
        ContentLeftOut,
        Element,
        Other,
    }

    /// <summary>
    /// Classifies <paramref name="kid"/> of an element whose page is <paramref name="place"/>: content that stays — a marked
    /// content identifier, a marked-content or object reference on a page the part gives or on none the copy names —, content
    /// on a page left out, an element, or what is none of them. The root's kids are elements only.
    /// </summary>
    private Kind Classify(PdfObject kid, Place place, bool root, out PdfDictionary? element)
    {
        var value = kid is PdfReference reference ? _copier.Read(reference.Id) : kid;
        element = value as PdfDictionary;

        switch (value)
        {
            case PdfInteger when !root:
                return place == Place.Excluded ? Kind.ContentLeftOut : Kind.Content;
            case PdfDictionary dictionary when dictionary.GetName(PdfName.Type) == MarkedContentReference:
                return root ? Kind.Other : Lives(PlaceOf(dictionary.GetRaw(Pg), out _), place);
            case PdfDictionary dictionary when dictionary.GetName(PdfName.Type) == ObjectReference:
                return root ? Kind.Other : Lives(ObjectPlace(dictionary), place);
            case PdfDictionary dictionary when !Structural(dictionary):
                // A page, a node of a tree, the catalog or a root is no element: copied as one, it would carry what it leads to.
                // Each names another type, or, untyped, no structure type, which an element always does.
                return Kind.Other;
            case PdfDictionary:
                return kid is PdfReference { Id: var id } && _copier.IsPage(id) ? Kind.Other : Kind.Element;
            default:
                return Kind.Other;
        }

        static Kind Lives(Place own, Place element) =>
            (own == Place.None ? element : own) == Place.Excluded ? Kind.ContentLeftOut : Kind.Content;
    }

    /// <summary>
    /// Tells whether <paramref name="dictionary"/> may be a structure element: of type <c>/StructElem</c>, or of none and
    /// naming a structure type, as an element always does.
    /// </summary>
    private static bool Structural(PdfDictionary dictionary) =>
        dictionary.GetName(PdfName.Type) is { } type ? type == StructElem : dictionary.ContainsKey(S);

    /// <summary>The page an object reference names: its own <c>/Pg</c>, or the page its object, an annotation, says it is on.</summary>
    private Place ObjectPlace(PdfDictionary reference)
    {
        var own = PlaceOf(reference.GetRaw(Pg), out _);

        if (own != Place.None || reference.GetRaw(Obj) is not PdfReference target)
        {
            return own;
        }

        return _copier.Read(target.Id) is PdfDictionary annotation && annotation.GetRaw(P) is PdfReference page
            ? PlaceOf(page, out _)
            : Place.None;
    }

    /// <summary>
    /// Where <paramref name="raw"/>, a <c>/Pg</c>, places content: on a page the part gives, on one it leaves out — a page of
    /// the tree, or a page dictionary the tree no longer holds, which the copy must not reach —, or on none the copy names.
    /// </summary>
    private Place PlaceOf(PdfObject? raw, out PdfObjectId target)
    {
        target = default;

        return raw switch
        {
            null => Place.None,
            PdfReference reference when _copier.TryGetPage(reference.Id, out target) => Place.Kept,
            PdfReference reference when _copier.IsPage(reference.Id) || IsPage(_copier.Read(reference.Id)) => Place.Excluded,
            _ => Place.Unknown,
        };

        static bool IsPage(PdfObject value) => value is PdfDictionary dictionary && dictionary.GetName(PdfName.Type) == PdfName.Page;
    }

    private static PdfObjectId IdOf(PdfObject kid) => kid is PdfReference reference ? reference.Id : default;

    /// <summary>
    /// The kids of an element as it writes them: an array's items, or the one value it gives instead; in a list each call
    /// fills anew, read before the next. <paramref name="container"/> is the number of the array when it is an object of its
    /// own, which the elements written directly in it are numbered by.
    /// </summary>
    private List<PdfObject> Kids(PdfDictionary element, out PdfObjectId container)
    {
        _scratch.Clear();
        container = default;
        var raw = element.GetRaw(K);

        switch (raw is PdfReference reference ? _copier.Read(reference.Id) : raw)
        {
            case PdfArray array:
                container = IdOf(raw!);
                _scratch.AddRange(array);
                break;
            case null or PdfNull:
                break;
            default:
                _scratch.Add(raw!);
                break;
        }

        return _scratch;
    }


    private static void Reverse<TItem>(Stack<TItem> stack, int start)
    {
        var count = stack.Count - start;

        if (count < 2)
        {
            return;
        }

        var items = new TItem[count];

        for (var i = 0; i < count; i++)
        {
            items[i] = stack.Pop();
        }

        foreach (var item in items)
        {
            stack.Push(item);
        }
    }

    private static string Renamed(string name, Dictionary<string, string> renames) => renames.GetValueOrDefault(name, name);

    /// <summary>
    /// Gives <paramref name="identifier"/>, a name or an identifier, as a message prints it: its bytes outside printable ASCII
    /// as <c>#XX</c>, and no more than <see cref="PrintedLength"/> of them — a longer one's first and last, around an
    /// ellipsis, so that a renamed one shows its suffix —, so that a report grows with what was renamed, not with its length.
    /// </summary>
    private static string Printable(string identifier)
    {
        var builder = new StringBuilder(PrintedLength + 3);

        if (identifier.Length <= PrintedLength)
        {
            Append(builder, identifier);
        }
        else
        {
            Append(builder, identifier.AsSpan(0, PrintedLength - PrintedEnd));
            Append(builder.Append("..."), identifier.AsSpan(identifier.Length - PrintedEnd));
        }

        return builder.ToString();

        static void Append(StringBuilder builder, ReadOnlySpan<char> text)
        {
            foreach (var character in text)
            {
                _ = character is >= ' ' and <= '~' ? builder.Append(character) : builder.Append(CultureInfo.InvariantCulture, $"#{(int)character:X2}");
            }
        }
    }

    private static IEnumerable<PdfName> ClassNames(PdfObject? classes)
    {
        switch (classes.Resolved())
        {
            case PdfName name:
                yield return name;
                break;
            case PdfArray array:
                foreach (var item in array)
                {
                    if (item.Resolved() is PdfName each)
                    {
                        yield return each;
                    }
                }

                break;
        }
    }

    /// <summary>
    /// Where an element written directly stands: kid <see cref="At"/> of its parent, the element of ordinal
    /// <see cref="Parent"/> in object <see cref="Holder"/> — 0 for the indirect element itself, a number of the first walk's
    /// for one written directly in it, unique in the part. Both walks name it alike, so that the second finds the number the
    /// first gave, in memory that follows the elements, not their depth.
    /// </summary>
    private readonly record struct Slot(PdfObjectId Holder, int Parent, int At)
    {
        /// <summary>
        /// Gives the element at <paramref name="holder"/> and <paramref name="ordinal"/> as one number, a key of the seeded
        /// tables: an object's number names it, as the reader holds one generation of each.
        /// </summary>
        public static long Place(PdfObjectId holder, int ordinal) => ((long)holder.Number << 32) | (uint)ordinal;

        /// <summary>Gets the slot as a key of the seeded tables.</summary>
        public (long, int) Key => (Place(Holder, Parent), At);
    }

    /// <summary>
    /// An element of the first walk to enter — one written directly, at its slot, or an indirect one by its number —, or the
    /// mark that its kids are done.
    /// </summary>
    private readonly record struct Pending(PdfDictionary? Direct, PdfObjectId Id, Slot Slot, int Frame, bool Exit);

    /// <summary>
    /// An element of the first walk whose kids are being walked: the object that holds it — itself when indirect — and its
    /// ordinal there, 0 when indirect.
    /// </summary>
    private readonly record struct Frame(PdfObjectId Id, PdfObjectId Holder, int Ordinal, Slot Slot, Place Place, int Parent, PdfDictionary? Element)
    {
        public bool Lives { get; init; }

        public bool Empty { get; init; }
    }

    /// <summary>
    /// An element of the second walk to write — one written directly, or an indirect one by its number, its holder —, its
    /// ordinal in its holder, its number and its parent's.
    /// </summary>
    private readonly record struct Writing(PdfDictionary? Direct, PdfObjectId Target, PdfObjectId Holder, int Ordinal, PdfObjectId Parent, bool Top);

    /// <summary>Lists each element the part's parent tree names that the tree does not reach, once, in the tree's order.</summary>
    private readonly struct DetachedFinder(StructurePart part, List<PdfObjectId> candidates, HashSet<PdfObjectId> visited, HashSet<PdfObjectId> listed, HashSet<PdfObjectId> read) : NumberTree.IVisitor
    {
        public bool Visit(long key, PdfObject value)
        {
            part._copier.Check();

            // An object entries share, as an array of elements keys share, is read once, whatever the number of keys.
            if (value is PdfReference reference && !read.Add(reference.Target()))
            {
                return true;
            }

            // An entry names an element, or an array of them — an object of its own, or written directly.
            if ((value is PdfReference { Id: var id } ? part._copier.Read(id) : value) is PdfArray items)
            {
                foreach (var item in items)
                {
                    List(item);
                }
            }
            else
            {
                List(value);
            }

            return true;
        }

        private void List(PdfObject item)
        {
            // By the number written, as the walks enter an element.
            if (item is PdfReference { Id: var id } && !visited.Contains(id) && listed.Add(id))
            {
                candidates.Add(id);
            }
        }
    }

    /// <summary>Hands the entries of the part's parent tree to <see cref="ParentEntry"/>.</summary>
    private readonly struct ParentTreeVisitor(StructurePart part, List<NumberTree.Entry> entries) : NumberTree.IVisitor
    {
        public bool Visit(long key, PdfObject value)
        {
            // Each entry checks cancellation: the tree holds every page's of the document, not the part's alone.
            part._copier.Check();

            // Only the entries whose keys the copy met: no key is taken while they are written.
            if (part._keys.ContainsKey(key))
            {
                entries.Add(new NumberTree.Entry(key, value));
            }

            return true;
        }
    }
}
