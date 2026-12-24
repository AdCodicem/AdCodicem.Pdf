using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Reads the portfolio a document is into a value (<see cref="IPdfDocument.Portfolio"/>).</summary>
/// <remarks>
/// <b>What a file cannot make grow.</b> The folders are walked from <c>/Child</c> and <c>/Next</c> alone, with a stack of its
/// own and a set of those entered, so that a loop ends. An object of its own is read once for each way of reading it, however
/// many members refer to it (<see cref="ReferenceChain"/>), while each use of a text weighs its length against
/// <see cref="PdfReaderLimits.MaxPortfolioLength"/>: what is held, and what the sort compares, stays within it.
/// </remarks>
internal sealed class PortfolioReader
{
    /// <summary>What a field, a folder or a value weighs beside its texts, in characters: about the memory it takes.</summary>
    internal const int EntryWeight = 128;

    /// <summary>What looking one field up for one member weighs: a file of a few megabytes can ask for billions.</summary>
    private const int LookupWeight = 16;

    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName Child = PdfName.Get("Child");
    private static readonly PdfName CI = PdfName.Get("CI");
    private static readonly PdfName Collection = PdfName.Get("Collection");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Desc = PdfName.Get("Desc");
    private static readonly PdfName E = PdfName.Get("E");
    private static readonly PdfName FoldersKey = PdfName.Get("Folders");
    private static readonly PdfName Id = PdfName.Get("ID");
    private static readonly PdfName N = PdfName.Get("N");
    private static readonly PdfName Name = PdfName.Get("Name");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName O = PdfName.Get("O");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName Schema = PdfName.Get("Schema");
    private static readonly PdfName SortKey = PdfName.Get("Sort");
    private static readonly PdfName V = PdfName.Get("V");
    private static readonly PdfName ViewKey = PdfName.Get("View");

    private readonly PdfDocument _document;
    private readonly ReferenceChain _chain = new();
    private readonly int _bound;

    // What each object of its own was read as, one memo for each way of reading it.
    private readonly Dictionary<PdfObjectId, PdfObject?> _scalars = [];
    private readonly Dictionary<PdfObjectId, PdfPortfolioValue?> _values = [];
    private readonly Dictionary<PdfObjectId, KeyValuePair<string, PdfPortfolioValue>[]?> _items = [];

    private long _weight;
    private bool _cut;

    private PortfolioReader(PdfDocument document)
    {
        _document = document;
        _bound = document.Reader.Guard.Bound(PdfLimit.PortfolioLength);
    }

    /// <summary>Reads the portfolio <paramref name="document"/> is; null where its catalog has no <c>/Collection</c>.</summary>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="PdfLimitExceededException">A guard was reached, and the document was opened to throw on one.</exception>
    public static PdfPortfolio? Read(PdfDocument document) =>
        document.Catalog.GetDictionary(Collection) is { } collection ? new PortfolioReader(document).Read(collection) : null;

    private PdfPortfolio Read(PdfDictionary collection)
    {
        // Listed first: an encrypted document is refused there, whatever else its collection holds.
        var attachments = _document.Attachments;
        var fields = Fields(collection.GetDictionary(Schema));
        var sort = Sort(collection.GetDictionary(SortKey), fields);
        var root = Folders(collection.GetDictionary(FoldersKey), out var byId);
        var members = new List<PdfPortfolioMember>();
        var initial = collection.GetRaw(D).AsString()?.ToText();
        PdfPortfolioMember? first = null;
        PdfPortfolioMember? byKey = null;

        foreach (var attachment in attachments)
        {
            if (attachment is not { Level: PdfAttachmentLevel.Document, Key: { } key })
            {
                continue;
            }

            _document.Reader.Monitor.Check();
            var name = key;
            var folder = root;
            var missing = false;

            // Only a collection that has folders names one in its keys: elsewhere a key that starts so is a file's name.
            if (root is not null && FolderOf(key) is { } prefix)
            {
                name = key[prefix.Length..];
                missing = !byId.TryGetValue(prefix.Folder, out folder);
            }

            var member = new PdfPortfolioMember(
                attachment,
                attachment.FileName.Length == 0 || attachment.FileName == key ? name : attachment.FileName,
                folder == root ? null : folder,
                Values(attachment, fields))
            {
                Key = name,
                FolderMissing = missing && !_cut,
            };

            members.Add(member);
            first ??= key == initial ? member : null;
            byKey ??= name == initial ? member : null;
        }

        // Left in the order of their keys where sorting them would pass the bound.
        var ordered = Ordered(members, sort.Count == 0 || Look((long)members.Count * sort.Count) ? sort : [], root, out var top);

        if (_cut)
        {
            _document.Reader.Guard.Reach(
                PdfLimit.PortfolioLength,
                null,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The portfolio's fields, folders and values hold more than {CountText.Of(_bound, "character", "characters")}: they are read up to there, the rest left out, and every member is listed."),
                -1);
        }

        return new PdfPortfolio
        {
            Fields = fields.AsReadOnly(),
            Sort = sort.AsReadOnly(),
            View = collection.GetName(ViewKey)?.Value switch
            {
                "T" => PdfPortfolioView.Tiles,
                "H" => PdfPortfolioView.Hidden,
                "C" => PdfPortfolioView.Navigator,
                _ => PdfPortfolioView.Details,
            },
            InitialMember = first ?? byKey,
            Folders = top,
            Members = ordered,
            Weight = _weight,
        };
    }

