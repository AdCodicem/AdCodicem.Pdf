using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>An object a revision after a signature added, defined again or freed, and what that change is.</summary>
/// <remarks>
/// The field a change concerns is kept as the links of the field tree its name is made of, which the changes to the fields
/// of one tree share: what a classification keeps of names follows the fields of the file, not the changes times the length
/// of a name, and <see cref="FieldName"/> makes the name each time it is asked (#757).
/// </remarks>
public sealed class PdfObjectChange
{
    private readonly FieldNameLink? _field;

    internal PdfObjectChange(
        PdfObjectId id, PdfObjectChangeKind kind, PdfChangeClass changeClass, PdfSignaturePermissionKind? brokenPermission, FieldNameLink? field)
    {
        Id = id;
        Kind = kind;
        Class = changeClass;
        BrokenPermission = brokenPermission;
        _field = field;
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

    /// <summary>
    /// Gets the fully qualified name of the form field the change concerns, or null where it concerns none, or where the name
    /// weighs more than one object may (<see cref="PdfReaderLimits.MaxObjectLength"/>). Made each time it is asked.
    /// </summary>
    public string? FieldName => _field?.ToQualifiedName();

    /// <summary>Gets a value indicating whether the change concerns a form field whose name is kept, without making the name.</summary>
    internal bool HasFieldName => _field is not null;

    /// <inheritdoc/>
    public override string ToString() => $"{Id} {Kind} {Class}{(BrokenPermission is { } broken ? $" breaks {broken}" : string.Empty)}";
}
