using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads what a signature says may change after it (<see cref="PdfSignaturePermissions"/>): its <c>/Reference</c> entries,
/// and the <c>/Lock</c> of the field it was found at.
/// </summary>
/// <remarks>
/// <c>/Reference</c> and <c>/Fields</c> are arrays as long as the parser admitted them; each element is read once, an
/// indirect one resolved, nothing recursed into. The names of the fields a lock names are kept each once.
/// </remarks>
internal static class SignaturePermissionReader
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

    /// <summary>Reads the permissions of <paramref name="signature"/>, whose dictionary is <paramref name="dictionary"/>.</summary>
    /// <param name="signature">What the walk found of the signature.</param>
    /// <param name="dictionary">The signature dictionary.</param>
    /// <param name="encrypted">Whether the document is encrypted, its text strings ciphertext.</param>
    public static PdfSignaturePermissions Read(FoundSignature signature, PdfDictionary dictionary, bool encrypted)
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
                usageRights ??= UsageRights.Equals(method) || LegacyUsageRights.Equals(method) ? reference.GetDictionary(TransformParams) : null;
                digest ??= reference.GetName(DigestMethod)?.Value;
            }
        }

        int? level = signature.IsDocMdp ? ReadLevel(docMdp?.GetDictionary(TransformParams)?.Get(Permission), DefaultDocMdp) : null;
        var fieldLock = signature.FieldLock.AsDictionary() is { } written ? ReadLock(written, encrypted) : null;
        var referenceLock = fieldMdp?.GetDictionary(TransformParams) is { } parameters ? ReadLock(parameters, encrypted) : null;
        var union = Union(fieldLock, referenceLock);

        return level is null && union is null && usageRights is null && digest is null
            ? PdfSignaturePermissions.None
            : new PdfSignaturePermissions(level, fieldLock, referenceLock, union, usageRights, digest);
    }

    /// <summary>An access permission as written: 1 to 3, <paramref name="absent"/> when absent, 1 when anything else.</summary>
    private static int? ReadLevel(PdfObject? value, int? absent) => value switch
    {
        null => absent,
        PdfInteger { Value: >= 1 and <= 3 } integer => (int)integer.Value,
        _ => MostRestrictive,
    };

    /// <summary>
    /// Reads a lock — a <c>/Lock</c> dictionary or a <c>/FieldMDP</c> transform's parameters: its action, an unreadable one
    /// taken as <c>/All</c>; the text strings of its <c>/Fields</c>, each once, for an action that names fields; its
    /// <c>/P</c>, which a PDF 2.0 <c>/Lock</c> writes.
    /// </summary>
    private static PdfFieldLock ReadLock(PdfDictionary written, bool encrypted)
    {
        var name = written.GetName(Action);
        var action = Include.Equals(name) ? PdfFieldLockAction.Include
            : Exclude.Equals(name) ? PdfFieldLockAction.Exclude
            : PdfFieldLockAction.All;
        var fields = new List<string>();

        if (action != PdfFieldLockAction.All && !encrypted && written.GetArray(Fields) is { } names)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);

            for (var i = 0; i < names.Count; i++)
            {
                if (names[i].AsText() is { } text && seen.Add(text))
                {
                    fields.Add(text);
                }
            }
        }

        return new PdfFieldLock(action, fields.AsReadOnly(), ReadLevel(written.Get(Permission), absent: null));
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
