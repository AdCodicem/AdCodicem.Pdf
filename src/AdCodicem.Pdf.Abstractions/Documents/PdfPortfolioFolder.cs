namespace AdCodicem.Pdf.Documents;

/// <summary>A folder of a portfolio (ISO 32000-2, 7.11.6; Adobe's extension level 3 to PDF 1.7).</summary>
public sealed class PdfPortfolioFolder
{
    internal PdfPortfolioFolder(string name, string? description = null) => (Name, Description) = (name, description);

    /// <summary>Gets the folder's name; empty where the file gives none.</summary>
    public string Name { get; }

    /// <summary>Gets the folder's description; null where the file gives none.</summary>
    public string? Description { get; }

    /// <summary>Gets the folders it holds, by name.</summary>
    public IReadOnlyList<PdfPortfolioFolder> Folders { get; internal set; } = [];

    /// <summary>Gets the members it holds itself, not those of its folders, in the collection's order.</summary>
    public IReadOnlyList<PdfPortfolioMember> Members { get; internal set; } = [];

    /// <inheritdoc/>
    public override string ToString() => Name;
}
