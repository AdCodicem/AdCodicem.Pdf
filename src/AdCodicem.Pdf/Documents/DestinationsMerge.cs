using System.Diagnostics;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The merge of what leads into the pages (M06, *Destinations and outlines*): the named destinations of the catalog's
/// <c>/Dests</c> and of its <c>/Dests</c> name tree, merged into one name tree; the outline, each part's placed as its options
/// say (<see cref="OutlineAssembly"/>), or the caller's in place of them all (<see cref="OwnOutline"/>); and the base's open action, or the caller's (<see cref="AssemblySettings.OpenAction"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Analysis.</b> Each part's named destinations are read — the name tree's strings, then <c>/Dests</c>'s names, a key met
/// twice kept at its first; once for all the parts of a split (<see cref="DestinationIndex"/>) —, and each lands through the part's page map (<see cref="DestinationMap"/>): one whose page is not
/// copied is left out and reported. Once every part is analyzed, every key kept is given the key it is written under
/// (<see cref="NameKeys"/>): the first part in plan order keeps its own, whatever the base, a later key whose text collides
/// with one given is renamed in its own
/// encoding and reported, and every link, action and item naming it follows. Keys are compared as the text they read as, as
/// viewers compare them (#933): <c>(chapter)</c> and <c>&lt;FEFF0063…&gt;</c> are one key, which two parts holding it in the two
/// encodings would otherwise each write, a link of the later part opening the earlier part's destination. A name object
/// becomes a string, the key the name tree holds. What a name tree's walk left out is reported among the part's diagnostics
/// (<see cref="Diagnostics.PdfDiagnosticCode.NameTreeEntriesIgnored"/>).
/// </para>
/// <para>
/// <b>Copy.</b> Each part's copier is given its map, so that the links of its pages that go nowhere are left out and the
/// destinations it copies are named as the document written names them. Once its pages are copied, its destinations' values
/// and its outline items are written through it; the name tree, the outline's root and the open action are set last.
/// </para>
/// <para>
/// The memory held is the plan's metadata: a key and the value carried for each named destination kept — a reference where the
/// source wrote one, the small array it wrote otherwise —, and a few numbers for each outline item.
/// </para>
/// </remarks>
internal sealed class DestinationsMerge : CatalogMerge
{
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Sd = PdfName.Get("SD");
    private static readonly PdfName Base = PdfName.Get("Base");
    private static readonly PdfName UriKey = PdfName.Get("URI");
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");

    private readonly List<DestinationMap> _maps = [];
    private readonly List<Candidate> _candidates = [];

    /// <summary>The range of <see cref="_candidates"/> each part's named destinations fill, by part.</summary>
    private readonly List<(int Start, int End)> _parts = [];

    /// <summary>The text of every named destination any part holds, those left out included, until the keys are given.</summary>
    private HashSet<string> _held = new(StringComparer.Ordinal);
    private readonly List<(PdfString Key, PdfObject Value)> _tree = [];
    private readonly OutlineAssembly _outlines = new();
    private bool _given;

    /// <summary>The parts' links to one another's files; null where they are left as they are.</summary>
    private PieceLinks? _pieces;

    /// <summary>Whether the part of a split claims PDF/UA-2, which <see cref="Structural"/> writes for; null until it is asked.</summary>
    private bool? _claimsPdfUA2;

    /// <summary>The structure element a destination to each page names, by the page, once looked for; null for none.</summary>
    private readonly Dictionary<int, PdfObjectId?> _elements = new(SeededComparer.Instance);

    /// <summary>The caller's outline, which the document is written with in place of the parts'; null for theirs.</summary>
    private OwnOutline? _own;

    /// <summary>The key each named destination of the output is written under, by the text it reads as; null until one is asked for.</summary>
    private Dictionary<string, PdfString>? _keys;

    /// <summary>The first part of the base's document, read as the base is analyzed: its other parts carry the base's action.</summary>
    private int _baseOrigin = -1;

