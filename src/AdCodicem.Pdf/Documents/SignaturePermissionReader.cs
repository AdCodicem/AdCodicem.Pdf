using System.Globalization;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads what a signature says may change after it (<see cref="PdfSignaturePermissions"/>): its <c>/Reference</c> entries,
/// and the <c>/Lock</c> of every field that reaches it.
/// </summary>
/// <remarks>
/// <c>/Reference</c> and <c>/Fields</c> are arrays as long as the parser admitted them; each element is read once, an
/// indirect one resolved, nothing recursed into. One reader serves a whole listing and reads what the file shares once: an
/// indirect <c>/Reference</c> array, an indirect lock, an indirect <c>/Fields</c> array and an indirect name each once,
/// whatever the number of signatures, locks or elements that name them; a name's text is kept once, every list that holds
/// it pointing at the same string, and an element told from those before it by that string's identity, never by hashing
/// its text again: every name of a listing comes from one table, so that the sets the unions build compare names by
/// identity. The union of two locks is computed once an ordered pair of locks, and keeps no copy of either lock it equals; what the
/// unions of a listing read in all is bounded by <see cref="PdfReaderLimits.MaxObjectLength"/> bytes, a name weighing the
/// reference a union keeps of it, reported under <c>limit.object</c> past it, every pair of locks with names united from then on taken as locking all. The reading
/// is linear in the file's bytes; the unions, in that bound.
/// </remarks>
/// <param name="encrypted">Whether the document is encrypted, its text strings ciphertext.</param>
/// <param name="guard">The guard the unions' bound is reached through.</param>
internal sealed class SignaturePermissionReader(bool encrypted, PdfLimitGuard guard)
{
    private static readonly PdfName Reference = PdfName.Get("Reference");
    private static readonly PdfName TransformMethod = PdfName.Get("TransformMethod");
    private static readonly PdfName TransformParams = PdfName.Get("TransformParams");
    private static readonly PdfName DocMdp = PdfName.Get("DocMDP");
    private static readonly PdfName FieldMdp = PdfName.Get("FieldMDP");
    private static readonly PdfName UsageRights = PdfName.Get("UR3");
    private static readonly PdfName LegacyUsageRights = PdfName.Get("UR");
    private static readonly PdfName DigestMethod = PdfName.Get("DigestMethod");
    private static readonly PdfName Permission = PdfName.Get("P");
    private static readonly PdfName Action = PdfName.Get("Action");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName Include = PdfName.Get("Include");
    private static readonly PdfName Exclude = PdfName.Get("Exclude");

    /// <summary>The transform parameters of usage rights whose transform writes none that can be read.</summary>
    private static readonly PdfDictionary EmptyParameters = PdfDictionary.CreateReadOnly();

    /// <summary>The access permission a certification grants when its transform writes none (ISO 32000-2, Table 257).</summary>
    private const int DefaultDocMdp = 2;

    /// <summary>What a name a union reads or keeps weighs against the unions' bound, in bytes: a reference to its text.</summary>
    private const int NameWeight = 8;

    /// <summary>The most restrictive access permission, which a value that cannot be read is taken as.</summary>
    private const int MostRestrictive = 1;

    /// <summary>Whether an indirect <c>/Lock</c> reads as null.</summary>
    private readonly Dictionary<PdfObjectId, bool> _nullLocks = [];

    /// <summary>What the indirect <c>/Reference</c> entries give: their transform and digest method, never their dictionary.</summary>
    private readonly Dictionary<PdfObjectId, (EntryKind Kind, string? Digest)> _entries = [];

    /// <summary>The <c>/FieldMDP</c> locks of indirect <c>/Reference</c> entries.</summary>
    private readonly Dictionary<PdfObjectId, PdfFieldLock> _transforms = [];

    /// <summary>
    /// The unions computed, by the pair of locks — told apart by identity, a lock overriding neither equality nor hash —,
    /// and whether the two disagree.
    /// </summary>
    private readonly Dictionary<(PdfFieldLock, PdfFieldLock), (PdfFieldLock Union, bool Disagrees)> _unions = [];

    /// <summary>The bytes the unions may still weigh, null until the first, -1 once the bound is reached.</summary>
    private long? _unionBudget;

    /// <summary>The indirect <c>/Reference</c> arrays read.</summary>
    private readonly Dictionary<PdfObjectId, References> _references = [];

