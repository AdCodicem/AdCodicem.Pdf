using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Puts an outline in a document's change set (<see cref="IPdfDocument.SetOutline"/>).</summary>
/// <remarks>
/// <para>
/// An item read from the document is written over the object it was read from, read again as it stands: what the item says as
/// that object does is left as the object holds it — so are the keys an item does not say —, and an object nothing changed in
/// is not recorded. An object is written over once, where the item stands first, and only one that reads as an item, with a
/// title and a parent and no type: a hand-made outline whose item is a page of the document leaves the page as it is. Any other
/// item takes an object of its own, the keys of the one it was read from kept.
/// </para>
/// <para>
/// What an edit took out from under an item's object is not looked for: the action the object still leads to, and its structure
/// element, stay as they are, their references to what was taken out null as every other the document holds, and an item placed
/// again is given both as that object has them. An action the item's object does not lead to, or no longer does, and the
/// element of an item whose object is gone, are looked through: the item loses what names an object taken out, reported.
/// </para>
/// <para>
/// Everything is read, and every number taken, before the first change, so that a refusal leaves the document as it was. The
/// items an earlier call added that nothing reaches any longer are let go (<see cref="PdfDocument.ForgetItems"/>).
/// </para>
/// </remarks>
internal sealed class OutlineEditor
{
    private readonly PdfDocument _document;
    private readonly PdfOutline _outline;
    private readonly PageList _pages;
    private readonly OutlineReader _reader;
    private readonly List<OutlineLayout.Node> _nodes;
    private readonly List<PdfOperationEntry> _entries = [];
    private readonly ContainerWalk _walk = new();
    private int _structured;

    /// <summary>Whether the document claims PDF/UA-2 and no item broke the claim yet; null until an item written asks.</summary>
    private bool? _claimsPdfUA2;

    /// <summary>The names found to break no PDF/UA-2 claim, each looked at once however many items lead by it: a key may be long, and read as a short name.</summary>
    private readonly HashSet<PdfObject> _structuredNames = new(ReferenceEqualityComparer.Instance);

    /// <summary>The document's metadata, as it reads; null until an item written asks, and where it has none that parses.</summary>
    private (XmpPacket Packet, PdfStream Stream)? _metadata;

    /// <summary>
    /// What takes the PDF/UA-2 claim an item broke out: the metadata written again, or none where its packet does not parse and
    /// the claim cannot be taken out of it; null where no item broke one.
    /// </summary>
    private (PdfStream? Written, PdfObjectId? Id)? _unclaimed;

    /// <summary>What names each destination, by the text an item gives: one object, however many items name it.</summary>
    private readonly Dictionary<string, PdfObject> _names = new(StringComparer.Ordinal);

    /// <summary>The names written as objects of their own (<see cref="OutlineLayout.IsPadded"/>), and what names a destination by each.</summary>
    private readonly Dictionary<PdfObject, List<EditedDictionary>> _padded = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether each action the document held still refers to objects it has: read once however many items share it.</summary>
    private readonly Dictionary<PdfDictionary, bool> _whole = new(ReferenceEqualityComparer.Instance);

    /// <summary>Whether each object an action or an item names leads to one taken out: found once however many name it.</summary>
    private readonly Dictionary<PdfObjectId, bool> _gone = [];

    private readonly ReferenceChain _chain = new();

    private OutlineEditor(PdfDocument document, PdfOutline outline)
    {
        _document = document;
        _outline = outline;
        _pages = document.Pages.Listed();
        _reader = OutlineReader.Again(document);
        _nodes = OutlineLayout.Of(outline);

        if (outline.IsCut)
        {
            _entries.Add(new PdfOperationEntry(PdfOperationCode.OutlineCut, Cut));
        }
    }

    /// <summary>What the report says of an outline whose reading stopped.</summary>
    public const string Cut = "The outline was made from one read in part, up to a limit of the reader, PdfReaderLimits.MaxOutlineLength or MaxObjectStreamDecodePasses: the items past it are not in the outline written.";

    /// <summary>What the report says of an action another document holds.</summary>
    public const string Dropped = "An outline item runs an action this document does not hold, read from another one or taken out since: the item was written without a target.";

    /// <summary>What the report says of a destination that could not be read, which the item's new place does not get.</summary>
    public const string Unread = "An outline item's destination could not be read, or leads to no page, where the item was read: the item was written without a target.";

