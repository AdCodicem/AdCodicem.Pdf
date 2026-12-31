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
/// catalog resolves to nothing, and <c>/Parent</c> is left out of every object copied — a field's —, though not of a
/// dictionary written inside another, nor where the caller gives it (<see cref="Replace"/>): the structures it leads into
/// belong to a document's catalog, whose merges give the links they keep. A popup's is kept where it names an annotation the
/// copy has given its number by then — its markup, listed by the page the popup lies on, or written before it —, so that it
/// still opens over its markup; elsewhere it is left out.
/// </para>
/// <para>
/// <b>What a caller decides.</b> A merge of the catalog reserves the number of an object it will write itself
/// (<see cref="Reserve"/>, <see cref="WriteReserved"/>), replaces entries of an object before it is written
/// (<see cref="Replace"/>), or leaves an object out, every reference to it then written as nothing (<see cref="Omit"/>).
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
/// live to the numbers it reserved for them (<see cref="Premap"/>), and excludes those it pruned (<see cref="UseExclusion"/>),
/// before the first page: a reference copied to an element resolves to the element written, or to nothing. The keys a copied page,
/// annotation or XObject holds into the parent tree — <c>/StructParents</c>, <c>/StructParent</c> — are given anew through
/// its <see cref="IStructureKeys"/> (<see cref="UseStructureKeys"/>), or left out where it maps none; with none given, they
/// are copied as they are. So are those of a dictionary written direct inside another — an annotation an invalid file writes
/// in a page's <c>/Annots</c> (ISO 32000-1, Table 30) — and of a value carried (#939); a value that holds such a dictionary
/// is never shared (<see cref="StructuralKeys"/>).
/// </para>
/// <para>
/// <b>Signature values.</b> A signature covers the bytes of the file it was made in, which the document written is not: every
/// dictionary written whose own <c>/FT</c> is the name <c>/Sig</c> — an object, a dictionary written direct inside one, a
/// value carried — is written without its <c>/V</c> (#928), whatever the form's field tree says, as a widget split from its
/// form by an earlier tool still holds its value. What the copy leaves out is found, reported and refused before a byte is
/// written (<see cref="PartSignaturePolicy"/>).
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
    private static readonly PdfName AF = PdfName.Get("AF");
    private static readonly PdfName Popup = PdfName.Get("Popup");
    private static readonly PdfName Screen = PdfName.Get("Screen");
    private static readonly PdfName Movie = PdfName.Get("Movie");
    private static readonly PdfName Sound = PdfName.Get("Sound");
    private static readonly PdfName RichMedia = PdfName.Get("RichMedia");
    private static readonly PdfName ThreeD = PdfName.Get("3D");
    private static readonly PdfName Rect = PdfName.Get("Rect");
    private static readonly PdfName FT = PdfName.Get("FT");
    private static readonly PdfName Sig = PdfName.Get("Sig");
    private static readonly PdfName V = PdfName.Get("V");
    private static readonly PdfName ByteRange = PdfName.Get("ByteRange");
    private static readonly PdfName DocTimeStamp = PdfName.Get("DocTimeStamp");
    private static readonly PdfName Widget = PdfName.Get("Widget");

    private readonly PdfDocument _document;
    private readonly PdfFileReader _reader;
    private readonly PdfFileReader _monitor;
    private readonly IObjectOutput _writer;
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

    /// <summary>The objects of the source whose numbers the caller reserved, and writes through <see cref="WriteReserved"/>.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _reserved = [];

    /// <summary>The objects of the source every reference to which is written as nothing (<see cref="Omit"/>).</summary>
    private readonly HashSet<PdfObjectId> _omitted = [];

    /// <summary>The entries replaced in dictionaries of the source when they are written (<see cref="Replace"/>).</summary>
    private readonly Dictionary<PdfObjectId, Dictionary<PdfName, PdfObject?>> _replaced = [];

    /// <summary>The signatures written direct the policy reports that the copy did not meet yet (<see cref="ExpectDirectSignatures"/>).</summary>
    private int _directSignatures;

    /// <summary>What a field's type says of its value.</summary>
    private enum FieldType
    {
        /// <summary>No field gives one.</summary>
        None,

        /// <summary><c>/Sig</c>.</summary>
        Signature,

        /// <summary>Any other.</summary>
        Other,
    }

    /// <summary>Where the references read for the fields' values and types end.</summary>
    private readonly ChainEnds _ends = new();

    /// <summary>The type each field climbed through gives those under it (<see cref="FieldTypeOf"/>).</summary>
    private readonly Dictionary<PdfObjectId, FieldType> _fieldTypes = [];

    /// <summary>The name each object a <c>/Type</c> or a <c>/Subtype</c> names is, or <see cref="PdfNull"/> where it is none.</summary>
    private readonly Dictionary<PdfObjectId, PdfObject> _names = [];

    /// <summary>The type each object an <c>/FT</c> names is.</summary>
    private readonly Dictionary<PdfObjectId, FieldType> _typeObjects = [];

    /// <summary>Whether each object a <c>/V</c> names is a signature dictionary.</summary>
    private readonly Dictionary<PdfObjectId, bool> _signatureValues = [];

    private readonly Queue<Item> _queue = new();

    /// <summary>The popups met before their markup, which wait for it from the first page written to the last (<see cref="WritePopups"/>); null at any other time.</summary>
    private List<Item>? _popups;

    /// <summary>The streams met and not yet written: their data goes where the writer settles the copy (<see cref="Settle"/>).</summary>
    private readonly List<Pending> _streams = [];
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
        IObjectOutput writer,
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

    /// <summary>Whether the source says it is signed; null until a page is copied.</summary>
    private bool? _isSigned;

    /// <summary>Whether the lists of annotations met have marks, by number: pages may share one.</summary>
    private readonly Dictionary<int, bool> _marked = new(SeededComparer.Instance);

    private bool IsSigned => _isSigned ??= PageMarks.IsSigned(_document);

    /// <summary>The pages of the source not copied that a value copied referred to.</summary>
    private readonly HashSet<PdfObjectId> _droppedPages = [];

    /// <summary>The entries a dictionary copied is written with in place of its own, where the caller replaces none.</summary>
    private readonly KeyValuePair<PdfName, PdfObject?>[] _entries = new KeyValuePair<PdfName, PdfObject?>[4];

    /// <summary>What gives the keys into the output's parent tree; null to copy them as they are.</summary>
    private IStructureKeys? _structureKeys;

    // The dictionaries Carry gave keys into the output's parent tree: written with the copier as their map, they are not
    // mapped a second time, an output's key read as a part's.
    private HashSet<PdfDictionary>? _carriedKeys;

    /// <summary>What tells the objects of the source written as nothing besides the page tree's nodes and the catalog; null for none.</summary>
    private IExclusion? _exclusion;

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

        /// <summary>Gets a value indicating whether object <paramref name="source"/> of the source is an element the merge writes.</summary>
        bool Writes(PdfObjectId source);
    }

    /// <summary>
    /// Tells the objects of the source a reference to which is written as nothing, for as long as the copier lives: the
    /// structure elements a part leaves out, and the root they hang from (M06, #944).
    /// </summary>
    internal interface IExclusion
    {
        /// <summary>Gets a value indicating whether a reference to object <paramref name="source"/> is written as nothing.</summary>
        bool Excludes(PdfObjectId source);
    }

    /// <summary>Gets the pages of the source the copy writes, by their numbers.</summary>
    public IReadOnlyCollection<PdfObjectId> SourcePages => _pages.Keys;

    /// <summary>
    /// Gets the signature fields and widgets whose value the copy left out though the search of the part's signatures did not
    /// find them, each by the object it is, null for one written direct: a field an action alone names, which is not of the
    /// form (ISO 32000-1, 12.7.2).
    /// </summary>
    public List<PdfObjectId?> SignaturesLeftOut { get; } = [];

    /// <summary>
    /// Says how many of the signatures found for the part are written direct in a widget written direct: so many the copy
    /// leaves out that <see cref="SignaturesLeftOut"/> does not tell, the policy reporting them.
    /// </summary>
    /// <param name="count">How many.</param>
    public void ExpectDirectSignatures(int count) => _directSignatures = count;

    /// <summary>Gets how many pages of the source that are not copied were referred to, each reference written as nothing.</summary>
    public int DroppedPageReferences => _droppedPages.Count;

    /// <summary>
    /// Gets how many multimedia annotations — <c>/Screen</c>, <c>/Movie</c>, <c>/Sound</c>, <c>/RichMedia</c>, <c>/3D</c> —
    /// the copy wrote, each an object of its own, as ISO 32000 has a page list its annotations: what they play is carried with
    /// them, as written (ADR 37).
    /// </summary>
    public int MediaAnnotations { get; private set; }

    /// <summary>
    /// Gets or sets where the source's destinations land in the document written: with one, a link going nowhere is left out
    /// of its page (<see cref="DestinationMap.FilterLinks"/>). The map rewrites what it names as one of
    /// <see cref="Rewriters"/>.
    /// </summary>
    public DestinationMap? Destinations { get; set; }

    /// <summary>
    /// Gets the rewrites of the values the copier writes, applied in order (<see cref="ICopyRewriter"/>): to each page, each
    /// object it reaches and each value carried, never to an object shared across the output.
    /// </summary>
    public List<ICopyRewriter> Rewriters { get; } = [];

    /// <summary>
    /// Gets or sets what leaves out of each page, and of each form, pattern and font it leads to, the resources its content
    /// does not name (<see cref="PdfResourceUsage"/>); null to copy every one.
    /// </summary>
    public PdfResourceUsage? Resources { get; set; }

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

    /// <summary>
    /// Gets a value indicating whether object <paramref name="source"/> of the source is a structure element the structure
    /// merge writes (<see cref="UseStructureKeys"/>): a reference to it lands on the element written, not on a copy of the
    /// tree it hangs from.
    /// </summary>
    public bool WritesElement(PdfObjectId source) => _structureKeys?.Writes(source) == true;

    /// <summary>Throws when the operation was canceled: a walk of the source's objects outside the copy checks so too.</summary>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    public void Check() => _monitor.Monitor.Check();

    /// <summary>Gives the page of the output that page <paramref name="source"/> of the source is copied as, if it is.</summary>
    public bool TryGetPage(PdfObjectId source, out PdfObjectId target) => _pages.TryGetValue(source, out target);

    /// <summary>
    /// Gets a value indicating whether the source is the document the output writes into, kept in place (#1038): each of its
    /// objects is its own target, never read nor written — a reference to one, carried or written, names it as it is —, and
    /// what a merge writes of it is written as the output's. Nothing the source holds is left out: a signature's value stays.
    /// </summary>
    public bool InPlace { get; init; }

    /// <summary>
    /// Gets whether the node of the output the pages are written under gives a crop box, and a rotation, that a page written
    /// would inherit in place of its document's: a page that has none of its own is then given its media box as its crop box,
    /// and no rotation, as its document gave it (#1038).
    /// </summary>
    public (bool CropBox, bool Rotate) Shadowed { get; init; }

    /// <summary>
    /// Gets or sets the pages of the document that other parts of it copy, each to the page of the document written that is
    /// its first copy: a reference to one is written as that page, not dropped, though this copier copies other pages.
    /// </summary>
    public IReadOnlyDictionary<PdfObjectId, PdfObjectId>? Elsewhere { get; set; }

    /// <summary>
    /// Gets the decoding of the color profiles the keys read, shared by the copiers of one operation so that each encoding
    /// decodes once and all within one budget; a copier of its own by default.
    /// </summary>
    public ProfileDecoding Profiles { get; init; } = new();

    /// <summary>
    /// Gets a value indicating whether an object of the shared context is looked up in the output's deduplication index by its
    /// structural key, and one equal to an object written already maps to it: true by default; false copies every object as
    /// its own, its key never computed.
    /// </summary>
    public bool Deduplicate { get; init; } = true;

    /// <summary>Gets a value indicating whether object <paramref name="source"/> is a page of the source, copied or not.</summary>
    public bool IsPage(PdfObjectId source) => _allPages.Contains(source);

    /// <summary>
    /// Has a reference to each object of the source <paramref name="exclusion"/> excludes written as a reference to nothing,
    /// as one to a node of the page tree is, until another exclusion is used, or this one is let go (<see cref="ReleaseExclusion"/>): a
    /// set the copier asks rather than one it is given, so that excluding costs nothing per object excluded.
    /// </summary>
    public void UseExclusion(IExclusion exclusion) => _exclusion = exclusion;

    /// <summary>Lets go of the exclusion used (<see cref="UseExclusion"/>), and of what it holds: nothing is excluded any more.</summary>
    public void ReleaseExclusion() => _exclusion = null;

    /// <summary>
    /// Writes page <paramref name="page"/> of the source as object <paramref name="target"/> under node
    /// <paramref name="parent"/>, its inherited attributes made its own, then every object it leads to.
    /// </summary>
    /// <param name="target">The page's number, reserved.</param>
    /// <param name="page">The page.</param>
    /// <param name="parent">The node of the output's tree that holds it.</param>
    /// <param name="index">The page's index in the document written.</param>
    /// <param name="buffer">The copy buffer.</param>
    /// <param name="associated">
    /// A file specification of the output to add to the page's associated files, <c>/AF</c>, after its own; default for none.
    /// </param>
    public void WritePage(PdfObjectId target, PdfPage page, PdfObjectId parent, int index, byte[] buffer, PdfObjectId associated = default)
    {
        _popups ??= [];
        CountInherited(page);
        var written = Flattened(page.Dictionary, page.Values, Own(parent), copy: true);

        if (Shadowed.CropBox && PdfPage.Present(written.GetRaw(PdfName.CropBox)) is null)
        {
            written.Set(PdfName.CropBox, written.GetRaw(PdfName.MediaBox)!);
        }

        if (Shadowed.Rotate && PdfPage.Present(written.GetRaw(PdfName.Rotate)) is null)
        {
            written.Set(PdfName.Rotate, PdfInteger.Zero);
        }

        MapStructureKey(written, StructParents);

        // A page is no content item, but one that says it is takes a key of the output's, never one another may hold.
        MapStructureKey(written, StructParent);
        Associate(written, associated);

        var annotations = written.GetRaw(PdfName.Annots) ?? PdfNull.Instance;

        // Before the search, which reads what the copy writes and nothing it leaves out.
        if (Destinations is { } destinations && annotations is not PdfNull && destinations.FilterLinks(annotations, index, out annotations) is { } kept)
        {
            if (kept is PdfNull)
            {
                _ = written.Remove(PdfName.Annots);
            }
            else
            {
                written.Set(PdfName.Annots, kept);
            }
        }

        // A signed document's pages say nothing of the marks some annotations are, which the output may no more be known to have (PageMarks).
        if (IsSigned && !written.ContainsKey(PageMarks.Key) && HasMarks(annotations))
        {
            written.Set(PageMarks.Key, PdfBoolean.True);
        }

        if (Resources?.Prune(written, annotations, index) is { } pruned)
        {
            written.Set(PdfName.Resources, pruned);
        }

        if (written.GetRaw(PdfName.Resources) is { } resources)
        {
            MapShared(resources);
        }

        _shared = false;
        _writer.WriteObject(target, Rewritten(written), this, _objectStreams);
        Drain(buffer);
    }

    /// <summary>Whether <paramref name="annotations"/>, what a page lists, has a mark of this library.</summary>
    private bool HasMarks(PdfObject annotations)
    {
        if (annotations is not PdfReference reference)
        {
            return Any(annotations);
        }

        var number = reference.Target().Number;

        if (!_marked.TryGetValue(number, out var isMarked))
        {
            _marked[number] = isMarked = Any(annotations.Resolve());
        }

        return isMarked;

        static bool Any(PdfObject? list) =>
            list is PdfArray entries && entries.Any(static entry => entry.AsDictionary() is { } annotation && PageMarks.IsAnnotation(annotation));
    }

    /// <summary>
    /// Writes a blank page of US Letter size with no resources as object <paramref name="target"/>, with
    /// <paramref name="associated"/>, when set, as its one associated file (<see cref="WritePage"/>).
    /// </summary>
    public void WriteBlank(PdfObjectId target, PdfObjectId parent, PdfObjectId associated = default)
    {
        var written = new PdfDictionary(5);
        written.Set(PdfName.Type, PdfName.Page);
        written.Set(PdfName.Parent, Own(parent));
        written.Set(PdfName.MediaBox, Letter());
        written.Set(PdfName.Resources, new PdfDictionary(0));

        if (Shadowed.CropBox)
        {
            written.Set(PdfName.CropBox, Letter());
        }

        if (Shadowed.Rotate)
        {
            written.Set(PdfName.Rotate, PdfInteger.Zero);
        }

        Associate(written, associated);
        _writer.WriteObject(target, written, this, _objectStreams);
    }

    /// <summary>
    /// Writes a page of the source as a form XObject: <paramref name="data"/> under <paramref name="dictionary"/>, a dictionary of
    /// the caller's that holds references of the source — the page's resources, shared across the output as a page's are — and none of its keys
    /// into the parent tree.
    /// </summary>
    /// <returns>The form's number: its data is written where the writer settles the copy (<see cref="Settle"/>).</returns>
    public PdfObjectId WriteForm(PdfDictionary dictionary, PdfStreamData data, byte[] buffer)
    {
        MapShared(dictionary.GetRaw(PdfName.Resources) ?? PdfNull.Instance);
        var target = _writer.Reserve();
        _queue.Enqueue(new Item(target, new PdfStream((PdfDictionary)Rewritten(dictionary), data), shared: false));
        Drain(buffer);
        return target;
    }

    /// <summary>
    /// Has every reference to object <paramref name="source"/> of the source written as nothing — left out of a dictionary,
    /// null in an array —, wherever the copy meets one: a value no copy may carry, such as a signature dictionary. Called before
    /// the pages are copied, so that no reference to it was mapped already.
    /// </summary>
    public void Omit(PdfObjectId source) => _omitted.Add(source);

    /// <summary>
    /// Has the entry <paramref name="key"/> of dictionary <paramref name="source"/> of the source written as
    /// <paramref name="value"/> when the copy writes that dictionary — its other entries copied as they are, in place, with no
    /// copy of the dictionary made. The value is a scalar or an array of
    /// scalars, written as it is: a reference in it names an object of the output, built with <see cref="Own"/>, for the
    /// copier does not map it. Not for a page, which <see cref="WritePage"/> writes, nor a stream. Called before the
    /// copy writes that dictionary; a later call for the same key, here or to <see cref="LeaveOut"/>, replaces the earlier, and
    /// the entries are forgotten once the dictionary is written.
    /// </summary>
    public void Replace(PdfObjectId source, PdfName key, PdfObject value) => Replacements(source)[key] = value;

    /// <summary>
    /// Has the entry <paramref name="key"/> of dictionary <paramref name="source"/> of the source left out when the copy writes
    /// that dictionary, under the terms of <see cref="Replace"/>.
    /// </summary>
    public void LeaveOut(PdfObjectId source, PdfName key) => Replacements(source)[key] = null;

    /// <summary>Gives what the entries of dictionary <paramref name="source"/> are written as, by key: null where one is left out.</summary>
    private Dictionary<PdfName, PdfObject?> Replacements(PdfObjectId source)
    {
        if (!_replaced.TryGetValue(source, out var entries))
        {
            entries = [];
            _replaced.Add(source, entries);
        }

        return entries;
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
        _queue.Enqueue(new Item(target, value, shared: false));
        Drain(buffer);
    }

    /// <summary>
    /// Writes <paramref name="value"/>, a dictionary or an array of the caller's that may hold references of the source and
    /// of the output, as object <paramref name="target"/>, reserved, and every object it leads to.
    /// </summary>
    public void WriteObject(PdfObjectId target, PdfObject value, byte[] buffer)
    {
        _shared = false;
        _writer.WriteObject(target, Rewritten(value), this, _objectStreams);
        Drain(buffer);
    }

    /// <summary>
    /// Gives the structural key of <paramref name="value"/>, a direct value of the source, as <see cref="StructuralKeys"/>
    /// keys an object: what tells two values of two sources apart, or null when it holds what no key names.
    /// </summary>
    public ObjectKey? KeyOfValue(PdfObject value) => _keys.KeyOfValue(value);

    /// <summary>
    /// Gives a reference to an object of its own that <paramref name="value"/>, a value the copier writes in place of one of
    /// the source, is written as when the walk reaches it: what the source held once by reference is written once, however
    /// many values refer to it.
    /// </summary>
    public PdfReference WriteOnce(PdfObject value)
    {
        var target = _writer.Reserve();
        _queue.Enqueue(new Item(target, value, shared: false));
        return Own(target);
    }

    /// <summary>
    /// Gives <paramref name="value"/>, a value of the source, as the output holds it: each reference to an object of the
    /// source mapped to the object written in its place, a direct dictionary or array rebuilt around its mapped entries, a
    /// scalar as it is. Every object it leads to is written by the time this returns. The copier's
    /// rewrites (<see cref="Rewriters"/>) are applied to it first.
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
    /// the reader's nesting guard. Each dictionary is carried as the copy writes one: a signature field's value left out, its
    /// keys into the parent tree mapped or left out.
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
        value = Rewritten(value);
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
                var signature = LeavesValueOut(dictionary);

                if (_structureKeys is not null && HoldsStructureKey(dictionary))
                {
                    (_carriedKeys ??= new(ReferenceEqualityComparer.Instance)).Add(into);
                }

                foreach (var (key, entry) in dictionary)
                {
                    if (signature && key == V)
                    {
                        continue;
                    }

                    if (_structureKeys is not null && (key == StructParent || key == StructParents))
                    {
                        if (_structureKeys.TryMapKey(entry, out var structureKey))
                        {
                            into.Set(key, PdfInteger.Create(structureKey));
                        }

                        continue;
                    }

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
    /// Gives object <paramref name="source"/> of the source the number <paramref name="target"/>, which the caller reserved:
    /// a reference to it is written as a reference to <paramref name="target"/>, and the copy writes it only when
    /// <see cref="WriteReserved"/> asks — a form's field, which its widget's page and the form both name.
    /// </summary>
    public void Reserve(PdfObjectId source, PdfObjectId target) => _reserved.Add(source, target);

    /// <summary>Writes object <paramref name="source"/>, reserved, under its number, and every object it leads to.</summary>
    public void WriteReserved(PdfObjectId source, byte[] buffer)
    {
        _queue.Enqueue(new Item(_reserved[source], source, Shared: false));
        Drain(buffer);
    }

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

    /// <summary>Gets what loading objects of the document again took, whoever asked for them (<see cref="PdfFileReader.ReloadingCost"/>).</summary>
    public long ReloadingCost => _reader.ReloadingCost;

    /// <summary>Gets how many entries the tables that tell an object loaded again hold (<see cref="PdfFileReader.ReloadTables"/>).</summary>
    public int ReloadTables => _reader.ReloadTables;

    /// <summary>
    /// Has the pages written without the resources they do not use, what is kept because their content is not known whole
    /// reported into <paramref name="entries"/> of <paramref name="part"/>. The parts of one document share the bound of
    /// what is read for it through <paramref name="reads"/>.
    /// </summary>
    public void Prune(List<PdfOperationEntry> entries, int? part = null, DocumentReads? reads = null)
    {
        _reader.CountReloads();
        Resources = new PdfResourceUsage(this, _document.Catalog?.GetRaw(PdfName.Get("AcroForm")) ?? PdfNull.Instance, _reader.Guard, entries, part, reads);
    }

    /// <summary>Has the document's reader tell what loading objects again takes no more: nothing weighs it any longer.</summary>
    public void EndCountingReloads() => _reader.CountReloads(counting: false);

    /// <summary>
    /// Reads object <paramref name="id"/> of the source as the copy writes it: a holder of content with the resources
    /// <see cref="Resources"/> gives it, so that its key names what is written and nothing it leaves out is read.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The guard cut a read.</exception>
    internal PdfObject ReadPruned(PdfObjectId id)
    {
        var value = Read(id);

        if (Resources?.RecordOf(id) is { } record && value is PdfStream marked)
        {
            var own = marked.Dictionary.Clone();
            own.Set(PageMarks.Key, record);
            return new PdfStream(own, marked.Data);
        }

        if (Resources?.PrunedOf(id) is not { } resources)
        {
            return value;
        }

        // The scan met the object as a stream or a dictionary, and the index was settled before it.
        var stream = value as PdfStream;
        var dictionary = (stream?.Dictionary ?? (PdfDictionary)value).Clone();
        dictionary.Set(PdfName.Resources, resources);
        return stream is null ? dictionary : new PdfStream(dictionary, stream.Data);
    }

    /// <summary>Gets a value indicating whether a reference to object <paramref name="id"/> is written as nothing.</summary>
    private bool Excluded(PdfObjectId id) => _structural.Contains(id) || _exclusion?.Excludes(id) == true;

    /// <summary>
    /// Whether object <paramref name="id"/>, whose value is <paramref name="value"/>, may be shared: no page, node of the
    /// page tree or catalog, nothing that carries <c>/StructParent</c> or <c>/StructParents</c>, and no parameters of a file
    /// the source's attachments added, which that file's copy fills only as it writes it.
    /// </summary>
    public bool Shareable(PdfObjectId id, PdfObject value)
    {
        if (_allPages.Contains(id) || Excluded(id) || _document.IsAddedFileParameters(id))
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
            || !HoldsStructureKey(dictionary) && !(dictionary.GetRaw(PdfName.Type) is PdfName type && (type == Ocg || type == Ocmd));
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

    /// <summary>
    /// Tells whether a reference to object <paramref name="id"/> is written as nothing though the source has it: left out by the
    /// caller, a page not copied, a node of the page tree.
    /// </summary>
    public bool WritesNothing(PdfObjectId id) =>
        _omitted.Contains(id) || Excluded(id) ||
        (_allPages.Contains(id) && !_pages.ContainsKey(id) && Elsewhere?.ContainsKey(id) != true);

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

    /// <summary>
    /// Writes the popups met before the markup they open over, each under the number it was given and with its <c>/Parent</c> where a page
    /// copied since led to it: a caller of <see cref="WritePage"/> calls it after its last page, then settles the copy.
    /// </summary>
    /// <param name="buffer">The copy buffer.</param>
    public void WritePopups(byte[] buffer)
    {
        // Read again rather than held: of many popups a file may name, no more than their numbers is kept.
        var popups = _popups ?? [];
        _popups = null;

        foreach (var popup in popups)
        {
            _queue.Enqueue(popup);
        }

        Drain(buffer);
    }

    /// <summary>Tells whether <paramref name="dictionary"/> is a popup whose markup the copy gave no number yet, and may still.</summary>
    private bool Awaits(PdfDictionary dictionary) =>
        _popups is not null && dictionary.GetRaw(PdfName.Parent) is PdfReference markup && !_targets.ContainsKey(markup.Id) && !_omitted.Contains(markup.Id)
        && dictionary.GetRaw(PdfName.Subtype) is PdfName subtype && subtype == Popup;

    /// <summary>Tells whether the copy already reached object <paramref name="id"/>, asking for nothing where it did not.</summary>
    public bool Copied(PdfObjectId id) => _targets.ContainsKey(id) && !_omitted.Contains(id);

    /// <inheritdoc/>
    public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
    {
        if (_omitted.Contains(id))
        {
            mapped = default;
            return false;
        }

        if (_pages.TryGetValue(id, out mapped) || (Elsewhere is { } elsewhere && elsewhere.TryGetValue(id, out mapped)))
        {
            return true;
        }

        if (_allPages.Contains(id))
        {
            _ = _droppedPages.Add(id);
            return false;
        }

        if (Excluded(id) || _nothing.Contains(id))
        {
            return false;
        }

        if (_reserved.TryGetValue(id, out mapped) || _targets.TryGetValue(id, out mapped))
        {
            return true;
        }

        if (InPlace)
        {
            // The document written: the object is there, under its number, whatever it holds.
            mapped = id;
            return true;
        }

        if (Read(id) is PdfNull)
        {
            _ = _nothing.Add(id);
            return false;
        }

        if (_shared && Deduplicate && _keys.KeyOf(id) is { } key)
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
        _queue.Enqueue(new Item(mapped, id, _shared));
        return true;
    }

    /// <inheritdoc/>
    public PdfObjectId MapNothing(PdfObjectId id)
    {
        if (!_nulls.TryGetValue(id, out var mapped))
        {
            mapped = _writer.Reserve();
            _nulls.Add(id, mapped);
            _queue.Enqueue(new Item(mapped, PdfNull.Instance, shared: false));
        }

        return mapped;
    }

    /// <inheritdoc/>
    public PdfObjectId MapStream(PdfStream stream)
    {
        var mapped = _writer.Reserve();
        _queue.Enqueue(new Item(mapped, stream, _shared));
        return mapped;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _keys.Dispose();
        EndCountingReloads();

        // What it kept is let go with the part, whatever still refers to its copier.
        Resources = null;
    }

    /// <summary>
    /// Writes the streams the copy met and has not written, in the order they were met, and what their dictionaries lead to:
    /// the point where a write gives its bytes to the stream, asynchronously when <paramref name="flush"/> is set — between
    /// the pieces of each stream's data, and once all are written.
    /// </summary>
    /// <param name="buffer">The copy buffer.</param>
    /// <param name="flush">Whether the writer is deferred, and given to the stream through its asynchronous writes.</param>
    /// <param name="cancellationToken">Given to the stream's writes.</param>
    /// <exception cref="IOException">A source ended before a stream's data: the file changed since it was read.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public async ValueTask Settle(byte[] buffer, bool flush, CancellationToken cancellationToken)
    {
        // A stream's dictionary may lead to streams of its own: added as it is written, and written after it.
        for (var i = 0; i < _streams.Count; i++)
        {
            _monitor.Monitor.Check();
            var (target, stream, shared) = _streams[i];
            _shared = shared;
            _document.SplitReads?.CountData(stream.Data.Length);
            await _writer.WriteStream(target, stream, _monitor, buffer, this, flush, cancellationToken).ConfigureAwait(false);

            // A cancellation the data's last piece met stops the write here, before what the stream's dictionary leads to.
            _monitor.Monitor.Check();
            Drain(buffer);
        }

        _streams.Clear();

        if (flush)
        {
            await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Writes the objects given a number and not yet written, those they lead to included, in the order they were met.</summary>
    private void Drain(byte[] buffer)
    {
        while (_queue.TryDequeue(out var item))
        {
            _monitor.Monitor.Check();
            _shared = item.Shared;
            var value = item.Direct ?? ReadPruned(item.Source);

            switch (value)
            {
                case PdfStream stream:
                    if (_structureKeys is not null && HoldsStructureKey(stream.Dictionary))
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

                    // Its data is written where the writer settles the copy (Settle), which an asynchronous write awaits.
                    _streams.Add(new Pending(item.Target, stream, item.Shared));
                    break;
                case PdfDictionary read when item is { Shared: false, Direct: null } && Awaits(read):
                    _popups!.Add(item);
                    break;
                case PdfDictionary read:
                    var rewritten = item.Shared ? read : (PdfDictionary)Rewritten(read);

                    // An annotation has a /Rect; a rich media instance or configuration of the same /Subtype has none.
                    if (read.GetRaw(PdfName.Subtype) is PdfName subtype &&
                        (subtype == Screen || subtype == Movie || subtype == Sound || subtype == RichMedia || subtype == ThreeD) &&
                        read.ContainsKey(Rect))
                    {
                        MediaAnnotations++;
                    }

                    if (!item.Shared && rewritten.GetRaw(AP) is { } appearances)
                    {
                        // An annotation's appearances are resources of a kind: shared, where the annotation is not.
                        MapShared(appearances);
                        _shared = false;
                    }

                    var replaced = item.Direct is not null ? Replaced(rewritten)
                        : _replaced.Remove(item.Source, out var given) ? ReplacedAsGiven(rewritten, item.Source, given)
                        : Replaced(rewritten, item.Source);

                    if (replaced.Length > 0)
                    {
                        _writer.WriteDictionary(item.Target, rewritten, replaced, this, _objectStreams);
                    }
                    else
                    {
                        _writer.WriteObject(item.Target, rewritten, this, _objectStreams);
                    }

                    break;
                default:
                    _writer.WriteObject(item.Target, item.Shared ? value : Rewritten(value), this, _objectStreams);
                    break;
            }
        }

        // What a caller maps next is no resource, whatever was written last: a sheet's links after the form of their page.
        _shared = false;
    }

    /// <summary>
    /// Gives what <paramref name="dictionary"/>, which the caller replaces no entry of, is written with in place of its own
    /// entries: no <c>/Parent</c>, unless the dictionary is a popup whose markup the copy has given its number; no signature
    /// value; and its keys into the parent tree mapped or left out.
    /// </summary>
    /// <param name="dictionary">The dictionary written.</param>
    /// <param name="id">The object it is; none for a direct value.</param>
    private ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> Replaced(PdfDictionary dictionary, PdfObjectId? id = null)
    {
        var count = 0;

        if (dictionary.GetRaw(PdfName.Parent) is { } parent)
        {
            // A popup opens over its markup, which a page copied gave its number, before the popup's or after it (WritePopups): looking
            // it up reads nothing.
            _entries[count++] = parent is PdfReference markup && dictionary.GetRaw(PdfName.Subtype) is PdfName subtype && subtype == Popup &&
                _targets.TryGetValue(markup.Id, out var written) ? new(PdfName.Parent, Own(written)) : PdfWriter.Without(PdfName.Parent);
        }

        if (LeavesValueOut(dictionary, id))
        {
            _entries[count++] = PdfWriter.Without(V);
        }

        count = StructureKeys(dictionary, _entries, count);
        return _entries.AsSpan(0, count);
    }

    /// <summary>
    /// Gives what <paramref name="dictionary"/>, object <paramref name="id"/>, is written with in place of its own entries:
    /// those the caller replaces (<see cref="Replace"/>) or leaves out (<see cref="LeaveOut"/>), <paramref name="given"/>; and,
    /// unless they give them, no <c>/Parent</c>, no signature value, and its keys into the parent tree mapped or left out.
    /// </summary>
    private ReadOnlySpan<KeyValuePair<PdfName, PdfObject?>> ReplacedAsGiven(PdfDictionary dictionary, PdfObjectId id, Dictionary<PdfName, PdfObject?> given)
    {
        // One of a few, as a form's field: written with entries of its own.
        var entries = new KeyValuePair<PdfName, PdfObject?>[given.Count + 4];
        var at = 0;

        foreach (var entry in given)
        {
            entries[at++] = entry;
        }

        if (!given.ContainsKey(PdfName.Parent))
        {
            entries[at++] = PdfWriter.Without(PdfName.Parent);
        }

        if (!given.ContainsKey(V) && LeavesValueOut(dictionary, id))
        {
            entries[at++] = PdfWriter.Without(V);
        }

        at = StructureKeys(dictionary, entries, at, given);
        return entries.AsSpan(0, at);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// What only an invalid file writes direct: a signature field's value and a widget's <c>/Parent</c> left out, and the keys
    /// into the parent tree mapped or left out, of an annotation or a field written in an array of its page or its parent
    /// rather than as an object of its own (ISO 32000-1, 12.7.4.5 and Table 30). Any other dictionary costs a lookup or three, and is written as it is.
    /// </remarks>
    public KeyValuePair<PdfName, PdfObject?>[]? Replacing(PdfDictionary dictionary)
    {
        var signature = LeavesValueOut(dictionary);

        // As of a widget that is an object of its own (Replaced): a field the form does not give would be written for it.
        var parent = !InPlace && dictionary.GetRaw(PdfName.Parent) is { } above && Widget.Equals(NameOf(dictionary, PdfName.Subtype)) &&
            !(above is PdfReference field && _reserved.ContainsKey(_ends.Of(field)));
        var structure = _structureKeys is not null && HoldsStructureKey(dictionary) && _carriedKeys?.Contains(dictionary) != true;

        if (!signature && !structure && !parent)
        {
            return null;
        }

        var entries = new KeyValuePair<PdfName, PdfObject?>[4];
        var count = 0;

        if (signature)
        {
            entries[count++] = PdfWriter.Without(V);
        }

        if (parent)
        {
            entries[count++] = PdfWriter.Without(PdfName.Parent);
        }

        if (structure)
        {
            count = StructureKeys(dictionary, entries, count);
        }
        return count == entries.Length ? entries : entries.AsSpan(0, count).ToArray();
    }

    /// <summary>
    /// Tells whether the value of <paramref name="dictionary"/> is a signature's, which no copy carries (#925, #928, #1014):
    /// its <c>/V</c>, where its field type, its own or that of a field above it, is <c>/Sig</c>, or where no field gives one and
    /// the value reads as a signature dictionary. One the search of the part's signatures did not find, as it reaches neither
    /// the form nor a page's annotation, is told in <see cref="SignaturesLeftOut"/>.
    /// </summary>
    /// <param name="dictionary">The dictionary written.</param>
    /// <param name="id">The object it is; none for one written direct.</param>
    private bool LeavesValueOut(PdfDictionary dictionary, PdfObjectId? id = null)
    {
        if (InPlace || dictionary.GetRaw(V) is not { } value)
        {
            return false;
        }

        var target = value is PdfReference reference ? _ends.Of(reference) : (PdfObjectId?)null;

        if (target is { } known && _omitted.Contains(known))
        {
            // Found by the search, or left out for a field before this one: reported once, and not read again.
            return true;
        }

        var type = FieldTypeOf(dictionary);

        if (type == FieldType.Other)
        {
            return false;
        }

        var signature = ReadsAsSignature(value, target);

        if (type == FieldType.None && !signature)
        {
            return false;
        }

        // The search reports a value written direct in a page's widget written direct, which has no number to leave out: any
        // dictionary in a signature field's.
        if (type == FieldType.Signature && value is PdfDictionary && id is null && _directSignatures > 0)
        {
            _directSignatures--;
        }
        else if (signature)
        {
            SignaturesLeftOut.Add(id);

            if (target is { } left)
            {
                _ = _omitted.Add(left);
            }
        }

        return true;
    }

    /// <summary>
    /// Tells whether <paramref name="field"/>, whose type is its own or that of a field above it, is a signature field whose
    /// value the copy leaves out: never where the source is kept in place (<see cref="InPlace"/>).
    /// </summary>
    public bool LeavesSignatureOut(PdfDictionary field) => !InPlace && FieldTypeOf(field) == FieldType.Signature;

    /// <summary>
    /// Gives the name <paramref name="dictionary"/> holds under <paramref name="key"/>, <see cref="PdfNull"/> for none: an object many
    /// dictionaries name is read once, however large it is and however soon the reader's cache lets it go.
    /// </summary>
    private PdfObject NameOf(PdfDictionary dictionary, PdfName key)
    {
        if (dictionary.GetRaw(key) is not PdfReference reference)
        {
            return dictionary.GetRaw(key) as PdfName ?? (PdfObject)PdfNull.Instance;
        }

        var id = _ends.Of(reference);

        if (!_names.TryGetValue(id, out var name))
        {
            name = reference.Resolve() as PdfName ?? (PdfObject)PdfNull.Instance;
            _names.Add(id, name);
        }

        return name;
    }

    /// <summary>
    /// Tells whether <paramref name="value"/>, the object <paramref name="target"/> when it has a number, is a signature
    /// dictionary: each object read once.
    /// </summary>
    private bool ReadsAsSignature(PdfObject value, PdfObjectId? target)
    {
        if (target is { } id && _signatureValues.TryGetValue(id, out var known))
        {
            return known;
        }

        var signature = value.Resolve() is PdfDictionary dictionary &&
            (dictionary.ContainsKey(ByteRange) || (NameOf(dictionary, PdfName.Type) is PdfName type && (type == Sig || type == DocTimeStamp)));

        if (target is { } read)
        {
            _signatureValues.Add(read, signature);
        }

        return signature;
    }

    /// <summary>
    /// Gives the type of <paramref name="field"/>, its own or that of the nearest field above it that has one. Each field
    /// climbed through is read once for the part; a climb that comes back to one gives <see cref="FieldType.None"/>.
    /// </summary>
    private FieldType FieldTypeOf(PdfDictionary field)
    {
        List<PdfObjectId>? climbed = null;
        var type = FieldType.None;

        for (var at = field; at is not null;)
        {
            type = OwnFieldType(at);

            if (type != FieldType.None)
            {
                break;
            }

            var above = at.GetRaw(PdfName.Parent);

            if (above is PdfReference reference)
            {
                var id = _ends.Of(reference);

                if (_fieldTypes.TryGetValue(id, out type))
                {
                    break;
                }

                _fieldTypes.Add(id, FieldType.None);
                (climbed ??= []).Add(id);
            }

            at = above?.Resolve() as PdfDictionary;
        }

        if (climbed is not null)
        {
            foreach (var id in climbed)
            {
                _fieldTypes[id] = type;
            }
        }

        return type;
    }

    /// <summary>Gives the type <paramref name="field"/> writes itself, an <c>/FT</c> many fields name read once.</summary>
    private FieldType OwnFieldType(PdfDictionary field)
    {
        if (field.GetRaw(FT) is not PdfReference reference)
        {
            return Of(field.GetRaw(FT));
        }

        var id = _ends.Of(reference);

        if (!_typeObjects.TryGetValue(id, out var type))
        {
            type = Of(reference.Resolve());
            _typeObjects.Add(id, type);
        }

        return type;

        static FieldType Of(PdfObject? type) =>
            type is null or PdfNull ? FieldType.None : Sig.Equals(type) ? FieldType.Signature : FieldType.Other;
    }

    /// <summary>Gets a value indicating whether <paramref name="dictionary"/> holds a key into a parent tree.</summary>
    internal static bool HoldsStructureKey(PdfDictionary dictionary) =>
        dictionary.ContainsKey(StructParent) || dictionary.ContainsKey(StructParents);

    /// <summary>
    /// Adds to <paramref name="entries"/>, from <paramref name="count"/>, the keys of <paramref name="dictionary"/> into the
    /// parent tree, mapped or left out, but those <paramref name="given"/> replaces.
    /// </summary>
    /// <returns>How many entries <paramref name="entries"/> then holds.</returns>
    private int StructureKeys(PdfDictionary dictionary, KeyValuePair<PdfName, PdfObject?>[] entries, int count, Dictionary<PdfName, PdfObject?>? given = null)
    {
        if (_structureKeys is null)
        {
            return count;
        }

        if (given?.ContainsKey(StructParent) != true && dictionary.GetRaw(StructParent) is { } single)
        {
            entries[count++] = new(StructParent, _structureKeys.TryMapKey(single, out var key) ? PdfInteger.Create(key) : null);
        }

        if (given?.ContainsKey(StructParents) != true && dictionary.GetRaw(StructParents) is { } several)
        {
            entries[count++] = new(StructParents, _structureKeys.TryMapKey(several, out var key) ? PdfInteger.Create(key) : null);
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

    /// <summary>Gives <paramref name="value"/> as the copier's rewrites leave it, each applied in turn.</summary>
    private PdfObject Rewritten(PdfObject value)
    {
        for (var i = 0; i < Rewriters.Count; i++)
        {
            value = Rewriters[i].Rewrite(value);
        }

        return value;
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
    /// Adds the file specification <paramref name="associated"/> of the output, when set, after the associated files
    /// <paramref name="page"/> has of its own: its <c>/AF</c>, an array or a reference to one, read through the copier.
    /// </summary>
    private void Associate(PdfDictionary page, PdfObjectId associated)
    {
        if (associated == default)
        {
            return;
        }

        var own = page.GetRaw(AF) switch
        {
            PdfReference reference when OfSource(reference) => Read(reference.Id) as PdfArray,
            PdfArray array => array,
            _ => null,
        };

        var files = new PdfArray((own?.Count ?? 0) + 1);

        for (var i = 0; i < (own?.Count ?? 0); i++)
        {
            files.Add(own![i]);
        }

        files.Add(Own(associated));
        page.Set(AF, files);
    }

    /// <summary>
    /// Gives page <paramref name="source"/> as it is written under the node <paramref name="parent"/> names: with what
    /// <paramref name="values"/> say it inherited made its own. A copy into a new document also leaves out its article bead,
    /// which belongs to a thread the catalog holds, calls it a page whatever the kid the reader took for one called itself,
    /// and gives it the default box and empty resources it would otherwise lack.
    /// </summary>
    internal static PdfDictionary Flattened(PdfDictionary source, PdfPage.Inherited values, PdfReference parent, bool copy)
    {
        var written = new PdfDictionary(source.Count + 5) { IsCut = source.IsCut };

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

    /// <summary>Counts, for a split, what <paramref name="page"/> is written with that a node of the page tree holds.</summary>
    private void CountInherited(PdfPage page)
    {
        if (_document.SplitReads is not { } reads)
        {
            return;
        }

        Count(PdfName.Resources, page.Values.Resources);
        Count(PdfName.MediaBox, page.Values.MediaBox);
        Count(PdfName.CropBox, page.Values.CropBox);
        Count(PdfName.Rotate, page.Values.Rotate);

        void Count(PdfName key, PdfObject? value)
        {
            if (value is not null && !ReferenceEquals(page.Dictionary.GetRaw(key), value))
            {
                reads.CountInherited(value);
            }
        }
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
    private readonly record struct Item(PdfObjectId Target, PdfObjectId Source, bool Shared)
    {
        public Item(PdfObjectId target, PdfObject direct, bool shared)
            : this(target, default(PdfObjectId), shared) => Direct = direct;

        /// <summary>Gets the direct value written; null for an object of the source.</summary>
        public PdfObject? Direct { get; }
    }

    /// <summary>A stream met and given its number, written when the copy settles.</summary>
    private readonly record struct Pending(PdfObjectId Target, PdfStream Stream, bool Shared);

    /// <summary>The source of the references the copier builds to objects of the output itself.</summary>
    internal sealed class Written : IPdfObjectSource
    {
        public static readonly Written Instance = new();

        public PdfObject GetObject(PdfObjectId id) => PdfNull.Instance;
    }
}
