namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a save does with a document that holds signatures (<see cref="PdfSaveOptions.Signatures"/>), whatever the change: marks put on its
/// pages, their geometry, pages moved, turned, added or removed, or any other edit.
/// </summary>
/// <remarks>
/// A document holds a signature where a signature field, or an entry of the catalog's <c>/Perms</c>, has a value that signed bytes: one whose
/// <c>/ByteRange</c> is pairs of integers, two pairs or more. The room a signing tool reserves before it signs is no signature.
/// <para>
/// A copy of pages — an extraction, an assembly, a split, an imposition — leaves the document as it was and carries no signature: under
/// <see cref="AllowInvalidatingSignatures"/> its save copies a certified document, as <see cref="PdfCertifiedPartPolicy.Insist"/> says, and
/// under <see cref="RefuseSignedDocuments"/> it refuses signature fields that hold a signature, as <see cref="PdfSignedPartPolicy.Refuse"/>
/// says. Usage rights, which only the document they were granted for has, are left out of the copy and reported
/// (<see cref="PdfOperationCode.UsageRightsRemoved"/>), whatever the policy.
/// </para>
/// </remarks>
public enum PdfSignaturePolicy
{
    /// <summary>
    /// What breaks a signature is refused with <see cref="Diagnostics.PdfSignatureInvalidationException"/>: a full rewrite, and an
    /// incremental update that makes a change a certification's permission or a field lock forbids. What the signatures allow is written after
    /// them, and reported (<see cref="PdfOperationCode.ChangedAfterSignature"/>). The default.
    /// </summary>
    ProtectSignatures,

    /// <summary>
    /// What breaks a signature is written all the same, each loss reported as
    /// <see cref="Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated"/>.
    /// </summary>
    AllowInvalidatingSignatures,

    /// <summary>
    /// Any change of a document that holds a signature is refused with <see cref="Diagnostics.PdfSignatureInvalidationException"/>, one its
    /// signatures allow included, and so is a full rewrite of it. An incremental update that changes nothing writes the file as it is.
    /// </summary>
    RefuseSignedDocuments,
}