    /// <summary>What the report says of an action cut to where it leads.</summary>
    public const string Shortened = "An outline item's action held more than where it led, the actions after it, its window or its structure destination: the item was written without the rest.";

    /// <summary>What the report says of <paramref name="count"/> items whose structure element the document written lacks.</summary>
    public static string Unstructured(int count) =>
        $"The outline holds {CountText.Of(count, "item", "items")} that named an element of another document's logical structure, or one taken out since: each was written without it.";

    /// <summary>Why an item that leads to page <paramref name="page"/> breaks a PDF/UA-2 claim.</summary>
    public static string Unstructured(PdfPageIndex page) =>
        string.Create(CultureInfo.InvariantCulture, $"an outline item leads to page {page.Value}, and names no structure element there {Clause}");

    /// <summary>Why an item that leads to the destination <paramref name="name"/> names breaks a PDF/UA-2 claim.</summary>
    public static string Unstructured(PdfObject name) =>
        $"an outline item leads to the named destination {DestinationMap.Quote(name)}, which names no structure element {Clause}";

    /// <summary>What asks that a destination within its document name an element, as veraPDF's PDF/UA-2 profile states it.</summary>
    private const string Clause = "(ISO 14289-2, 8.8)";

    /// <summary>Puts <paramref name="outline"/>, whose pages the caller checked, in <paramref name="document"/>.</summary>
    /// <exception cref="InvalidOperationException">The document has no catalog of its own, or no object number is left.</exception>
    /// <exception cref="PdfLimitExceededException">A guard was reached.</exception>
    public static void Write(PdfDocument document, PdfOutline outline)
    {
        var catalogId = PageLabelEditor.CatalogId(document)
            ?? throw new InvalidOperationException("The document has no catalog, which holds its outline: it cannot be given one.");
        var cuts = document.Reader.WalkCuts;
        document.Reader.BeginWalk("edit of the outline");
        OutlineEditor editor;

        try
        {
            editor = new OutlineEditor(document, outline);
            editor.Read(catalogId);
            DocumentRewriter.ThrowIfCut(document.Reader, cuts);
        }
        finally
        {
            document.Reader.EndWalk();
        }

        editor.Record(catalogId);
    }

    /// <summary>
    /// Reads all the edit needs: the object each item, and the root, is written over, none for one that takes an object of its
    /// own, and what it is written as, but for its links.
    /// </summary>
    private void Read(PdfObjectId catalogId)
    {
        if (_nodes.Count == 1)
        {
            return;
        }

        var taken = new HashSet<PdfObjectId>();

        foreach (var node in _nodes)
        {
            var source = node.Item is { } item ? SourceOf(item) : RootOf(catalogId);
            var over = Over(node, source) is { } id && id != catalogId && taken.Add(id);
            node.Id = over ? source!.Value.Id : default;

            if (over)
            {
                node.Edited = EditedDictionary.Over(source!.Value.Value);
            }
            else
            {
                node.Edited = node.Item is not null && source is { } held ? EditedDictionary.CopyOf(held.Value) : EditedDictionary.New();
            }

            if (node.Item is not null)
            {
                Fill(node, source?.Value);
            }
            else if (!over)
            {
                node.Edited.Set(PdfName.Type, PdfName.Outlines);
            }
        }

        if (_structured > 0)
        {
            _entries.Add(new PdfOperationEntry(PdfOperationCode.OutlineStructureDropped, Unstructured(_structured)));
        }
    }

    private static PdfObjectId? Over(OutlineLayout.Node node, (PdfObjectId Id, PdfDictionary Value)? source = null) => source is { } held
        && (node.Item is null
            ? !held.Value.ContainsKey(OutlineLayout.Title) && (held.Value.GetRaw(PdfName.Type) is null || held.Value.GetName(PdfName.Type) == PdfName.Outlines)
            : held.Value.ContainsKey(OutlineLayout.Title) && held.Value.ContainsKey(PdfName.Parent) && !held.Value.ContainsKey(PdfName.Type))
                ? held.Id
                : null;

    private (PdfObjectId Id, PdfDictionary Value)? RootOf(PdfObjectId catalogId) =>
        (_document.GetObject(catalogId) as PdfDictionary)?.GetRaw(PdfName.Outlines) is PdfReference reference && reference.Target() is var id
            && _document.GetObject(id) is PdfDictionary held
                ? (id, held)
                : null;

