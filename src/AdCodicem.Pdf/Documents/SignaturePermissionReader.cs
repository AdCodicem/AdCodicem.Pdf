using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads what a signature says may change after it (<see cref="PdfSignaturePermissions"/>): its <c>/Reference</c> entries,
/// and the <c>/Lock</c> of the field it was found at.
/// </summary>
/// <remarks>
/// <c>/Reference</c> and <c>/Fields</c> are arrays as long as the parser admitted them; each element is read once, an
/// indirect one resolved, nothing recursed into. One reader serves a whole listing: an indirect lock, an indirect
/// <c>/Fields</c> array and an indirect name are each decoded once whatever the number of signatures or elements that name
/// them, so that a file sharing one large lock among many fields, or one long string among many elements, costs what its
/// bytes do, not their product. The names a lock names are kept each once.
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

    /// <summary>The access permission a certification grants when its transform writes none (ISO 32000-2, Table 257).</summary>
    private const int DefaultDocMdp = 2;

    /// <summary>The most restrictive access permission, which a value that cannot be read is taken as.</summary>
    private const int MostRestrictive = 1;

    /// <summary>The locks read, by the identifier of their dictionary or, for a direct one, of their <c>/Fields</c> array.</summary>
    private readonly Dictionary<(PdfObjectId Id, bool Written), PdfFieldLock> _locks = [];

    /// <summary>The indirect names read, null for one that is no string.</summary>
    private readonly Dictionary<PdfObjectId, string?> _texts = [];

    /// <summary>Reads the permissions of <paramref name="signature"/>, whose dictionary is <paramref name="dictionary"/>.</summary>
    /// <param name="signature">What the walk found of the signature.</param>
    /// <param name="dictionary">The signature dictionary.</param>
    public PdfSignaturePermissions Read(FoundSignature signature, PdfDictionary dictionary)
    {
        PdfDictionary? docMdp = null;
        PdfDictionary? fieldMdp = null;
        PdfDictionary? usageRights = null;
        string? digest = null;

        if (dictionary.GetArray(Reference) is { } references)
        {
            for (var i = 0; i < references.Count; i++)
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
        }

        // A certification whose terms are not in the file — no DocMDP transform — grants the least.
        int? level = !signature.IsDocMdp ? null
            : docMdp is null ? MostRestrictive
            : ReadLevel(docMdp.GetDictionary(TransformParams)?.Get(Permission), DefaultDocMdp);
        var fieldLock = ReadLock(signature.FieldLock, written: true);
        var referenceLock = fieldMdp is null ? null : ReadLock(fieldMdp.GetRaw(TransformParams), written: false);
        var union = Union(fieldLock, referenceLock);

        // Usage rights are only those of the signature /Perms names for them; one whose transform writes no parameters
        // still grants them, an empty dictionary standing for what it does not say.
        var rights = signature.IsUsageRights || signature.IsLegacyUsageRights
            ? usageRights is null ? null : usageRights.GetDictionary(TransformParams) ?? EmptyParameters
            : null;

        return level is null && union is null && rights is null && digest is null
            ? PdfSignaturePermissions.None
            : new PdfSignaturePermissions(level, fieldLock, referenceLock, union, rights, digest);
    }

    /// <summary>The transform parameters of usage rights whose transform writes none.</summary>
    private static readonly PdfDictionary EmptyParameters = PdfDictionary.CreateReadOnly();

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
    /// once for an indirect one: see <see cref="Decode"/>. Null when <paramref name="value"/> is no dictionary.
    /// </summary>
    private PdfFieldLock? ReadLock(PdfObject? value, bool written)
    {
        if (value.AsDictionary() is not { } dictionary)
        {
            return null;
        }

        var key = value as PdfReference ?? dictionary.GetRaw(Fields) as PdfReference;

        if (key is null)
        {
            return Decode(dictionary, written);
        }

        if (!_locks.TryGetValue((key.Id, written), out var read))
        {
            read = Decode(dictionary, written);
            _locks.Add((key.Id, written), read);
        }

        return read;
    }

    /// <summary>
    /// Decodes a lock: its action, an unreadable one taken as <c>/All</c>; the text strings of its <c>/Fields</c>, each once,
    /// for an action that names fields — <c>/All</c> as well when <c>/Fields</c> is no array, the fields a lock names being
    /// unknown; the <c>/P</c> of a PDF 2.0 <c>/Lock</c>, which a <c>/FieldMDP</c> transform does not define.
    /// </summary>
    private PdfFieldLock Decode(PdfDictionary dictionary, bool written)
    {
        var name = dictionary.GetName(Action);
        var action = Include.Equals(name) ? PdfFieldLockAction.Include
            : Exclude.Equals(name) ? PdfFieldLockAction.Exclude
            : PdfFieldLockAction.All;
        var names = action == PdfFieldLockAction.All ? null : dictionary.GetArray(Fields);
        action = names is null ? PdfFieldLockAction.All : action;
        var fields = new List<string>();

        if (names is not null && !encrypted)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);

            for (var i = 0; i < names.Count; i++)
            {
                if (TextOf(names[i]) is { } text && seen.Add(text))
                {
                    fields.Add(text);
                }
            }
        }

        var permission = written ? ReadLevel(dictionary.Get(Permission), absent: null) : null;
        return new PdfFieldLock(action, fields.AsReadOnly(), permission);
    }

    /// <summary>The text of an element of <c>/Fields</c>, an indirect one decoded once.</summary>
    private string? TextOf(PdfObject element)
    {
        if (element is not PdfReference reference)
        {
            return element.AsText();
        }

        if (!_texts.TryGetValue(reference.Id, out var text))
        {
            text = reference.AsText();
            _texts.Add(reference.Id, text);
        }

        return text;
    }

    /// <summary>The union of what two locks lock, either of which may be absent.</summary>
    private static PdfFieldLock? Union(PdfFieldLock? first, PdfFieldLock? second)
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
