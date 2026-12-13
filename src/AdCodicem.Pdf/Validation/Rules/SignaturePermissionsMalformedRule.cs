using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SignaturePermissionsMalformed"/>: what the signatures declare may change after them is
/// written as ISO 32000-2 requires.
/// </summary>
/// <remarks>
/// <para>
/// Reported, each from what <see cref="PdfSignatureInfo.Permissions"/> reads: a signature whose <c>/Reference</c> holds a
/// DocMDP transform beside the certification <c>/Perms /DocMDP</c> names — two certifications, where a document has one at
/// most (12.8.2.2), or, with no certification, one that certifies nothing; a certification whose terms cannot be read — no DocMDP transform, parameters that are no dictionary, a
/// <c>/P</c> outside 1 to 3 —, read as the most restrictive level; a <c>/Perms /DocMDP</c> that names no field's signature
/// (12.8.4.4), but in an encrypted document, whose fields may lie in object streams read only once decrypted; a field's
/// <c>/Lock</c> that disagrees with its signature's FieldMDP reference
/// (<see cref="PdfSignaturePermissions.LockDisagrees"/>), their union applying; and a certification that closes a later
/// revision than an approval signature, where it shall be the first signature (12.8.2.2).
/// </para>
/// <para>
/// The document reads as written; what the signers meant to allow is read the most restrictive way, which other validators
/// may not share: a warning (ADR 45).
/// </para>
/// </remarks>
internal sealed class SignaturePermissionsMalformedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SignaturePermissionsMalformed;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var signatures = context.Signatures;

        // An encrypted document's fields may lie in object streams, which are read only once decrypted (M16): a
        // certification no field the reader could read holds may be held by one it could not.
        var encrypted = context.Document.IsEncrypted;
        var firstApproval = int.MaxValue;
        var hasCertification = false;

        foreach (var signature in signatures)
        {
            if (signature.Kind == PdfSignatureKind.Approval && signature.Revision is int revision)
            {
                firstApproval = Math.Min(firstApproval, revision);
            }

            hasCertification |= signature.Kind == PdfSignatureKind.Certification;
        }

        foreach (var signature in signatures)
        {
            var permissions = signature.Permissions;

            if (signature.Kind != PdfSignatureKind.Certification && permissions.DeclaresDocMdp)
            {
                Report(
                    context,
                    signature,
                    hasCertification
                        ? "holds a DocMDP transform beside the certification /Perms /DocMDP names: a document has one certification at most (ISO 32000-2, 12.8.2.2)"
                        : "holds a DocMDP transform that no /Perms /DocMDP names: it certifies nothing (ISO 32000-2, 12.8.2.2)");
            }

            if (signature.Kind != PdfSignatureKind.Certification)
            {
                if (permissions.LockDisagrees)
                {
                    Report(context, signature, "has a field /Lock that disagrees with its FieldMDP reference: the union of what they lock applies", LockRemedy);
                }

                continue;
            }

            if (permissions.DocMdpMalformed)
            {
                Report(context, signature, "declares terms that cannot be read (no DocMDP transform, parameters that are no dictionary, or a /P outside 1 to 3): they are read as the most restrictive, no change allowed");
            }

            if (!signature.InField && !encrypted)
            {
                Report(context, signature, "is named by /Perms /DocMDP and held by no signature field (ISO 32000-2, 12.8.4.4)");
            }

            if (permissions.LockDisagrees)
            {
                Report(context, signature, "has a field /Lock that disagrees with its FieldMDP reference: the union of what they lock applies", LockRemedy);
            }

            if (signature.Revision is int certified && certified > firstApproval)
            {
                Report(context, signature, "closes a later revision than an approval signature, where a certification shall be the document's first signature (ISO 32000-2, 12.8.2.2)");
            }
        }
    }

    private const string CertificationRemedy =
        "Certify once, first, with a DocMDP transform whose /P is 1, 2 or 3 that /Perms /DocMDP names, its signature held by a field.";

    private const string LockRemedy = "Sign with a field /Lock that names the fields its FieldMDP reference names.";

    private void Report(ValidationContext context, PdfSignatureInfo signature, string what, string remedy = CertificationRemedy) =>
        context.Report(this, SignatureFindings.LocationOf(signature), $"{SignatureFindings.NameOf(signature)} {what}.", remedy);
}
