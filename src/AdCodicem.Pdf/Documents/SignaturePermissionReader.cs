using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads what a signature says may change after it (<see cref="PdfSignaturePermissions"/>): its <c>/Reference</c> entries,
/// and the <c>/Lock</c> of the field it was found at.
/// </summary>
/// <remarks>
/// <c>/Reference</c> and <c>/Fields</c> are arrays as long as the parser admitted them; each element is read once, an
/// indirect one resolved, nothing recursed into. One reader serves a whole listing and reads what the file shares once: an
/// indirect <c>/Reference</c> array, an indirect lock, an indirect <c>/Fields</c> array and an indirect name each once,
/// whatever the number of signatures, locks or elements that name them; a name's text is kept once, every list that holds
/// it pointing at the same string, and an element told from those before it by that string's identity, never by hashing
/// its text again. What the listing does is then linear in the file's bytes, the union of two locks left to the first
/// caller who asks for it (<see cref="PdfSignaturePermissions.FieldLock"/>).
/// </remarks>
internal sealed class SignaturePermissionReader(bool encrypted)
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

    /// <summary>The most restrictive access permission, which a value that cannot be read is taken as.</summary>
    private const int MostRestrictive = 1;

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
    public PdfSignaturePermissions Read(FoundSignature signature, PdfDictionary dictionary)
    {
        var references = ReadReferences(dictionary.GetRaw(Reference));

        // A certification whose terms are not in the file — no DocMDP transform, or parameters that are no dictionary —
        // grants the least.
        int? level = !signature.IsDocMdp ? null
            : references.DocMdp is not { } docMdp ? MostRestrictive
            : docMdp.Get(TransformParams) switch
            {
                null or PdfNull => DefaultDocMdp,
                PdfDictionary parameters => ReadLevel(parameters.Get(Permission), DefaultDocMdp),
                _ => MostRestrictive,
            };
        var fieldLock = signature.FieldLock.AsDictionary() is null ? null : ReadLock(signature.FieldLock, written: true);
        var referenceLock = references.FieldMdp;

        // Usage rights are only those of the signature /Perms names for them; one whose transform writes no parameters
        // that can be read still grants them, an empty dictionary standing for what it does not say.
        var rights = (signature.IsUsageRights || signature.IsLegacyUsageRights) && references.UsageRights is { } usage
            ? usage.GetDictionary(TransformParams) ?? EmptyParameters
            : null;

        return level is null && fieldLock is null && referenceLock is null && rights is null && references.Digest is null
            ? PdfSignaturePermissions.None
            : new PdfSignaturePermissions(level, fieldLock, referenceLock, rights, references.Digest);
    }

    /// <summary>
    /// The first <c>/Reference</c> entry of each transform — the <c>/FieldMDP</c> one as the lock it declares — and the first
    /// digest method, an indirect array read once.
    /// </summary>
    private References ReadReferences(PdfObject? value)
    {
        if (value is not PdfReference shared)
        {
            return Scan(value.AsArray());
        }

        if (!_references.TryGetValue(shared.Id, out var read))
        {
            read = Scan(value.AsArray());
            _references.Add(shared.Id, read);
        }

        return read;
    }

    private References Scan(PdfArray? references)
    {
        PdfDictionary? docMdp = null;
        PdfDictionary? fieldMdp = null;
        PdfDictionary? usageRights = null;
        string? digest = null;

        for (var i = 0; references is not null && i < references.Count; i++)
        {
            if (references[i].AsDictionary() is not { } reference)
            {
                continue;
            }

            var method = reference.GetName(TransformMethod);
            docMdp ??= DocMdp.Equals(method) ? reference : null;
            fieldMdp ??= FieldMdp.Equals(method) ? reference : null;
            usageRights ??= UsageRights.Equals(method) || LegacyUsageRights.Equals(method) ? reference : null;
            digest ??= reference.GetName(DigestMethod)?.Value;
        }

        var referenceLock = fieldMdp is null ? null : ReadLock(fieldMdp.GetRaw(TransformParams), written: false);
        return new References(docMdp, referenceLock, usageRights, digest);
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
            return new Names([], Unreadable: false);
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

    /// <summary>The <c>/Reference</c> entries a signature's permissions are read from.</summary>
    private readonly record struct References(PdfDictionary? DocMdp, PdfFieldLock? FieldMdp, PdfDictionary? UsageRights, string? Digest);

    /// <summary>The names of a <c>/Fields</c> array, and whether one of its elements is no string.</summary>
    private readonly record struct Names(System.Collections.ObjectModel.ReadOnlyCollection<string>? List, bool Unreadable);

    /// <summary>The union of what two locks lock, either of which may be absent.</summary>
    internal static PdfFieldLock? Union(PdfFieldLock? first, PdfFieldLock? second)
    {
        if (first is null || second is null)
        {
            return first ?? second;
        }

        var permission = (first.Permission, second.Permission) switch
        {
            (null, var other) => other,
            (var one, null) => one,
            (var one, var other) => Math.Min(one!.Value, other!.Value),
        };

        if (first.Action == PdfFieldLockAction.All || second.Action == PdfFieldLockAction.All)
        {
            return new PdfFieldLock(PdfFieldLockAction.All, [], permission);
        }

        if (first.Action == PdfFieldLockAction.Include && second.Action == PdfFieldLockAction.Include)
        {
            return new PdfFieldLock(PdfFieldLockAction.Include, Merge(first.Fields, second.Fields, keep: true), permission);
        }

        if (first.Action == PdfFieldLockAction.Exclude && second.Action == PdfFieldLockAction.Exclude)
        {
            // Unlocked are the fields both leave out.
            return new PdfFieldLock(PdfFieldLockAction.Exclude, Common(first.Fields, second.Fields), permission);
        }

        // One includes, one excludes: unlocked are the fields the exclusion leaves out and the inclusion does not lock.
        var (included, excluded) = first.Action == PdfFieldLockAction.Include ? (first, second) : (second, first);
        return new PdfFieldLock(PdfFieldLockAction.Exclude, Merge(excluded.Fields, included.Fields, keep: false), permission);
    }

    /// <summary>
    /// The names of <paramref name="first"/>, in order, followed by those of <paramref name="second"/> it lacks when
    /// <paramref name="keep"/> is true; the names of <paramref name="first"/> that <paramref name="second"/> lacks otherwise.
    /// </summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<string> Merge(IReadOnlyList<string> first, IReadOnlyList<string> second, bool keep)
    {
        var other = new HashSet<string>(second, StringComparer.Ordinal);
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
            var mine = new HashSet<string>(first, StringComparer.Ordinal);

            foreach (var name in second)
            {
                if (!mine.Contains(name))
                {
                    names.Add(name);
                }
            }
        }

        return names.AsReadOnly();
    }

    /// <summary>The names <paramref name="first"/> and <paramref name="second"/> share, in the order of the first.</summary>
    private static System.Collections.ObjectModel.ReadOnlyCollection<string> Common(IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        var other = new HashSet<string>(second, StringComparer.Ordinal);
        var names = new List<string>();

        foreach (var name in first)
        {
            if (other.Contains(name))
            {
                names.Add(name);
            }
        }

        return names.AsReadOnly();
    }
}
