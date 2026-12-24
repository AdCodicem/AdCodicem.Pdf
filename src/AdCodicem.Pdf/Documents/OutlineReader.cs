using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Reads a document's outline into a value (<see cref="IPdfDocument.Outline"/>).</summary>
/// <remarks>
/// <para>
/// <b>The walk</b> is a merge's (<see cref="OutlineAssembly"/>): from <c>/First</c> and <c>/Next</c> alone — never
/// <c>/Parent</c>, <c>/Prev</c> or <c>/Last</c> —, with a stack of its own and a set of the items entered, an item kept where
/// it is met first, so that a loop ends and an outline of any depth is read. What it leaves out is reported once a read
/// (<see cref="PdfDiagnosticCode.OutlineItemsIgnored"/>).
/// </para>
/// <para>
/// <b>What a file cannot make grow.</b> Every value many items can share as an object of its own — a title, an action, a
/// destination, a file specification, a color, a name — is read once, and what it was read as is shared
/// (<see cref="ReferenceChain"/>). What the outline holds or is read from — each object read, whatever it is, the <c>/Dests</c> name tree's included, and each text decoded — is weighed
/// against <see cref="PdfReaderLimits.MaxOutlineLength"/>, since a few kilobytes of compressed object streams can hold
/// gigabytes of titles; the walk stops at the item that passes it. A text items share is weighed at each of them, which is what
/// writing the outline elsewhere, or comparing it, costs.
/// </para>
/// </remarks>
internal sealed class OutlineReader
{
    /// <summary>What an item weighs beside its texts, in characters: about the memory its own values take.</summary>
    internal const int ItemWeight = 128;

    /// <summary>What a value an object read holds weighs beside its bytes, in characters.</summary>
    private const int ValueWeight = 16;

    /// <summary>
    /// What a byte of a string the <c>/Dests</c> name tree holds weighs, in characters: a key is held as its bytes, a character
    /// each, and as the text it reads as.
    /// </summary>
    private const int NameWeight = 3;

    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName C = PdfName.Get("C");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName Dos = PdfName.Get("DOS");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName Mac = PdfName.Get("Mac");
    private static readonly PdfName N = PdfName.Get("N");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName NewWindow = PdfName.Get("NewWindow");
    private static readonly PdfName R = PdfName.Get("R");
    private static readonly PdfName Fs = PdfName.Get("FS");
    private static readonly PdfName Sd = PdfName.Get("SD");
    internal static readonly PdfName Se = PdfName.Get("SE");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName UF = PdfName.Get("UF");
    private static readonly PdfName Unix = PdfName.Get("Unix");
    private static readonly PdfName Uri = PdfName.Get("URI");

    private readonly PdfDocument _document;
    private readonly DestinationReader _destinations;
    private readonly ReferenceChain _chain = new();
    private readonly ContainerWalk _walk = new();
    private readonly long _bound;

    /// <summary>The reference to the action being read; null for one its item holds.</summary>
    private PdfReference? _action;

    /// <summary>The item being read, which holds an action that is no object of its own.</summary>
    private PdfObjectId _item;

    // What each object of its own was read as, one memo for each way of reading it.
    private readonly Dictionary<PdfObjectId, string?> _texts = [];
    private readonly Dictionary<PdfObjectId, PdfObject?> _scalars = [];
    private readonly Dictionary<PdfObjectId, bool> _present = [];
    private readonly Dictionary<PdfObjectId, PdfRgbColor?> _colors = [];
    private readonly Dictionary<PdfObjectId, PdfOutlineTarget?> _destinationTargets = [];
    private readonly Dictionary<PdfObjectId, (PdfOutlineTarget? Target, bool HoldsMore)> _actionTargets = [];
    private readonly Dictionary<PdfObjectId, (PdfDestination? Destination, string? Name)> _local = [];
    private readonly Dictionary<PdfObjectId, PdfRemoteDestination> _remote = [];
    private readonly Dictionary<PdfObjectId, string?> _files = [];
    private readonly Dictionary<PdfObjectId, string?> _uris = [];
    private readonly Dictionary<PdfObjectId, string?> _attachments = [];