    /// <summary>The indirect locks read, a <c>/Lock</c> (written) apart from a <c>/FieldMDP</c> transform's parameters.</summary>
    private readonly Dictionary<(PdfObjectId Id, bool Written), PdfFieldLock> _locks = [];

    /// <summary>The indirect <c>/Fields</c> arrays read: their names, or null for one an unreadable element leaves unknown.</summary>
    private readonly Dictionary<PdfObjectId, Names> _fields = [];

    /// <summary>The indirect names read, null for one that is no string.</summary>
    private readonly Dictionary<PdfObjectId, string?> _texts = [];

    /// <summary>Every name's text, kept once.</summary>
    private readonly Dictionary<string, string> _canonical = new(StringComparer.Ordinal);

    /// <summary>Reads the permissions of <paramref name="signature"/>, whose dictionary is <paramref name="dictionary"/>.</summary>
    /// <param name="signature">What the walk found of the signature.</param>
    /// <param name="dictionary">The signature dictionary.</param>
    /// <param name="position">Where the signature is, for a report of the unions' bound.</param>
    public PdfSignaturePermissions Read(FoundSignature signature, PdfDictionary dictionary, long position)
    {
        var written = dictionary.GetRaw(Reference);
        var references = ReadReferences(written, signature, position);

        // What the cache keeps of an entry is where it is, never its dictionary: the few signatures /Perms names — three at
        // most — read theirs again from the array, a second read of one array and one entry each.
        var docMdpEntry = !signature.IsDocMdp || references.DocMdpAt < 0 ? null : written.AsArray()?[references.DocMdpAt].AsDictionary();
        // Usage rights are read from a transform of their own kind first — /UR3 for /Perms /UR3, /UR for the legacy /Perms
        // /UR —, from the other kind else: ISO 32000-2 names the transform /UR for the signature /Perms /UR3 names.
        var usageAt = signature.IsUsageRights ? (references.UsageRightsAt >= 0 ? references.UsageRightsAt : references.LegacyUsageRightsAt)
            : signature.IsLegacyUsageRights ? (references.LegacyUsageRightsAt >= 0 ? references.LegacyUsageRightsAt : references.UsageRightsAt)
            : -1;
        var usageEntry = usageAt < 0 ? null : written.AsArray()?[usageAt].AsDictionary();

        // A certification whose terms are not in the file — no DocMDP transform, or parameters that are no dictionary —
        // grants the least.
        int? level = !signature.IsDocMdp ? null
            : docMdpEntry is not { } docMdp ? MostRestrictive
            : docMdp.Get(TransformParams) switch
            {
                null or PdfNull => DefaultDocMdp,
                PdfDictionary parameters => ReadLevel(parameters.Get(Permission), DefaultDocMdp),
                _ => MostRestrictive,
            };
        // A /Lock that is absent or null declares none; one that is no dictionary, a lock that cannot be read.
        var fieldLock = signature.FieldLock is null || DeclaresNone(signature.FieldLock) ? null : ReadLock(signature.FieldLock, written: true);
        var referenceLock = references.FieldMdp;

        // Usage rights are only those of the signature /Perms names for them; one whose transform writes no parameters
        // that can be read still grants them, an empty dictionary standing for what it does not say.
        var rights = usageEntry is { } usage
            ? usage.GetDictionary(TransformParams) ?? EmptyParameters
            : null;

        // A certification's terms that cannot be read as written — no transform, parameters that are no dictionary, a /P
        // outside 1 to 3 —, and a DocMDP transform on a signature /Perms does not name, are what signature.permissions-malformed
        // reports.
        var docMdpMalformed = signature.IsDocMdp && (docMdpEntry is not { } terms || terms.Get(TransformParams) switch
        {
            null or PdfNull => false,
            PdfDictionary parameters => parameters.Get(Permission) is not (null or PdfNull or PdfInteger { Value: >= 1 and <= 3 }),
            _ => true,
        });
        var declaresDocMdp = references.DocMdpAt >= 0;

        if (level is null && fieldLock is null && referenceLock is null && rights is null && references.Digest is null && !declaresDocMdp)
        {
            return PdfSignaturePermissions.None;
        }

        var (union, disagrees) = fieldLock is null || referenceLock is null
            ? (fieldLock ?? referenceLock, false)
            : UnionOf(fieldLock, referenceLock, signature, position);
        return new PdfSignaturePermissions(level, fieldLock, referenceLock, union, disagrees, rights, references.Digest)
        {
            DocMdpMalformed = docMdpMalformed,
            DeclaresDocMdp = declaresDocMdp,
        };
    }