    /// <summary>Gives the object <paramref name="item"/> was read from, as it stands; null for one of another document, or a caller's.</summary>
    private (PdfObjectId Id, PdfDictionary Value)? SourceOf(PdfOutlineItem item) =>
        item.Origin is { } origin && ReferenceEquals(origin.Document, _document.Identity) && _document.GetObject(origin.Id) is PdfDictionary held
            ? (origin.Id, held)
            : null;

    /// <summary>Gives <paramref name="node"/>, whose object <paramref name="source"/> was, all it is written with but its links.</summary>
    private void Fill(OutlineLayout.Node node, PdfDictionary? source = null)
    {
        var (item, edited) = (node.Item!, node.Edited!);
        var read = source is null ? null : _reader.Read(source, item.Origin!.Id);

        if (source is null && item.Origin is { HasStructure: true } origin)
        {
            // The item's own object may be gone, let go by a later edit, and the element it named still there.
            if (origin.Structure is { } element && ReferenceEquals(origin.Document, _document.Identity) && !IsGone(_document.ReferenceTo(element)))
            {
                edited.Set(OutlineReader.Se, _document.ReferenceTo(element));
            }
            else
            {
                _structured++;
            }
        }

        if (read?.Title != item.Title || !edited.Holds(OutlineLayout.Title))
        {
            edited.Set(OutlineLayout.Title, PdfString.FromText(item.Title));
        }

        if (read?.Color != item.Color)
        {
            edited.Remove(OutlineLayout.C);

            if (item.Color is { } color)
            {
                edited.Set(OutlineLayout.C, OutlineLayout.ColorOf(color));
            }
        }

        if ((read?.IsBold ?? false) != item.IsBold || (read?.IsItalic ?? false) != item.IsItalic)
        {
            var style = OutlineLayout.StyleOf(item, source?.GetRaw(OutlineLayout.F).AsInteger() ?? 0);
            edited.Remove(OutlineLayout.F);

            if (style != 0)
            {
                edited.Set(OutlineLayout.F, PdfInteger.Create(style));
            }
        }

        Lead(node, item, read);
    }

    /// <summary>Has <paramref name="node"/> lead where <paramref name="item"/> does: as it did, where that is where its object leads.</summary>
    private void Lead(OutlineLayout.Node node, PdfOutlineItem item, PdfOutlineItem? read = null)
    {
        var edited = node.Edited!;

        if (read is null ? item.Target is null && item.Origin is not ({ HoldsMore: true } or { IsUnread: true }) : Same(read.Target, item.Target))
        {
            node.KeepsAction = read?.Target is PdfOtherTarget held && _document.HoldsItsAction(held.Item);
            return;
        }

        edited.Remove(OutlineLayout.Dest);
        edited.Remove(OutlineLayout.A);

        if (item.Target is PdfOtherTarget other && !IsHeld(other))
        {
            Report(PdfOperationCode.OutlineActionDropped, Dropped);
        }
        else if (item.Target is { } target)
        {
            var (key, value) = OutlineLayout.Written(target, PageAt, NameOf);
            edited.Set(key, value);
            Break(target, value);

            if (target is PdfNamedDestinationTarget named && OutlineLayout.IsPadded(value, named.Name))
            {
                if (!_padded.TryGetValue(value, out var naming))
                {
                    _padded.Add(value, naming = []);
                }

                naming.Add(edited);
            }
        }

        if (read is null && item is { Target: null, Origin.IsUnread: true })
        {
            Report(PdfOperationCode.OutlineActionDropped, Unread);
        }

        if ((read ?? item).Origin is { HoldsMore: true } && item.Target is not PdfOtherTarget)
        {
            Report(PdfOperationCode.OutlineActionShortened, Shortened);
        }

        void Report(PdfOperationCode code, string message) =>
            _entries.Add(new PdfOperationEntry(code, message, ObjectId: read is null ? null : item.Origin!.Id));
    }