    /// <summary>The items, each before the items below it, and these before the next at its level; the first is the root.</summary>
    private readonly List<Item> _items = [new Item(-1)];

    /// <summary>What the outline read so far holds, in characters.</summary>
    private long _weight;

    /// <summary>How many characters were decoded so far, those of a value many items share once.</summary>
    private long _decoded;

    /// <summary>What names the destinations holds, for an edit (<see cref="AdmitAgain"/>).</summary>
    private long _named;
    private int _repeated;
    private int _notItems;
    private int _direct;

    private bool _cut;

    private OutlineReader(PdfDocument document, long bound, bool again = false)
    {
        _document = document;
        _bound = bound;
        // An edit weighs what names the destinations alone: the items it reads again were weighed when their outline was read.
        _destinations = again ? new DestinationReader(document, AdmitAgain) : new DestinationReader(
            document,
            value =>
            {
                Weigh(value, NameWeight);
                return _weight <= _bound;
            },
            value => Weigh(value, NameWeight));
    }

    /// <summary>
    /// Weighs what names the document's destinations, apart from the items read again: an item a caller adds may be the first to
    /// name one, and a name is not written by a table read in part.
    /// </summary>
    private bool AdmitAgain(PdfObject value)
    {
        var before = _weight;
        Weigh(value, NameWeight);
        _named += _weight - before;
        var guard = _document.Reader.Guard;
        return _named <= guard.Bound(PdfLimit.OutlineLength)
            ? true
            : throw guard.Refusal(PdfLimit.OutlineLength, "What names the document's destinations, which the outline names one of, holds more characters than an outline may.");
    }

    /// <summary>Reads the outline of <paramref name="document"/>: <see cref="PdfOutline.Empty"/> where it has none.</summary>
    /// <exception cref="PdfLimitExceededException">A guard was reached, and the document was opened to throw on one.</exception>
    public static PdfOutline Read(PdfDocument document)
    {
        if (document.Catalog.GetDictionary(PdfName.Outlines) is not { } outlines || !outlines.ContainsKey(PdfName.First))
        {
            return PdfOutline.Empty;
        }

        var reader = new OutlineReader(document, document.Reader.Guard.Bound(PdfLimit.OutlineLength));
        var cuts = document.Reader.WalkCuts;
        reader.Walk(outlines);
        reader._cut |= document.Reader.WalkCuts != cuts;
        reader.Report();
        return reader.Build();
    }

    /// <summary>
    /// Gives a reader of single items of <paramref name="document"/>, as they stand now, for an edit that puts items read
    /// before back. The items have no bound, weighed when the outline they come from was read; what names the destinations keeps
    /// its own, past which the edit is refused (<see cref="AdmitAgain"/>).
    /// </summary>
    public static OutlineReader Again(PdfDocument document) => new(document, long.MaxValue, again: true);

    /// <summary>Gives the item <paramref name="source"/>, object <paramref name="id"/>, without the items below it.</summary>
    public PdfOutlineItem Read(PdfDictionary source, PdfObjectId id) => Made(Read(source, id, 0));

    /// <summary>Gives what names the destination <paramref name="name"/> reads as (<see cref="DestinationReader.KeyFor"/>).</summary>
    public PdfObject KeyFor(string name) => _destinations.KeyFor(name);

    /// <summary>Tells whether <paramref name="name"/> leads to a page and to no element (<see cref="DestinationReader.LacksElement"/>).</summary>
    public bool LacksElement(PdfObject name) => _destinations.LacksElement(name);

