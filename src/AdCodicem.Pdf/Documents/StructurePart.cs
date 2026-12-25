using System.Globalization;
using System.Runtime.InteropServices;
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
/// <b>From the document's index.</b> What the document's structure holds is worked out once for every part that gives the
/// document (<see cref="StructureIndex"/>, #944); a part derives what it keeps from its own pages. Before a page is copied
/// (<see cref="Prepare"/>), the content each page the part gives holds, and the content on no page the copy can name, make
/// the elements that list it live, and those above them; so do the elements that list nothing and name no page left out.
/// The time follows those elements and their ancestors, never the tree. The elements that live are read then, each once, in
/// the order the walk of the tree left them, and given their numbers, which the copier maps references to them to
/// (<see cref="PdfObjectCopier.Premap"/>); each that does not, and the root, map to nothing
/// (<see cref="PdfObjectCopier.UseExclusion"/>): a value of a page that points into the tree never leads the copy up its
/// <c>/P</c>. Once the pages are copied (<see cref="Collect"/>), the elements that live are written down from the root, each
/// under the parent the walk met it under first, its <c>/K</c> the kids that live and the content kept, in the order it
/// lists them, its <c>/P</c> and <c>/Pg</c> rewritten; the parent tree's entries the copy met keys for are written last, each
/// element pruned in them read as null. An element the parent tree names that the tree does not reach — as LiveCycle writes a
/// widget's <c>Form</c> element — is written as the source holds it, outside the tree, so that the content and the
/// annotations it holds keep their element.
/// </para>
/// <para>
/// <b>Bounds.</b> The index's walk bounds the elements and their kids (<see cref="StructureIndex"/>). The elements written
/// are read down paths of the tree that lives, an element written directly found again by its place among its parent's
/// kids, read once a walk for all of them, so that what is held follows the depth of the tree and the widths along one
/// path, and what is read the elements kept; each step checks the operation's cancellation. An element that lives is read whole, its own kids' array with it where it writes them directly, which
/// lists every kid of its, however few a part keeps: what a part reads follows the elements it keeps and their size, never
/// the kids' objects of an element.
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
internal sealed class StructurePart : PdfObjectCopier.IStructureKeys, PdfObjectCopier.IExclusion
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName C = PdfName.Get("C");
    private static readonly PdfName ClassMap = PdfName.Get("ClassMap");
    private static readonly PdfName Headers = PdfName.Get("Headers");
    private static readonly PdfName ID = PdfName.Get("ID");
    private static readonly PdfName Title = PdfName.Get("T");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Namespaces = PdfName.Get("Namespaces");
    private static readonly PdfName NS = PdfName.Get("NS");
    private static readonly PdfName O = PdfName.Get("O");
    private static readonly PdfName P = PdfName.Get("P");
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
    private readonly StructureIndex _index;

    /// <summary>The number given to each indirect element that lives.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _elements = [];

    /// <summary>The elements of the index that live, each with its number once given.</summary>
    private readonly Dictionary<int, PdfObjectId> _living = new(SeededComparer.Instance);

    /// <summary>The kids of each element that live, in the order it lists them.</summary>
    private readonly Dictionary<int, List<int>> _children = new(SeededComparer.Instance);

    /// <summary>The places, among each element's kids, of the content it keeps, in the order it lists them.</summary>
    private readonly Dictionary<int, List<int>> _kept = new(SeededComparer.Instance);

    /// <summary>The elements that live the root lists, in its order.</summary>
    private readonly List<int> _tops = [];

    /// <summary>
    /// The elements the parent tree names that the tree does not reach, as roots of their own, that live, in the order the
    /// index's walk entered them: written outside the tree, as the source holds them, so that the content and annotations
    /// they hold keep their element.
    /// </summary>
    private readonly List<int> _held = [];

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
    private readonly Func<string, bool> _typeTaken;
    private readonly Func<string, bool> _classTaken;
    private readonly Func<string, bool> _identifierTaken;

    private Dictionary<string, string>? _roleMap;
    private Dictionary<string, PdfObject>? _classMap;
    private PdfObject? _language;
    private PdfObjectId _part;
    private int _prunedElements;
    private int _prunedItems;
    private int _lostIdentifiers;

    /// <summary>The items of the parent tree's entries the copy keeps that named an element of an old tree, which no part writes.</summary>
    private int _staleItems;

    /// <summary>Builds the copy of <paramref name="part"/>'s structure into <paramref name="merge"/>'s, from <paramref name="index"/>, its document's.</summary>
    public StructurePart(StructureMerge merge, in CatalogPart part, CatalogOutput output, StructureIndex index)
    {
        _merge = merge;
        _source = part.Source;
        _copier = part.Copier;
        _buffer = part.Buffer;
        _output = output;
        _index = index;
        var raw = _source.Catalog.GetRaw(PdfName.StructTreeRoot);
        _rootId = StructureIndex.RootId(raw);
        _root = raw.AsDictionary()!;
        _typeTaken = TypeTaken;
        _classTaken = ClassTaken;
        _identifierTaken = IdentifierTaken;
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

    /// <inheritdoc/>
    public bool Excludes(PdfObjectId source) => _index.Walked(source) && !_elements.ContainsKey(source);

    /// <summary>
    /// Readies the copy before the part's pages are copied: works out which elements live, gives them their numbers, and the
    /// renames the part's types and identifiers take.
    /// </summary>
    public void Prepare()
    {
        Live();
        _copier.UseExclusion(this);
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

    // ---- What lives ----

    /// <summary>
    /// Works out the elements that live from the part's pages — the content they hold, the elements that list nothing and
    /// name them —, and from what every part keeps; then reads each, its kids first, to give it its number and note what it
    /// names.
    /// </summary>
    private void Live()
    {
        var kept = 0;

        // The index is in memory: what follows reads nothing of the file until the elements that live are read, each a step.
        foreach (var page in _copier.SourcePages)
        {
            var items = _index.ContentOn(page);
            kept += items.Count;

            foreach (var item in items)
            {
                Keep(item);
            }

            foreach (var node in _index.EmptyOn(page))
            {
                Lives(node);
            }
        }

        foreach (var item in _index.ContentNowhere)
        {
            Keep(item);
        }

        foreach (var node in _index.EmptyNowhere)
        {
            Lives(node);
        }

        _prunedItems = _index.PageItems - kept;
        _prunedElements = _index.Count - _living.Count;

        // In the order the walk entered them, each element after its parent and its earlier siblings: each list follows the
        // order its element lists its kids in.
        var living = new List<int>(_living.Keys);
        living.Sort();

        foreach (var node in living)
        {
            var parent = _index.ParentOf(node);

            if (parent >= 0)
            {
                List(_children, parent).Add(node);
            }
            else
            {
                (_index.IsDetached(node) ? _held : _tops).Add(node);
            }
        }

        // A page given before another it follows in the source, or content on no page, lists an element's content out of order.
        foreach (var (_, places) in _kept)
        {
            places.Sort();
        }

        // Numbers are given in the order the walk left the elements, its kids first, as the tree first and then the elements
        // held outside it: the order the output's objects take, whatever the pages the part gives.
        Number(_tops);
        Number(_held);
    }

    /// <summary>Keeps <paramref name="item"/>: its element lives, and lists it.</summary>
    private void Keep(StructureIndex.Item item)
    {
        Lives(item.Node);
        List(_kept, item.Node).Add(item.At);
    }

    /// <summary>
    /// Makes <paramref name="node"/> live, and the elements above it: the climb ends at the first that lives already, so that
    /// each element is climbed through once in the part, a step checked each.
    /// </summary>
    private void Lives(int node)
    {
        while (node >= 0 && _living.TryAdd(node, default))
        {
            _copier.Check();
            node = _index.ParentOf(node);
        }
    }

    /// <summary>Gives the list <paramref name="lists"/> holds for <paramref name="node"/>, added empty where it holds none.</summary>
    private static List<int> List(Dictionary<int, List<int>> lists, int node)
    {
        ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(lists, node, out _);
        return list ??= [];
    }

    /// <summary>Gives each element under <paramref name="roots"/> that lives its number, its kids first, and notes what it names.</summary>
    private void Number(List<int> roots)
    {
        foreach (var (node, element, leaving) in Forest(roots))
        {
            if (!leaving)
            {
                continue;
            }

            var target = _output.Writer.Reserve();
            _living[node] = target;

            var id = _index.IdOf(node);

            if (id != default)
            {
                _elements.Add(id, target);
                _copier.Premap(id, target);
            }

            Note(element);
        }
    }

    /// <summary>
    /// Walks the elements that live under <paramref name="roots"/>, in order, each kid after its parent: a step as each is
    /// entered, read, and one as it is left, its kids done. The path holds the elements read down to the one entered, and
    /// the kids of each, read once the first of them written directly is entered, as such an element is read in its parent:
    /// an array of kids that is an object of its own is read once for all its kids, however many the reader's cache let go
    /// of it in between.
    /// </summary>
    private IEnumerable<(int Node, PdfDictionary Element, bool Leaving)> Forest(List<int> roots)
    {
        var path = new List<Frame>();
        PdfObject? tops = null;

        foreach (var root in roots)
        {
            var element = ElementOf(root, _root, ref tops);
            path.Add(new Frame(root, element, _children.GetValueOrDefault(root), 0));
            yield return (root, element, false);

            while (path.Count > 0)
            {
                _copier.Check();
                var frame = path[^1];

                if (frame.Children is { } children && frame.Next < children.Count)
                {
                    var child = children[frame.Next];
                    var kids = frame.Kids;
                    var kid = ElementOf(child, frame.Element, ref kids);
                    path[^1] = frame with { Next = frame.Next + 1, Kids = kids };
                    path.Add(new Frame(child, kid, _children.GetValueOrDefault(child), 0));
                    yield return (child, kid, false);
                    continue;
                }

                path.RemoveAt(path.Count - 1);
                yield return (frame.Node, frame.Element, true);
            }
        }
    }

    /// <summary>
    /// Reads element <paramref name="node"/>: by its number, or, written directly, as the kid of <paramref name="parent"/> it
    /// is — the root for an element the root lists —, in <paramref name="kids"/>, the parent's kids, read here the first time.
    /// </summary>
    /// <exception cref="ArgumentException">The element is not where the index found it: the part's document changed.</exception>
    private PdfDictionary ElementOf(int node, PdfDictionary parent, ref PdfObject? kids)
    {
        var id = _index.IdOf(node);

        if (id != default)
        {
            return _copier.Read(id) as PdfDictionary ?? throw PageAssemblyWriter.Changed("a structure element is gone");
        }

        // The walk took the kid there for an element written directly: the same file reads the same there, and an opening
        // of another file is told.
        kids ??= parent.GetRaw(K) is PdfReference reference ? _copier.Read(reference.Id) : parent.GetRaw(K);
        var at = _index.AtOf(node);
        var kid = kids is PdfArray array ? (uint)at < (uint)array.Count ? array[at] : null : kids;
        return kid as PdfDictionary ?? throw PageAssemblyWriter.Changed("a structure element is gone");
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
            if (_merge.Identifiers.ContainsKey(identifier) || _merge.DocumentHolds(identifier))
            {
                var fresh = StructureMerge.Fresh(identifier, _merge.IdentifierSuffixes, _identifierTaken);
                _ = _chosenIdentifiers.Add(fresh);
                _idRenames[identifier] = fresh;
                ReportIdentifier(identifier, fresh, "an earlier part's element holds it");
            }
        }
    }

    private bool IdentifierTaken(string candidate) =>
        _merge.Identifiers.ContainsKey(candidate) || _merge.DocumentHolds(candidate) || _ownIdentifiers.Contains(candidate) ||
        _chosenIdentifiers.Contains(candidate);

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
        var parent = default(PdfObjectId);

        if (_tops.Count > 0)
        {
            parent = Parent(out var language);
            LanguageCarried = _language is not null && !_merge.Single;

            if (_part != default)
            {
                _merge.TopElements.Add(_part);
            }
            else
            {
                foreach (var top in _tops)
                {
                    _merge.TopElements.Add(_living[top]);
                }
            }

            foreach (var step in Write(_tops, parent, held: false, language))
            {
                yield return step;
            }

            if (_part != default)
            {
                WritePart(_part);
            }
        }

        // An element outside the tree that names the root as its parent names where the part's top-level elements go.
        foreach (var step in Write(_held, parent != default ? parent : _merge.Single ? _merge.Root : _merge.DocumentElement, held: true))
        {
            yield return step;
        }
    }

    /// <summary>
    /// Writes the elements under <paramref name="roots"/>, each before its kids: a top-level one under
    /// <paramref name="parent"/>, taking <paramref name="language"/>; one <paramref name="held"/> outside the tree, as the
    /// source holds it — no parent lists it —, with its <c>/P</c> where it names an element written, or
    /// <paramref name="parent"/> where it names the root, and the part's language where it differs from the output's.
    /// </summary>
    /// <returns>A step after each element written.</returns>
    private IEnumerable<bool> Write(List<int> roots, PdfObjectId parent, bool held, PdfObject? language = null)
    {
        foreach (var (node, element, leaving) in Forest(roots))
        {
            if (leaving)
            {
                continue;
            }

            var above = _index.ParentOf(node);

            if (above >= 0)
            {
                WriteElement(node, element, _living[above]);
            }
            else if (!held)
            {
                WriteElement(node, element, parent, language);
            }
            else
            {
                // The parent named by the object its chain of references ends at, as the root and the elements are known: the
                // number written is tried first, unread, and a chain followed only where it names neither.
                var named = element.GetRaw(P) is PdfReference reference ? Parent(reference, parent) : default;
                LanguageCarried |= _language is not null && !_merge.Single;
                WriteElement(node, element, named, _merge.Single ? null : SharedLanguage());
            }

            yield return true;
        }
    }

    /// <summary>Gives what <paramref name="reference"/>, an element's <c>/P</c>, names in the output: <paramref name="root"/> for the root.</summary>
    private PdfObjectId Parent(PdfReference reference, PdfObjectId root)
    {
        var id = reference.Id;

        if (id != _rootId && !_elements.ContainsKey(id))
        {
            id = reference.Target();
        }

        return id == _rootId ? root : _elements.GetValueOrDefault(id);
    }

    private void WritePart(PdfObjectId part)
    {
        var element = new PdfDictionary(7);
        element.Set(PdfName.Type, StructElem);
        element.Set(S, PartType);
        _merge.SetNamespace(element, _output);
        element.Set(P, PdfObjectCopier.Own(_merge.DocumentElement));

        if (_source.Title is { Length: > 0 } title)
        {
            element.Set(Title, PdfString.FromText(title));
        }

        if (_language is not null)
        {
            element.Set(PdfName.Lang, _language);
        }

        var kids = new PdfArray(_tops.Count);

        foreach (var top in _tops)
        {
            kids.Add(PdfObjectCopier.Own(_living[top]));
        }

        element.Set(K, kids);
        _copier.WriteAt(part, element, _buffer);
    }

    /// <summary>
    /// Writes element <paramref name="node"/>, read as <paramref name="element"/>, under <paramref name="parent"/>: its kids
    /// that live and the content it keeps, in the order it lists them; its page through the page map; its type, classes and
    /// identifier renamed.
    /// </summary>
    private void WriteElement(int node, PdfDictionary element, PdfObjectId parent, PdfObject? language = null)
    {
        var target = _living[node];
        var kidsRaw = element.GetRaw(K);
        var children = _children.GetValueOrDefault(node);
        var places = _kept.GetValueOrDefault(node);
        var childCount = children?.Count ?? 0;
        var placeCount = places?.Count ?? 0;
        var kept = new PdfArray(childCount + placeCount);

        // The content kept is the kid the element lists there, as it lists it: its array's item, or the one value it gives.
        var listed = placeCount == 0 ? null : (kidsRaw is PdfReference reference ? _copier.Read(reference.Id) : kidsRaw) as PdfArray;
        var c = 0;
        var p = 0;

        while (c < childCount || p < placeCount)
        {
            if (p == placeCount || (c < childCount && _index.AtOf(children![c]) < places![p]))
            {
                kept.Add(PdfObjectCopier.Own(_living[children![c++]]));
            }
            else
            {
                // A kid the index placed where this opening of the document has none tells the document changed.
                var at = places![p++];
                var item = listed is not null ? (uint)at < (uint)listed.Count ? listed[at] : null : kidsRaw;
                kept.Add(item ?? throw PageAssemblyWriter.Changed("a structure element's content is gone"));
            }
        }

        var written = new PdfDictionary(element.Count + 2);

        foreach (var (key, value) in element)
        {
            written.Set(key, value);
        }

        if (parent == default)
        {
            _ = written.Remove(P);
        }
        else
        {
            written.Set(P, PdfObjectCopier.Own(parent));
        }

        if (kept.Count == 0)
        {
            _ = written.Remove(K);
        }
        else
        {
            written.Set(K, kept.Count == 1 && !_index.IsListed(node) ? kept[0] : kept);
        }

        if (element.GetRaw(Pg) is PdfReference page && _copier.TryGetPage(page.Id, out var pageTarget))
        {
            written.Set(Pg, PdfObjectCopier.Own(pageTarget));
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

        Identify(written, element, target);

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

        _copier.WriteAt(target, written, _buffer);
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

        if (_merge.DocumentHolds(final) || !_merge.Identifiers.TryAdd(final, target))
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
    /// Writes the entries of the part's parent tree whose keys the copy met, under the output's keys, in the order the tree
    /// gives them: an element that lives as its number, one pruned as null; an entry whose element is pruned is left out.
    /// </summary>
    /// <returns>A step after each entry, whose array of elements may be written.</returns>
    private IEnumerable<bool> WriteParentTree()
    {
        var met = new List<(long Key, int Mapped, StructureIndex.Entry Entry)>();

        foreach (var (key, mapped) in _keys)
        {
            if (_index.TryGetEntry(key, out var entry))
            {
                met.Add((key, mapped, entry));
            }
        }

        met.Sort(static (left, right) => left.Entry.Rank.CompareTo(right.Entry.Rank));
        var entries = new List<NumberTree.Entry>(met.Count);

        // The entries are the index's: the loop reads nothing of the file, and the keys met follow the objects copied.
        foreach (var (_, mapped, entry) in met)
        {
            ParentEntry(mapped, entry, entries);
            yield return true;
        }

        entries.Sort(static (left, right) => left.Key.CompareTo(right.Key));
        _merge.ParentTreeEntries.AddRange(entries);
    }

    private void ParentEntry(int mapped, StructureIndex.Entry entry, List<NumberTree.Entry> entries)
    {
        // An array of elements that keys share, as annotations of one element may, is written once.
        if (entry.Shared != default && _parentArrays.TryGetValue(entry.Shared, out var sharedArray))
        {
            entries.Add(new NumberTree.Entry(mapped, PdfObjectCopier.Own(sharedArray)));
            return;
        }

        if (entry.Items is { } items)
        {
            var array = new PdfArray(items.Length);

            // The index is read once for a split's parts, and every page may name one array: each part writes it whole.
            _output.Settings.Reads?.CountNodes(items.Length);

            // An item that refers to no object reads as default, which no element is: no object has number 0.
            foreach (var item in items)
            {
                if (_elements.TryGetValue(item, out var target))
                {
                    array.Add(PdfObjectCopier.Own(target));
                    continue;
                }

                array.Add(PdfNull.Instance);
                _staleItems += _index.IsStale(item) ? 1 : 0;
            }

            var arrayId = _output.Writer.Reserve();
            _output.Writer.WriteObject(arrayId, array, BalancedPageTree.OwnNumbers.Instance, _output.ObjectStreams);
            entries.Add(new NumberTree.Entry(mapped, PdfObjectCopier.Own(arrayId)));

            if (entry.Shared != default)
            {
                _parentArrays.Add(entry.Shared, arrayId);
            }
        }
        else if (_elements.TryGetValue(entry.Shared, out var element))
        {
            entries.Add(new NumberTree.Entry(mapped, PdfObjectCopier.Own(element)));
        }
        else
        {
            _staleItems += _index.IsStale(entry.Shared) ? 1 : 0;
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

        if (_index.Repaired > 0 || _lostIdentifiers > 0 || _staleItems > 0)
        {
            var kids = _index.Repaired == 0 ? string.Empty : string.Create(
                CultureInfo.InvariantCulture,
                $" It listed {_index.Repaired} kid(s), or arrays of kids, met already — under another parent, or above itself — or that were neither an element nor content: each was left out, an element written once, under the parent met first.");
            var identifiers = _lostIdentifiers == 0 ? string.Empty : string.Create(
                CultureInfo.InvariantCulture,
                $" {_lostIdentifiers} element(s) held an identifier an earlier element of the part holds: each lost it.");
            var stale = _staleItems == 0 ? string.Empty : string.Create(
                CultureInfo.InvariantCulture,
                $" Its parent tree named, in {_staleItems} place(s) a page or an object copied keys, an element of a structure tree the catalog no longer names, which an earlier save left behind: each reads null.");
            _output.Report(PdfOperationCode.StructureRepaired, $"The part's structure tree was repaired.{kids}{identifiers}{stale}", _source.Reported);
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
    /// An element on the path of <see cref="Forest"/>: read, with its kids that live, the next to enter, and its kids as it
    /// lists them, once one written directly was read there.
    /// </summary>
    private readonly record struct Frame(int Node, PdfDictionary Element, List<int>? Children, int Next, PdfObject? Kids = null);
}