    /// <summary>
    /// Adds to <paramref name="current"/>, the permissions of a signature the walk handed at one field, the <c>/Lock</c> of
    /// another field that reaches it (<paramref name="written"/>): <see cref="PdfSignaturePermissions.Lock"/> becomes the
    /// union of both, and what is in force follows.
    /// </summary>
    /// <param name="current">The permissions read so far.</param>
    /// <param name="written">The other field's <c>/Lock</c>, as written.</param>
    /// <param name="signature">What the walk found of the signature, for a report of the unions' bound.</param>
    /// <param name="position">Where the signature is, for the same report.</param>
    public PdfSignaturePermissions AddLock(PdfSignaturePermissions current, PdfObject written, FoundSignature signature, long position)
    {
        if (DeclaresNone(written))
        {
            return current;
        }

        var added = ReadLock(written, written: true);
        var fieldLock = current.Lock is null ? added : UnionOf(current.Lock, added, signature, position).Union;

        if (ReferenceEquals(fieldLock, current.Lock))
        {
            return current;
        }

        var (union, disagrees) = current.ReferenceLock is null
            ? (fieldLock, false)
            : UnionOf(fieldLock, current.ReferenceLock, signature, position);
        return new PdfSignaturePermissions(
            current.DocMdp, fieldLock, current.ReferenceLock, union, disagrees, current.UsageRights, current.LegacyDigestMethod)
        {
            DocMdpMalformed = current.DocMdpMalformed,
            DeclaresDocMdp = current.DeclaresDocMdp,
        };
    }

    /// <summary>Whether a <c>/Lock</c> reads as null, which declares none; an indirect one resolved once a listing.</summary>
    private bool DeclaresNone(PdfObject value)
    {
        if (value is not PdfReference shared)
        {
            return value is PdfNull;
        }

        if (_locks.ContainsKey((shared.Id, true)))
        {
            return false;
        }

        if (!_nullLocks.TryGetValue(shared.Id, out var none))
        {
            none = shared.Resolve() is PdfNull;
            _nullLocks.Add(shared.Id, none);
        }

        return none;
    }

    /// <summary>
    /// The union of two declared locks and whether they disagree, once a pair; past the unions' bound, a lock of all fields
    /// that disagrees, what the two lock unknown.
    /// </summary>
    private (PdfFieldLock Union, bool Disagrees) UnionOf(PdfFieldLock first, PdfFieldLock second, FoundSignature signature, long position)
    {
        if (_unions.TryGetValue((first, second), out var known))
        {
            return known;
        }

        // A name a union reads may be one it keeps, a reference each: the bound weighs those references. Two locks of one
        // action over one list of names — locks written apart that share their /Fields — unite to either, reading nothing.
        var same = first.Action == second.Action && ReferenceEquals(first.Fields, second.Fields);
        var cost = same ? 0 : ((long)first.Fields.Count + second.Fields.Count) * NameWeight;
        var budget = _unionBudget ?? guard.Bound(PdfLimit.Object);

        if (cost > 0 && cost > budget)
        {
            if (budget >= 0)
            {
                guard.Reach(
                    PdfLimit.Object,
                    null,
                    string.Create(CultureInfo.InvariantCulture, $"The field locks the listing unites, reaching {signature.Describe()}, name more fields in all, at {NameWeight} bytes a name, than the {guard.Bound(PdfLimit.Object)} bytes one object may take: every pair of locks united from here on is taken as locking every field."),
                    position);
            }

            _unionBudget = -1;
            return (new PdfFieldLock(PdfFieldLockAction.All, [], Stricter(first.Permission, second.Permission)), true);
        }

        _unionBudget = budget - cost;
        known = same
            ? (Kept(first, second, first.Action, first.Fields, Stricter(first.Permission, second.Permission)), false)
            : (Union(first, second)!, !PdfSignaturePermissions.SameFields(first, second));
        _unions.Add((first, second), known);
        return known;
    }

    /// <summary>
    /// The first <c>/Reference</c> entry of each transform but <c>/FieldMDP</c>, whose entries are read as the union of the
    /// locks they declare, and the first digest method; an indirect array read once.
    /// </summary>
    private References ReadReferences(PdfObject? value, FoundSignature signature, long position)
    {
        if (value is not PdfReference shared)
        {
            return Scan(value.AsArray(), signature, position);
        }

        if (!_references.TryGetValue(shared.Id, out var read))
        {
            read = Scan(value.AsArray(), signature, position);
            _references.Add(shared.Id, read);
        }

        return read;
    }