    private void Walk(PdfDictionary outlines)
    {
        var visited = new HashSet<PdfObjectId>();
        var pending = new Stack<(PdfReference Reference, int Parent)>();
        Push(pending, outlines, PdfName.First, 0);

        while (pending.TryPop(out var next))
        {
            _document.Reader.Monitor.Check();

            // Followed here rather than as it is pushed: what it leads to is read, and weighed, one item at a time.
            if (_chain.Holder(next.Reference) is not { } id)
            {
                // Read as null, which the document is told of.
                _chain.ReportCut(next.Reference);
                continue;
            }

            if (!visited.Add(id))
            {
                _repeated++;
                continue;
            }

            // Weighed whatever it is, before anything is made of it.
            var read = _document.GetObject(id);
            Weigh(read, 1);
            var source = read as PdfDictionary;
            var item = source is null ? null : Read(source, id, next.Parent);

            if (_weight > _bound)
            {
                _cut = true;
                _document.Reader.Guard.Reach(
                    PdfLimit.OutlineLength,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The outline holds more than {CountText.Of((int)_bound, "character", "characters")}, every object it is read from counted: the outline is read up to its first {CountText.Of(_items.Count - 1, "item", "items")}, the rest left out."),
                    -1);
                return;
            }

            if (source is null || item is null)
            {
                // An object the file lacks reads as null, and ends the list (ISO 32000-1, 7.3.10).
                _notItems += read is PdfNull ? 0 : 1;
                continue;
            }

            _items.Add(item);

            // The next item is pushed first, so that the items below this one come before it.
            Push(pending, source, Next, next.Parent);
            Push(pending, source, PdfName.First, _items.Count - 1);
        }
    }

    /// <summary>
    /// Pushes the item <paramref name="holder"/>'s <paramref name="key"/> refers to, under <paramref name="parent"/>, not read
    /// yet. One written inside the item before it, which ISO 32000-1 (Table 153) does not allow, is counted and left out with what it
    /// leads to, as viewers leave it.
    /// </summary>
    private void Push(Stack<(PdfReference Reference, int Parent)> pending, PdfDictionary holder, PdfName key, int parent)
    {
        switch (holder.GetRaw(key))
        {
            case PdfReference reference:
                pending.Push((reference, parent));
                break;
            case PdfDictionary:
                _direct++;
                break;
        }
    }

    private Item Read(PdfDictionary source, PdfObjectId id, int parent)
    {
        _weight += ItemWeight;
        _item = id;
        var decoded = _decoded;
        var style = Integer(source, F);
        var (target, holdsMore, isUnread) = Target(source);
        var title = Text(source, Title) ?? string.Empty;

        // A text items share is held once, but whatever writes or compares the outline pays for it at each of them.
        _weight += Math.Max(0, title.Length + TextLength(target) - (_decoded - decoded));

        return new Item(parent)
        {
            Id = id,
            HoldsMore = holdsMore,
            IsUnread = isUnread,
            HasStructure = source.GetRaw(Se) is not (null or PdfNull),
            Structure = (source.GetRaw(Se) as PdfReference)?.Id,
            Title = title,
            Target = target,
            IsOpen = Integer(source, PdfName.Count) > 0,
            Color = Memoized(source, C, _colors, static (reader, value) => reader.Color(value)),
            IsItalic = (style & 1) != 0,
            IsBold = (style & 2) != 0,
        };
    }

    /// <summary>
    /// Gives where an item leads: its <c>/Dest</c>, which a merge takes too, or its <c>/A</c>; null where it gives neither, or
    /// an explicit destination that lands on no page. And whether its action holds more than that
    /// (<see cref="PdfOutlineOrigin.HoldsMore"/>), or its <c>/Dest</c> is one that is not read
    /// (<see cref="PdfOutlineOrigin.IsUnread"/>).
    /// </summary>
    private (PdfOutlineTarget? Target, bool HoldsMore, bool IsUnread) Target(PdfDictionary item)
    {
        if (IsPresent(item, Dest))
        {
            var target = Memoized(item, Dest, _destinationTargets, static (reader, value) => reader.DestinationTarget(value));
            return (target, false, target is null);
        }

        _action = item.GetRaw(A) as PdfReference;
        var (led, holdsMore) = Memoized(item, A, _actionTargets, static (reader, value) => value is PdfDictionary action ? reader.Led(action) : default);
        return (led, holdsMore, false);
    }

