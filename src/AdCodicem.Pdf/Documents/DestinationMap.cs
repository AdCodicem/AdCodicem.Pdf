using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where the destinations of one part of a document written from pages land (M06, *Destinations and outlines*): through the
/// page map for an explicit destination, through the merged name tree for a named one.
/// </summary>
/// <remarks>
/// <para>
/// <b>An explicit destination</b> names a page object: one copied is written as the page written in its place, which the
/// part's copier does; one not copied makes the destination go nowhere. A destination that names its page by an index, which
/// only a remote destination may, is written as a reference to the page the index named when that page is copied: read as an
/// index in the document written, it would land on another part's page.
/// </para>
/// <para>
/// <b>A named destination</b> is looked up in the part's own names, which the merge of the name trees filled
/// (<see cref="DestinationsMerge"/>), then, in a split, in the whole document's, whose page the part lacks: a name object and a string are two keys, as the catalog's <c>/Dests</c> and the
/// <c>/Dests</c> name tree hold them, each looked up by its bytes among its kind's keys, then among the other kind's, then —
/// where no key has its bytes — by the text it reads as, as viewers compare keys (#933): a link naming <c>(chapter)</c> lands
/// on a key held as <c>&lt;FEFF0063…&gt;</c>, and is written as the merged tree names it. Every name lands in the merged name
/// tree as a string, renamed where it collided; one the part lacks, or whose page was not copied, goes nowhere — written as it
/// was, it could name another part's destination.
/// </para>
/// <para>
/// <b>What is rewritten.</b> A link annotation whose destination goes nowhere means nothing, and is taken out of its page's
/// <c>/Annots</c> (<see cref="FilterLinks"/>). Every other value the copier writes has its go-to actions' <c>/D</c> and its links'
/// <c>/Dest</c> written as the document written names them (<see cref="Rewrite"/>): a name renamed or made a string, an index
/// made a page; a go-to action whose named destination goes nowhere has its <c>/D</c> written as null. An explicit destination
/// whose page was not copied is left to the copier, which writes the page as nothing and counts it. A go-to's <c>/SD</c>
/// stays where it names an element the structure merge writes (<see cref="Structured"/>), and is left out otherwise. In a part
/// of a split, a link or a go-to action whose page another part holds is kept, and opens that part's file
/// (<see cref="CrossPartTargets"/>).
/// </para>
/// <para>
/// <b>What a file cannot make grow.</b> A destination, a go-to action, a link and an <c>/Annots</c> array the source holds as
/// an object of its own are looked up once, however many values refer to them, and through however many chains of
/// references (<see cref="ReferenceChain"/>), and what one of them is rewritten as is written once, as an object of its own
/// that each value refers to: the output, its depth and the work grow as the file does, never as the references times what
/// they name. A reference already looked up is not read again, and a chain is followed through what was read of it before
/// (<see cref="ReferenceChain"/>), so that a large object the reader's cache let go of is not parsed again for each value
/// naming it. A destination named by a page index keeps its page, its type and four numbers,
/// all a destination holds (ISO 32000-1, Table 151), and one written a level deeper than its source held it keeps no more
/// (<see cref="Bounded"/>). A key is quoted in a message only when an entry is written, cut as a name's quote is
/// (<see cref="Quote"/>).
/// </para>
/// </remarks>
internal sealed class DestinationMap : ICopyRewriter
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName GoTo = PdfName.Get("GoTo");
    private static readonly PdfName Link = PdfName.Get("Link");
    private static readonly PdfName NextAction = PdfName.Get("Next");
    private static readonly PdfName Pa = PdfName.Get("PA");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName Sd = PdfName.Get("SD");

    /// <summary>
    /// The most values after its page a destination written with the page an index named keeps: its type and four
    /// numbers, which <c>/FitR</c>'s rectangle fills (ISO 32000-1, Table 151). What follows no viewer reads.
    /// </summary>
    private const int MaxOperands = 5;

    /// <summary>The reader of the part's document; null while the part is closed (<see cref="Detach"/>).</summary>
    private PdfFileReader? _reader;

    /// <summary>The part's pages, as its document lists them; null while the part is closed.</summary>
    private PageList? _list;
    private readonly IReadOnlyDictionary<PdfObjectId, PdfObjectId> _pages;
    private readonly Dictionary<PdfObjectId, int> _indexes;
    private readonly Dictionary<string, Named> _names;
    private readonly Dictionary<string, Named> _strings;
    private readonly List<PdfOperationEntry> _entries;
    private readonly int? _part;
    private readonly ContainerWalk _walk = new();

    // Each memo is keyed by the object a reference reaches through a chain of objects whose values are references, which a
    // valid file never writes and a hostile one could give each referrer to miss it, and by the reference held
    // (ReferenceChain).

    /// <summary>Where each destination the source holds as an object of its own lands, once looked up.</summary>
    private readonly Dictionary<PdfObjectId, Landing> _resolved = [];

    /// <summary>Where each action the source holds as an object of its own leads, once looked up.</summary>
    private readonly Dictionary<PdfObjectId, Landing> _actions = [];

    /// <summary>Whether each destination the source holds as an object of its own is explicit, once looked at.</summary>
    private readonly Dictionary<PdfObjectId, bool> _explicit = [];

    /// <summary>
    /// Where each link annotation the source holds as an object of its own leads, once looked up, with the object that holds
    /// it, which a link reached through several references is reported as once.
    /// </summary>
    private readonly Dictionary<PdfObjectId, (Landing Landing, PdfObjectId Link, bool IsLink)> _links = [];

    /// <summary>What each <c>/Annots</c> array pages share is written as, once filtered: null when it is written as it is.</summary>
    private readonly Dictionary<PdfObjectId, PdfObject?> _annotations = [];

    /// <summary>
    /// The object each destination the source holds as an object of its own is written as, where it changes, and each action
    /// led to another part's file (<see cref="Led"/>): no object is both.
    /// </summary>
    private readonly Dictionary<PdfObjectId, PdfReference> _written = [];

    private PdfObjectCopier? _copier;

    /// <summary>
    /// Builds the map of a part whose pages are <paramref name="list"/>, of which those <paramref name="pages"/> holds are
    /// copied, each to the page it names in the document written.
    /// </summary>
    /// <param name="reader">The reader of the part's document, whose monitor the walks check.</param>
    /// <param name="list">The part's pages, as its document lists them.</param>
    /// <param name="pages">The target of each page copied.</param>
    /// <param name="entries">The report's entries, which the links removed are added to.</param>
    /// <param name="part">The part's number in the report; null when the document written has one part.</param>
    public DestinationMap(PdfFileReader reader, PageList list, IReadOnlyDictionary<PdfObjectId, PdfObjectId> pages, List<PdfOperationEntry> entries, int? part = null)
        : this(reader, list, new Document(list, pages), entries, part)
    {
    }

    /// <summary>
    /// Builds the map of a part of <paramref name="document"/>, a document given as several parts: the parts share its pages'
    /// targets and its named destinations, worked out once.
    /// </summary>
    /// <param name="reader">The reader of the part's document, whose monitor the walks check.</param>
    /// <param name="list">The part's pages, as its document lists them.</param>
    /// <param name="document">What the parts of the document share.</param>
    /// <param name="entries">The report's entries, which the links removed are added to.</param>
    /// <param name="part">The part's number in the report; null when the document written has one part.</param>
    public DestinationMap(PdfFileReader reader, PageList list, Document document, List<PdfOperationEntry> entries, int? part = null)
    {
        _reader = reader;
        _list = list;
        _pages = document.Pages;
        _indexes = document.Indexes;
        _names = document.Names;
        _strings = document.Strings;
        _entries = entries;
        _part = part;
        Shared = document;
    }

    /// <summary>Gets what the map shares with the maps of the other parts of its document.</summary>
    public Document Shared { get; }

    /// <summary>Gets where the destinations of pages other parts of a split hold lead; null for a copy that is no part of one.</summary>
    public CrossPartTargets.View? CrossPart { get; init; }

    /// <summary>Gets or sets the part's links to the files of the volume's parts; null where they are left as they are.</summary>
    public PieceLinks.View? Pieces { get; set; }

    /// <summary>Gets where the pages lie on the sheets of an imposition, which an explicit destination follows; null where each page is written as a page.</summary>
    public ImposedPages? Sheets { get; init; }

    /// <summary>Gives a reference to <paramref name="value"/>, written once by the part's copier for what names it.</summary>
    public PdfReference WriteOnce(PdfObject value)
    {
        Debug.Assert(_copier is not null, "What a part holds is rewritten as it is copied, once the map is attached.");
        return _copier!.WriteOnce(value);
    }

    /// <summary>The longest name of a destination written again for each value that names it, in bytes; a longer one is written once.</summary>
    internal const int MaxRepeated = 512;

    /// <summary>The object each long key is written as, by the key, which the maps hold one of.</summary>
    private readonly Dictionary<PdfObject, PdfReference> _repeated = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Gives <paramref name="written"/>, what a part's map holds for a destination, as each value that names the destination is written: as it is, or, for a key longer than
    /// <see cref="MaxRepeated"/>, the reference to the one object it is written as. A short name may name a long key, one that
    /// reads as the same text (<see cref="ByText"/>).
    /// </summary>
    public PdfObject Repeated(PdfObject written)
    {
        if (written is not PdfString { Bytes.Length: > MaxRepeated })
        {
            return written;
        }

        if (!_repeated.TryGetValue(written, out var reference))
        {
            _repeated.Add(written, reference = WriteOnce(written));
        }

        return reference;
    }

    /// <summary>Gets how many go-to actions copied had their named destination go nowhere, their <c>/D</c> written as null.</summary>
    public int ActionsLost { get; private set; }

    /// <summary>
    /// Records where the part's named destination <paramref name="key"/> lands: under <paramref name="written"/> in the merged
    /// name tree, or, with none, nowhere, its page <paramref name="page"/> not copied. A key recorded already keeps its first
    /// landing, as a reader finds the first.
    /// </summary>
    /// <param name="nameObject">Whether the key is a name object, of the catalog's <c>/Dests</c>, rather than a string.</param>
    /// <param name="key">The key's bytes, a character each.</param>
    /// <param name="written">The key in the merged name tree; null when the destination is left out.</param>
    /// <param name="page">The page, not copied, the destination left out went to.</param>
    /// <param name="target">The page of the document written a destination kept lands on; none where it lands on no page.</param>
    /// <param name="asItIs">
    /// Whether the key stays where its document holds it, outside the merged tree: an entry of the catalog's <c>/Dests</c> of
    /// the document pages are inserted into (#1038), which what names it finds as it did.
    /// </param>
    public void Name(bool nameObject, string key, PdfString? written = null, int? page = null, PdfObjectId target = default, bool asItIs = false)
    {
        if (!(nameObject ? _names : _strings).TryAdd(key, new Named(written, target, page, asItIs)))
        {
            return;
        }

        Shared.Recoded |= !NameKeys.ReadsAsItsBytes(key);

        if (Shared.Texts is { } texts)
        {
            Prefer(texts, NameKeys.TextOf(key), nameObject, key);
        }
    }

    /// <summary>
    /// Records that the part's named destination <paramref name="key"/>, kept, is written under <paramref name="written"/>
    /// in the merged name tree, once every part's keys are known.
    /// </summary>
    public void Rename(bool nameObject, string key, PdfString written)
    {
        var names = nameObject ? _names : _strings;
        names[key] = new Named(written, names.TryGetValue(key, out var named) ? named.Target : default);

        // A destination looked up before every key was given lands under the key given now.
        _resolved.Clear();
        _actions.Clear();
    }

    /// <summary>
    /// Reads the part, from now on, through another instance of its document, opened again for its copy: the chains met lead
    /// into the one analyzed, now closed, and are forgotten, and so are the landings met: one can hold an operand read there.
    /// </summary>
    /// <param name="reader">The reader of the document opened again.</param>
    /// <param name="list">Its pages, as it lists them: the same objects, the file unchanged since its analysis.</param>
    public void Rebind(PdfFileReader reader, PageList list)
    {
        _reader = reader;
        _list = list;
        Chain = new();
        _resolved.Clear();
        _actions.Clear();
        Pieces?.Clear();
    }

    /// <summary>
    /// Lets go of the part's document, closed or done with: its reader, its pages, its copier and what was met through them,
    /// so that a closed part holds no memory but the names and pages the map gives the parts after it. A part opened again
    /// is bound to its new instance (<see cref="Rebind"/>) before the map reads it again.
    /// </summary>
    public void Detach()
    {
        _reader = null;
        _list = null;
        _copier = null;
        Chain = new();
        _resolved.Clear();
        _actions.Clear();
        _explicit.Clear();
        _links.Clear();
        _annotations.Clear();
        _written.Clear();
        _repeated.Clear();
        Pieces?.Clear();
    }

    /// <summary>
    /// Makes this map one of the rewrites of <paramref name="copier"/>, the copier of its part, which writes once what a
    /// destination the source holds as an object of its own is rewritten as.
    /// </summary>
    public void Attach(PdfObjectCopier copier)
    {
        _copier = copier;
        copier.Destinations = this;
        copier.Rewriters.Add(this);
    }

    /// <summary>Gets the chains of references the copy of the part met, which every memo of the part's looks up through.</summary>
    public ReferenceChain Chain { get; private set; } = new();

    /// <summary>
    /// Recalls what <paramref name="memo"/>, a memo of the part's, holds for what <paramref name="reference"/> reaches, as
    /// <see cref="ReferenceChain.TryRecall"/> does.
    /// </summary>
    public bool TryRecall<T>(PdfReference reference, Dictionary<PdfObjectId, T> memo, out PdfObjectId? key, [MaybeNullWhen(false)] out T value) =>
        Chain.TryRecall(reference, memo, out key, out value);

    /// <summary>
    /// Gives whether <paramref name="destination"/> is an explicit destination, a non-empty array, rather than a name or
    /// nothing: looked at once for one the source holds as an object of its own, however many values name it.
    /// </summary>
    public bool IsExplicit(PdfObject? destination)
    {
        if (destination is not PdfReference reference)
        {
            return destination is PdfArray { Count: > 0 };
        }

        if (!TryRecall(reference, _explicit, out var key, out var isExplicit))
        {
            isExplicit = Chain.Value(reference, key) is PdfArray { Count: > 0 };
            ReferenceChain.Remember(reference, _explicit, key, isExplicit);
        }

        return isExplicit;
    }

    /// <summary>
    /// Gives where <paramref name="value"/>, the value of a named destination, lands, and whether it is an explicit destination or
    /// a dictionary holding one under <c>/D</c>: looked at once for one the source holds as an object of its own, however many
    /// keys name it (<paramref name="looked"/>).
    /// </summary>
    public (bool Explicitly, Landing Landing) Look(PdfObject value, Dictionary<PdfObjectId, (bool Explicitly, Landing Landing)> looked)
    {
        PdfObjectId? shared = null;

        if (value is PdfReference reference && TryRecall(reference, looked, out shared, out var known))
        {
            return known;
        }

        var read = value is PdfReference held ? Chain.Value(held, shared) : value;
        var destination = read is PdfDictionary dictionary ? dictionary.GetRaw(D) : read;
        var isExplicit = IsExplicit(destination);
        var found = (isExplicit, isExplicit ? Resolve(destination) : new Landing(DestinationFate.Missing));

        if (value is PdfReference kept)
        {
            ReferenceChain.Remember(kept, looked, shared, found);
        }

        return found;
    }

    /// <summary>Gives where destination <paramref name="destination"/>, as a link, an action or an outline item holds it, lands.</summary>
    public Landing Resolve(PdfObject? destination)
    {
        if (destination is not PdfReference reference)
        {
            return Land(destination);
        }

        if (!TryRecall(reference, _resolved, out var key, out var landing))
        {
            landing = Land(Chain.Value(reference, key));
            ReferenceChain.Remember(reference, _resolved, key, landing);
        }

        return landing;
    }

    /// <summary>Gives where the destination of action <paramref name="action"/> lands: a go-to action's, or, for any other, its own place.</summary>
    public Landing ResolveAction(PdfObject? action)
    {
        if (action is not PdfReference reference)
        {
            return LandAction(action);
        }

        if (!TryRecall(reference, _actions, out var key, out var landing))
        {
            landing = LandAction(Chain.Value(reference, key));
            ReferenceChain.Remember(reference, _actions, key, landing);
        }

        return landing;
    }

    /// <summary>
    /// Gives the <c>/Annots</c> of the page written <paramref name="page"/> without the links whose destination goes nowhere,
    /// each reported: an array, a reference to the array written once for every page that shares it, or null — the
    /// <see cref="PdfNull"/> instance — when no annotation stays; null when every annotation stays.
    /// </summary>
    /// <remarks>
    /// A link the array lists twice is reported once. An array pages share is filtered once, and its links are reported on
    /// the first page that holds it.
    /// </remarks>
    /// <param name="annotations">What the page's <c>/Annots</c> is.</param>
    /// <param name="page">The page's index in the document written.</param>
    /// <param name="read">
    /// The annotations that stay, to be read: an array of the source's values, or null — the <see cref="PdfNull"/> instance —
    /// where none does, or where an earlier page gave them.
    /// </param>
    public PdfObject? FilterLinks(PdfObject annotations, int page, out PdfObject read)
    {
        if (annotations is not PdfReference reference)
        {
            var direct = Filter(annotations, page);
            read = direct ?? annotations;
            return direct;
        }

        read = annotations;

        if (!TryRecall(reference, _annotations, out var key, out var filtered))
        {
            filtered = Filter(Chain.Value(reference, key), page);
            read = filtered ?? annotations;

            if (filtered is PdfArray kept)
            {
                Debug.Assert(_copier is not null, "Links are filtered as pages are copied, once the map is attached.");
                filtered = _copier!.WriteOnce(kept);
            }

            ReferenceChain.Remember(reference, _annotations, key, filtered);
        }
        else if (filtered is not null)
        {
            read = PdfNull.Instance;
        }

        return filtered;
    }

    /// <summary>
    /// Gives the annotations of a page laid on a sheet, without the links whose destination goes nowhere, each reported; null where it
    /// has none, or where an array an earlier page gave holds them (<paramref name="given"/>), which is not read again.
    /// </summary>
    /// <param name="annotations">What the page's <c>/Annots</c> is.</param>
    /// <param name="page">The page's index in its document.</param>
    /// <param name="given">Whether an earlier page gave the array.</param>
    public PdfArray? KeptOf(PdfObject annotations, int page, out bool given)
    {
        given = false;

        if (annotations is PdfReference reference)
        {
            if (TryRecall(reference, _annotations, out var key, out _))
            {
                given = true;
                return null;
            }

            ReferenceChain.Remember(reference, _annotations, key, null);
            annotations = Chain.Value(reference, key);
        }

        return (Filter(annotations, page) ?? annotations).AsArray();
    }

    /// <summary>
    /// Gives <paramref name="value"/>, or a copy of it in which every go-to action's <c>/D</c> and every link's <c>/Dest</c>
    /// is written as the document written names its destination.
    /// </summary>
    /// <remarks>
    /// The value is walked once, each container once by identity (<see cref="ContainerWalk"/>): direct containers only, since
    /// each indirect object is given to this method when the copier writes it. Nothing is copied unless something changes.
    /// </remarks>
    public PdfObject Rewrite(PdfObject value)
    {
        if (value is not (PdfDictionary or PdfArray) || !Walk(value, apply: false))
        {
            return value;
        }

        PdfObject copy = value is PdfDictionary dictionary ? dictionary.Clone() : ((PdfArray)value).Clone();
        _ = Walk(copy, apply: true);
        return copy;
    }

    /// <summary>
    /// Gives the value destination <paramref name="destination"/> is written as, or null when it is written as it is: what
    /// it lands as, written once as an object of its own where the source held it as one, or null where it goes nowhere.
    /// </summary>
    public PdfObject? Replacement(PdfObject destination)
    {
        var landing = Resolve(destination);

        switch (landing.Fate)
        {
            case DestinationFate.Kept when landing.Written is { } written:
                return destination is PdfReference reference ? Once(reference, written) : Repeated(written);
            case DestinationFate.Kept:
                return null;

            // The copier writes the page as nothing, and counts it. An action whose page another part holds goes nowhere too:
            // what opens that part is written by the annotation or the item that runs it first.
            case DestinationFate.PageObjectLeftOut:
            case DestinationFate.Remote when landing.OfPageObject:
                return null;
            default:
                return PdfNull.Instance;
        }
    }

    /// <summary>Says where a destination that goes nowhere went, for a report's message.</summary>
    public static string Where(Landing landing) => landing switch
    {
        { Name: { } name, Page: { } page } => string.Create(
            CultureInfo.InvariantCulture,
            $"to the named destination {Quote(name)}, whose page {page} was not copied"),
        { Fate: DestinationFate.Missing, Name: { } name } => $"to the named destination {Quote(name)}, which its document does not hold",
        { Name: { } name } => $"to the named destination {Quote(name)}, which was left out",
        { Page: { } page } => string.Create(CultureInfo.InvariantCulture, $"to page {page} of its document, which was not copied"),
        _ => "to a page its document does not have",
    };

    /// <summary>
    /// Quotes the key of a named destination, a name as a writer writes it, a string's bytes between parentheses as a
    /// name's are written, each cut past <see cref="FileQuote.MaxBytes"/> bytes: a key is bytes, which viewers compare as
    /// they are, and a message never grows with it.
    /// </summary>
    public static string Quote(PdfObject key) =>
        key is PdfName name ? FileQuote.Name(name) : "(" + FileQuote.Keyword(((PdfString)key).Bytes.Span) + ")";

    /// <summary>
    /// Gets a value indicating whether <paramref name="value"/> — a structure destination (<c>/SD</c>), its element first, or an
    /// outline item's element (<c>/SE</c>) — names a structure element <paramref name="copier"/>'s structure merge writes: only
    /// then is it carried, the element written where the merge writes it.
    /// </summary>
    public static bool Structured(PdfObjectCopier copier, PdfObject value) => value switch
    {
        PdfReference element => copier.WritesElement(element.Id),
        PdfArray { Count: > 0 } destination when destination[0] is PdfReference element => copier.WritesElement(element.Id),
        _ => false,
    };

    /// <summary>Gives a string key's bytes, a character each: the form the maps hold keys in.</summary>
    public static string Key(PdfString text) => Encoding.Latin1.GetString(text.Bytes.Span);

    /// <summary>
    /// Gives an explicit destination written deeper than its source held it — a value of a <c>/Dests</c> of its own, written
    /// in the name tree's leaf —: as it is when it holds its page, its type and four numbers at most, all scalars, as every
    /// destination does; otherwise cut to them, a container written as null, so that it nests no deeper than a destination.
    /// </summary>
    public static PdfObject Bounded(PdfObject destination)
    {
        if (destination is not PdfArray array)
        {
            return destination;
        }

        var bounded = array.Count <= MaxOperands + 1;

        for (var at = 0; bounded && at < array.Count; at++)
        {
            bounded = array[at] is not (PdfDictionary or PdfArray or PdfStream);
        }

        if (bounded)
        {
            return array;
        }

        var cut = new PdfArray(MaxOperands + 1);

        for (var at = 0; at < array.Count && at <= MaxOperands; at++)
        {
            cut.Add(Operand(array[at]));
        }

        return cut;
    }

    /// <summary>
    /// Gives an element of a destination written anew: a container, which no destination holds, as null — copied, it would
    /// nest the destination deeper than the source held it.
    /// </summary>
    private static PdfObject Operand(PdfObject element) => element is PdfDictionary or PdfArray or PdfStream ? PdfNull.Instance : element;

    /// <summary>Gives where destination <paramref name="destination"/>, its value read, lands, looked up.</summary>
    private Landing Land(PdfObject? destination)
    {
        var landing = LandHere(destination);
        return landing.Fate is DestinationFate.PageLeftOut or DestinationFate.PageObjectLeftOut && CrossPart is { } others && others.Find(destination!, out var action, out var file)
            ? landing with { Fate = DestinationFate.Remote, Written = action, File = file, OfPageObject = landing.Fate == DestinationFate.PageObjectLeftOut }
            : landing;
    }

    /// <summary>Gives where destination <paramref name="destination"/>, its value read, lands in the document written.</summary>
    private Landing LandHere(PdfObject? destination) => destination switch
    {
        PdfArray { Count: > 0 } explicitly => Explicit(explicitly),
        PdfName name => Look(nameObject: true, name.Value, name),
        PdfString text => Look(nameObject: false, Key(text), text),
        _ => Landing.AsItIs,
    };

    private Landing Explicit(PdfArray array)
    {
        switch (array[0])
        {
            case PdfReference page when Sheets is { } sheets && _pages.TryGetValue(page.Id, out var sheet) && _indexes.TryGetValue(page.Id, out var laid):
                return new Landing(DestinationFate.Kept, sheets.Placements[laid].Destination(sheet, array), laid, Target: sheet);
            case PdfReference page when _pages.TryGetValue(page.Id, out var copy):
                return Landing.AsItIs with { Target = copy, Page = _indexes.TryGetValue(page.Id, out var place) ? place : null };
            case PdfReference page when _indexes.TryGetValue(page.Id, out var index):
                return new Landing(DestinationFate.PageObjectLeftOut, Page: index);
            case PdfInteger number when number.Value >= 0 && number.Value < _list!.Count:
                var index32 = (int)number.Value;

                if (_list![index32].Id is { Number: > 0 } id && _pages.TryGetValue(id, out var target))
                {
                    if (Sheets is { } on)
                    {
                        return new Landing(DestinationFate.Kept, on.Placements[index32].Destination(target, array), index32, Target: target);
                    }

                    var written = new PdfArray(Math.Min(array.Count, MaxOperands + 1));
                    written.Add(PdfObjectCopier.Own(target));

                    for (var at = 1; at < array.Count && at <= MaxOperands; at++)
                    {
                        written.Add(Operand(array[at]));
                    }

                    return new Landing(DestinationFate.Kept, written, index32, Target: target);
                }

                return new Landing(DestinationFate.PageLeftOut, Page: index32);
            case PdfInteger:
                return new Landing(DestinationFate.Missing);
            case PdfReference:
                // An object the page tree does not list — a page a later revision took out of the tree, an object freed — is no
                // page of the document: written, it would be a page no tree holds, which a viewer may take for the first.
                return new Landing(DestinationFate.Missing);
            default:
                // A first element that is neither an object nor an index names no page a copy could lose: the destination is
                // written as it is.
                return Landing.AsItIs;
        }
    }

    /// <summary>
    /// Looks the named destination <paramref name="name"/>, whose key is <paramref name="key"/>, up among the keys of its
    /// kind — the catalog's <c>/Dests</c> for a name, the name tree for a string — and, where they lack it, among the other
    /// kind's, as viewers do; where no key has its bytes, by the text it reads as.
    /// </summary>
    private Landing Look(bool nameObject, string key, PdfObject name) =>
        TryFind(nameObject, key, out var named) || TryFind(!nameObject, key, out named) ? LandingOf(named, name) : ByText(key, name);

    /// <summary>
    /// Finds where the key <paramref name="key"/> of the kind <paramref name="nameObject"/> says lands: in a part of a split,
    /// whose own keys alone were recorded, one of the whole document's (<see cref="Document.Whole"/>) goes to a page not copied.
    /// </summary>
    private bool TryFind(bool nameObject, string key, out Named named)
    {
        if ((nameObject ? _names : _strings).TryGetValue(key, out named))
        {
            return true;
        }

        if (Shared.Whole is not { } whole || !(nameObject ? whole.Names : whole.Strings).TryGetValue(key, out var left))
        {
            return false;
        }

        named = new Named(Page: left.Page);
        return true;
    }

    /// <summary>
    /// Looks the named destination <paramref name="name"/>, whose bytes are <paramref name="key"/> and which no key has the
    /// bytes of, up by the text it reads as: missing where no key reads so either.
    /// </summary>
    /// <remarks>
    /// Where every key of the document reads as its bytes (<see cref="Document.Recoded"/>), each is its own text, and the text
    /// is looked up as a key, a string's before a name's: a name that reads as its bytes finds none its bytes did not. The
    /// table of texts is made only where a key reads otherwise.
    /// </remarks>
    private Landing ByText(string key, PdfObject name)
    {
        var text = NameKeys.TextOf(key);
        var keys = Shared.Whole ?? Shared;

        if (!keys.Recoded)
        {
            return !ReferenceEquals(text, key) && (TryFind(nameObject: false, text, out var named) || TryFind(nameObject: true, text, out named))
                ? LandingOf(named, name)
                : new Landing(DestinationFate.Missing, Name: name);
        }

        return (keys.Texts ??= Texts(keys.Names, keys.Strings)).TryGetValue(text, out var found) && TryFind(found.NameObject, found.Key, out var kept)
            ? LandingOf(kept, name)
            : new Landing(DestinationFate.Missing, Name: name);
    }

    /// <summary>
    /// Gives each text a key of the part's document reads as, its key: among keys that read alike, a string's before a
    /// name's, then the one whose bytes come first, whatever order the keys were recorded in.
    /// </summary>
    private static Dictionary<string, (bool NameObject, string Key)> Texts(Dictionary<string, Named> names, Dictionary<string, Named> strings)
    {
        var texts = new Dictionary<string, (bool NameObject, string Key)>(names.Count + strings.Count, StringComparer.Ordinal);

        foreach (var (key, _) in strings)
        {
            Prefer(texts, NameKeys.TextOf(key), false, key);
        }

        foreach (var (key, _) in names)
        {
            Prefer(texts, NameKeys.TextOf(key), true, key);
        }

        return texts;
    }

    /// <summary>Holds <paramref name="key"/> as the key of <paramref name="text"/> where it comes before the one held.</summary>
    private static void Prefer(Dictionary<string, (bool NameObject, string Key)> texts, string text, bool nameObject, string key)
    {
        if (!texts.TryGetValue(text, out var held)
            || (held.NameObject && !nameObject)
            || (held.NameObject == nameObject && string.CompareOrdinal(key, held.Key) < 0))
        {
            texts[text] = (nameObject, key);
        }
    }

    /// <summary>Gives where the named destination <paramref name="name"/>, found as <paramref name="named"/>, lands.</summary>
    private static Landing LandingOf(Named named, PdfObject name)
    {
        if (named.AsItIs)
        {
            return Landing.AsItIs with { Target = named.Target };
        }

        if (named.Written is not { } written)
        {
            return new Landing(DestinationFate.PageLeftOut, Page: named.Page, Name: name);
        }

        // A string unchanged is written as it is; a name, or a key renamed, as the merged tree's string.
        return name is PdfString same && same.Bytes.Span.SequenceEqual(written.Bytes.Span)
            ? Landing.AsItIs with { Target = named.Target }
            : new Landing(DestinationFate.Kept, written, Target: named.Target);
    }

    /// <summary>Gives the reference to the object the destination the source holds as an object of its own is written as.</summary>
    private PdfReference Once(PdfReference destination, PdfObject written)
    {
        if (!TryRecall(destination, _written, out var key, out var reference))
        {
            Debug.Assert(_copier is not null, "Destinations are rewritten as a part is copied, once the map is attached.");
            reference = _copier!.WriteOnce(written);
            ReferenceChain.Remember(destination, _written, key, reference);
        }

        return reference;
    }

    /// <summary>Gives <paramref name="annotations"/> without the links whose destination goes nowhere, as <see cref="FilterLinks"/> does.</summary>
    private PdfObject? Filter(PdfObject annotations, int page)
    {
        if (annotations.AsArray() is not { } array)
        {
            return null;
        }

        List<PdfObject>? kept = null;
        HashSet<PdfObjectId>? reported = null;

        for (var at = 0; at < array.Count; at++)
        {
            _reader!.Monitor.Check();
            var element = array[at];
            var (landing, link, isLink) = LinkOf(element);

            var removed = isLink && landing.Piece is PieceElsewhere { IsEmbedded: false } && Pieces!.RemovesUnresolved;

            if (landing.Fate is DestinationFate.Kept or DestinationFate.Remote && !removed)
            {
                kept?.Add(element);

                if (landing.Piece is { } piece && (link is not { } opening || (reported ??= []).Add(opening)))
                {
                    var (code, message) = PieceLinks.Told($"{(isLink ? "A link" : "An annotation")} on page {page.ToString(CultureInfo.InvariantCulture)}", piece);
                    _entries.Add(new PdfOperationEntry(code, message, (PdfPageIndex)page, link, _part));
                }

                if (landing.Fate == DestinationFate.Remote && (link is not { } led || (reported ??= []).Add(led)))
                {
                    _entries.Add(new PdfOperationEntry(
                        PdfOperationCode.LinkMadeRemote,
                        $"{(isLink ? "A link" : "An annotation")} on page {page.ToString(CultureInfo.InvariantCulture)} went {Where(landing)}: it opens that page in the part '{landing.File}'.",
                        (PdfPageIndex)page,
                        link,
                        _part));
                }

                continue;
            }

            if (kept is null)
            {
                kept = new List<PdfObject>(array.Count);

                for (var before = 0; before < at; before++)
                {
                    kept.Add(array[before]);
                }
            }

            if (link is not { } id || (reported ??= []).Add(id))
            {
                _entries.Add(new PdfOperationEntry(
                    PdfOperationCode.LinkRemoved,
                    $"A link on page {page.ToString(CultureInfo.InvariantCulture)} went {(removed ? $"to {PieceLinks.Named(landing.Piece!)}, none of the parts" : Where(landing))}: it was left out.",
                    (PdfPageIndex)page,
                    link,
                    _part));
            }
        }

        return kept switch
        {
            null => null,
            { Count: 0 } when !array.IsCut => PdfNull.Instance,
            _ => new PdfArray(kept) { IsCut = array.IsCut },
        };
    }

    /// <summary>
    /// Gives where annotation <paramref name="element"/> leads — a link's destination, or, for any other annotation, its own
    /// place, but for one whose action opens another part of a split —, the object that holds it, null for one written in its
    /// array, and whether it is a link.
    /// </summary>
    private (Landing Landing, PdfObjectId? Link, bool IsLink) LinkOf(PdfObject element)
    {
        if (element is not PdfReference reference)
        {
            return (LandLink(element, out var isLink), null, isLink);
        }

        if (!TryRecall(reference, _links, out var key, out var link))
        {
            link = (LandLink(Chain.Value(reference, key), out var isLink), key ?? reference.Id, isLink);
            ReferenceChain.Remember(reference, _links, key, link);
        }

        return link;
    }

    /// <summary>Gives where annotation <paramref name="element"/> leads, looked up.</summary>
    private Landing LandLink(PdfObject element, out bool isLink)
    {
        var annotation = element.AsDictionary();
        isLink = annotation?.GetRaw(PdfName.Subtype) is PdfName subtype && subtype == Link;

        if (isLink && annotation!.GetRaw(Dest) is { } dest)
        {
            return Resolve(dest);
        }

        // An action opens a file, or leads to a place: one that leads nowhere opens none.
        var landing = isLink ? ResolveAction(annotation!.GetRaw(A)) : annotation is not null && Across(annotation) is { } across ? across : Landing.AsItIs;
        return Pieces is { } pieces && annotation?.GetRaw(A) is { } action && pieces.Of(action) is { } piece ? landing with { Piece = piece } : landing;
    }

    /// <summary>
    /// Gives where the action annotation <paramref name="holder"/> runs first leads, where that is a page another part of a
    /// split holds; null anywhere else, and for a link that has a destination of its own, which a viewer opens instead.
    /// </summary>
    private Landing? Across(PdfDictionary holder) =>
        CrossPart is not null && holder.GetRaw(PdfName.Subtype) is PdfName subtype && holder.GetRaw(A) is { } action
            && !(subtype == Link && holder.GetRaw(Dest) is not null) && ResolveAction(action) is { Fate: DestinationFate.Remote } landing
                ? landing
                : null;

    /// <summary>
    /// Gives action <paramref name="held"/>, a go-to whose page another part holds, as the go-to of that part's file
    /// <paramref name="landing"/> gives, with what runs after it and nothing else it held: written once for one the source
    /// holds as an object of its own. A stream is read by its dictionary, as where it leads was.
    /// </summary>
    public PdfObject Led(PdfObject held, Landing landing)
    {
        var across = (PdfDictionary)landing.Written!;

        if (held is not PdfReference reference)
        {
            return Copy(held.AsDictionary()!);
        }

        if (!TryRecall(reference, _written, out var key, out var written))
        {
            Debug.Assert(_copier is not null, "Actions are rewritten as a part is copied, once the map is attached.");
            written = _copier!.WriteOnce(Copy(Chain.Value(reference, key).AsDictionary()!));
            ReferenceChain.Remember(reference, _written, key, written);
        }

        return written;

        PdfDictionary Copy(PdfDictionary action)
        {
            var copy = across.Clone();

            if (action.GetRaw(NextAction) is { } next)
            {
                copy.Set(NextAction, next);
            }

            return copy;
        }
    }

    /// <summary>Gives where the destination of action <paramref name="action"/> lands, looked up.</summary>
    private Landing LandAction(PdfObject? action) =>
        action.AsDictionary() is { } dictionary && dictionary.GetRaw(S) is PdfName type && type == GoTo
            ? Resolve(dictionary.GetRaw(D))
            : Landing.AsItIs;

    private bool Walk(PdfObject root, bool apply)
    {
        try
        {
            return WalkFrom(root, apply);
        }
        finally
        {
            _walk.End();
        }
    }

    /// <summary>The walk <see cref="Walk"/> makes, its memory empty when it starts.</summary>
    private bool WalkFrom(PdfObject root, bool apply)
    {
        _walk.Push(root);
        var changed = false;

        while (_walk.TryPop(out var current))
        {
            if (current is PdfArray array)
            {
                for (var at = array.Count - 1; at >= 0; at--)
                {
                    _walk.Push(array[at]);
                }

                continue;
            }

            if (current is not PdfDictionary dictionary)
            {
                continue;
            }

            if (Pieces?.Read(dictionary) is PieceInside inside)
            {
                if (!apply)
                {
                    return true;
                }

                Pieces.Lead(dictionary, inside);
                changed = true;

                // Its destination is of the document written already: only what runs after it is left to rewrite.
                if (dictionary.GetRaw(NextAction) is { } after)
                {
                    _walk.Push(after);
                }

                continue;
            }

            var key = dictionary.GetRaw(S) is PdfName type && type == GoTo ? D
                : dictionary.GetRaw(PdfName.Subtype) is PdfName subtype && subtype == Link ? Dest
                : null;

            if (dictionary.GetRaw(PdfName.Subtype) is PdfName kind && kind == Link && dictionary.GetRaw(Dest) is { } across && Resolve(across) is { Fate: DestinationFate.Remote, Written: { } opened })
            {
                if (!apply)
                {
                    return true;
                }

                _ = dictionary.Remove(Dest);
                dictionary.Set(A, opened);
                changed = true;
            }
            else if (Across(dictionary) is { } landing)
            {
                if (!apply)
                {
                    return true;
                }

                dictionary.Set(A, Led(dictionary.GetRaw(A)!, landing));
                changed = true;
            }

            if (key is not null && dictionary.GetRaw(key) is { } destination && Replacement(destination) is { } replacement)
            {
                if (!apply)
                {
                    return true;
                }

                if (replacement is PdfNull)
                {
                    ActionsLost++;
                }

                dictionary.Set(key, replacement);
                changed = true;
            }

            // A go-to's structure destination (PDF 2.0) naming no element the structure merge writes is left out: carried, it
            // would draw the part's structure tree in through its element's /P, written where nothing reaches it.
            if (key == D && dictionary.GetRaw(Sd) is { } structure && !Structured(_copier!, structure))
            {
                if (!apply)
                {
                    return true;
                }

                _ = dictionary.Remove(Sd);
                changed = true;
            }

            foreach (var (name, entry) in dictionary)
            {
                // A link's /PA is the address it had, which ISO 32000 has be one: no viewer runs it. One held as an object of
                // its own is copied without what holds it, and is written as any action is.
                if (name != Pa)
                {
                    _walk.Push(entry);
                }
            }
        }

        return changed;
    }

    /// <summary>
    /// Where a named destination of the part lands: its key in the merged tree, or nowhere, its page not copied, or where its
    /// document holds it (<see cref="Name"/>).
    /// </summary>
    internal readonly record struct Named(PdfString? Written = null, PdfObjectId Target = default, int? Page = null, bool AsItIs = false);

    /// <summary>
    /// What the parts of one document share: each page copied and the page of the document written it lands on — the first
    /// part's copy, where several parts copy it —, the place of each page in the document's list, and where each named
    /// destination lands.
    /// </summary>
    internal sealed class Document
    {
        /// <summary>Builds what the parts of a document whose pages are <paramref name="list"/> share, its pages copied to <paramref name="pages"/>.</summary>
        /// <param name="list">The document's pages.</param>
        /// <param name="pages">The target of each page copied.</param>
        /// <param name="indexes">The pages' indexes, where an earlier copy of the document worked them out.</param>
        public Document(PageList list, IReadOnlyDictionary<PdfObjectId, PdfObjectId> pages, Dictionary<PdfObjectId, int>? indexes = null)
        {
            Pages = pages;

            if (indexes is not null)
            {
                Indexes = indexes;
                return;
            }

            for (var i = 0; i < list.Count; i++)
            {
                if (list[i].Id.Number > 0)
                {
                    _ = Indexes.TryAdd(list[i].Id, i);
                }
            }
        }

        /// <summary>
        /// Gets the names of the whole document, for a part of a split, which records those that lead to its own pages alone;
        /// null for any other copy, which records them all.
        /// </summary>
        public Document? Whole { get; init; }

        public IReadOnlyDictionary<PdfObjectId, PdfObjectId> Pages { get; }

        public Dictionary<PdfObjectId, int> Indexes { get; } = [];

        public Dictionary<string, Named> Names { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, Named> Strings { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// Gets or sets the key of each text the keys read as: made at the first name looked up that no key has the bytes of,
        /// which a document whose links name its keys as it holds them never makes.
        /// </summary>
        public Dictionary<string, (bool NameObject, string Key)>? Texts { get; set; }

        /// <summary>Gets or sets a value indicating whether a key of the document reads otherwise than its bytes.</summary>
        public bool Recoded { get; set; }
    }
}
