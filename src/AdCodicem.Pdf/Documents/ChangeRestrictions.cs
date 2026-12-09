using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The permissions in force for the changes after a signature, as the revision it closes declares them: the DocMDP level of
/// its certification and the field locks of its signatures, read by <see cref="PdfDocument.GetSignatures"/> on the signed
/// revision's view (<see cref="PdfSignatureInfo.Permissions"/>), and what each allows (<see cref="ChangeClassifier"/>).
/// </summary>
/// <remarks>
/// They are read from the signed revision, never from the newest: an update that names another certification in
/// <c>/Perms</c>, or rewrites a signature's dictionary or a field's lock, changes what the newest revision declares, not what
/// was signed. A lock forbids changing the fields it names from the signature that sets it on; a later signature's lock does
/// not reach back to the changes made before it, which are classified against the signatures before them.
/// </remarks>
internal sealed class ChangeRestrictions
{
    private readonly List<LockEntry> _locks = [];

    /// <summary>Gets the DocMDP permission in force, 1 to 3; null where the signed revision names no certification.</summary>
    public int? DocMdp { get; private set; }

    /// <summary>
    /// Gathers the permissions <paramref name="signed"/>, the signatures of the signed revision's view, declare: the level
    /// of its certification, and the lock each signature has in force — the union of its field's <c>/Lock</c> and its
    /// FieldMDP reference.
    /// </summary>
    /// <remarks>
    /// A signature in force is one that was made: a placeholder, whose signing never happened, declares permissions nobody
    /// signed, and neither its level nor its lock binds (ISO 32000-2, Table 233: a lock applies when its field is signed). A
    /// malformed or partial signature was made, and what it declares is in force (#759).
    /// </remarks>
    public static ChangeRestrictions For(IReadOnlyList<PdfSignatureInfo> signed)
    {
        var restrictions = new ChangeRestrictions();

        // A lock many signatures share is one instance of the listing: it is added once, so that a lock of many names many
        // fields name costs its names once.
        var seen = new HashSet<PdfFieldLock>(ReferenceEqualityComparer.Instance);

        foreach (var signature in signed)
        {
            if (signature.Coverage == PdfSignatureCoverage.Placeholder)
            {
                continue;
            }

            var permissions = signature.Permissions;

            if (signature.Kind == PdfSignatureKind.Certification && restrictions.DocMdp is null && permissions.DocMdp is int level)
            {
                restrictions.DocMdp = level;
            }

            if (permissions.FieldLock is { } fieldLock && seen.Add(fieldLock))
            {
                restrictions.AddLock(fieldLock);
            }
        }

        return restrictions;
    }

    /// <summary>Gets a value indicating whether any lock is in force.</summary>
    public bool HasLocks => _locks.Count > 0;

    /// <summary>Tells whether a lock in force forbids changing the field named <paramref name="name"/>.</summary>
    /// <remarks>
    /// A lock names fully qualified fields; it locks the field it names and the fields below it, and a field above one it
    /// locks, whose name, value or place the fields below it take: renaming, moving or removing it changes theirs (#759). A
    /// field without a name is locked by <c>/All</c> and by <c>/Exclude</c> alone.
    /// </remarks>
    public bool Locks(string? name)
    {
        foreach (var (action, fields, lengths, above) in _locks)
        {
            if (action == PdfFieldLockAction.All)
            {
                return true;
            }

            var named = name is not null && Named(fields, lengths, name);

            if ((action == PdfFieldLockAction.Include && (named || (name is not null && above.Contains(name))))
                || (action == PdfFieldLockAction.Exclude && !named))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells whether <paramref name="fields"/> names <paramref name="name"/> or a field above it: only the prefixes up to a
    /// period whose length is that of a name in the lock (<paramref name="lengths"/>) are looked up, each as a span of the
    /// one string, so that a name costs its length once, plus the names' lengths, whatever periods it holds.
    /// </summary>
    private static bool Named(HashSet<string> fields, HashSet<int> lengths, string name)
    {
        var lookup = fields.GetAlternateLookup<ReadOnlySpan<char>>();
        var text = name.AsSpan();

        if (lengths.Contains(text.Length) && lookup.Contains(text))
        {
            return true;
        }

        for (var dot = text.IndexOf('.'); dot >= 0; dot = text.Slice(dot + 1).IndexOf('.') is >= 0 and var next ? dot + 1 + next : -1)
        {
            if (lengths.Contains(dot) && lookup.Contains(text[..dot]))
            {
                return true;
            }
        }

        return false;
    }

    private void AddLock(PdfFieldLock fieldLock)
    {
        var fields = new HashSet<string>(StringComparer.Ordinal);
        var lengths = new HashSet<int>(SeededComparer.Instance);
        var above = new HashSet<string>(StringComparer.Ordinal);

        foreach (var name in fieldLock.Fields)
        {
            fields.Add(name);
            lengths.Add(name.Length);

            // The fields above a named one, each a prefix up to a period: as many as the name has periods, within its length.
            for (var dot = name.IndexOf('.', StringComparison.Ordinal); dot >= 0; dot = name.IndexOf('.', dot + 1))
            {
                above.Add(name[..dot]);
            }
        }

        _locks.Add(new LockEntry(fieldLock.Action, fields, lengths, above));
    }

    /// <summary>A lock in force: its action, the names it gives, their lengths, and the names of the fields above them.</summary>
    private readonly record struct LockEntry(PdfFieldLockAction Action, HashSet<string> Fields, HashSet<int> Lengths, HashSet<string> Above);
}
