namespace AdCodicem.Pdf.Documents;

/// <summary>What the changes made after a signature amount to (<see cref="PdfSignatureChanges.Verdict"/>).</summary>
/// <remarks>
/// A verdict on what the file's revisions changed after the signature's, against the permissions its signatures declare —
/// never on whether a signature is valid, which needs the cryptography of <c>AdCodicem.Pdf.Signing</c> (ADR 41).
/// </remarks>
public enum PdfChangeVerdict
{
    /// <summary>
    /// Nothing changed after the signature: it closes the newest revision, or every later revision only wrote again what the
    /// signed one held, or wrote nothing.
    /// </summary>
    Intact,

    /// <summary>
    /// Every change after the signature is one the permissions in force allow — an approval signature that declares none
    /// allowing every change, each <see cref="PdfChangeClass.Other"/> still listed.
    /// </summary>
    AllowedChanges,

    /// <summary>
    /// A change after the signature is one a certification's DocMDP permission or a field lock forbids, each such change
    /// naming the permission it breaks (<see cref="PdfObjectChange.BrokenPermission"/>).
    /// </summary>
    ForbiddenChanges,

    /// <summary>The changes were not classified, for the reason <see cref="PdfSignatureChanges.NotAnalyzedReason"/> gives.</summary>
    NotAnalyzed,
}