    /// <summary>The parts of each document, by the document's first part: built once, at the first part's analysis.</summary>
    private Dictionary<int, List<int>>? _documents;
    private PdfObject? _openAction;

    /// <summary>The catalog's <c>/Dests</c> of the document pages are inserted into, kept as it is; null for none.</summary>
    private PdfObject? _keptDests;

    /// <summary>The text of each key of <see cref="_keptDests"/>, which no destination of the pages inserted is given.</summary>
    private readonly List<string> _keptKeys = [];

    /// <summary>
    /// Gets why the output does not keep a PDF/UA-2 claim: a destination made for another part's links names no structure
    /// element, or what the merge writes leads to a page without one — the bookmark of a part's title, one of the caller's
    /// outline, the opening given, a link to another part made internal —; null where none does. Known once the merge wrote its
    /// keys (<see cref="Write"/>). With it, the part that breaks it, as a report names it; null where no one part does.
    /// </summary>
    public (string Reason, int? Part)? PdfUA2Break { get; private set; }

    /// <inheritdoc/>
    public override bool Owns(PdfName key) => key == PdfName.Dests || key == PdfName.Outlines || key == OpenAction;

    /// <inheritdoc/>
    public override bool OwnsName(PdfName key) => key == PdfName.Dests;

    /// <inheritdoc/>
    /// <remarks>
    /// A document given as several parts is read once, through its first part (<see cref="CatalogSource.Origin"/>): its named
    /// destinations and its outline land on the first copy of their page any of its parts makes, and are left out only where
    /// none copies it; its other parts share the first's pages and names.
    /// </remarks>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        var document = part.Document;
        var cuts = document.Reader.WalkCuts;
        var list = document.Pages.Listed();

        if (part.IsBase)
        {
            _baseOrigin = part.Origin;
        }

        var reads = output.Settings.Reads;
        var index = reads is null ? null : reads.Destinations ??= DestinationIndex.Read(document, part.Catalog, list, reads.Indexes);
        var map = part.IsOrigin
            ? new DestinationMap(document.Reader, list, new DestinationMap.Document(list, Pages(part, list, output), index?.Whole.Indexes) { Whole = index?.Whole }, output.Entries, part.Reported) { CrossPart = output.Settings.CrossPart, Sheets = output.Settings.Sheets }
            : new DestinationMap(document.Reader, list, _maps[part.Origin].Shared, output.Entries, part.Reported);

        if (output.Settings.PieceLinks is { } pieces)
        {
            _pieces ??= new PieceLinks(pieces.Options, pieces.Names, _maps, _documents!, output);
            map.Pieces = new PieceLinks.View(_pieces, map, pieces.Names[part.Index], LinkedFile.IsOnServer(part.Catalog.GetDictionary(UriKey)?.Get(Base) as PdfString), part.Reported);
        }

        _maps.Add(map);
        reads?.Indexes = map.Shared.Indexes;
        var start = _candidates.Count;
        var considered = new Dictionary<PdfObjectId, (bool Explicitly, Landing Landing)>();

        if (index is not null)
        {
            Take(part, map, index, considered, output);
        }
        else if (part.IsOrigin && part.Catalog.GetDictionary(PdfName.Names) is { } names && names.GetRaw(PdfName.Dests) is { } tree)
        {
            foreach (var (key, value) in NameTreeReader.Read(document, tree, PdfName.Dests))
            {
                document.Reader.Monitor.Check();
                Consider(part, map, key, DestinationMap.Key(key), value, considered, output);
            }
        }

        if (index is null && part.IsOrigin && part.Catalog.GetDictionary(PdfName.Dests) is { } dests)
        {
            // The document pages are inserted into keeps its /Dests as it is, which its links name as they did: its keys are
            // taken, so that a destination of the pages inserted is renamed rather than shadow one, and written nowhere else.
            if (part.InPlace)
            {
                _keptDests = part.Catalog.GetRaw(PdfName.Dests);
            }

            foreach (var (key, value) in dests)
            {
                document.Reader.Monitor.Check();
                Consider(part, map, key, key.Value, value, considered, output, keptAsIs: part.InPlace);
            }
        }