    /// <summary>Gives where <paramref name="action"/> leads, and whether it holds more than that.</summary>
    private (PdfOutlineTarget Target, bool HoldsMore) Led(PdfDictionary action)
    {
        var target = ActionTarget(action);
        return (target, action.GetRaw(Next) is not (null or PdfNull) || action.GetRaw(NewWindow) is not (null or PdfNull)
            || action.GetRaw(Sd) is not (null or PdfNull)
            || (target is PdfRemoteTarget { Destination.Value: null } or PdfEmbeddedTarget { Destination.Value: null } && IsPresent(action, D)));
    }

    /// <summary>Gives how many characters the texts of <paramref name="target"/> hold.</summary>
    private long TextLength(PdfOutlineTarget? target = null) => target switch
    {
        PdfNamedDestinationTarget named => named.Name.Length,
        PdfRemoteTarget remote => remote.File.Length + NameLength(remote.Destination),
        PdfEmbeddedTarget embedded => embedded.Attachment.Length + NameLength(embedded.Destination),
        PdfUriTarget link => link.Uri.Length,
        PdfOtherTarget other => (Scalar(other.Action, S) as PdfName)?.Value.Length ?? 0,
        PdfPageTarget or null => 0,
    };

    private static long NameLength(PdfRemoteDestination destination) => destination.Value is string name ? name.Length : 0;

    private PdfOutlineTarget? DestinationTarget(PdfObject value) => TargetOf(Local(value));

    private static PdfOutlineTarget? TargetOf((PdfDestination? Destination, string? Name) local) => local switch
    {
        { Name: { } name, Destination: var destination } => new PdfNamedDestinationTarget(name) { Destination = destination },
        { Destination: { } destination } => new PdfPageTarget(destination),
        _ => null,
    };

    private PdfOutlineTarget ActionTarget(PdfDictionary action) => ((Scalar(action, S) as PdfName)?.Value switch
    {
        "GoTo" => TargetOf(Memoized(action, D, _local, static (reader, value) => reader.Local(value))),
        "GoToR" when File(action) is { } file => new PdfRemoteTarget(file, Remote(action)),
        "GoToE" when !IsPresent(action, F) && Attachment(action) is { } attachment => new PdfEmbeddedTarget(attachment, Remote(action)),
        "URI" when Memoized(action, Uri, _uris, static (reader, value) => value is PdfString text ? reader.UriOf(text) : null) is { } uri =>
            new PdfUriTarget(uri),
        _ => null,
    }) ?? new PdfOtherTarget(action) { Document = _document.Identity, Reference = _action, Item = _action is null ? _item : default };

    /// <summary>Gives where a destination of the document leads, and the name it gives where it is a named one.</summary>
    private (PdfDestination? Destination, string? Name) Local(PdfObject value) =>
        (_destinations.Read(value), value is PdfName or PdfString ? Name(value) : null);

    /// <summary>Gives where an action's <c>/D</c> leads in another file: a page by its index, or a name.</summary>
    private PdfRemoteDestination Remote(PdfDictionary action) =>
        Memoized(action, D, _remote, static (reader, value) => value switch
        {
            PdfArray array when reader._destinations.Explicit(array, remote: true) is { } page => page,
            PdfName or PdfString => reader.Name(value),
            _ => default(PdfRemoteDestination),
        });

    /// <summary>Gives a destination's name, a name object or a string, as the text it reads as.</summary>
    private string Name(PdfObject value) => Weighed(NameKeys.TextOf(DestinationReader.KeyOf(value)));

    private string? Attachment(PdfDictionary action) =>
        Memoized(action, T, _attachments, static (reader, value) => value is PdfDictionary target ? reader.AttachmentOf(target) : null);

    private string? File(PdfDictionary action) =>
        Memoized(action, F, _files, static (reader, value) => reader.FileName(value));

