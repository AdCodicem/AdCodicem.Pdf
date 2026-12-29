using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Diagnostics;

/// <summary>
/// Thrown when a save would invalidate the document's signatures and the caller did not say it may: a full rewrite of a
/// signed document, which renumbers and rewrites every byte its signatures cover; or an incremental update that makes a
/// change a certification's DocMDP permission or a field lock forbids. Thrown as well for any change of a signed document where the caller
/// asked it to be refused (<see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>), and for a copy of signed or certified pages its policy refuses.
/// </summary>
/// <remarks>
/// An incremental update (<see cref="PdfSaveMode.Incremental"/>) appends the changes after the signed bytes; it is refused
/// only for a change one of the document's signatures forbids, classified as <see cref="IPdfDocument.ClassifyChanges"/>
/// classifies a later revision. <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/> lets either save go on, and the
/// save then reports each loss as <see cref="PdfDiagnosticCode.WriteSignatureInvalidated"/>.
/// </remarks>
public sealed class PdfSignatureInvalidationException : PdfException
{
    /// <summary>Initializes a new instance, naming no field and no permission.</summary>
    /// <param name="message">The message.</param>
    public PdfSignatureInvalidationException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance naming the signature's field, and no permission.</summary>
    /// <param name="message">The message.</param>
    /// <param name="fieldName">The fully qualified name of the signature's field.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fieldName"/> is null.</exception>
    public PdfSignatureInvalidationException(string message, string fieldName)
        : base(message)
    {
        ArgumentNullException.ThrowIfNull(fieldName);
        FieldName = fieldName;
    }

    /// <summary>Initializes a new instance naming the permission the save would break, where the signature's field has no name to give.</summary>
    /// <param name="message">The message.</param>
    /// <param name="permission">The permission the save would break.</param>
    public PdfSignatureInvalidationException(string message, PdfSignaturePermissionKind permission)
        : base(message) => Permission = permission;

    /// <summary>Initializes a new instance naming the signature's field and the permission the save would break.</summary>
    /// <param name="message">The message.</param>
    /// <param name="fieldName">The fully qualified name of the signature's field.</param>
    /// <param name="permission">The permission the save would break.</param>
    /// <exception cref="ArgumentNullException"><paramref name="fieldName"/> is null.</exception>
    public PdfSignatureInvalidationException(string message, string fieldName, PdfSignaturePermissionKind permission)
        : this(message, fieldName)
    {
        Permission = permission;
    }

    /// <summary>
    /// Gets the fully qualified name of the field of the signature whose permission an incremental update's first forbidden
    /// change breaks; null for a full rewrite, which breaks every signature at once and names them in its message, where the
    /// signature has no field, or where the exception was made without one.
    /// </summary>
    public string? FieldName { get; }

    /// <summary>
    /// Gets the permission the save would break: <see cref="PdfSignaturePermissionKind.DocMdp"/> or
    /// <see cref="PdfSignaturePermissionKind.FieldLock"/> for an incremental update; null for a full rewrite, which breaks the
    /// bytes a signature covers rather than a permission it declares.
    /// </summary>
    public PdfSignaturePermissionKind? Permission { get; }
}
