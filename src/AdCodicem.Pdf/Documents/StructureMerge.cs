using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The merge of the parts' logical structure (M06, slice 9; ADR 17): the catalog's <c>/StructTreeRoot</c>, <c>/MarkInfo</c>
/// and <c>/Lang</c>, under the assembly's <see cref="PdfStructurePolicy"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The tree written.</b> A document of several parts gets a structure root holding a <c>Document</c> element, under which
/// each tagged part's top-level elements go — under a <c>Part</c> element of their own (<see cref="PdfStructurePolicy.Nest"/>),
/// or directly (<see cref="PdfStructurePolicy.Keep"/>). A document of one part keeps its structure's shape. Each part's
/// elements are copied by <see cref="StructurePart"/>, which prunes what lay only on pages the part does not give.
/// </para>
/// <para>
/// <b>A document given as several parts.</b> What a document's structure holds is worked out once
/// (<see cref="StructureIndex"/>), by the first of its parts copied, and shared by the others, each deriving from it what its
/// own pages keep; it is let go once the document's last part is copied (#944).
/// </para>
/// <para>
/// <b>What the parts share.</b> The parent tree's keys are given in the order the copy meets them, one run across the
/// volume, so that no part's keys can reach another's; <c>/ParentTreeNextKey</c> follows the last. The role map, the class
/// map and the identifiers of the elements are unioned, a later part's name renamed where an earlier part means another
/// thing by it; the namespaces, pronunciation lexicons and associated files of the roots are concatenated.
/// </para>
/// <para>
/// <b>Language.</b> The output's <c>/Lang</c> is the base part's. A part whose language differs gives it to its <c>Part</c>
/// element, or, under <see cref="PdfStructurePolicy.Keep"/>, to each of its top-level elements that names none: a part with
/// none gives the empty string, which ISO 32000-1 (14.9.2.1) reads as an unknown language, rather than the base's. A part
/// none of whose elements is written — its structure dropped, absent or pruned whole — takes the base's language: where its
/// catalog names another, that <c>/Lang</c> is reported left out (<see cref="PdfOperationCode.CatalogEntryDropped"/>), as a
/// key of the catalog no merge carries is; where it names none, there is no key to report.
/// </para>
/// <para>
/// <b>Untagged parts.</b> In a volume where a part is tagged, an untagged part's content is outside the structure, the output
/// stays marked, and the part is reported (<see cref="PdfOperationCode.UntaggedPart"/>); its keys into a parent tree are left
/// out, as there is none for them. Under <see cref="PdfStructurePolicy.Drop"/> nothing of the structure is written.
/// </para>
/// </remarks>
internal sealed class StructureMerge(PdfStructurePolicy policy) : CatalogMerge
{
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName ClassMap = PdfName.Get("ClassMap");
    private static readonly PdfName DocumentType = PdfName.Get("Document");
    private static readonly PdfName IDTree = PdfName.Get("IDTree");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Marked = PdfName.Get("Marked");
    private static readonly PdfName Namespaces = PdfName.Get("Namespaces");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName ParentTreeNextKey = PdfName.Get("ParentTreeNextKey");
    private static readonly PdfName PronunciationLexicon = PdfName.Get("PronunciationLexicon");
    private static readonly PdfName RoleMap = PdfName.Get("RoleMap");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName StructElem = PdfName.Get("StructElem");
    private static readonly PdfName Suspects = PdfName.Get("Suspects");
    private static readonly PdfName UserProperties = PdfName.Get("UserProperties");

    /// <summary>
    /// How many parts whose structure is copied each document given as parts has still to copy, by its first part
    /// (<see cref="CatalogSource.Origin"/>), and the index they share once built.
    /// </summary>
    private readonly Dictionary<int, int> _left = new(SeededComparer.Instance);
    private readonly Dictionary<int, StructureIndex> _indexes = new(SeededComparer.Instance);

    private int _parts;
    private bool _anyTagged;
    private PdfObjectId _root;
    private PdfObjectId _document;
    private StructurePart? _current;
    private PdfObject? _lang;
    private bool _suspects;
    private bool _userProperties;

    /// <summary>Gets the language of the output, the base part's decoded; null where it has none.</summary>
    internal string? Language { get; private set; }

    /// <summary>Gets a value indicating whether the output has one part, whose structure keeps its shape.</summary>
    internal bool Single => _parts == 1;

    /// <summary>Gets the policy the structure is merged under.</summary>
    internal PdfStructurePolicy Policy => policy;