    private References Scan(PdfArray? references, FoundSignature signature, long position)
    {
        var docMdpAt = -1;
        var usageRightsAt = -1;
        var legacyUsageRightsAt = -1;
        PdfFieldLock? fieldMdp = null;
        string? digest = null;

        for (var i = 0; references is not null && i < references.Count; i++)
        {
            var (kind, method) = EntryOf(references[i]);
            docMdpAt = docMdpAt < 0 && kind == EntryKind.DocMdp ? i : docMdpAt;
            usageRightsAt = usageRightsAt < 0 && kind == EntryKind.UsageRights ? i : usageRightsAt;
            legacyUsageRightsAt = legacyUsageRightsAt < 0 && kind == EntryKind.LegacyUsageRights ? i : legacyUsageRightsAt;

            // ISO 32000-2 bounds a signature to one DocMDP transform, not to one FieldMDP: every one it writes locks.
            if (kind == EntryKind.FieldMdp)
            {
                var declared = TransformLock(references[i]);
                fieldMdp = fieldMdp is null ? declared : UnionOf(fieldMdp, declared, signature, position).Union;
            }

            digest ??= method;
        }

        return new References(docMdpAt, fieldMdp, usageRightsAt, legacyUsageRightsAt, digest);
    }

    /// <summary>
    /// What a <c>/Reference</c> entry gives — its transform and its digest method —, an indirect entry read once a listing: an array naming many entries in turn is then read in time
    /// linear in its length, whatever the reader's cache has let go.
    /// </summary>
    private (EntryKind Kind, string? Digest) EntryOf(PdfObject element)
    {
        if (element is PdfReference shared && _entries.TryGetValue(shared.Id, out var known))
        {
            return known;
        }

        var read = element.AsDictionary() is not { } reference ? (EntryKind.None, (string?)null) : Classify(reference);

        if (element is PdfReference id)
        {
            _entries.Add(id.Id, read);
        }

        return read;
    }

    private static (EntryKind Kind, string? Digest) Classify(PdfDictionary reference)
    {
        var method = reference.GetName(TransformMethod);
        var kind = DocMdp.Equals(method) ? EntryKind.DocMdp
            : FieldMdp.Equals(method) ? EntryKind.FieldMdp
            : UsageRights.Equals(method) ? EntryKind.UsageRights
            : LegacyUsageRights.Equals(method) ? EntryKind.LegacyUsageRights
            : EntryKind.Other;
        return (kind, reference.GetName(DigestMethod)?.Value);
    }

    /// <summary>The lock a <c>/FieldMDP</c> entry declares, an indirect entry read once, whatever its parameters are written as.</summary>
    private PdfFieldLock TransformLock(PdfObject written)
    {
        if (written is not PdfReference shared)
        {
            return ReadLock(written.AsDictionary()!.GetRaw(TransformParams), written: false);
        }

        if (!_transforms.TryGetValue(shared.Id, out var read))
        {
            read = ReadLock(written.AsDictionary()!.GetRaw(TransformParams), written: false);
            _transforms.Add(shared.Id, read);
        }

        return read;
    }

    /// <summary>
    /// An access permission as written: 1 to 3; <paramref name="absent"/> when absent or null, a null object being an absent
    /// entry (ISO 32000-2, 7.3.9); 1 when anything else.
    /// </summary>
    private static int? ReadLevel(PdfObject? value, int? absent) => value switch
    {
        null or PdfNull => absent,
        PdfInteger { Value: >= 1 and <= 3 } integer => (int)integer.Value,
        _ => MostRestrictive,
    };

    /// <summary>
    /// Reads a lock — a <c>/Lock</c> dictionary (<paramref name="written"/>) or a <c>/FieldMDP</c> transform's parameters —,
    /// an indirect one once: see <see cref="Decode"/>.
    /// </summary>
    private PdfFieldLock ReadLock(PdfObject? value, bool written)
    {
        if (value is not PdfReference shared)
        {
            return Decode(value.AsDictionary(), written);
        }

        if (!_locks.TryGetValue((shared.Id, written), out var read))
        {
            read = Decode(value.AsDictionary(), written);
            _locks.Add((shared.Id, written), read);
        }

        return read;
    }