    /// <summary>
    /// Finds whether an item written with <paramref name="value"/>, which leads to <paramref name="target"/>, breaks a PDF/UA-2
    /// claim: a destination within the document is to name a structure element. One an item's object had already is the
    /// document's own, whatever it lacks. The claim is read once, for the first item that could break it.
    /// </summary>
    private void Break(PdfOutlineTarget target, PdfObject value)
    {
        if (_claimsPdfUA2 == false || target is not (PdfPageTarget or PdfNamedDestinationTarget))
        {
            return;
        }

        var held = _document.Catalog.GetRaw(PdfName.Metadata);

        if (_claimsPdfUA2 is null && held.Resolved() is PdfStream stream)
        {
            var read = MetadataMerge.Read.Of(_document, stream, _document.Diagnostics);
            _claimsPdfUA2 = (read.Packet is { } packet ? ConformanceClaims.Of(packet) : read.Scanned).PdfUAPart == 2;
            _metadata = read.Packet is { } parsed ? (parsed, stream) : null;
        }

        if ((_claimsPdfUA2 ??= false) && Unnamed(target, value) is { } reason)
        {
            _claimsPdfUA2 = false;
            Unclaim(reason, (held as PdfReference)?.Target());
        }
    }

    /// <summary>Gives why an item written with <paramref name="value"/> names no structure element; null where it names one, or leads nowhere.</summary>
    private string? Unnamed(PdfOutlineTarget target, PdfObject value) =>
        target is PdfPageTarget page ? Unstructured(page.Destination.Page)
        : _structuredNames.Add(value) && _reader.LacksElement(value) ? Unstructured(value)
        : null;

    /// <summary>
    /// Has the PDF/UA-2 claim, broken for <paramref name="reason"/>, taken out of the document's metadata, object
    /// <paramref name="id"/>, and reported; or the metadata out of the catalog where its packet does not parse, so that the claim
    /// cannot be.
    /// </summary>
    private void Unclaim(string reason, PdfObjectId? id = null)
    {
        if (_metadata is not var (packet, stream))
        {
            _unclaimed = (null, null);
            _entries.Add(new PdfOperationEntry(
                PdfOperationCode.ConformanceClaimRemoved,
                $"The PDF/UA-2 claim no longer holds: {reason}. The metadata makes it in a packet that does not parse, which it cannot be taken out of: the metadata was left out."));
            return;
        }

        var removed = new List<XmpSpan>();
        MetadataMerge.AddClaims(packet, XmpPropertyInfo.PdfUAIdentification, removed);
        _unclaimed = (MetadataPlanner.Written(XmpPacketWriter.Edit(packet, removed, []), stream), id);
        _entries.Add(new PdfOperationEntry(PdfOperationCode.ConformanceClaimRemoved, $"The PDF/UA-2 claim was removed: {reason}."));
    }

    /// <summary>
    /// Tells whether the document holds the action of <paramref name="target"/>, and what it refers to: an insertion of pages
    /// forgets what an earlier one added and nothing reached, which an outline read before may still name.
    /// </summary>
    private bool IsHeld(PdfOtherTarget target)
    {
        if (!ReferenceEquals(target.Document, _document.Identity))
        {
            return false;
        }

        if (!_whole.TryGetValue(target.Action, out var whole))
        {
            whole = (target.Reference is not { } reference || !IsGone(reference)) && IsWhole(target.Action);
            _whole.Add(target.Action, whole);
        }

        return whole;
    }

    /// <summary>Tells whether no reference <paramref name="action"/> holds, however deep in it, is to an object taken out since.</summary>
    private bool IsWhole(PdfDictionary action)
    {
        var whole = true;
        _walk.Push(action);

        while (whole && _walk.TryPop(out var container))
        {
            if (container is PdfDictionary dictionary)
            {
                foreach (var (_, entry) in dictionary)
                {
                    whole = whole && Follow(entry);
                }
            }
            else
            {
                foreach (var entry in (PdfArray)container)
                {
                    whole = whole && Follow(entry);
                }
            }
        }

        _walk.End();
        return whole;

        bool Follow(PdfObject entry)
        {
            _walk.Push(entry);
            return entry is not PdfReference held || !IsGone(held);
        }
    }

    /// <summary>
    /// Tells whether <paramref name="reference"/> is to an object taken out since, or leads to one through objects that hold a
    /// reference each, which no valid file writes: followed as far as a reference is resolved, each read once.
    /// </summary>
    private bool IsGone(PdfReference reference)
    {
        if (!_gone.TryGetValue(reference.Id, out var gone))
        {
            gone = _document.Changes is { Count: > 0 } && _chain.Holder(reference) is { } holder && _document.IsTakenOut(holder);
            _gone.Add(reference.Id, gone);
        }

        return gone;
    }

    private PdfObject NameOf(string text)
    {
        if (!_names.TryGetValue(text, out var name))
        {
            _names.Add(text, name = _reader.KeyFor(text));
        }

        return name;
    }