    /// <summary>Gets the structure root's number, reserved once a tagged part is readied; default before.</summary>
    internal PdfObjectId Root => _root;

    /// <summary>Gets the <c>Document</c> element's number, which a part's top-level elements go under; default for one part.</summary>
    internal PdfObjectId DocumentElement => _document;

    /// <summary>Gets the role map written: each structure type's value, by the type's name.</summary>
    internal Dictionary<string, string> RoleMapWritten { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the structure types an element written means as themselves: used or named with no mapping.</summary>
    internal HashSet<string> PlainTypes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the class map written: each class's key, and its value as the output holds it, by the class's name.</summary>
    internal Dictionary<string, (ObjectKey? Key, PdfObject Value)> ClassMapWritten { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the classes an element written names that no class map defines.</summary>
    internal HashSet<string> PlainClasses { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the identifier of each element written, its bytes a character each, and the element.</summary>
    internal Dictionary<string, PdfObjectId> Identifiers { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets, for each structure type renamed, the suffix its next rename tries first: every suffix below it names a type
    /// taken, as no name is ever given back, so that n renames of one type, across the parts, cost n tries.
    /// </summary>
    internal Dictionary<string, int> TypeSuffixes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets, for each class renamed, the suffix its next rename tries first (<see cref="TypeSuffixes"/>).</summary>
    internal Dictionary<string, int> ClassSuffixes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets, for each identifier renamed, the suffix its next rename tries first (<see cref="TypeSuffixes"/>).</summary>
    internal Dictionary<string, int> IdentifierSuffixes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the parent tree's entries, by key.</summary>
    internal List<NumberTree.Entry> ParentTreeEntries { get; } = [];

    /// <summary>Gets the next key the parent tree gives.</summary>
    internal int NextKey { get; private set; }

    /// <summary>Gets the elements the structure root, or the <c>Document</c> element, holds: in plan order.</summary>
    internal List<PdfObjectId> TopElements { get; } = [];

    /// <summary>Gets the namespaces of the parts' roots, as the output holds them.</summary>
    internal PdfArray NamespacesWritten { get; } = new();

    /// <summary>Gets the pronunciation lexicons of the parts' roots, as the output holds them.</summary>
    internal PdfArray Lexicons { get; } = new();

    /// <summary>Gets the associated files of the parts' roots, as the output holds them.</summary>
    internal PdfArray AssociatedFiles { get; } = new();

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == PdfName.StructTreeRoot || key == PdfName.MarkInfo || key == PdfName.Lang;

    /// <inheritdoc/>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        _parts++;
        var tagged = Tagged(part.Catalog);
        _anyTagged |= tagged;

        if (tagged && policy != PdfStructurePolicy.Drop)
        {
            _left[part.Origin] = _left.GetValueOrDefault(part.Origin) + 1;
        }

        if (part.IsBase)
        {
            Language = part.Catalog.GetText(PdfName.Lang);
        }
    }

    /// <inheritdoc/>
    public override void Prepare(in CatalogPart part, CatalogOutput output)
    {
        _current = null;

        if (policy == PdfStructurePolicy.Drop || !Tagged(part.Source.Catalog))
        {
            part.Copier.UseStructureKeys(NoKeys.Instance);
            return;
        }

        if (_root == default)
        {
            _root = output.Writer.Reserve();

            if (!Single)
            {
                _document = output.Writer.Reserve();
            }
        }

        var origin = part.Source.Origin;

        if (!_indexes.TryGetValue(origin, out var index))
        {
            index = StructureIndex.Build(part.Copier, part.Source.Catalog);
            _indexes.Add(origin, index);
        }

        _current = new StructurePart(this, part, output, index);
        _current.Prepare();
        part.Copier.UseStructureKeys(_current);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The part's structure is written once every merge collected the part, so that each object copied — a field's widget
    /// written by the form's merge, a template page — has its key into the parent tree.
    /// </remarks>
    public override IEnumerable<bool> Complete(CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;
        var catalog = source.Catalog;

        if (source.IsBase && catalog.GetRaw(PdfName.Lang) is { } lang)
        {
            _lang = part.Copier.Carry(lang, part.Buffer);
        }

        var carried = false;

        if (Collectable(part, output))
        {
            var marks = catalog.GetDictionary(PdfName.MarkInfo);
            _suspects |= marks.GetBoolean(Suspects, false);
            _userProperties |= marks.GetBoolean(UserProperties, false);
            var current = _current!;
            _current = null;

            // The streams the caller settles at each step take their keys into the parent tree, which are taken right after.
            foreach (var step in current.Collect())
            {
                yield return step;
            }

            // The parent tree's entries are taken: a key a later merge's copy met would point at none.
            part.Copier.UseStructureKeys(NoKeys.Instance);
            carried = current.LanguageCarried;
        }

        if (!source.IsBase && !carried && catalog.GetText(PdfName.Lang) is { } own && !string.Equals(own, Language, StringComparison.OrdinalIgnoreCase))
        {
            output.Report(
                PdfOperationCode.CatalogEntryDropped,
                "The catalog's /Lang is not carried: the document written takes the base part's, and no structure element of the part is written to carry the part's own.",
                source.Reported);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The index of the part's document is let go after its last part whose structure is copied. A part whose structure is
    /// not — under <see cref="PdfStructurePolicy.Drop"/>, or untagged — was counted by none, and finds no index to let go.
    /// </remarks>
    public override void Release(in CatalogPart part)
    {
        // The copier may outlive the part — the write's last part's until the write ends —: it lets go of the part's
        // elements, and through them of the index.
        part.Copier.UseExclusion(null);

        // A source whose tagging changed since the analysis — it is the caller's to keep unchanged — counted the parts its
        // analysis found tagged: the index goes with the last of those, or with a part the analysis did not count, and a
        // later part builds its own from the opening it reads.
        var origin = part.Source.Origin;

        if (_left.TryGetValue(origin, out var left) && left > 1)
        {
            _left[origin] = left - 1;
            return;
        }

        _ = _left.Remove(origin);
        _ = _indexes.Remove(origin);
    }

    /// <summary>Tells whether the part's structure is collected, or reports why it has none.</summary>
    private bool Collectable(in CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;
        var catalog = source.Catalog;
        var tagged = Tagged(catalog);

        if (policy == PdfStructurePolicy.Drop && tagged)
        {
            output.Report(
                PdfOperationCode.StructureDropped,
                "The part's logical structure — its structure tree, its marks and its pages' keys into the tree — was left out, as the policy asks.",
                source.Reported);
            return false;
        }

        if (!tagged)
        {
            if (_anyTagged && policy != PdfStructurePolicy.Drop)
            {
                output.Report(
                    PdfOperationCode.UntaggedPart,
                    "The part has no logical structure: its content is outside the structure of the document written, which other parts tag.",
                    source.Reported);
            }
            else if (catalog.ContainsKey(PdfName.MarkInfo))
            {
                output.Report(
                    PdfOperationCode.CatalogEntryDropped,
                    "The catalog's /MarkInfo is not carried: the document written has no structure tree for it to mark.",
                    source.Reported);
            }

            return false;
        }

        return true;
    }

    /// <inheritdoc/>
    /// <remarks>The parent tree and the identifier tree are written a node a step: they grow with the parts' structure.</remarks>
    public override IEnumerable<bool> Writing(CatalogOutput output)
    {
        if (_lang is not null)
        {
            output.Catalog.Set(PdfName.Lang, _lang);
        }

        if (_root == default)
        {
            yield break;
        }

        var writer = output.Writer;
        var own = BalancedPageTree.OwnNumbers.Instance;
        var root = new PdfDictionary(10);
        root.Set(PdfName.Type, PdfName.StructTreeRoot);

        if (Single)
        {
            if (TopElements.Count > 0)
            {
                root.Set(K, References(TopElements));
            }
        }
        else
        {
            var document = new PdfDictionary(4);
            document.Set(PdfName.Type, StructElem);
            document.Set(S, DocumentType);
            document.Set(P, PdfObjectCopier.Own(_root));

            if (TopElements.Count > 0)
            {
                document.Set(K, References(TopElements));
            }

            writer.WriteObject(_document, document, own, output.ObjectStreams);
            root.Set(K, PdfObjectCopier.Own(_document));
        }

        var parentTree = new NumberTree.Built();

        foreach (var step in NumberTree.Build(ParentTreeEntries, new Sink(writer, output.ObjectStreams), parentTree))
        {
            yield return step;
        }

        var parentTreeId = writer.Reserve();
        writer.WriteObject(parentTreeId, parentTree.Root!, own, output.ObjectStreams);
        root.Set(ParentTree, PdfObjectCopier.Own(parentTreeId));
        root.Set(ParentTreeNextKey, PdfInteger.Create(NextKey));

        if (RoleMapWritten.Count > 0)
        {
            var roleMap = new PdfDictionary(RoleMapWritten.Count);

            foreach (var (type, value) in RoleMapWritten)
            {
                roleMap.Set(PdfName.Get(type), PdfName.Get(value));
            }

            root.Set(RoleMap, roleMap);
        }

        if (ClassMapWritten.Count > 0)
        {
            var classMap = new PdfDictionary(ClassMapWritten.Count);

            foreach (var (name, (_, value)) in ClassMapWritten)
            {
                classMap.Set(PdfName.Get(name), value);
            }

            root.Set(ClassMap, classMap);
        }

        if (Identifiers.Count > 0)
        {
            var identifiers = new NameTreeWriter.Written();

            foreach (var step in NameTreeWriter.Writing(writer, SortedIdentifiers(), own, output.ObjectStreams, identifiers))
            {
                yield return step;
            }

            root.Set(IDTree, PdfObjectCopier.Own(identifiers.Root));
        }

        SetArray(root, Namespaces, NamespacesWritten);
        SetArray(root, PronunciationLexicon, Lexicons);
        SetArray(root, AF, AssociatedFiles);
        writer.WriteObject(_root, root, own, output.ObjectStreams);
        output.Catalog.Set(PdfName.StructTreeRoot, PdfObjectCopier.Own(_root));

        var markInfo = new PdfDictionary(3);
        markInfo.Set(Marked, PdfBoolean.True);

        if (_suspects)
        {
            markInfo.Set(Suspects, PdfBoolean.True);
        }

        if (_userProperties)
        {
            markInfo.Set(UserProperties, PdfBoolean.True);
        }

        output.Catalog.Set(PdfName.MarkInfo, markInfo);
    }

    /// <summary>Gives the parent tree the next key.</summary>
    internal int TakeKey() => NextKey++;

    /// <summary>Gets a value indicating whether <paramref name="catalog"/> names a structure tree.</summary>
    internal static bool Tagged(PdfDictionary catalog) => catalog.GetDictionary(PdfName.StructTreeRoot) is not null;

    /// <summary>
    /// Gives <paramref name="name"/> with the smallest suffix <c>_2</c>, <c>_3</c>… that <paramref name="taken"/> does not
    /// refuse, starting past the suffixes <paramref name="next"/> knows were taken for that name already.
    /// </summary>
    internal static string Fresh(string name, Dictionary<string, int> next, Func<string, bool> taken)
    {
        var suffix = next.GetValueOrDefault(name, 2);

        while (true)
        {
            var candidate = string.Create(CultureInfo.InvariantCulture, $"{name}_{suffix}");
            suffix++;

            if (!taken(candidate))
            {
                next[name] = suffix;
                return candidate;
            }
        }
    }

    private static PdfArray References(List<PdfObjectId> ids)
    {
        var array = new PdfArray(ids.Count);

        foreach (var id in ids)
        {
            array.Add(PdfObjectCopier.Own(id));
        }

        return array;
    }

    private static void SetArray(PdfDictionary root, PdfName key, PdfArray values)
    {
        if (values.Count > 0)
        {
            root.Set(key, values);
        }
    }

    private List<(PdfString Key, PdfObject Value)> SortedIdentifiers()
    {
        var keys = new string[Identifiers.Count];
        Identifiers.Keys.CopyTo(keys, 0);

        // A character each byte: the ordinal order of the strings is the order of the bytes.
        Array.Sort(keys, StringComparer.Ordinal);
        var sorted = new List<(PdfString Key, PdfObject Value)>(keys.Length);

        foreach (var key in keys)
        {
            sorted.Add((new PdfString(System.Text.Encoding.Latin1.GetBytes(key)), PdfObjectCopier.Own(Identifiers[key])));
        }

        return sorted;
    }

    /// <summary>Places the nodes of the parent tree as objects of the output.</summary>
    private sealed class Sink(PdfWriter writer, bool objectStreams) : NumberTree.ISink
    {
        public PdfReference Add(PdfObject value)
        {
            var id = writer.Reserve();
            writer.WriteObject(id, value, BalancedPageTree.OwnNumbers.Instance, objectStreams);
            return PdfObjectCopier.Own(id);
        }
    }

    /// <summary>Leaves out every key into a parent tree: a part whose structure is not written.</summary>
    private sealed class NoKeys : PdfObjectCopier.IStructureKeys
    {
        public static readonly NoKeys Instance = new();

        public bool TryMapKey(PdfObject value, out int key)
        {
            key = 0;
            return false;
        }

        public bool Writes(PdfObjectId source) => false;
    }
}
