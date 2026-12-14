namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an assembly does with a part whose signature fields hold signatures — approval signatures and document time stamps
/// (M06). A signature covers the bytes of the file it was made in, and a document made of copied pages is new bytes: no
/// signature survives into it, and none is claimed to, whichever policy is chosen.
/// </summary>
/// <remarks>
/// A certified part — one whose catalog's <c>/Perms /DocMDP</c> names a signature — follows <see cref="PdfCertifiedPartPolicy"/>
/// first; one it lets through is then a signed part like another.
/// </remarks>
public enum PdfSignedPartPolicy
{
    /// <summary>
    /// The part's signature fields are carried with their widgets and appearances, each without its value: the signature
    /// dictionary is left out, and each is reported as <see cref="PdfOperationCode.SignatureNotCarried"/>. The default.
    /// </summary>
    CarryUnsigned,

    /// <summary>
    /// As <see cref="CarryUnsigned"/>, and the part's original file, byte for byte, is attached to the first page the part
    /// contributes, as a page-level associated file with <c>/AFRelationship /Source</c>, so that its signatures can still be
    /// verified from the document written, and travel with the part's pages. The document's embedded files list it too, under
    /// the file's name — a second original of that name followed by <c> (2)</c> —, a key a part's own embedded files hold
    /// renamed as theirs are (<see cref="PdfOperationCode.AttachmentKeyRenamed"/>).
    /// </summary>
    AttachOriginal,

    /// <summary>
    /// The part is refused: the assembly throws <see cref="Diagnostics.PdfSignatureInvalidationException"/> before it writes
    /// a byte.
    /// </summary>
    Refuse,
}
