using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The permissions in force for the changes after a signature, as the revision it closes declares them: the certification its
/// catalog's <c>/Perms /DocMDP</c> names, and the locks of its signed signature fields (<see cref="ChangeClassifier"/>).
/// </summary>
/// <remarks>
/// They are read from the signed revision, never from the newest: an update that names another certification in
/// <c>/Perms</c>, or rewrites a signature's dictionary or a field's lock, changes what the newest revision declares, not what
/// was signed. A lock forbids changing the fields it names from the signature that sets it on; a later signature's lock does
/// not reach back to the changes made before it, which are classified against the signatures before them.
/// </remarks>
internal sealed class ChangeRestrictions
{
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName DocMdpKey = PdfName.Get("DocMDP");
    private static readonly PdfName Reference = PdfName.Get("Reference");
    private static readonly PdfName TransformMethod = PdfName.Get("TransformMethod");
    private static readonly PdfName TransformParams = PdfName.Get("TransformParams");
    private static readonly PdfName DocMdpMethod = PdfName.Get("DocMDP");
    private static readonly PdfName FieldMdpMethod = PdfName.Get("FieldMDP");
    private static readonly PdfName Permission = PdfName.Get("P");
    private static readonly PdfName Action = PdfName.Get("Action");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName All = PdfName.Get("All");
    private static readonly PdfName Include = PdfName.Get("Include");
    private static readonly PdfName Exclude = PdfName.Get("Exclude");

    private readonly List<LockEntry> _locks = [];

    /// <summary>Gets the DocMDP permission in force, 1 to 3; null where the signed revision names no certification.</summary>
    public int? DocMdp { get; private set; }

    /// <summary>Gathers the permissions <paramref name="signed"/>, the structures of the signed revision, declares.</summary>
    public static ChangeRestrictions For(ChangeRoles signed)
    {
        var restrictions = new ChangeRestrictions();

        if (signed.Catalog.GetDictionary(Perms).Get(DocMdpKey) is PdfDictionary certification)
        {
            restrictions.DocMdp = PermissionOf(certification);
        }

        // A lock many fields name, or a signature dictionary many fields hold, is read once: a lock is a set of names, and
        // reading it again per field would cost the fields times the names.
        var seenLocks = new HashSet<int>(SeededComparer.Instance);
        var seenSignatures = new HashSet<int>(SeededComparer.Instance);

        foreach (var field in signed.Fields)
        {
            if (!field.IsSigned)
            {
                continue;
            }

            if (field.LockNumber < 0 || seenLocks.Add(field.LockNumber))
            {
                restrictions.AddLock(field.Lock);
            }

            if ((field.SignatureNumber < 0 || seenSignatures.Add(field.SignatureNumber)) && field.Signature?.Get(Reference) is PdfArray references)
            {
                foreach (var item in references)
                {
                    if (item.Resolve() is PdfDictionary entry && entry.GetName(TransformMethod) == FieldMdpMethod)
                    {
                        restrictions.AddLock(entry.Get(TransformParams) ?? new PdfDictionary());
                    }
                }
            }
        }

        return restrictions;
    }

    /// <summary>Tells whether a lock in force forbids changing the field named <paramref name="name"/>.</summary>
    /// <remarks>
    /// A lock names fully qualified fields; it locks the field it names and the fields below it. A field without a name is
    /// locked by <c>/All</c> and by <c>/Exclude</c> alone.
    /// </remarks>
    public bool Locks(string? name)
    {
        foreach (var (action, fields, lengths) in _locks)
        {
            if (action == All)
            {
                return true;
            }

            var named = name is not null && Named(fields, lengths, name);

            if ((action == Include && named) || (action == Exclude && !named))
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

    /// <summary>
    /// Reads the DocMDP permission of a certification's signature dictionary: its DocMDP reference's <c>/P</c>, 2 where it is
    /// absent; a value outside 1 to 3 is read as 1, the most restrictive, since rejecting by default is the only safe reading.
    /// </summary>
    private static int PermissionOf(PdfDictionary? signature)
    {
        if (signature?.Get(Reference) is PdfArray references)
        {
            foreach (var item in references)
            {
                if (item.Resolve() is PdfDictionary entry && entry.GetName(TransformMethod) == DocMdpMethod)
                {
                    return entry.Get(TransformParams) is PdfDictionary parameters && parameters.GetRaw(Permission) is { } permission
                        ? permission.AsInteger() is >= 1 and <= 3 and var value ? (int)value : 1
                        : 2;
                }
            }
        }

        return 2;
    }

    /// <summary>
    /// Adds the lock <paramref name="fieldLock"/> declares, a <c>/Lock</c> or a FieldMDP reference's parameters, as
    /// the signatures' permissions read it: one that cannot be read — no dictionary, an <c>/Action</c> missing
    /// or unknown, an <c>/Include</c> or <c>/Exclude</c> without an array of names or with a name that is no string — locks
    /// every field, since rejecting by default is the only safe reading.
    /// </summary>
    private void AddLock(PdfObject? fieldLock)
    {
        if (fieldLock is null)
        {
            return;
        }

        var fields = new HashSet<string>(StringComparer.Ordinal);
        var action = (fieldLock as PdfDictionary).GetName(Action);

        if (action != Include && action != Exclude)
        {
            _locks.Add(new LockEntry(All, fields, new HashSet<int>(SeededComparer.Instance)));
            return;
        }

        if ((fieldLock as PdfDictionary).Get(Fields) is not PdfArray names)
        {
            _locks.Add(new LockEntry(All, fields, new HashSet<int>(SeededComparer.Instance)));
            return;
        }

        foreach (var name in names)
        {
            if (name.AsText() is not { } text)
            {
                _locks.Add(new LockEntry(All, fields, new HashSet<int>(SeededComparer.Instance)));
                return;
            }

            fields.Add(text);
        }

        var lengths = new HashSet<int>(SeededComparer.Instance);

        foreach (var field in fields)
        {
            lengths.Add(field.Length);
        }

        _locks.Add(new LockEntry(action, fields, lengths));
    }

    /// <summary>A lock in force: its action, the names it gives, and the lengths of those names.</summary>
    private readonly record struct LockEntry(PdfName Action, HashSet<string> Fields, HashSet<int> Lengths);
}
