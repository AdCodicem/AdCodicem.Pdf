namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The fields a signature locks once it is applied: a signature field's <c>/Lock</c>, or the <c>/FieldMDP</c> transform of
/// its signature's <c>/Reference</c> (ISO 32000-2, 12.7.5.5 and 12.8.2.4), or the union of both
/// (<see cref="PdfSignaturePermissions.FieldLock"/>).
/// </summary>
/// <remarks>
/// What the file says the signature forbids, never a judgment of what later revisions did: that is the change
/// classification's. An action the file does not write, or writes as anything but <c>/All</c>, <c>/Include</c> or
/// <c>/Exclude</c>, is read as <see cref="PdfFieldLockAction.All"/>, the most restrictive, and so is an <c>/Include</c> or an
/// <c>/Exclude</c> whose <c>/Fields</c> is no array: rejecting by default is the only safe reading of a lock that cannot be
/// read.
/// </remarks>
public sealed class PdfFieldLock
{
    internal PdfFieldLock(PdfFieldLockAction action, IReadOnlyList<string> fields, int? permission)
    {
        Action = action;
        Fields = fields;
        Permission = permission;
    }

    /// <summary>Gets which fields the lock locks.</summary>
    public PdfFieldLockAction Action { get; }

    /// <summary>
    /// Gets the fully qualified names of the fields <see cref="PdfFieldLockAction.Include"/> or
    /// <see cref="PdfFieldLockAction.Exclude"/> names, as the file writes them, each once — an element that is no text string
    /// left out, which under <see cref="PdfFieldLockAction.Include"/> makes the lock one of all fields —; empty for
    /// <see cref="PdfFieldLockAction.All"/>, and for an encrypted document, whose names are ciphertext until they are
    /// decrypted — its <see cref="PdfFieldLockAction.Include"/> then read as <see cref="PdfFieldLockAction.All"/>, the
    /// fields it names unknown. The names are a set: a union's are in no promised order.
    /// </summary>
    public IReadOnlyList<string> Fields { get; }

    /// <summary>
    /// Gets the access permission a PDF 2.0 <c>/Lock</c> grants the document once the signature is applied — 1, 2 or 3, as
    /// a certification's <see cref="PdfSignaturePermissions.DocMdp"/> —, or null when it writes none. A value outside 1 to 3
    /// is read as 1; a null one as none. A <c>/FieldMDP</c> transform, which defines no <c>/P</c>, has none.
    /// </summary>
    public int? Permission { get; }
}
