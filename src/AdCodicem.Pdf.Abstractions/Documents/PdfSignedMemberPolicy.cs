namespace AdCodicem.Pdf.Documents;

/// <summary>What an unpacking does with a member that is signed or certified: its pages are copied, and no signature survives a copy.</summary>
public enum PdfSignedMemberPolicy
{
    /// <summary>The member's pages are carried unsigned, its original file attached to the first of them as a page-level associated file, as
    /// <see cref="PdfSignedPartPolicy.AttachOriginal"/> does; a certified member is taken as a signed one. A member that is
    /// a portfolio, signed, is unpacked, its original file attached to the volume. The default.</summary>
    AttachOriginal,

    /// <summary>The unpacking is refused by a <see cref="Diagnostics.PdfSignatureInvalidationException"/> that names the member.</summary>
    Refuse,
}
