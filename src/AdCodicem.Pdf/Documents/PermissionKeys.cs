namespace AdCodicem.Pdf.Documents;

/// <summary>The entries of the catalog's <c>/Perms</c> that name a signature dictionary.</summary>
[Flags]
internal enum PermissionKeys : byte
{
    /// <summary>No entry names it.</summary>
    None = 0,

    /// <summary><c>/DocMDP</c>: the document's certification.</summary>
    DocMdp = 1,

    /// <summary><c>/UR3</c>: usage rights.</summary>
    UsageRights = 2,

    /// <summary><c>/UR</c>: the usage rights of PDF 1.5.</summary>
    LegacyUsageRights = 4,

    /// <summary>A key ISO 32000 does not define.</summary>
    Other = 8,
}