    /// <summary>
    /// Gives a URI as ASCII, which ISO 32000-1 (12.6.4.7) has it be: each byte past ASCII, which real producers write in UTF-8,
    /// is percent-encoded, so that the URI names what its bytes do. One written as a text string with a byte order mark is
    /// read as one first.
    /// </summary>
    private string UriOf(PdfString value)
    {
        var bytes = value.Bytes.Span;

        if (bytes is [0xFE, 0xFF, ..] or [0xFF, 0xFE, ..] or [0xEF, 0xBB, 0xBF, ..])
        {
            bytes = Encoding.UTF8.GetBytes(value.ToText());
        }

        if (Ascii.IsValid(bytes))
        {
            return Weighed(Encoding.ASCII.GetString(bytes));
        }

        var uri = new StringBuilder(bytes.Length);

        foreach (var octet in bytes)
        {
            _ = octet < 0x80 ? uri.Append((char)octet) : uri.Append(CultureInfo.InvariantCulture, $"%{octet:X2}");
        }

        return Weighed(uri.ToString());
    }

    /// <summary>
    /// Gives the file a specification names, a string or a dictionary (ISO 32000-1, 7.11.2 and 7.11.3): <c>/UF</c>, then
    /// <c>/F</c>, then the keys of single platforms ISO 32000 made obsolete, an empty one passed over.
    /// </summary>
    private string? FileName(PdfObject value)
    {
        if (value is PdfString text)
        {
            return Weighed(text.ToText());
        }

        // A specification of another file system, as a URL is, names no file: its action stays whole.
        if (value is PdfDictionary specification && !IsPresent(specification, Fs))
        {
            foreach (var key in (ReadOnlySpan<PdfName>)[UF, F, Dos, Mac, Unix])
            {
                if (Text(specification, key) is { Length: > 0 } name)
                {
                    return name;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Gives the name of the file the target dictionary <paramref name="target"/> (ISO 32000-1, 12.6.4.4) reaches where it is
    /// one of the document's own embedded files, found by its name: a child, with no target of its own.
    /// </summary>
    private string? AttachmentOf(PdfDictionary target) =>
        Scalar(target, R) is PdfName { Value: "C" } && !IsPresent(target, T) ? Text(target, N) : null;

    /// <summary>Gives the three amounts of a <c>/C</c>, each brought into 0 to 1, as a viewer shows them; null for any other value.</summary>
    private PdfRgbColor? Color(PdfObject value)
    {
        if (value is not PdfArray { Count: 3 } array)
        {
            return null;
        }

        return Amount(array[0]) is { } red && Amount(array[1]) is { } green && Amount(array[2]) is { } blue
            ? new PdfRgbColor(red, green, blue)
            : null;

        double? Amount(PdfObject entry) => Scalar(entry).AsNumber() is { } amount && !double.IsNaN(amount) ? Math.Clamp(amount, 0, 1) : null;
    }

    private string? Text(PdfDictionary holder, PdfName key) =>
        Memoized(holder, key, _texts, static (reader, read) => read is PdfString text ? reader.Weighed(text.ToText()) : null);

    /// <summary>Tells whether <paramref name="holder"/> gives <paramref name="key"/>: neither lacking nor null (ISO 32000-1, 7.3.9).</summary>
    private bool IsPresent(PdfDictionary holder, PdfName key) => Memoized(holder, key, _present, static (_, read) => read is not PdfNull);

    private long Integer(PdfDictionary holder, PdfName key) => Scalar(holder, key).AsInteger() ?? 0;

    /// <summary>Gives a value that holds no other and no text: a name or a number; null for any other.</summary>
    private PdfObject? Scalar(PdfDictionary holder, PdfName key) => holder.GetRaw(key) is { } value ? Scalar(value) : null;

    /// <inheritdoc cref="Scalar(PdfDictionary, PdfName)"/>
    private PdfObject? Scalar(PdfObject value) =>
        Memoized(value, _scalars, static (_, read) => read is PdfName or PdfInteger or PdfReal ? read : null);

    private string Weighed(string text)
    {
        _weight += text.Length;
        _decoded += text.Length;
        return text;
    }

    /// <summary>
    /// Weighs an object as it is read, whatever it turns out to be — an item, a value of its own, an object of the
    /// <c>/Dests</c> name tree —: each value it holds directly, each character of a name, and each byte of a string for
    /// <paramref name="stringWeight"/> characters. What it refers to is weighed when read.
    /// </summary>
    private void Weigh(PdfObject value, int stringWeight)
    {
        Add(value);

        while (_walk.TryPop(out var container))
        {
            if (container is PdfDictionary dictionary)
            {
                foreach (var (key, entry) in dictionary)
                {
                    _weight += key.Value.Length;
                    Add(entry);
                }
            }
            else
            {
                foreach (var entry in (PdfArray)container)
                {
                    Add(entry);
                }
            }
        }

        _walk.End();

        void Add(PdfObject entry)
        {
            _weight += ValueWeight + entry switch
            {
                PdfString text => (long)stringWeight * text.Bytes.Length,
                PdfName name => name.Value.Length,
                _ => 0,
            };
            _walk.Push(entry);
        }
    }

    /// <summary>Reads what <paramref name="holder"/> gives <paramref name="key"/>, as the overload below does; the default for none.</summary>
    private TRead? Memoized<TRead>(
        PdfDictionary holder, PdfName key, Dictionary<PdfObjectId, TRead?> memo, Func<OutlineReader, PdfObject, TRead?> read) =>
        holder.GetRaw(key) is { } value ? Memoized(value, memo, read) : default;

    /// <summary>
    /// Reads what <paramref name="value"/> is, resolved, with <paramref name="read"/>: once for one the file holds as an object
    /// of its own, however many items refer to it.
    /// </summary>
    private TRead? Memoized<TRead>(PdfObject value, Dictionary<PdfObjectId, TRead?> memo, Func<OutlineReader, PdfObject, TRead?> read)
    {
        if (value is not PdfReference reference)
        {
            return read(this, value);
        }

        // Past the bound the item is left out, whatever else it holds: nothing more is read for it.
        if (_weight > _bound)
        {
            return default;
        }

        if (!_chain.TryRecall(reference, memo, out var key, out var result))
        {
            var held = _chain.Value(reference, key);
            Weigh(held, 1);
            result = read(this, held);
            ReferenceChain.Remember(reference, memo, key, result);
        }

        return result;
    }

    private void Report()
    {
        if (_repeated + _notItems + _direct > 0)
        {
            _document.Diagnostics.RecordWarning(
                PdfDiagnosticCode.OutlineItemsIgnored,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The outline holds {_repeated} item(s) met again, {_notItems} that are no dictionary and {_direct} written inside another item: each was left out, with what only it leads to."));
        }
    }

    /// <summary>Makes the outline of the items read, from the last: the items below one come after it.</summary>
    private PdfOutline Build()
    {
        for (var at = _items.Count - 1; at > 0; at--)
        {
            var item = _items[at];
            (_items[item.Parent].Below ??= []).Add(Made(item));
        }

        return new PdfOutline(_items[0].Children()) { IsCut = _cut };
    }

    private PdfOutlineItem Made(Item item) => new(item.Title, item.Children())
    {
        Target = item.Target,
        IsOpen = item.IsOpen,
        Color = item.Color,
        IsBold = item.IsBold,
        IsItalic = item.IsItalic,
        Origin = new PdfOutlineOrigin(_document.Identity, item.Id) { HoldsMore = item.HoldsMore, IsUnread = item.IsUnread, HasStructure = item.HasStructure, Structure = item.Structure },
    };

    /// <summary>An item read, or the outline's root.</summary>
    private sealed class Item(int parent)
    {
        public int Parent { get; } = parent;

        public PdfObjectId Id { get; init; }

        public bool HoldsMore { get; init; }

        public bool IsUnread { get; init; }

        public bool HasStructure { get; init; }

        public PdfObjectId? Structure { get; init; }

        public string Title { get; init; } = string.Empty;

        public PdfOutlineTarget? Target { get; init; }

        public bool IsOpen { get; init; }

        public PdfRgbColor? Color { get; init; }

        public bool IsBold { get; init; }

        public bool IsItalic { get; init; }

        /// <summary>Gets or sets the items below it, made last first.</summary>
        public List<PdfOutlineItem>? Below { get; set; }

        public PdfOutlineItem[] Children()
        {
            if (Below is not { } below)
            {
                return [];
            }

            below.Reverse();
            Below = null;
            return [.. below];
        }
    }
}
