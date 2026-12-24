using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Where <see cref="SignatureFinder"/> found a signature dictionary, and what <c>/Perms</c> says of it.</summary>
/// <param name="inField">Whether a signature field holds it, rather than <c>/Perms</c> alone.</param>
/// <param name="permissions">The entries of <c>/Perms</c> that name it.</param>
/// <param name="reference">The reference that names the dictionary, or null for a direct one.</param>
/// <param name="holder">The field it was found at, when that field is indirect; null otherwise.</param>
/// <param name="name">The partial names of that field and of those above it, the nearest first; null for none.</param>
/// <param name="fieldLock">The <c>/Lock</c> the field it was found at writes, as written; null for none.</param>
/// <param name="firstPermission">The first entry of <c>/Perms</c> that names it, or null.</param>
/// <param name="container">For a direct dictionary, the indirect object it is written in, when the keys of <paramref name="path"/> lead to it there; null otherwise.</param>
/// <param name="path">The keys that lead from <paramref name="container"/> to a direct dictionary.</param>
/// <param name="typedByName">Whether the field it was found at writes its own <c>/FT</c> as the name <c>/Sig</c>.</param>
internal sealed class FoundSignature(
    bool inField,
    PermissionKeys permissions,
    PdfReference? reference = null,
    PdfReference? holder = null,
    FieldNameLink? name = null,
    PdfObject? fieldLock = null,
    PdfName? firstPermission = null,
    PdfReference? container = null,
    string[]? path = null,
    bool typedByName = false)
{
    /// <summary>
    /// Gets a value indicating whether the field it was found at writes its own <c>/FT</c> as the name <c>/Sig</c>, rather
    /// than inheriting it or naming it by reference: what a copy of pages tells a signature field by, reading nothing (#928).
    /// </summary>
    public bool TypedByName => typedByName;

    /// <summary>
    /// Gets, for a direct dictionary, the indirect object it is written in when keys alone lead to it there — a field's
    /// <c>/V</c>, an entry of <c>/Perms</c> —; null otherwise.
    /// </summary>
    public PdfReference? Container => container;

    /// <summary>Gets the keys that lead from <see cref="Container"/> to the direct dictionary; empty for none.</summary>
    public string[] Path => path ?? [];

    /// <summary>Gets the reference that names the dictionary, or null for a direct one.</summary>
    public PdfReference? Reference => reference;

    /// <summary>Gets the field it was found at, when that field is indirect; null otherwise.</summary>
    public PdfReference? Holder => holder;

    /// <summary>Gets the partial names of the field it was found at and of those above it, the nearest first; null for none.</summary>
    public FieldNameLink? Name => name;

    /// <summary>Gets a value indicating whether a signature field holds it, rather than <c>/Perms</c> alone.</summary>
    public bool InField => inField;

    /// <summary>Gets the <c>/Lock</c> the field it was found at writes, as written — not inheritable —; null for none.</summary>
    public PdfObject? FieldLock => fieldLock;

    /// <summary>Gets a value indicating whether <c>/Perms /DocMDP</c> names it: the document's certification.</summary>
    public bool IsDocMdp => (permissions & PermissionKeys.DocMdp) != 0;

    /// <summary>Gets a value indicating whether <c>/Perms /UR3</c> names it.</summary>
    public bool IsUsageRights => (permissions & PermissionKeys.UsageRights) != 0;

    /// <summary>Gets a value indicating whether <c>/Perms /UR</c>, the usage rights of PDF 1.5, names it.</summary>
    public bool IsLegacyUsageRights => (permissions & PermissionKeys.LegacyUsageRights) != 0;

    /// <summary>Says where it stands, for a message: <c>the signature field 4 0 R</c>, <c>/Perms /UR3</c>.</summary>
    public string Describe()
    {
        if (!inField)
        {
            return $"/Perms {firstPermission}";
        }

        return holder is not null ? $"the signature field {holder.Id}" : "a signature field written direct";
    }
}