    /// <summary>
    /// Decodes a lock: its action, and the text strings of its <c>/Fields</c>, each once, for an action that names fields;
    /// <c>/All</c>, the most restrictive, for what cannot be read — no dictionary (a <c>/FieldMDP</c> transform without
    /// parameters), an action that is none of the three, a <c>/Fields</c> that is no array, an <c>/Include</c> one of whose
    /// names is no string. The <c>/P</c> of a PDF 2.0 <c>/Lock</c>; a <c>/FieldMDP</c> transform defines none.
    /// </summary>
    private PdfFieldLock Decode(PdfDictionary? dictionary, bool written)
    {
        var name = dictionary?.GetName(Action);
        var action = Include.Equals(name) ? PdfFieldLockAction.Include
            : Exclude.Equals(name) ? PdfFieldLockAction.Exclude
            : PdfFieldLockAction.All;
        var permission = written ? ReadLevel(dictionary?.Get(Permission), absent: null) : null;
        var names = action == PdfFieldLockAction.All ? default : NamesOf(dictionary!.GetRaw(Fields));

        // Under /Exclude a name left out of the list locks one field more than the file says, which errs strict.
        return names.List is null || (action == PdfFieldLockAction.Include && names.Unreadable)
            ? new PdfFieldLock(PdfFieldLockAction.All, [], permission)
            : new PdfFieldLock(action, names.List, permission);
    }

    /// <summary>The names of a <c>/Fields</c> array, an indirect one read once; no list when it is no array.</summary>
    private Names NamesOf(PdfObject? value)
    {
        if (value is not PdfReference shared)
        {
            return Collect(value.AsArray());
        }

        if (!_fields.TryGetValue(shared.Id, out var read))
        {
            read = Collect(value.AsArray());
            _fields.Add(shared.Id, read);
        }

        return read;
    }

    private Names Collect(PdfArray? names)
    {
        if (names is null)
        {
            return default;
        }

        if (encrypted)
        {
            // The names are ciphertext: an /Include of names unknown locks all, as one that cannot be read does.
            return new Names([], Unreadable: true);
        }

        var fields = new List<string>();
        var seen = new HashSet<string>(ReferenceEqualityComparer.Instance);
        var unreadable = false;

        for (var i = 0; i < names.Count; i++)
        {
            if (TextOf(names[i]) is not { } text)
            {
                unreadable = true;
            }
            else if (seen.Add(text))
            {
                fields.Add(text);
            }
        }

        return new Names(fields.AsReadOnly(), unreadable);
    }

    /// <summary>The text of an element of <c>/Fields</c>, kept once whatever the elements that write it, an indirect one decoded once.</summary>
    private string? TextOf(PdfObject element)
    {
        if (element is not PdfReference reference)
        {
            return Canonical(element.AsText());
        }

        if (!_texts.TryGetValue(reference.Id, out var text))
        {
            text = Canonical(reference.AsText());
            _texts.Add(reference.Id, text);
        }

        return text;
    }

    private string? Canonical(string? text)
    {
        if (text is null)
        {
            return null;
        }

        if (!_canonical.TryGetValue(text, out var kept))
        {
            kept = text;
            _canonical.Add(text, kept);
        }

        return kept;
    }

    /// <summary>The transform of a <c>/Reference</c> entry, as the permissions read it.</summary>
    private enum EntryKind
    {
        /// <summary>No dictionary.</summary>
        None,

        /// <summary>A transform the permissions do not read.</summary>
        Other,

        /// <summary><c>/DocMDP</c>.</summary>
        DocMdp,

        /// <summary><c>/FieldMDP</c>.</summary>
        FieldMdp,

        /// <summary><c>/UR3</c>.</summary>
        UsageRights,

        /// <summary><c>/UR</c>, the legacy usage rights.</summary>
        LegacyUsageRights,
    }

    /// <summary>
    /// What a signature's permissions read of its <c>/Reference</c>: where its DocMDP and usage-rights entries are, -1 for
    /// none, the union of the locks its FieldMDP entries declare, its first digest method.
    /// </summary>
    private readonly record struct References(int DocMdpAt, PdfFieldLock? FieldMdp, int UsageRightsAt, int LegacyUsageRightsAt, string? Digest);

    /// <summary>The names of a <c>/Fields</c> array, and whether one of its elements is no string.</summary>
    private readonly record struct Names(System.Collections.ObjectModel.ReadOnlyCollection<string>? List, bool Unreadable);

