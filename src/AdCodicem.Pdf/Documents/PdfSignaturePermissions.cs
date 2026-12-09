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
    private PdfFieldLock? _fieldLock;
    private int _disagrees;

    internal PdfSignaturePermissions(
        int? docMdp, PdfFieldLock? @lock, PdfFieldLock? referenceLock, PdfDictionary? usageRights, string? legacyDigestMethod)
    {
        DocMdp = docMdp;
        Lock = @lock;
        ReferenceLock = referenceLock;
        UsageRights = usageRights;
        LegacyDigestMethod = legacyDigestMethod;
    }

    /// <summary>Gets permissions that restrict nothing: an approval signature with no lock.</summary>
    internal static PdfSignaturePermissions None { get; } = new(null, null, null, null, null);

    /// <summary>
    /// Gets the access permission of a certification — 1, no change but a document time stamp and a security store; 2,
    /// filling forms and signing too; 3, annotating too —, or null for a signature that is not the one
    /// <c>/Perms /DocMDP</c> names.
    /// </summary>
    public int? DocMdp { get; }

    /// <summary>Gets the lock the signature field's <c>/Lock</c> declares, or null when it declares none.</summary>
    public PdfFieldLock? Lock { get; }

    /// <summary>
    /// Gets the lock the signature's <c>/Reference</c> declares through its <c>/FieldMDP</c> transform, or null when it
    /// declares none.
    /// </summary>
    public PdfFieldLock? ReferenceLock { get; }

    /// <summary>
    /// Gets the lock in force once the signature is applied: <see cref="Lock"/> or <see cref="ReferenceLock"/>, whichever is
    /// declared, or the union of what both lock — all fields when either locks all; when both include, the fields either
    /// includes; otherwise every field but those both leave out, or those one leaves out and the other does not include —;
    /// null when neither is declared.
    /// </summary>
    /// <remarks>
    /// The union is computed on first use, in time linear in the names of both locks, and kept: a listing does not pay for
    /// the unions no caller reads, which a file sharing one long lock among many signatures would multiply.
    /// </remarks>
    public PdfFieldLock? FieldLock => Lock is null || ReferenceLock is null
        ? Lock ?? ReferenceLock
        : _fieldLock ??= SignaturePermissionReader.Union(Lock, ReferenceLock);

    /// <summary>
    /// Gets a value indicating whether the signature field's <c>/Lock</c> and its <c>/Reference</c>'s <c>/FieldMDP</c> are
    /// both declared and lock different fields.
    /// </summary>
    /// <remarks>Computed on first use, as <see cref="FieldLock"/> is.</remarks>
    public bool LockDisagrees
    {
        get
        {
            if (_disagrees == 0)
            {
                _disagrees = Lock is not null && ReferenceLock is not null && !SameFields(Lock, ReferenceLock) ? 1 : -1;
            }

            return _disagrees > 0;
        }
    }

    /// <summary>
    /// Gets the transform parameters of the usage rights the signature grants — its <c>/Reference</c> entry whose transform is
    /// <c>/UR3</c>, or the legacy <c>/UR</c> — as the file writes them, for M16 to read, empty when the transform writes none
    /// that is a dictionary;
    /// null for a signature <c>/Perms</c> does not name for usage rights.
    /// </summary>
    public PdfDictionary? UsageRights { get; }

    /// <summary>
    /// Gets the digest method a <c>/Reference</c> entry names for a legacy object digest — <c>MD5</c> in the files that
    /// write one —, recorded and never verified; null when none names one.
    /// </summary>
    public string? LegacyDigestMethod { get; }

    private static bool SameFields(PdfFieldLock a, PdfFieldLock b)
    {
        if (a.Action != b.Action)
        {
            return false;
        }

        if (a.Action == PdfFieldLockAction.All)
        {
            return true;
        }

        var names = new HashSet<string>(a.Fields, StringComparer.Ordinal);
        return names.SetEquals(b.Fields);
    }
}
