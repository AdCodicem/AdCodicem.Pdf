using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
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
/// own pages keep; it is let go once the document's last part is copied (#944). The parts of a split, each a write of its
/// own, share it too (<see cref="DocumentReads.Structure"/>).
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
/// <para>
/// <b>In place</b> (#1038). The document pages are inserted into is the first part, whose objects stay where they are: none
/// of its structure is copied or indexed, and its pages keep their keys. Where the pages inserted bring no structure, or
/// the policy drops theirs, its <c>/StructTreeRoot</c>, <c>/MarkInfo</c> and <c>/Lang</c> stay as they are, unread. Where
/// they bring one, it goes into the document's tree: its root is written again under its own number — another where that
/// number is a page's, a node's of the page tree, the catalog's, the form's or a stream's —, every entry it holds kept but
/// those the merge extends; its role map, class map, identifiers, namespaces, lexicons and associated files are the first
/// part's, which the pages' names are renamed against; its parent tree's entries are read, each key once, and written again
/// with the pages' after them, whose keys start past every key the tree and the document's pages hold. The pages' elements
/// go under the root's one <c>Document</c> element where it lists only that one, or under the root: among its kids right
/// after the one that leads to the content of the last page before them that holds any read last in the tree's order,
/// found through that page's entry of the parent tree and the elements' <c>/P</c>, and past the kids after it that hold
/// content of a page before them, up to the one that leads to the content of the first page after them that holds any read
/// first, or up to the last where no page after them holds any; first where no page before them holds any, last where
/// they go after every page. Where one kid leads to both, and further down to either, and is a grouping element of its own
/// — a section, an article, a division —, they go among its kids, and so on down, so that their content is read where
/// their pages lie; the element they go under is written again under its number, as the root is. A paragraph, a list or a
/// table that runs on past them stays whole, and they go after it. The identifier tree is read and written again only where the pages' elements hold identifiers. A document
/// with no structure gets one for the pages' alone, its own content outside it, reported as an untagged part's.
/// </para>
/// </remarks>
internal sealed class StructureMerge(PdfStructurePolicy policy, bool imposed = false) : CatalogMerge
{
    /// <summary>The standard structure namespace of PDF 2.0 (ISO 32000-2, 14.8.6.1).</summary>
    private const string StandardNamespace = "http://iso.org/pdf2/ssn";

    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName ClassMap = PdfName.Get("ClassMap");
    private static readonly PdfName DocumentType = PdfName.Get("Document");
    private static readonly PdfName IDTree = PdfName.Get("IDTree");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Marked = PdfName.Get("Marked");
    private static readonly PdfName Namespace = PdfName.Get("Namespace");
    private static readonly PdfName Namespaces = PdfName.Get("Namespaces");
    private static readonly PdfName NS = PdfName.Get("NS");
    private static readonly PdfName MarkedContentReference = PdfName.Get("MCR");
    private static readonly PdfName ObjectReference = PdfName.Get("OBJR");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName ParentTreeNextKey = PdfName.Get("ParentTreeNextKey");
    private static readonly PdfName PronunciationLexicon = PdfName.Get("PronunciationLexicon");
    private static readonly PdfName RoleMap = PdfName.Get("RoleMap");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName StructElem = PdfName.Get("StructElem");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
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

    /// <summary>Whether the first part is the document pages are inserted into, and whether the pages' structure goes into it.</summary>
    private bool _inPlace;
    private bool _merging;

    /// <summary>
    /// In place, the document's structure root, and the element the pages' elements go under — the root, or its one
    /// <c>Document</c> element —, as the document holds them; null where it has none, or nothing goes into it.
    /// </summary>
    private PdfDictionary? _own;
    private PdfDictionary? _container;

    /// <summary>
    /// In place, the kids of <see cref="_container"/> as it held them when it was read, and where among them the pages'
    /// elements go.
    /// </summary>
    private List<PdfObject> _kids = [];
    private int _insertAt;

