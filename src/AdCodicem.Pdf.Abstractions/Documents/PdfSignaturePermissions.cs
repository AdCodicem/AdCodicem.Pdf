using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a signature says may change after it (<see cref="PdfSignatureInfo.Permissions"/>): a certification's access
/// permission, the fields it locks, the usage rights it grants — as the file declares them, before any later revision is
/// weighed against them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="DocMdp"/> is read from the <c>/Reference</c> entry whose <c>/TransformMethod</c> is <c>/DocMDP</c>, in the
/// signature <c>/Perms /DocMDP</c> names (ISO 32000-2, 12.8.2.2): its <c>/TransformParams /P</c>, 2 when absent or null. A value
/// outside 1 to 3, or not an integer, is read as 1, the most restrictive, and so is a certification with no DocMDP transform:
/// rejecting by default is the only safe reading.
/// </para>
/// <para>
/// A field lock is declared in two places: the signature field's <c>/Lock</c>, and the <c>/Reference</c> entry whose
/// transform is <c>/FieldMDP</c>. Each is kept as read (<see cref="Lock"/>, <see cref="ReferenceLock"/>); where both are
/// written and differ, <see cref="LockDisagrees"/> says so and <see cref="FieldLock"/> holds the union of what they lock.
/// </para>
/// <para>
/// Nothing here is cryptographic: the legacy object digests a <c>/Reference</c> may write (<c>/DigestMethod</c>,
/// <c>/DigestValue</c>, <c>/DigestLocation</c>) are recorded, never verified, which is <c>AdCodicem.Pdf.Signing</c>'s.
/// </para>
/// </remarks>
public sealed class PdfSignaturePermissions
{
    /// <summary>Initializes the permissions of a signature that declares none.</summary>
    private PdfSignaturePermissions()
    {
    }

    internal PdfSignaturePermissions(
        int? docMdp,
        PdfFieldLock? @lock,
        PdfFieldLock? referenceLock,
        PdfFieldLock? fieldLock,
        bool lockDisagrees,
        PdfDictionary? usageRights,
        string? legacyDigestMethod)
    {
        DocMdp = docMdp;
        Lock = @lock;
        ReferenceLock = referenceLock;
        FieldLock = fieldLock;
        LockDisagrees = lockDisagrees;
        UsageRights = usageRights;
        LegacyDigestMethod = legacyDigestMethod;
    }

    /// <summary>Gets permissions that restrict nothing: an approval signature with no lock.</summary>
    internal static PdfSignaturePermissions None { get; } = new();

    /// <summary>
    /// Gets the access permission of a certification — 1, no change but a document time stamp and a security store; 2,
    /// filling forms and signing too; 3, annotating too —, or null for a signature that is not the one
    /// <c>/Perms /DocMDP</c> names.
    /// </summary>
    public int? DocMdp { get; }

    /// <summary>
    /// Gets the lock the signature field's <c>/Lock</c> declares — the union of the locks of every field that reaches the
    /// signature, a kid that inherits it or another field that names it —, or null when none declares one.
    /// </summary>
    /// <remarks>
    /// The field's own declaration alone; the lock a change is judged against is <see cref="FieldLock"/>, which unites it
    /// with <see cref="ReferenceLock"/>.
    /// </remarks>
    public PdfFieldLock? Lock { get; }

    /// <summary>
    /// Gets the lock the signature's <c>/Reference</c> declares through its <c>/FieldMDP</c> transforms — the union of all
    /// it writes —, or null when it declares none.
    /// </summary>
    public PdfFieldLock? ReferenceLock { get; }

    /// <summary>
    /// Gets the lock in force once the signature is applied: <see cref="Lock"/> or <see cref="ReferenceLock"/>, whichever is
    /// declared, or the union of what both lock — all fields when either locks all; when both include, the fields either
    /// includes; otherwise every field but those both leave out, or those one leaves out and the other does not include —;
    /// null when neither is declared.
    /// </summary>
    /// <remarks>
    /// The listing computes a union once a pair of locks, and bounds what its unions read in all by
    /// <see cref="PdfReaderLimits.MaxObjectLength"/> bytes, 8 a name, the reference a union keeps of it: past it, reported
    /// under <c>limit.object</c>, the
    /// pairs of locks with names united from then on are taken as locking all fields, and as disagreeing.
    /// </remarks>
    public PdfFieldLock? FieldLock { get; }

    /// <summary>
    /// Gets a value indicating whether the signature field's <c>/Lock</c> and its <c>/Reference</c>'s <c>/FieldMDP</c> are
    /// both declared and lock different fields.
    /// </summary>
    /// <remarks>Past the bound <see cref="FieldLock"/> names, true: what the two lock is then unknown.</remarks>
    public bool LockDisagrees { get; }

    /// <summary>
    /// Gets the transform parameters of the usage rights the signature grants — its <c>/Reference</c> entry whose transform is
    /// <c>/UR3</c> or <c>/UR</c>, one of the signature's own kind first: <c>/UR3</c> for the signature <c>/Perms /UR3</c>
    /// names, <c>/UR</c> for the legacy one <c>/Perms /UR</c> names — as the file writes them, for M16 to read, empty when
    /// the transform writes none that is a dictionary; null for a signature <c>/Perms</c> does not name for usage rights,
    /// or whose <c>/Reference</c> holds neither transform.
    /// </summary>
    /// <remarks>
    /// The dictionary is the document's own, as its reader read it, not a copy: a reference it holds is resolved through the
    /// document when read, so it is read while the document is open. Unlike the rest of the description, it is not computed
    /// once and for all.
    /// </remarks>
    public PdfDictionary? UsageRights { get; }

    /// <summary>
    /// Gets the digest method a <c>/Reference</c> entry names for a legacy object digest — <c>MD5</c> in the files that
    /// write one —, recorded and never verified; null when none names one.
    /// </summary>
    public string? LegacyDigestMethod { get; }

    /// <summary>Whether two locks lock the same fields.</summary>
    internal static bool SameFields(PdfFieldLock a, PdfFieldLock b)
    {
        if (a.Action != b.Action)
        {
            return false;
        }

        if (a.Action == PdfFieldLockAction.All)
        {
            return true;
        }

        // Every name of a listing comes from one table, so names are compared by identity (SignaturePermissionReader).
        var names = new HashSet<string>(a.Fields, ReferenceEqualityComparer.Instance);
        return names.SetEquals(b.Fields);
    }

    /// <summary>
    /// Gets a value indicating whether the certification's terms cannot be read as written — no DocMDP transform, parameters
    /// that are no dictionary, a <c>/P</c> outside 1 to 3 —, <see cref="DocMdp"/> then reading them as the most restrictive.
    /// </summary>
    internal bool DocMdpMalformed { get; init; }

    /// <summary>Gets a value indicating whether the signature's <c>/Reference</c> holds a DocMDP transform, named by <c>/Perms</c> or not.</summary>
    internal bool DeclaresDocMdp { get; init; }
}