        // What the links of a split's other parts lead to in this one, under names the document does not give.
        foreach (var (name, destination) in output.Settings.CrossPart?.Created ?? [])
        {
            // Recorded under no name of the document's: a link of this part that names one the document lacks goes nowhere.
            var value = OpenActionReader.Written(destination, PdfInteger.Create(destination.Page.Value));
            var key = DestinationMap.Key(name);
            _candidates.Add(new Candidate(part.Index, part.Reported, name, key, key, name, value) { Created = destination });
        }

        _parts.Add((start, _candidates.Count));

        if (output.Settings.Outline is null)
        {
            _outlines.Analyze(part, map, output, _documents?.GetValueOrDefault(part.Origin));
        }

        DocumentRewriter.ThrowIfCut(document.Reader, cuts);

        // A part opened again for its copy is closed after its analysis: the map holds nothing of it until it is rebound.
        if (part.Reopened)
        {
            map.Detach();
        }
    }

    /// <summary>
    /// Gives each page of <paramref name="part"/>'s document that a part of it copies the page of the document written it
    /// lands on: the first copy, where several parts copy it, so that a destination lands once.
    /// </summary>
    private Dictionary<PdfObjectId, PdfObjectId> Pages(in CatalogSource part, PageList list, CatalogOutput output)
    {
        var pages = new Dictionary<PdfObjectId, PdfObjectId>();

        // The parts of each document, listed once for every document.
        if (_documents is null)
        {
            _documents = new Dictionary<int, List<int>>(SeededComparer.Instance);

            for (var p = 0; p < output.Layout.Length; p++)
            {
                var origin = output.Layout[p].Origin;

                if (!_documents.TryGetValue(origin, out var parts))
                {
                    _documents.Add(origin, parts = []);
                }

                parts.Add(p);
            }
        }

        foreach (var p in _documents[part.Index])
        {
            var (_, given, first) = output.Layout[p];
            Add(pages, list, given, first, output);
        }

        return pages;

        static void Add(Dictionary<PdfObjectId, PdfObjectId> pages, PageList list, int[] given, int first, CatalogOutput output)
        {
            for (var i = 0; i < given.Length; i++)
            {
                // Each part's pages were counted against its own opening of the document: the first's may count fewer.
                if (given[i] >= list.Count)
                {
                    throw PageAssemblyWriter.Changed("a part of its document names a page the first part's opening lacks");
                }

                if (list[given[i]].Id is { Number: > 0 } id)
                {
                    _ = pages.TryAdd(id, output.Tree.Page(first + i));
                }
            }
        }
    }

    /// <inheritdoc/>
    public override void Prepare(in CatalogPart part, CatalogOutput output)
    {
        if (!_given)
        {
            _given = true;
            Give(output);

            if (output.Settings.Outline is { } outline)
            {
                _own = new OwnOutline(outline, output);
            }
            else
            {
                _outlines.Link(output);
            }

            PdfUA2Break = (_own is null ? _outlines.Page : _own.Page) is { } page ? (OutlineEditor.Unstructured(page), _own is null ? _outlines.TitledPart : null)
                : output.Settings.OpenAction?.Destination is { } opening ? (string.Create(CultureInfo.InvariantCulture, $"the opening given leads to page {opening.Page.Value}, and names no structure element there (ISO 14289-2, 8.8)"), null)
                : null;
        }

        var map = _maps[part.Source.Index];

        if (part.Source.Reopened)
        {
            map.Rebind(part.Source.Document.Reader, part.Source.Document.Pages.Listed());
        }

        map.Attach(part.Copier);
        map.Pieces?.Bind(part.Source.Document);
    }

    /// <inheritdoc/>
    /// <remarks>The part's outline is written a few items a step: a large one would otherwise sit whole in a deferred writer.</remarks>
    public override IEnumerable<bool> Collecting(CatalogPart part, CatalogOutput output)
    {
        var map = CollectNames(part, output);

        // The caller's outline is written once, with the first part.
        var items = _own is null ? _outlines.Write(part, output) : part.Source.Index == 0 ? _own.Write(output, KeyFor) : [];

        foreach (var step in items)
        {
            yield return step;
        }

        OpenActionOf(part, map, output);

        if (map.ActionsLost > 0)
        {
            output.Report(
                PdfOperationCode.ActionDestinationRemoved,
                $"{map.ActionsLost.ToString(CultureInfo.InvariantCulture)} {(map.ActionsLost == 1 ? "go-to action or link" : "go-to actions or links")} named a destination the document written does not hold: each goes nowhere.",
                part.Source.Reported);
        }
    }

    /// <summary>Adds the named destinations <paramref name="part"/> keeps to the output's tree, and gives its map.</summary>
    private DestinationMap CollectNames(in CatalogPart part, CatalogOutput output)
    {
        var source = part.Source;
        var map = _maps[source.Index];
        var (start, end) = _parts[source.Index];
        var values = new Dictionary<PdfObjectId, (PdfObject Written, bool IsStructured)>();
        var reread = source.Reopened && start < end ? Reread(source) : null;

        for (var i = start; i < end; i++)
        {
            source.Document.Reader.Monitor.Check();
            var candidate = _candidates[i];
            var value = candidate.Created is { } created ? Structural(part, map, created, candidate.Value!, output)
                : candidate.Value ?? Again(reread!, candidate);
            var key = candidate.WrittenKey ?? candidate.Key;
            var (written, isStructured) = Value(value, map, part, values);
            _tree.Add((key, written));

            candidate.IsStructured = isStructured;

            if (!isStructured && PdfUA2Break is null && _own?.Names(key) == true)
            {
                PdfUA2Break = (OutlineEditor.Unstructured(key), null);
            }
        }

        return map;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The map rewrites every object the part's copier writes, those of the merges after this one and of their completion
    /// included: it lets go of what it read the part through only once the copier wrote its last object.
    /// </remarks>
    public override void Release(in CatalogPart part) => _maps[part.Source.Index].Detach();

    /// <summary>
    /// Gives <paramref name="value"/>, that of a destination made for the links of a split's other parts, as a part that claims
    /// PDF/UA-2 is to hold it: with a structure destination (<c>/SD</c>) to an element that has content on its page. Where
    /// there is none it can name, the claim does not hold (<see cref="PdfUA2Break"/>).
    /// </summary>
    /// <remarks>
    /// ISO 14289-2, 8.8, as veraPDF's PDF/UA-2 profile states it — the standard itself was not at hand —: "All destinations whose
    /// target lies within the current document shall be structure destinations". The profile's tests follow links, bookmarks and the open action, not a name that nothing in
    /// its own file uses, so that veraPDF passes a part without this. A link that opens another file is not one.
    /// </remarks>
    private PdfObject Structural(in CatalogPart part, DestinationMap map, PdfDestination created, PdfObject value, CatalogOutput output)
    {
        var reads = output.Settings.Reads;
        _claimsPdfUA2 ??= reads?.Metadata?.Packet is { } packet && ConformanceClaims.Of(packet).PdfUAPart == 2;

        if (_claimsPdfUA2 == false)
        {
            return value;
        }

        if (!_elements.TryGetValue(created.Page.Value, out var element))
        {
            element = reads?.Structure is { } structure ? ElementOn(part, structure, map.Shared.Pages, created.Page) : null;
            _elements.Add(created.Page.Value, element);
        }

        if (element is { } id)
        {
            var entry = new PdfDictionary(2);
            entry.Set(D, value);
            entry.Set(Sd, OpenActionReader.Written(created, new PdfReference(id, part.Source.Document.ObjectSource)));
            return entry;
        }

        PdfUA2Break ??= (string.Create(CultureInfo.InvariantCulture, $"a link of another part leads to page {created.Page.Value} of the document, on which no structure element a destination can name has content (ISO 14289-2, 8.8)"), null);
        return value;
    }

    /// <summary>
    /// Gives the element a destination to page <paramref name="page"/> names: the first that has content there and none on the page
    /// before, where the part holds that one (<paramref name="held"/>) and a viewer may take the element to begin; or else the
    /// first that has some; null for none.
    /// </summary>
    private static PdfObjectId? ElementOn(
        in CatalogPart part, StructureIndex structure, IReadOnlyDictionary<PdfObjectId, PdfObjectId> held, PdfPageIndex page)
    {
        var pages = part.Source.Document.Pages.Listed();
        var items = structure.ContentOn(pages[page.Value].Id);
        var before = page.Value > 0 && held.ContainsKey(pages[page.Value - 1].Id) ? structure.ContentOn(pages[page.Value - 1].Id) : [];
        var begun = new HashSet<int>(SeededComparer.Instance);
        PdfObjectId? first = null;

        foreach (var item in before)
        {
            _ = begun.Add(item.Node);
        }

        foreach (var item in items)
        {
            if (part.Copier.WritesElement(structure.IdOf(item.Node)) && !begun.Contains(item.Node))
            {
                return structure.IdOf(item.Node);
            }

            // An element written in its parent has no number a destination could name: the parent stands for it.
            for (var node = item.Node; first is null && node >= 0; node = structure.ParentOf(node))
            {
                first = part.Copier.WritesElement(structure.IdOf(node)) ? structure.IdOf(node) : null;
            }
        }

        return first;
    }

    /// <summary>The value <paramref name="candidate"/> had when analyzed, as read again: refused when the part changed since.</summary>
    private static PdfObject Again(Dictionary<(bool Name, string Text), PdfObject> reread, Candidate candidate) =>
        reread.TryGetValue((candidate.Name is PdfName, candidate.Text), out var value)
            ? value
            : throw PageAssemblyWriter.Changed("a named destination it held is gone");

    /// <summary>
    /// Reads again the named destinations of a part opened again for its copy, each key's first value, as
    /// <see cref="Analyze"/> met them: the values it read lead into the document it analyzed, now closed.
    /// </summary>
    private static Dictionary<(bool Name, string Text), PdfObject> Reread(in CatalogSource part)
    {
        var values = new Dictionary<(bool Name, string Text), PdfObject>();
        var document = part.Document;

        if (part.Catalog.GetDictionary(PdfName.Names) is { } names && names.GetRaw(PdfName.Dests) is { } tree)
        {
            foreach (var (key, value) in NameTreeReader.Read(document, tree, PdfName.Dests))
            {
                document.Reader.Monitor.Check();
                _ = values.TryAdd((false, DestinationMap.Key(key)), value);
            }
        }

        if (part.Catalog.GetDictionary(PdfName.Dests) is { } dests)
        {
            foreach (var (key, value) in dests)
            {
                document.Reader.Monitor.Check();
                _ = values.TryAdd((true, key.Value), value);
            }
        }

        return values;
    }

    /// <summary>
    /// Carries the base's open action, its destination remapped; another document's is left out and reported once, at its first
    /// part. Where the caller gives one, no part's is carried, and none is reported.
    /// </summary>
    private void OpenActionOf(in CatalogPart part, DestinationMap map, CatalogOutput output)
    {
        var source = part.Source;

        if (output.Settings.OpenAction is not null || source.Catalog.GetRaw(OpenAction) is not { } openAction)
        {
            return;
        }

        if (!source.IsBase)
        {
            // A document given as several parts is reported once, at its first part; the base's other parts carry nothing
            // the base's action does not (#976), wherever the base stands among them.
            if (source.IsOrigin && source.Origin != _baseOrigin)
            {
                output.Report(PdfOperationCode.CatalogEntryDropped, "The catalog's /OpenAction is the base's alone: this part's was left out.", source.Reported);
            }

            return;
        }

        var action = openAction.Resolve() is PdfDictionary;
        var landing = action ? map.ResolveAction(openAction) : map.Resolve(openAction);

        if (landing.Fate == DestinationFate.Kept)
        {
            // An action is carried whole, its go-to's destination named as the document written names it as it is carried.
            _openAction = part.Copier.Carry(action ? openAction : map.Replacement(openAction) ?? openAction, part.Buffer);
        }
        else
        {
            output.Report(
                PdfOperationCode.OpenActionRemoved,
                $"The document opened {DestinationMap.Where(landing)}: the document written opens at its first page.",
                source.Reported);
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        if (_pieces is { } pieces)
        {
            // Every link is written by now, and every name's value.
            int? leading = null;
            PdfUA2Break ??= pieces.LeadsToPage ? ("a link to another part, made internal, leads to a page, and names no structure element there (ISO 14289-2, 8.8)", pieces.LeadingPart)
                : _candidates.Find(candidate => !candidate.IsStructured && pieces.LeadsTo(candidate.WrittenKey ?? candidate.Key, out leading)) is { } unstructured
                    ? ($"a link to another part, made internal, leads to the named destination {DestinationMap.Quote(unstructured.WrittenKey ?? unstructured.Key)}, which names no structure element (ISO 14289-2, 8.8)", leading)
                : null;
        }

        if (_tree.Count > 0)
        {
            NameTreeWriter.Sort(_tree);
            var root = NameTreeWriter.Write(output.Writer, _tree, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
            output.Names.Set(PdfName.Dests, PdfObjectCopier.Own(root));
        }

        if ((_own is null ? _outlines.WriteRoot(output) : _own.Root) is { } outline)
        {
            output.Catalog.Set(PdfName.Outlines, PdfObjectCopier.Own(outline));
        }

        if (output.Settings.OpenAction?.Destination is { } given)
        {
            // The assembler refused a page past the last before the write began (PdfAssembler.Own).
            Debug.Assert((int)given.Page < output.Tree.Count, "The caller's open action names a page written.");
            output.Catalog.Set(OpenAction, OpenActionReader.Written(given, PdfObjectCopier.Own(output.Tree.PageAt(given.Page))));
        }
        else if (_openAction is { } openAction and not PdfNull)
        {
            output.Catalog.Set(OpenAction, openAction);
        }

        if (_keptDests is { } dests)
        {
            output.Catalog.Set(PdfName.Dests, dests);
        }
    }

    /// <summary>
    /// Takes in the named destinations a part of a split keeps, those of <paramref name="index"/> that lead to its pages, and
    /// reports the others: the first, and how many more.
    /// </summary>
    private void Take(
        in CatalogSource part,
        DestinationMap map,
        DestinationIndex index,
        Dictionary<PdfObjectId, (bool Explicitly, Landing Landing)> considered,
        CatalogOutput output)
    {
        var reads = output.Settings.Reads!;
        var kept = index.Pages.Of(map.Shared.Pages.Keys);
        kept.Sort();
        _held = index.Texts;

        foreach (var at in kept)
        {
            part.Document.Reader.Monitor.Check();
            Taken(part, index.Entries[at]);
        }

        var left = index.Entries.Count - kept.Count;
        var next = 0;
        var listed = 0;

        for (var at = 0; left > 0 && listed < DocumentReads.MaxListed; at++)
        {
            if (next < kept.Count && kept[next] == at)
            {
                next++;
                continue;
            }

            Taken(part, index.Entries[at]);
            left--;
            listed++;
        }

        reads.CountUnlisted(PdfOperationCode.NamedDestinationRemoved, left);

        void Taken(in CatalogSource source, DestinationIndex.Entry entry)
        {
            reads.CountDestination(entry.Key.Length + entry.Text);
            Consider(source, map, entry.Name, entry.Key, entry.Value, considered, output);
        }
    }

    /// <summary>
    /// Takes in a named destination of a part, <paramref name="name"/> its key as the source holds it and
    /// <paramref name="key"/> its bytes: kept where it lands, left out and reported where it does not. A value the source
    /// holds as an object of its own, which many keys may name, is looked at once (<paramref name="considered"/>). An entry
    /// <paramref name="keptAsIs"/>, of the <c>/Dests</c> of the document pages are inserted into, stays where it is: its key
    /// taken, neither written in the tree nor reported.
    /// </summary>
    private void Consider(
        in CatalogSource part,
        DestinationMap map,
        PdfObject name,
        string key,
        PdfObject value,
        Dictionary<PdfObjectId, (bool Explicitly, Landing Landing)> considered,
        CatalogOutput output,
        bool keptAsIs = false)
    {
        var nameObject = name is PdfName;

        // The key as the name tree holds it, a string: a name's bytes, written as a string.
        var written = name as PdfString ?? new PdfString(Encoding.Latin1.GetBytes(key));
        var text = NameKeys.TextOf(key);
        _ = _held.Add(text);
        var (explicitly, landing) = map.Look(value, considered);

        if (keptAsIs)
        {
            // An entry of a /Dests kept as it is: what names it finds it where it did, whether it goes somewhere or not.
            _keptKeys.Add(text);
            map.Name(nameObject, key, target: landing.Target, asItIs: true);
            return;
        }

        if (landing.Fate == DestinationFate.Kept)
        {
            map.Name(nameObject, key, written, target: landing.Target);
            // A part opened again for its copy reads its value again then: this one leads into a document closed.
            _candidates.Add(new Candidate(part.Index, part.Reported, name, key, text, written, part.Reopened ? null : value, part.InPlace));
            return;
        }

        map.Name(nameObject, key, page: landing.Page);

        // A key of the document pages are inserted into that goes nowhere is left out, and given to none of the pages': what
        // names it goes nowhere still.
        if (part.InPlace)
        {
            _keptKeys.Add(text);
        }

        output.Report(
            PdfOperationCode.NamedDestinationRemoved,
            explicitly
                ? $"The named destination {DestinationMap.Quote(name)} went {DestinationMap.Where(landing)}: it was left out."
                : $"The named destination {DestinationMap.Quote(name)} is no destination: it was left out.",
            part.Reported);
    }

    /// <summary>Gives every named destination kept the key it is written under, once every part is analyzed.</summary>
    private void Give(CatalogOutput output)
    {
        var keys = new NameKeys(_held, output.Settings.Reads);

        // The keys of the document pages are inserted into stay its own: what it holds names them as they are.
        foreach (var text in _keptKeys)
        {
            keys.Claim(text);
        }

        foreach (var candidate in _candidates)
        {
            if (candidate.Own)
            {
                keys.Claim(candidate.Read);
                continue;
            }

            var renamed = keys.Give(candidate.Key, candidate.Read);

            if (!ReferenceEquals(renamed, candidate.Key))
            {
                candidate.WrittenKey = renamed;
                _maps[candidate.Part].Rename(candidate.Name is PdfName, candidate.Text, renamed);
                output.Report(
                    PdfOperationCode.DestinationRenamed,
                    $"The named destination {DestinationMap.Quote(candidate.Name)} collides with one written before: it was renamed {DestinationMap.Quote(renamed)}, and what names it follows.",
                    candidate.Reported);
            }
        }

        // The texts were needed only to give the keys: the write holds none of them from here on.
        _held = [];
    }

    /// <summary>Gives what names the destination whose name in the output reads as <paramref name="text"/>: its key, or the text for none.</summary>
    private PdfString KeyFor(string text)
    {
        if (_keys is null)
        {
            _keys = new Dictionary<string, PdfString>(StringComparer.Ordinal);

            foreach (var candidate in _candidates)
            {
                var key = candidate.WrittenKey ?? candidate.Key;
                _ = _keys.TryAdd(NameKeys.TextOf(DestinationMap.Key(key)), key);
            }
        }

        return _keys.TryGetValue(text, out var given) ? given : PdfString.FromText(text);
    }

    /// <summary>
    /// Gives the value a named destination kept is written as in the name tree, carried through its part's copier: one the
    /// source holds as an object of its own written once, whatever number of keys name it (<paramref name="values"/>). And whether it
    /// is written with a structure destination.
    /// </summary>
    private static (PdfObject Written, bool IsStructured) Value(
        PdfObject value, DestinationMap map, in CatalogPart part, Dictionary<PdfObjectId, (PdfObject Written, bool IsStructured)> values)
    {
        var reference = value as PdfReference;
        PdfObjectId? shared = null;

        if (reference is not null && map.TryRecall(reference, values, out shared, out var known))
        {
            return known;
        }

        PdfObject written;
        var isStructured = false;

        // A direct destination may be written a level deeper than its source held it, in the tree's leaf: bounded, it nests no
        // deeper than a destination does.
        if ((reference is null ? value : map.Chain.Value(reference, shared)) is PdfDictionary dictionary)
        {
            var entry = new PdfDictionary(2);
            entry.Set(D, DestinationMap.Bounded(map.Replacement(dictionary.GetRaw(D)!) ?? dictionary.GetRaw(D)!));

            // A structure destination (PDF 2.0) is carried where its element is one the structure merge writes.
            if (dictionary.GetRaw(Sd) is { } structure && DestinationMap.Structured(part.Copier, structure))
            {
                entry.Set(Sd, DestinationMap.Bounded(structure));
                isStructured = true;
            }

            written = reference is null ? part.Copier.Carry(entry, part.Buffer) : PdfObjectCopier.Own(part.Copier.WriteDirect(entry, part.Buffer));
        }
        else
        {
            written = part.Copier.Carry(DestinationMap.Bounded(map.Replacement(value) ?? value), part.Buffer);
        }

        if (reference is not null)
        {
            ReferenceChain.Remember(reference, values, shared, (written, isStructured));
        }

        return (written, isStructured);
    }

    /// <summary>A named destination kept: its key as its part holds it, a name or a string, and its value.</summary>
    /// <param name="Part">The part's index.</param>
    /// <param name="Reported">The part's number in the report.</param>
    /// <param name="Name">The key, a name of <c>/Dests</c> or a string of the name tree.</param>
    /// <param name="Text">The key's bytes, a character each.</param>
    /// <param name="Read">The text the key reads as: <paramref name="Text"/> itself where its bytes read as themselves.</param>
    /// <param name="Key">The key as the name tree holds it, a string.</param>
    /// <param name="Value">The value, as its part holds it; null where the part is opened again for its copy, and read again then.</param>
    /// <param name="Own">Whether the key is one of the document pages are inserted into, never renamed.</param>
    private sealed record Candidate(int Part, int? Reported, PdfObject Name, string Text, string Read, PdfString Key, PdfObject? Value, bool Own = false)
    {
        /// <summary>Gets or sets the key the destination is renamed to, where it collides; null where it keeps its own.</summary>
        public PdfString? WrittenKey { get; set; }

        /// <summary>Gets where it leads, for one made for the links of a split's other parts; null for one of the document's.</summary>
        public PdfDestination? Created { get; init; }

        /// <summary>Gets or sets a value indicating whether it is written with a structure destination.</summary>
        public bool IsStructured { get; set; }
    }
}