    /// <summary>In place, the document's identifier tree as its root holds it, and its pairs and keys once a part looked one up.</summary>
    private PdfDocument? _ownDocument;
    private PdfObject? _ownIdTree;
    private List<(PdfString Key, PdfObject Value)>? _ownIdPairs;
    private HashSet<string>? _ownIdKeys;
    /// <summary>
    /// In place, the grouping type each type the document's elements were looked at with maps to, through its role map
    /// alone, before the pages' are merged into it; null for none.
    /// </summary>
    private readonly Dictionary<string, string?> _groupings = new(StringComparer.Ordinal);

    private PdfObjectId _root;
    private PdfObjectId _document;
    private PdfObjectId _namespace;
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

    /// <summary>
    /// Gets the number of the element a part's top-level elements go under: the <c>Document</c> element's, or, in place, the
    /// root's or the grouping element's that holds the content around the pages inserted; default for one part.
    /// </summary>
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

        // The document pages are inserted into keeps its structure where it is: none of it is copied, nor indexed.
        if (part.InPlace)
        {
            _inPlace = true;
        }
        else if (tagged && policy != PdfStructurePolicy.Drop)
        {
            _left[part.Origin] = _left.GetValueOrDefault(part.Origin) + 1;
            _merging |= _inPlace;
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

        // In place, the document's objects keep their keys into its parent tree: its copier maps none.
        if (part.Source.InPlace)
        {
            if (_merging)
            {
                ReadOwn(part.Source, output);
            }

            return;
        }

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
            // The parts of a split are each a write of its own, of the one document: the first builds what they share.
            index = output.Settings.Reads?.Structure ?? StructureIndex.Build(part.Copier, part.Source.Catalog);
            _indexes.Add(origin, index);
            output.Settings.Reads?.Structure = index;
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

        if (source.InPlace)
        {
            // The document keeps its language, and its structure and marks where the pages' structure does not go into it.
            output.Keep(catalog, PdfName.Lang);

            if (!_merging)
            {
                output.Keep(catalog, PdfName.StructTreeRoot);
                output.Keep(catalog, PdfName.MarkInfo);
            }
            else if (_own is null)
            {
                output.Report(
                    PdfOperationCode.UntaggedPart,
                    "The document has no logical structure: its content is outside the structure the pages inserted bring.",
                    source.Reported);
            }

            yield break;
        }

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
        part.Copier.ReleaseExclusion();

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
                imposed ? PdfOperationCode.ImposedStructureDropped : PdfOperationCode.StructureDropped,
                imposed
                    ? "The document's logical structure was left out: the pages drawn on a sheet are no pages it could name."
                    : "The part's logical structure — its structure tree, its marks and its pages' keys into the tree — was left out, as the policy asks.",
                source.Reported);
            return false;
        }

        if (!tagged)
        {
            // In place, a tagged document keeps its structure whatever the policy, the part's content outside it.
            if (_anyTagged && (policy != PdfStructurePolicy.Drop || _inPlace))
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
        var root = new PdfDictionary(10 + (_own?.Count ?? 0));

        if (_own is not null)
        {
            // In place, every entry of the document's root stays, as it holds it, but those the merge extends.
            Copy(_own, root);
        }

        root.Set(PdfName.Type, PdfName.StructTreeRoot);

        if (_own is not null)
        {
            if (_container != _own)
            {
                var container = Copy(_container!, new PdfDictionary(_container!.Count));
                container.Set(K, Merged());
                writer.WriteObject(_document, container, own, output.ObjectStreams);
            }
            else
            {
                root.Set(K, Merged());
            }
        }
        else if (Single)
        {
            if (TopElements.Count > 0)
            {
                root.Set(K, References(TopElements));
            }
        }
        else
        {
            var document = new PdfDictionary(5);
            document.Set(PdfName.Type, StructElem);
            document.Set(S, DocumentType);
            SetNamespace(document, output);
            document.Set(P, PdfObjectCopier.Own(_root));

            if (TopElements.Count > 0)
            {
                document.Set(K, References(TopElements));
            }

            writer.WriteObject(_document, document, own, output.ObjectStreams);
            root.Set(K, PdfObjectCopier.Own(_document));
        }

        if (_namespace != default)
        {
            var standard = new PdfDictionary(2);
            standard.Set(PdfName.Type, Namespace);
            standard.Set(NS, PdfString.FromText(StandardNamespace));
            writer.WriteObject(_namespace, standard, own, output.ObjectStreams);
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
        else
        {
            _ = root.Remove(RoleMap);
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
        else
        {
            _ = root.Remove(ClassMap);
        }

        // In place, the document's identifier tree stays as it is where the pages' elements hold no identifier.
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

    /// <summary>
    /// Puts <paramref name="element"/>, a <c>Document</c> or a <c>Part</c> the merge writes, in the standard structure namespace of
    /// PDF 2.0, where the output is written in it: an element that names none is in PDF 1.7's, and PDF/UA-2 asks the root's one
    /// <c>Document</c> element to be in PDF 2.0's (ISO 14289-2, 8.2.5.2).
    /// </summary>
    internal void SetNamespace(PdfDictionary element, CatalogOutput output)
    {
        if (output.Version < 20)
        {
            return;
        }

        if (_namespace == default)
        {
            _namespace = output.Writer.Reserve();
            NamespacesWritten.Add(PdfObjectCopier.Own(_namespace));
        }

        element.Set(NS, PdfObjectCopier.Own(_namespace));
    }

    /// <summary>Gives the parent tree the next key.</summary>
    /// <exception cref="InvalidOperationException">
    /// In place, the document's parent tree or pages hold keys up to the greatest an integer key can be: none is left. An
    /// assembly's keys start at 0, and never reach it.
    /// </exception>
    internal int TakeKey() =>
        NextKey < int.MaxValue
            ? NextKey++
            : throw new InvalidOperationException("The document's structure holds keys into its parent tree up to the greatest a key can be: none is left for the pages inserted, which cannot be inserted with their structure. Drop their structure (PdfPageInsertOptions.Structure).");

    /// <summary>
    /// Determines whether an element of the document pages are inserted into holds <paramref name="identifier"/>, its bytes a
    /// character each: its identifier tree read the first time a part asks.
    /// </summary>
    internal bool DocumentHolds(string identifier) => _ownDocument is { } document && OwnIdentifiers(document).Contains(identifier);

    /// <summary>Gives the identifiers the document pages are inserted into holds, its tree read the first time.</summary>
    /// <exception cref="PdfLimitExceededException">The walks' guard cut a read of the tree.</exception>
    private HashSet<string> OwnIdentifiers(PdfDocument document)
    {
        if (_ownIdKeys is null)
        {
            // Read while a part is copied, past the checks of the document's own reads: a tree cut would lose identifiers.
            var reader = document.Reader;
            var cuts = reader.WalkCuts;
            _ownIdPairs = NameTreeReader.Read(document, _ownIdTree, out var faults);
            DocumentRewriter.ThrowIfCut(reader, cuts);
            NameTreeReader.Report(document, IDTree, faults, PdfDiagnosticCode.NameTreeEntriesIgnored, "The structure tree's identifier tree", "the identifier tree written again holds the value each key was met with first.");
            _ownIdKeys = new HashSet<string>(_ownIdPairs.Count, StringComparer.Ordinal);

            foreach (var (key, _) in _ownIdPairs)
            {
                _ = _ownIdKeys.Add(System.Text.Encoding.Latin1.GetString(key.Bytes.Span));
            }
        }

        return _ownIdKeys;
    }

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

    /// <summary>
    /// Reads, in place, what the document pages are inserted into holds that the pages' structure goes into: its root, the
    /// element their elements go under and where, its maps, its parent tree, and the keys its pages hold.
    /// </summary>
    private void ReadOwn(in CatalogSource part, CatalogOutput output)
    {
        var document = part.Document;
        var pages = output.Tree;
        var count = part.Pages.Length;
        var catalog = part.Catalog;
        var marks = catalog.GetDictionary(PdfName.MarkInfo);
        _suspects |= marks.GetBoolean(Suspects, false);
        _userProperties |= marks.GetBoolean(UserProperties, false);

        // A key a page holds that no parent tree does still names nothing of the pages inserted.
        var next = 0L;

        for (var written = 0; written < count; written++)
        {
            document.Reader.Monitor.Check();

            if (pages.Page(written) is { Number: > 0 } page && document.GetObject(page).AsDictionary().GetInteger(StructParents) is { } key)
            {
                next = Math.Max(next, Past(key));
            }
        }

        var raw = catalog.GetRaw(PdfName.StructTreeRoot);

        if (raw.AsDictionary() is { } own)
        {
            next = Math.Max(next, ReadTree(document, catalog, raw, own, output, count));
        }

        NextKey = (int)Math.Clamp(next, 0, int.MaxValue);
    }

    /// <summary>Gives the key past <paramref name="key"/>, or the greatest a key can be where none is past it.</summary>
    private static long Past(long key) => key < int.MaxValue ? key + 1 : int.MaxValue;

    /// <summary>Reads, in place, the document's structure root <paramref name="own"/>, as <paramref name="catalog"/> writes it, <paramref name="raw"/>.</summary>
    /// <returns>The key past every key its parent tree holds and its root says next.</returns>
    private long ReadTree(PdfDocument document, PdfDictionary catalog, PdfObject? raw, PdfDictionary own, CatalogOutput output, int count)
    {
        // Written again under its number, as its elements name it — unless that number is no root of its own to write again.
        var excluded = FormFieldTree.Excluded(document, catalog.GetRaw(AcroForm) ?? PdfNull.Instance);
        _root = Own(raw, excluded) ?? output.Writer.Reserve();
        _own = own;
        _ownDocument = document;
        _ownIdTree = own.GetRaw(IDTree);
        Read(own.GetRaw(Namespaces), NamespacesWritten);
        Read(own.GetRaw(PronunciationLexicon), Lexicons);
        Read(own.GetRaw(AF), AssociatedFiles);

        if (own.GetDictionary(RoleMap) is { } roles)
        {
            foreach (var (type, value) in roles)
            {
                if (value.AsName() is { } mapped)
                {
                    _ = RoleMapWritten.TryAdd(type.Value, mapped.Value);
                }
            }
        }

        // A class of the document's is compared by no key: a part's class of the same name is renamed, as one that differs.
        if (own.GetDictionary(ClassMap) is { } classes)
        {
            foreach (var (name, value) in classes)
            {
                _ = ClassMapWritten.TryAdd(name.Value, (null, value));
            }
        }

        // The parent tree's entries in order of their keys, each key once with the value it was met with first.
        var entries = new Entries([]);
        NumberTree.Read(own.GetRaw(ParentTree), ref entries);
        entries.Met.Sort(static (a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Order.CompareTo(b.Order));
        var next = own.GetInteger(ParentTreeNextKey) ?? 0;

        foreach (var (key, value, _) in entries.Met)
        {
            if (ParentTreeEntries.Count == 0 || ParentTreeEntries[^1].Key != key)
            {
                ParentTreeEntries.Add(new NumberTree.Entry(key, value));
                next = Math.Max(next, Past(key));
            }
        }

        // The root's one Document element takes the pages' elements, where it is an element of its own to write again.
        _document = _root;
        _container = own;
        var kids = own.GetRaw(K);
        var lone = kids?.Resolve() is PdfArray { Count: 1 } single ? single[0] : kids;

        if (lone is PdfReference reference && reference.Resolve().AsDictionary() is { } element && Grouping(document, element) == "Document" &&
            Own(reference, excluded) is { } id)
        {
            _document = id;
            _container = element;
        }

        Place(document, output.Tree, count, excluded);
        return next;
    }

    /// <summary>
    /// Gives the number <paramref name="raw"/> names, where it is an object of its own to write again as a structure root or
    /// element: not one of <paramref name="excluded"/>, which it joins, nor a stream; null otherwise.
    /// </summary>
    private static PdfObjectId? Own(PdfObject? raw, HashSet<PdfObjectId> excluded) =>
        raw is PdfReference reference && reference.Resolve() is PdfDictionary && excluded.Add(reference.Target()) ? reference.Target() : null;

    /// <summary>
    /// Gives the grouping type — <c>Document</c>, <c>DocumentFragment</c>, <c>Part</c>, <c>Art</c>, <c>Sect</c>, <c>Div</c> or
    /// <c>NonStruct</c> — <paramref name="element"/>'s type is, as the document's role map maps it; null for another. Each type
    /// the role map is followed through is followed once, what it maps to kept for the next element.
    /// </summary>
    private string? Grouping(PdfDocument document, PdfDictionary element)
    {
        var type = element.GetRaw(S).AsName()?.Value;
        var met = new HashSet<string>(StringComparer.Ordinal);
        string? grouping = null;

        while (type is not null && met.Add(type))
        {
            document.Reader.Monitor.Check();

            if (Groups(type))
            {
                grouping = type;
                break;
            }

            if (_groupings.TryGetValue(type, out grouping))
            {
                break;
            }

            type = RoleMapWritten.GetValueOrDefault(type);
        }

        foreach (var name in met)
        {
            _ = _groupings.TryAdd(name, grouping);
        }

        return grouping;
    }

    /// <summary>Determines whether <paramref name="type"/> is a standard type that groups elements a page or more long.</summary>
    private static bool Groups(string type) =>
        type is "Document" or "DocumentFragment" or "Part" or "Art" or "Sect" or "Div" or "NonStruct";

    /// <summary>
    /// Finds where the pages' elements go: among the kids of <see cref="_container"/>, between the one that leads to the
    /// content read last of the last page before them that holds any and the one that leads to the content read first of
    /// the first page after them that holds any; first where no page before them holds any, last where they go after the
    /// document's <paramref name="count"/> pages; past the kids after the first that hold content of the pages before them,
    /// up to the second, or up to the last where no page after them holds any. Where both are
    /// one, which leads further down to either, and a grouping element of its own, not one of <paramref name="excluded"/>,
    /// which it joins, they go among its kids instead, and so on down: a section, an article that runs on past them takes
    /// them, a paragraph or a table does not, and they go after it.
    /// </summary>
    private void Place(PdfDocument document, IOutputPages pages, int count, HashSet<PdfObjectId> excluded)
    {
        var at = pages.Position(count);
        _kids = Items(_container!.GetRaw(K));
        _insertAt = 0;

        if (at >= count)
        {
            _insertAt = _kids.Count;
            return;
        }

        var walk = new Walk([], [], []);

        foreach (var item in _kids)
        {
            if (item is PdfReference kid)
            {
                _ = walk.Kids.Add(kid.Target());
            }
        }

        if (Around(document, pages, at - 1, -1, walk) is not { } before)
        {
            return;
        }

        // Where no page after them holds content, there is nothing to descend toward, and they go past the kids that hold
        // content of the pages before them, up to the last.
        var after = Around(document, pages, at, count, walk) ?? [];
        var depth = 0;

        while (depth < before.Count && depth < after.Count && before[depth].Id == after[depth].Id &&
            (depth + 1 < before.Count || depth + 1 < after.Count))
        {
            var id = before[depth].Id;

            if (document.GetObject(id) is not PdfDictionary element || Grouping(document, element) is null || !excluded.Add(id))
            {
                break;
            }

            _document = id;
            _container = element;
            depth++;
        }

        if (depth > 0)
        {
            _kids = Items(_container.GetRaw(K));
        }

        // Right after the kid that leads to the content before them, and past what follows it that holds content of the pages
        // before them, up to the kid that leads to the content after them where it follows.
        var lead = depth < after.Count ? after[depth].Place : -1;
        var behind = depth < before.Count ? before[depth].Place : -1;
        var limit = lead > behind ? lead : _kids.Count;
        _insertAt = behind + 1;

        if (_insertAt < limit)
        {
            var earlier = new HashSet<PdfObjectId>();

            for (var page = 0; page < at; page++)
            {
                if (pages.Page(page) is { Number: > 0 } id)
                {
                    _ = earlier.Add(id);
                }
            }

            var parent = _container.GetRaw(Pg);

            while (_insertAt < limit && Earlier(document, _kids[_insertAt], parent, earlier))
            {
                _insertAt++;
            }
        }
    }

    /// <summary>
    /// Determines whether <paramref name="kid"/>, a kid of the element the pages' elements go under, holds content of one of
    /// the pages <paramref name="earlier"/> holds: the page its <c>/Pg</c> names, or <paramref name="parent"/>, its parent's,
    /// for a marked-content identifier and a marked-content or object reference that names none.
    /// </summary>
    private static bool Earlier(PdfDocument document, PdfObject kid, PdfObject? parent, HashSet<PdfObjectId> earlier)
    {
        document.Reader.Monitor.Check();
        var page = kid.Resolve() switch
        {
            PdfInteger => parent,
            PdfDictionary item => item.GetRaw(Pg) ?? (item.GetRaw(PdfName.Type) is PdfName type && (type == MarkedContentReference || type == ObjectReference) ? parent : null),
            _ => null,
        };

        return page is PdfReference reference && earlier.Contains(reference.Target());
    }

    /// <summary>
    /// Walks the document's pages from <paramref name="from"/> towards <paramref name="to"/>, which it stops short of, to the
    /// first whose content leads to a kid of <see cref="_container"/>, and gives the elements from that kid down to the one
    /// that holds its content read last walking back, read first walking on, each with its place among its parent's kids;
    /// null where none does.
    /// </summary>
    private List<(PdfObjectId Id, int Place)>? Around(PdfDocument document, IOutputPages pages, int from, int to, Walk walk)
    {
        var step = from < to ? 1 : -1;

        // Each entry of the parent tree, and each array several entries name, read once, whatever the pages that lead to it.
        var ends = new Ends(new(SeededComparer.Instance), []);

        for (var page = from; page != to; page += step)
        {
            document.Reader.Monitor.Check();

            if (End(document, pages.Page(page), ends, last: step < 0, walk) is { } path)
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>
    /// Gives the elements from a kid of <see cref="_container"/> down to the one that holds the content of
    /// <paramref name="page"/> read <paramref name="last"/>, or first, through its entry of the parent tree; null where none
    /// leads to a kid. An entry, and an array several entries name, is read the first time a page leads to it, what it gives
    /// kept in <paramref name="ends"/>.
    /// </summary>
    private List<(PdfObjectId Id, int Place)>? End(PdfDocument document, PdfObjectId page, Ends ends, bool last, Walk walk)
    {
        if (page.Number <= 0 || document.GetObject(page).AsDictionary().GetInteger(StructParents) is not { } key)
        {
            return null;
        }

        var found = ParentTreeEntries.BinarySearch(new NumberTree.Entry(key, PdfNull.Instance), EntryKeys.Instance);

        if (found < 0)
        {
            return null;
        }

        if (ends.ByEntry.TryGetValue(found, out var end))
        {
            return end;
        }

        var value = ParentTreeEntries[found].Value;
        var array = value is PdfReference reference ? reference.Target() : default;

        if (array.Number <= 0 || !ends.ByArray.TryGetValue(array, out end))
        {
            end = Reach(document, value.Resolve() as PdfArray, last, walk);

            if (array.Number > 0)
            {
                ends.ByArray.Add(array, end);
            }
        }

        ends.ByEntry.Add(found, end);
        return end;
    }

    /// <summary>
    /// Gives the elements from a kid of <see cref="_container"/> down to the one that holds the content
    /// <paramref name="elements"/>, an entry of the parent tree, names that is read <paramref name="last"/>, or first: down
    /// from the container, the last kid, or the first, that leads to any of it, at each level, with its place among them;
    /// null where none leads to a kid.
    /// </summary>
    private List<(PdfObjectId Id, int Place)>? Reach(PdfDocument document, PdfArray? elements, bool last, Walk walk)
    {
        var reached = new HashSet<PdfObjectId>();
        var count = elements?.Count ?? 0;

        for (var i = 0; i < count; i++)
        {
            document.Reader.Monitor.Check();

            if (elements![i] is PdfReference element && element.Resolve() is PdfDictionary)
            {
                Climb(document, element.Target(), walk, reached);
            }
        }

        if (reached.Count == 0)
        {
            return null;
        }

        // Each level a kid of the one above, as the climbs found it: each step goes down the tree they built, which ends. A
        // kids array an element above lists already, which no valid file shares, ends it too, so that each is read once.
        var path = new List<(PdfObjectId Id, int Place)>();
        var container = _document;
        var kids = _kids;
        var arrays = new HashSet<PdfObjectId>();

        if (_container!.GetRaw(K) is PdfReference listed)
        {
            _ = arrays.Add(listed.Target());
        }

        while (true)
        {
            document.Reader.Monitor.Check();
            PdfObjectId? chosen = null;
            var place = 0;

            for (var i = 0; i < kids.Count; i++)
            {
                if (kids[i] is PdfReference kid && reached.Contains(kid.Target()) && walk.Ups[kid.Target()] == container)
                {
                    chosen = kid.Target();
                    place = i;

                    if (!last)
                    {
                        break;
                    }
                }
            }

            if (chosen is not { } next)
            {
                return path;
            }

            path.Add((next, place));
            container = next;
            var raw = document.GetObject(next).AsDictionary()?.GetRaw(K);

            if (raw is PdfReference array && !arrays.Add(array.Target()))
            {
                return path;
            }

            kids = Items(raw);
        }
    }

    /// <summary>
    /// Climbs from <paramref name="element"/> up the <c>/P</c> of each element to a kid of <see cref="_container"/>, or to an
    /// element known to lead to one, and adds it and every element above it to <paramref name="reached"/>; adds nothing
    /// where the climb meets no kid — it ends, loops, reaches the container first, or meets an element known to lead to none
    /// —, each element it climbed then known to lead to none.
    /// </summary>
    private void Climb(PdfDocument document, PdfObjectId element, Walk walk, HashSet<PdfObjectId> reached)
    {
        var path = new List<PdfObjectId>();
        var current = element;

        while (true)
        {
            if (current == _document)
            {
                return;
            }

            if (walk.Ups.ContainsKey(current))
            {
                break;
            }

            if (walk.Kids.Contains(current))
            {
                walk.Ups.Add(current, _document);
                break;
            }

            // Marked as leading to no kid while it is climbed, so that a loop of /P ends there.
            if (!walk.Nowhere.Add(current))
            {
                return;
            }

            path.Add(current);
            document.Reader.Monitor.Check();

            if (document.GetObject(current).AsDictionary()?.GetRaw(P) is not PdfReference parent)
            {
                return;
            }

            current = parent.Target();
        }

        // What leads to a kid leads somewhere: the walk the other way may climb it again.
        for (var i = 0; i < path.Count; i++)
        {
            _ = walk.Nowhere.Remove(path[i]);
            walk.Ups.Add(path[i], i + 1 < path.Count ? path[i + 1] : current);
        }

        var up = element;

        while (up != _document && reached.Add(up))
        {
            up = walk.Ups[up];
        }
    }

    /// <summary>Gives the kids <paramref name="raw"/>, an element's <c>/K</c>, lists: its array's items, the one kid it names, or none.</summary>
    private static List<PdfObject> Items(PdfObject? raw) =>
        raw is null ? [] : raw.Resolve() is PdfArray array ? [.. array] : [raw];

    /// <summary>Gives the kids of the element the pages' elements go under, with the pages' top-level elements among them.</summary>
    private PdfArray Merged()
    {
        var items = _kids;
        var at = _insertAt;
        var merged = new PdfArray(items.Count + TopElements.Count);

        for (var i = 0; i < at; i++)
        {
            merged.Add(items[i]);
        }

        foreach (var id in TopElements)
        {
            merged.Add(PdfObjectCopier.Own(id));
        }

        for (var i = at; i < items.Count; i++)
        {
            merged.Add(items[i]);
        }

        return merged;
    }

    /// <summary>Adds the items of the array <paramref name="raw"/> names to <paramref name="into"/>, as they are.</summary>
    private static void Read(PdfObject? raw, PdfArray into)
    {
        if (raw?.Resolve() is PdfArray array)
        {
            foreach (var item in array)
            {
                into.Add(item);
            }
        }
    }

    /// <summary>Copies the entries of <paramref name="from"/> into <paramref name="into"/>, as they are.</summary>
    private static PdfDictionary Copy(PdfDictionary from, PdfDictionary into)
    {
        foreach (var (key, value) in from)
        {
            into.Set(key, value);
        }

        return into;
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
        else
        {
            _ = root.Remove(key);
        }
    }

    /// <summary>Gives the identifiers' pairs in the order a name tree holds them, each key once: the keys are a character a byte.</summary>
    private List<(PdfString Key, PdfObject Value)> SortedIdentifiers()
    {
        var sorted = new List<(PdfString Key, PdfObject Value)>(Identifiers.Count + (_ownIdPairs?.Count ?? 0));

        foreach (var (key, id) in Identifiers)
        {
            sorted.Add((new PdfString(System.Text.Encoding.Latin1.GetBytes(key)), PdfObjectCopier.Own(id)));
        }

        // In place, the document's pairs as it holds them: no part's identifier is one of theirs.
        if (_ownDocument is { } document)
        {
            _ = OwnIdentifiers(document);
            sorted.AddRange(_ownIdPairs!);
        }

        NameTreeWriter.Sort(sorted);
        return sorted;
    }

    /// <summary>
    /// The elements down to the one that holds the content read last, or first, of the pages that lead to each entry of the
    /// parent tree, by its index, and to each array of the file an entry names, by its number; null for none.
    /// </summary>
    private readonly record struct Ends(
        Dictionary<int, List<(PdfObjectId Id, int Place)>?> ByEntry,
        Dictionary<PdfObjectId, List<(PdfObjectId Id, int Place)>?> ByArray);

    /// <summary>
    /// What the walks around the pages inserted learn of the document's elements: the kids of the element they go under, the
    /// elements found to lead to none of them, and the element each found to lead to one climbs to — the container itself for
    /// a kid —, a tree whose every branch ends.
    /// </summary>
    private readonly record struct Walk(HashSet<PdfObjectId> Kids, HashSet<PdfObjectId> Nowhere, Dictionary<PdfObjectId, PdfObjectId> Ups);

    /// <summary>Collects the entries of a parent tree as the walk meets them, each with the order it was met in.</summary>
    private readonly struct Entries(List<(long Key, PdfObject Value, int Order)> met) : NumberTree.IVisitor
    {
        public List<(long Key, PdfObject Value, int Order)> Met { get; } = met;

        public bool Visit(long key, PdfObject value)
        {
            Met.Add((key, value, Met.Count));
            return true;
        }
    }

    /// <summary>Compares the entries of a parent tree by their keys.</summary>
    private sealed class EntryKeys : IComparer<NumberTree.Entry>
    {
        public static readonly EntryKeys Instance = new();

        public int Compare(NumberTree.Entry x, NumberTree.Entry y) => x.Key.CompareTo(y.Key);
    }

    /// <summary>Places the nodes of the parent tree as objects of the output.</summary>
    private sealed class Sink(IObjectOutput writer, bool objectStreams) : NumberTree.ISink
    {
        public PdfReference Add(PdfObject value)
        {
            var id = writer.Reserve();
            writer.WriteObject(id, value, BalancedPageTree.OwnNumbers.Instance, objectStreams);
            return PdfObjectCopier.Own(id);
        }
    }

    /// <summary>Leaves out every key into a parent tree: a part whose structure is not written.</summary>
    internal sealed class NoKeys : PdfObjectCopier.IStructureKeys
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