    /// <summary>
    /// Tells whether an object that leads to <paramref name="read"/> leads where an item does, one action the document holds being
    /// itself however often it was read: named by one reference, or held by one item whose action no edit has changed since.
    /// </summary>
    private bool Same(PdfOutlineTarget? read = null, PdfOutlineTarget? target = null) =>
        read == target || (read is PdfOtherTarget held && target is PdfOtherTarget given && ReferenceEquals(held.Document, given.Document)
            && (held.Reference is { } reference
                ? given.Reference?.Id == reference.Id
                : held.Item == given.Item && _document.HoldsItsAction(held.Item)));

    /// <summary>Gives the page at <paramref name="index"/>, or the index itself for one the file lacks, which no reference leads to.</summary>
    private PdfObject PageAt(PdfPageIndex index) =>
        _pages[index.Value].Id is { Number: > 0 } id ? _document.ReferenceTo(id) : PdfInteger.Create(index.Value);

    /// <summary>Takes the numbers the edit needs, all or none, links the items to one another and records what changed.</summary>
    private void Record(PdfObjectId catalogId)
    {
        var added = _nodes.Count == 1 ? [] : _nodes.FindAll(static node => node.Id == default);
        var numbers = _document.NumberObjects(added.Count + _padded.Count);

        for (var at = 0; at < added.Count; at++)
        {
            added[at].Id = numbers[at];
        }

        var given = new HashSet<PdfObjectId>(numbers);
        var next = added.Count;

        foreach (var (name, naming) in _padded)
        {
            var id = numbers[next++];
            _document.RecordWritten(id, name, added: true);

            foreach (var edited in naming)
            {
                edited.Set(OutlineLayout.Dest, _document.ReferenceTo(id));
            }
        }

        foreach (var node in _nodes)
        {
            if (node.Edited is not { } edited)
            {
                continue;
            }

            if (node.Item is not null)
            {
                Link(edited, PdfName.Parent, _nodes[node.Parent].Id);
                Link(edited, OutlineLayout.Prev, node.Prev);
                Link(edited, OutlineLayout.Next, node.Next);
            }

            Link(edited, PdfName.First, node.First);
            Link(edited, OutlineLayout.Last, node.Last);

            // An item closed with nothing below it may say 0, which says the same.
            if ((edited.Raw(PdfName.Count) as PdfInteger)?.Value != (node.Count ?? 0))
            {
                edited.Remove(PdfName.Count);

                if (node.Count is { } count)
                {
                    edited.Set(PdfName.Count, PdfInteger.Create(count));
                }
            }

            if (edited.Changed is { } written)
            {
                _document.RecordWritten(node.Id, written, given.Contains(node.Id));

                if (node.KeepsAction)
                {
                    _document.KeepAction(node.Id);
                }
            }
        }

        SetRoot(catalogId);

        if (OutlineLayout.Needs(_outline) is { Version: > 10 } needs)
        {
            _document.Require(needs.Version, needs.Cause);
        }

        _document.ForgetItems(numbers);

        foreach (var entry in _entries)
        {
            _document.Report(entry);
        }
    }

    private void SetRoot(PdfObjectId catalogId)
    {
        var catalog = (PdfDictionary)_document.GetObject(catalogId);
        var changed = EditedDictionary.Over(catalog);

        if (_nodes.Count == 1)
        {
            changed.Remove(PdfName.Outlines);
        }
        else if (RootOf(catalogId)?.Id != _nodes[0].Id)
        {
            changed.Set(PdfName.Outlines, _document.ReferenceTo(_nodes[0].Id));
        }

        switch (_unclaimed)
        {
            case { Written: { } metadata, Id: { } id }:
                _document.RecordWritten(id, metadata, added: false);
                break;
            case { Written: { } metadata }:
                changed.Set(PdfName.Metadata, metadata);
                break;
            case { Written: null }:
                changed.Remove(PdfName.Metadata);
                break;
        }

        if (changed.Changed is { } written)
        {
            _document.SetObject(catalogId, written);
        }
    }

    private void Link(EditedDictionary edited, PdfName key, int node) => Link(edited, key, node == 0 ? default : _nodes[node].Id);

    private void Link(EditedDictionary edited, PdfName key, PdfObjectId id)
    {
        if (id == default)
        {
            edited.Remove(key);
        }
        else if (edited.Raw(key) is not PdfReference held || held.Id != id)
        {
            edited.Set(key, _document.ReferenceTo(id));
        }
    }
}
