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
    private bool _all;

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

    /// <summary>
    /// Gets a value indicating whether what <see cref="Locks"/> tells depends on a field's name: a lock that includes or
    /// excludes names is in force, and none on every field, which locks each field whatever its name.
    /// </summary>
    public bool NamesFields { get; private set; }

    /// <summary>Gets the locks in force, each of which <see cref="Locks"/> may match a name against once.</summary>
    public int LockCount => _locks.Count;

    /// <summary>Tells whether a lock in force forbids changing the field named <paramref name="name"/>.</summary>
    /// <remarks>
    /// A lock names fully qualified fields; it locks the field it names and the fields below it, and a field above one it
    /// locks, whose name, value or place the fields below it take: renaming, moving or removing it changes theirs (#759). A
    /// field without a name is locked by <c>/All</c> and by <c>/Exclude</c> alone. A period is read as the separator of
    /// partial names wherever it is, as the lock's names give no other: a <c>/T</c> holding one, which ISO 32000-2 does not
    /// allow, reads as a field below another.
    /// </remarks>
    public bool Locks(string name)
    {
        foreach (var (action, fields, lengths, sorted) in _locks)
        {
            if (action == PdfFieldLockAction.All)
            {
                return true;
            }

            var named = Named(fields, lengths, name);

            if ((action == PdfFieldLockAction.Include && (named || Above(sorted, name)))
                || (action == PdfFieldLockAction.Exclude && !named))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether a lock in force forbids changing a field without a name, as <see cref="Locks"/> says.</summary>
    public bool LocksUnnamed()
    {
        foreach (var (action, _, _, _) in _locks)
        {
            if (action is PdfFieldLockAction.All or PdfFieldLockAction.Exclude)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gives what <see cref="Locks"/> hashes to look <paramref name="name"/> up, in characters: the whole name, and each prefix
    /// up to a period, wherever its length is one a lock gives (#776). Found in one pass over
    /// the name for each lock, hashing nothing.
    /// </summary>
    public long LookupCost(string name)
    {
        var cost = 0L;

        // A lock on every field gives no names, and so no lengths: it costs nothing.
        foreach (var (_, _, lengths, _) in _locks)
        {
            var text = name.AsSpan();
            cost += lengths.Contains(text.Length) ? text.Length : 0;

            for (var dot = text.IndexOf('.'); dot >= 0; dot = text.Slice(dot + 1).IndexOf('.') is >= 0 and var next ? dot + 1 + next : -1)
            {
                cost += lengths.Contains(dot) ? dot : 0;
            }
        }

        return cost;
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

    /// <summary>
    /// Tells whether <paramref name="sorted"/>, a lock's names in ordinal order, names a field below <paramref name="name"/>:
    /// one that starts with it and a period. Those sort together, from the first name not before <c>name.</c>, which a
    /// binary search finds comparing spans: a lookup costs the name's length times the logarithm of the names' count, and
    /// allocates nothing.
    /// </summary>
    private static bool Above(string[] sorted, string name)
    {
        var low = 0;
        var high = sorted.Length;

        while (low < high)
        {
            var middle = low + ((high - low) / 2);

            if (Before(sorted[middle], name))
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low < sorted.Length && sorted[low].Length > name.Length && sorted[low][name.Length] == '.'
            && sorted[low].AsSpan().StartsWith(name, StringComparison.Ordinal);
    }

    /// <summary>Tells whether <paramref name="entry"/> sorts, ordinally, before <paramref name="name"/> followed by a period.</summary>
    private static bool Before(string entry, string name)
    {
        var common = Math.Min(entry.Length, name.Length);
        var order = entry.AsSpan(0, common).SequenceCompareTo(name.AsSpan(0, common));

        if (order != 0)
        {
            return order < 0;
        }

        // A name that entry starts, or equals, sorts before the name and its period; a longer one, by its next character.
        return entry.Length <= name.Length || entry[name.Length] < '.';
    }

    private void AddLock(PdfFieldLock fieldLock)
    {
        var fields = new HashSet<string>(StringComparer.Ordinal);
        var lengths = new HashSet<int>(SeededComparer.Instance);

        foreach (var name in fieldLock.Fields)
        {
            fields.Add(name);
            lengths.Add(name.Length);
        }

        // The names in ordinal order, for the fields above them: no prefix is made, whatever periods a name holds.
        var sorted = new string[fields.Count];
        fields.CopyTo(sorted);
        Array.Sort(sorted, StringComparer.Ordinal);
        _locks.Add(new LockEntry(fieldLock.Action, fields, lengths, sorted));
        _all |= fieldLock.Action == PdfFieldLockAction.All;
        NamesFields = !_all;
    }

    /// <summary>A lock in force: its action, the names it gives, their lengths, and the names in ordinal order.</summary>
    private readonly record struct LockEntry(PdfFieldLockAction Action, HashSet<string> Fields, HashSet<int> Lengths, string[] Sorted);
}