    /// <summary>The stricter of two access permissions either of which may be absent.</summary>
    private static int? Stricter(int? first, int? second) => first is null || second is null ? first ?? second : Math.Min(first.Value, second.Value);

    /// <summary>The union of what two locks lock, either of which may be absent.</summary>
    internal static PdfFieldLock? Union(PdfFieldLock? first, PdfFieldLock? second)
    {
        if (first is null || second is null)
        {
            return first ?? second;
        }

        var permission = Stricter(first.Permission, second.Permission);

        if (first.Action == PdfFieldLockAction.All || second.Action == PdfFieldLockAction.All)
        {
            return Kept(first, second, PdfFieldLockAction.All, first.Action == PdfFieldLockAction.All ? first.Fields : second.Fields, permission);
        }

        if (first.Action == PdfFieldLockAction.Include && second.Action == PdfFieldLockAction.Include)
        {
            return Kept(first, second, PdfFieldLockAction.Include, Merge(first.Fields, second.Fields, keep: true), permission);
        }

        if (first.Action == PdfFieldLockAction.Exclude && second.Action == PdfFieldLockAction.Exclude)
        {
            // Unlocked are the fields both leave out.
            return Kept(first, second, PdfFieldLockAction.Exclude, Common(first.Fields, second.Fields), permission);
        }

        // One includes, one excludes: unlocked are the fields the exclusion leaves out and the inclusion does not lock.
        var (included, excluded) = first.Action == PdfFieldLockAction.Include ? (first, second) : (second, first);
        return Kept(first, second, PdfFieldLockAction.Exclude, Merge(excluded.Fields, included.Fields, keep: false), permission);
    }

    /// <summary>
    /// The union <paramref name="action"/>, <paramref name="fields"/> and <paramref name="permission"/> make: either lock
    /// itself when it is that union, so that uniting a lock with one it already holds gives it back — a pair the listing
    /// then knows — and nothing new is weighed again.
    /// </summary>
    private static PdfFieldLock Kept(PdfFieldLock first, PdfFieldLock second, PdfFieldLockAction action, IReadOnlyList<string> fields, int? permission) =>
        first.Action == action && ReferenceEquals(first.Fields, fields) && first.Permission == permission ? first
        : second.Action == action && ReferenceEquals(second.Fields, fields) && second.Permission == permission ? second
        : new PdfFieldLock(action, fields, permission);

    /// <summary>
    /// The names of <paramref name="first"/>, in order, followed by those of <paramref name="second"/> it lacks when
    /// <paramref name="keep"/> is true; the names of <paramref name="first"/> that <paramref name="second"/> lacks otherwise.
    /// A result that holds the names of either list is that list, in its own order.
    /// </summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<string> Merge(IReadOnlyList<string> first, IReadOnlyList<string> second, bool keep)
    {
        var other = new HashSet<string>(second, ReferenceEqualityComparer.Instance);
        var names = new List<string>();

        foreach (var name in first)
        {
            if (keep || !other.Contains(name))
            {
                names.Add(name);
            }
        }

        if (keep)
        {
            var mine = new HashSet<string>(first, ReferenceEqualityComparer.Instance);

            foreach (var name in second)
            {
                if (!mine.Contains(name))
                {
                    names.Add(name);
                }
            }
        }

        return names.Count == first.Count ? AsCollection(first)
            : keep && names.Count == second.Count ? AsCollection(second)
            : Trimmed(names);
    }

    /// <summary>A lock's names as the collection they already are, so that a union equal to one lock keeps no copy.</summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<string> AsCollection(IReadOnlyList<string> names) =>
        names as System.Collections.ObjectModel.ReadOnlyCollection<string> ?? new List<string>(names).AsReadOnly();

    /// <summary>A union's names, kept without the room the list grew into.</summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<string> Trimmed(List<string> names)
    {
        names.TrimExcess();
        return names.AsReadOnly();
    }

    /// <summary>The names <paramref name="first"/> and <paramref name="second"/> share, in the order of the first.</summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<string> Common(IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        var other = new HashSet<string>(second, ReferenceEqualityComparer.Instance);
        var names = new List<string>();

        foreach (var name in first)
        {
            if (other.Contains(name))
            {
                names.Add(name);
            }
        }

        return names.Count == first.Count ? AsCollection(first)
            : names.Count == second.Count ? AsCollection(second)
            : Trimmed(names);
    }
}