    /// <summary>
    /// Gives the folder a key names, and the length of what names it: <c>&lt;12&gt;</c> before the file's name (ISO 32000-2,
    /// 7.11.6). Null for a key that names none.
    /// </summary>
    private static (long Folder, int Length)? FolderOf(string key)
    {
        var end = key.StartsWith('<') ? key.IndexOf('>', StringComparison.Ordinal) : -1;
        return end > 1 && long.TryParse(key.AsSpan(1, end - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? (id, end + 1) : null;
    }

    private List<PdfPortfolioField> Fields(PdfDictionary? schema)
    {
        var fields = new List<PdfPortfolioField>();

        if (schema is null)
        {
            return fields;
        }

        foreach (var (key, value) in schema)
        {
            // The schema's own /Type is no field, nor is any value but a dictionary.
            if (value.Resolve() is not PdfDictionary field)
            {
                continue;
            }

            var name = Text(field.GetRaw(N));

            if (!Weigh(key.Value.Length))
            {
                break;
            }

            fields.Add(new PdfPortfolioField(key.Value, string.IsNullOrEmpty(name) ? key.Value : name, TypeOf(field.GetName(PdfName.Subtype)))
            {
                Order = Scalar(field.GetRaw(O)).AsNumber() is { } order && Math.Abs(order) <= int.MaxValue ? (int)order : null,
                IsVisible = Scalar(field.GetRaw(V)) is not PdfBoolean { Value: false },
                IsEditable = Scalar(field.GetRaw(E)) is PdfBoolean { Value: true },
            });
        }

        // A stable sort: the fields of one order, and those of none, stay as the schema lists them.
        return [.. fields.OrderBy(static field => field.Order ?? long.MaxValue)];
    }

    private static PdfPortfolioFieldType TypeOf(PdfName? subtype) => subtype?.Value switch
    {
        "N" => PdfPortfolioFieldType.Number,
        "D" => PdfPortfolioFieldType.Date,
        "F" => PdfPortfolioFieldType.FileName,
        "Desc" => PdfPortfolioFieldType.Description,
        "ModDate" => PdfPortfolioFieldType.ModificationDate,
        "CreationDate" => PdfPortfolioFieldType.CreationDate,
        "Size" => PdfPortfolioFieldType.Size,
        "CompressedSize" => PdfPortfolioFieldType.CompressedSize,
        _ => PdfPortfolioFieldType.Text,
    };

    /// <summary>
    /// Gives the fields the members are sorted by: <c>/S</c>, a name or an array of them, each a field of the schema and taken
    /// once, with the direction <c>/A</c> gives, a boolean for all or an array of one each; ascending where it gives none.
    /// </summary>
    private static List<PdfPortfolioSort> Sort(PdfDictionary? sort, List<PdfPortfolioField> fields)
    {
        var sorts = new List<PdfPortfolioSort>();
        var byKey = fields.ToDictionary(static field => field.Key, StringComparer.Ordinal);
        var ascending = sort?.Get(A);

        switch (sort?.Get(S))
        {
            case PdfName name:
                Add(name, ascending is PdfArray { Count: > 0 } one ? one.Resolved(0) : ascending);
                break;
            case PdfArray names:
                for (var i = 0; i < names.Count && byKey.Count > 0; i++)
                {
                    Add(names.Resolved(i) as PdfName, ascending is PdfArray each ? i < each.Count ? each.Resolved(i) : null : ascending);
                }

                break;
        }

        return sorts;

        void Add(PdfName? name, PdfObject? direction)
        {
            if (name is not null && byKey.Remove(name.Value, out var field))
            {
                sorts.Add(new PdfPortfolioSort(field, direction is not PdfBoolean { Value: false }));
            }
        }
    }

    /// <summary>
    /// Reads the folders below <paramref name="top"/>, the one that stands for the portfolio, into the one it gives back; null
    /// for a collection without folders. A folder met again is left out with what only it leads to.
    /// </summary>
    private PdfPortfolioFolder? Folders(PdfDictionary? top, out Dictionary<long, PdfPortfolioFolder?> byId)
    {
        byId = new Dictionary<long, PdfPortfolioFolder?>(SeededComparer.Instance);

        if (top is null)
        {
            return null;
        }

        var root = new PdfPortfolioFolder(string.Empty, null) { Folders = new List<PdfPortfolioFolder>() };
        var visited = new HashSet<PdfDictionary>(ReferenceEqualityComparer.Instance);
        var entered = new HashSet<PdfObjectId>();
        var pending = new Stack<(PdfObject? Raw, PdfPortfolioFolder Parent)>();
        Identify(byId, top, root);

        // A folder beside the top one, which no file should have, is read as one below it.
        pending.Push((top.GetRaw(Next), root));
        pending.Push((top.GetRaw(Child), root));

        while (pending.TryPop(out var next))
        {
            _document.Reader.Monitor.Check();

            if (next.Raw is PdfReference reference && _chain.Holder(reference) is { } id && !entered.Add(id))
            {
                continue;
            }

            if (next.Raw?.Resolve() is not PdfDictionary source || !visited.Add(source))
            {
                continue;
            }

            var folder = new PdfPortfolioFolder(Text(source.GetRaw(Name)) ?? string.Empty, Text(source.GetRaw(Desc))) { Folders = new List<PdfPortfolioFolder>() };

            if (!Weigh(0))
            {
                break;
            }

            ((List<PdfPortfolioFolder>)next.Parent.Folders).Add(folder);
            Identify(byId, source, folder);
            pending.Push((source.GetRaw(Next), next.Parent));
            pending.Push((source.GetRaw(Child), folder));
        }

        return root;

        // The first folder to take an identifier keeps it.
        void Identify(Dictionary<long, PdfPortfolioFolder?> byId, PdfDictionary source, PdfPortfolioFolder folder)
        {
            if (Scalar(source.GetRaw(Id)).AsInteger() is { } id)
            {
                _ = byId.TryAdd(id, folder);
            }
        }
    }

    private System.Collections.ObjectModel.ReadOnlyDictionary<string, PdfPortfolioValue> Values(PdfAttachment attachment, List<PdfPortfolioField> fields)
    {
        if (fields.Count == 0 || !Look(fields.Count))
        {
            return System.Collections.ObjectModel.ReadOnlyDictionary<string, PdfPortfolioValue>.Empty;
        }

        var values = new Dictionary<string, PdfPortfolioValue>(StringComparer.Ordinal);
        var given = attachment.FileSpecification.GetRaw(CI) is { } raw ? Memoized(raw, _items, value => value is PdfDictionary item ? Item(item, fields) : null) : null;

        foreach (var (key, value) in given ?? [])
        {
            if (!Weigh(value switch { PdfPortfolioText text => text.Text.Length, _ => 0 } + (value.Prefix?.Length ?? 0)))
            {
                break;
            }

            values[key] = value;
        }

        foreach (var field in fields)
        {
            if (_cut)
            {
                break;
            }

            if (OfFile(attachment, field.Type) is { } value && Weigh(value is PdfPortfolioText text ? text.Text.Length : 0))
            {
                values[field.Key] = value;
            }
        }

        return values.AsReadOnly();
    }

    /// <summary>Gives what an item dictionary holds for the fields that are the members' own.</summary>
    private KeyValuePair<string, PdfPortfolioValue>[] Item(PdfDictionary item, List<PdfPortfolioField> fields)
    {
        var values = new List<KeyValuePair<string, PdfPortfolioValue>>();

        foreach (var field in fields)
        {
            if (_cut)
            {
                break;
            }

            if (field.Type is PdfPortfolioFieldType.Text or PdfPortfolioFieldType.Number or PdfPortfolioFieldType.Date
                && item.GetRaw(PdfName.Get(field.Key)) is { } raw
                && Memoized(raw, _values, Value) is { } value)
            {
                // Read as a date for the field that is one: an object of its own may serve a field of text too.
                values.Add(new(field.Key, field.Type == PdfPortfolioFieldType.Date && value is PdfPortfolioText text && PdfAttachmentCollection.DateOf(text.Text) is { } date
                    ? new PdfPortfolioDate(date) { Prefix = value.Prefix }
                    : value));
            }
        }

        return [.. values];
    }

    /// <summary>Gives the value an item holds, itself or in a subitem dictionary with a prefix; null for one that is no text and no number.</summary>
    private PdfPortfolioValue? Value(PdfObject held)
    {
        var subitem = held as PdfDictionary;
        var data = subitem is null ? held : Scalar(subitem.GetRaw(D));
        PdfPortfolioValue? value = data switch
        {
            PdfString text => Counted(text) is { } read ? new PdfPortfolioText(read) : null,
            PdfName name => new PdfPortfolioText(name.Value),
            _ when data.AsNumber() is { } number => new PdfPortfolioNumber(number),
            _ => null,
        };

        return value is not null && Text(subitem?.GetRaw(P)) is { } prefix ? value with { Prefix = prefix } : value;
    }

    private static PdfPortfolioValue? OfFile(PdfAttachment attachment, PdfPortfolioFieldType type) => type switch
    {
        PdfPortfolioFieldType.FileName => new PdfPortfolioText(attachment.FileName),
        PdfPortfolioFieldType.Description when attachment.Description is { } description => new PdfPortfolioText(description),
        PdfPortfolioFieldType.ModificationDate when attachment.ModificationDate is { } date => new PdfPortfolioDate(date),
        PdfPortfolioFieldType.CreationDate when attachment.CreationDate is { } date => new PdfPortfolioDate(date),
        PdfPortfolioFieldType.Size when attachment.Size is { } size => new PdfPortfolioNumber(size),
        PdfPortfolioFieldType.CompressedSize when PdfAttachmentCollection.Content(attachment.FileSpecification) is { } stream => new PdfPortfolioNumber(stream.Data.Length),
        _ => null,
    };

    /// <summary>
    /// Orders the members: those of <paramref name="root"/>, then each folder's before those below it, the folders by name, and
    /// within a folder by <paramref name="sort"/>, then as the name tree lists them.
    /// </summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<PdfPortfolioMember> Ordered(
        List<PdfPortfolioMember> members,
        List<PdfPortfolioSort> sort,
        PdfPortfolioFolder? root,
        out IReadOnlyList<PdfPortfolioFolder> top)
    {
        // A stable sort, over every member: each folder's own are then in order as they are dealt out.
        var sorted = sort.Count == 0 ? members : [.. members.Order(Comparer<PdfPortfolioMember>.Create((left, right) => Compare(left, right, sort)))];
        var ordered = new List<PdfPortfolioMember>(members.Count);
        var dealt = new Dictionary<PdfPortfolioFolder, List<PdfPortfolioMember>>(ReferenceEqualityComparer.Instance);

        foreach (var member in sorted)
        {
            if (member.Folder is not { } folder)
            {
                ordered.Add(member);
                continue;
            }

            if (!dealt.TryGetValue(folder, out var own))
            {
                dealt.Add(folder, own = []);
            }

            own.Add(member);
        }

        top = [];
        var pending = new Stack<PdfPortfolioFolder>();

        if (root is not null)
        {
            Below(root);
            top = root.Folders;
        }

        while (pending.TryPop(out var folder))
        {
            if (dealt.TryGetValue(folder, out var own))
            {
                folder.Members = own.AsReadOnly();
                ordered.AddRange(own);
            }

            Below(folder);
        }

        return ordered.AsReadOnly();

        void Below(PdfPortfolioFolder holder)
        {
            List<PdfPortfolioFolder> below = [.. holder.Folders.OrderBy(static folder => folder.Name, NameComparer)];
            holder.Folders = below.AsReadOnly();

            for (var i = below.Count - 1; i >= 0; i--)
            {
                pending.Push(below[i]);
            }
        }
    }

    /// <summary>Compares texts by their characters, whatever their case, then by it: the same everywhere, whatever the culture.</summary>
    private static readonly Comparer<string> NameComparer = Comparer<string>.Create(static (left, right) =>
        string.Compare(left, right, StringComparison.OrdinalIgnoreCase) is var order and not 0 ? order : string.CompareOrdinal(left, right));

    private static int Compare(PdfPortfolioMember left, PdfPortfolioMember right, List<PdfPortfolioSort> sort)
    {
        foreach (var (field, ascending) in sort)
        {
            var (hasLeft, hasRight) = (left.Values.TryGetValue(field.Key, out var a), right.Values.TryGetValue(field.Key, out var b));

            if (!hasLeft || !hasRight)
            {
                // A member that gives nothing comes last, whichever way the others go.
                if (hasLeft != hasRight)
                {
                    return hasLeft ? -1 : 1;
                }

                continue;
            }

            var order = (a, b) switch
            {
                (PdfPortfolioNumber x, PdfPortfolioNumber y) => x.Number.CompareTo(y.Number),
                (PdfPortfolioDate x, PdfPortfolioDate y) => x.Date.CompareTo(y.Date),
                // Texts that differ by their case alone are left to the next field.
                (PdfPortfolioText x, PdfPortfolioText y) => string.Compare(x.Text, y.Text, StringComparison.OrdinalIgnoreCase),
                _ => Rank(a!).CompareTo(Rank(b!)),
            };

            if (order != 0)
            {
                return ascending ? order : -Math.Sign(order);
            }
        }

        return 0;

        // Values of two kinds under one field: the numbers, the dates, then the texts.
        static int Rank(PdfPortfolioValue value) => value switch
        {
            PdfPortfolioNumber => 0,
            PdfPortfolioDate => 1,
            PdfPortfolioText => 2,
        };
    }

    /// <summary>Weighs an entry whose texts are <paramref name="length"/> characters: false past the bound, where it is left out.</summary>
    private bool Weigh(long length)
    {
        _weight += EntryWeight + length;
        _cut |= _weight > _bound;
        return !_cut;
    }

    /// <summary>Counts <paramref name="count"/> look-ups of a field's value; false past the bound.</summary>
    private bool Look(long count)
    {
        _weight += LookupWeight * count;
        _cut |= _weight > _bound;
        return !_cut;
    }

    private string? Text(PdfObject? raw) => Scalar(raw) is PdfString text ? Counted(text) : null;

    /// <summary>Gives a string as text, weighed before it is decoded; null past the bound.</summary>
    private string? Counted(PdfString text)
    {
        _weight += text.Bytes.Length;
        _cut |= _weight > _bound;
        return _cut ? null : text.ToText();
    }

    /// <summary>Gives a value that holds no other: a string, a name, a number or a boolean; null for any other.</summary>
    private PdfObject? Scalar(PdfObject? raw) =>
        raw is null ? null : Memoized(raw, _scalars, static value => value is PdfString or PdfName or PdfInteger or PdfReal or PdfBoolean ? value : null);

    /// <summary>Reads what <paramref name="value"/> is, resolved: once for an object of its own, however many refer to it.</summary>
    private TRead? Memoized<TRead>(PdfObject value, Dictionary<PdfObjectId, TRead?> memo, Func<PdfObject, TRead?> read)
        where TRead : class
    {
        if (value is not PdfReference reference)
        {
            return read(value);
        }

        if (!_chain.TryRecall(reference, memo, out var key, out var result))
        {
            result = read(_chain.Value(reference, key));
            ReferenceChain.Remember(reference, memo, key, result);
        }

        return result;
    }
}
