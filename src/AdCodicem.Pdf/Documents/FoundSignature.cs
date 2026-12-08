using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>A signature dictionary <see cref="SignatureFinder"/> found, and where.</summary>
/// <param name="value">The dictionary, or the reference that names it.</param>
/// <param name="holder">The field it was found at, when that field is indirect; null otherwise.</param>
/// <param name="name">The partial names of that field and of those above it, the nearest first; null for none.</param>
/// <param name="inField">Whether a signature field holds it, rather than <c>/Perms</c> alone.</param>
internal sealed class FoundSignature(PdfObject value, PdfReference? holder, FieldNameLink? name, bool inField)
{
    private static readonly PdfName DocMdp = PdfName.Get("DocMDP");
    private static readonly PdfName UsageRights = PdfName.Get("UR3");
    private static readonly PdfName LegacyUsageRights = PdfName.Get("UR");

    /// <summary>Gets the dictionary, or the reference that names it.</summary>
    public PdfObject Value => value;

    /// <summary>Gets the field it was found at, when that field is indirect; null otherwise.</summary>
    public PdfReference? Field => holder;

    /// <summary>Gets the partial names of that field and of those above it, the nearest first; null for none.</summary>
    public FieldNameLink? Name => name;

    /// <summary>Gets a value indicating whether a signature field holds it, rather than <c>/Perms</c> alone.</summary>
    public bool InField => inField;

    /// <summary>Gets the first entry of <c>/Perms</c> that names it, or null.</summary>
    public PdfName? FirstPermission { get; private set; }

    /// <summary>Gets a value indicating whether <c>/Perms /DocMDP</c> names it: the document's certification.</summary>
    public bool IsDocMdp { get; private set; }

    /// <summary>Gets a value indicating whether <c>/Perms /UR3</c> names it.</summary>
    public bool IsUsageRights { get; private set; }

    /// <summary>Gets a value indicating whether <c>/Perms /UR</c>, the usage rights of PDF 1.5, names it.</summary>
    public bool IsLegacyUsageRights { get; private set; }

    /// <summary>Records that the entry <paramref name="key"/> of <c>/Perms</c> names it.</summary>
    public void TakePermission(PdfName key)
    {
        FirstPermission ??= key;
        IsDocMdp |= DocMdp.Equals(key);
        IsUsageRights |= UsageRights.Equals(key);
        IsLegacyUsageRights |= LegacyUsageRights.Equals(key);
    }

    /// <summary>Says where it stands, for a message: <c>the signature field 4 0 R</c>, <c>/Perms /UR3</c>.</summary>
    public string Describe()
    {
        if (!inField)
        {
            return $"/Perms {FirstPermission}";
        }

        return holder is not null ? $"the signature field {holder.Id}" : "a signature field written direct";
    }
}
