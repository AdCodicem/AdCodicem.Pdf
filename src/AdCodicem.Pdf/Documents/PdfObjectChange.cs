using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>An object a revision after a signature added, defined again or freed, and what that change is.</summary>
public sealed class PdfObjectChange
{
    internal PdfObjectChange(
        PdfObjectId id, PdfObjectChangeKind kind, PdfChangeClass changeClass, PdfSignaturePermissionKind? brokenPermission, string? fieldName)
    {
        Id = id;
        Kind = kind;
        Class = changeClass;
        BrokenPermission = brokenPermission;
        FieldName = fieldName;
    }

    /// <summary>Gets the object's identifier: in the newest revision, or in the signed one for an object freed.</summary>
    public PdfObjectId Id { get; }

    /// <summary>Gets what the later revisions did to the object.</summary>
    public PdfObjectChangeKind Kind { get; }

    /// <summary>Gets what the change is.</summary>
    public PdfChangeClass Class { get; }

    /// <summary>
    /// Gets the permission the change breaks, or null where the permissions in force allow it — or declare none, as an
    /// approval signature without a lock does, whatever its class.
    /// </summary>
    public PdfSignaturePermissionKind? BrokenPermission { get; }

    /// <summary>Gets the fully qualified name of the form field the change concerns, or null where it concerns none.</summary>
    public string? FieldName { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Id} {Kind} {Class}{(BrokenPermission is { } broken ? $" breaks {broken}" : string.Empty)}";
}
