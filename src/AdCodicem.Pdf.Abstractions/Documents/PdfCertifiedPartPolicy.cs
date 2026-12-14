namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an assembly does with a certified part: one whose catalog's <c>/Perms /DocMDP</c> names a signature that signed bytes,
/// by which its author said what may change after it (ISO 32000-2, 12.8.2.2). Copying its pages into another document voids
/// the certification, whatever its permission level.
/// </summary>
public enum PdfCertifiedPartPolicy
{
    /// <summary>
    /// The part is refused: the assembly throws <see cref="Diagnostics.PdfSignatureInvalidationException"/>, naming
    /// <see cref="PdfSignaturePermissionKind.DocMdp"/>, before it writes a byte. The default.
    /// </summary>
    Refuse,

    /// <summary>
    /// The part is copied all the same, its certification treated as an approval signature under
    /// <see cref="PdfSignedPartPolicy"/>, and reported as <see cref="PdfOperationCode.CertificationVoided"/>.
    /// </summary>
    Insist,
}
