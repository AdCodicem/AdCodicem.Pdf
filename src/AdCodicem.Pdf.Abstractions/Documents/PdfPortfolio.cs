namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The portfolio a document is (ISO 32000-1, 7.11.6): the files it embeds, shown by a viewer in place of its pages, with the
/// fields that describe them and the folders that hold them. Read from a document by <see cref="IPdfDocument.Portfolio"/>;
/// <see cref="IPdfUnpacker"/> makes one volume of its members.
/// </summary>
/// <remarks>
/// Folders nest as deep as the file makes them: a caller that walks those of a file it did not produce walks them from a stack
/// of its own, never by recursion.
/// </remarks>
public sealed class PdfPortfolio
{
    internal PdfPortfolio()
    {
    }

    /// <summary>Gets the fields of the schema, by their order, then as the schema lists them; none where there is no schema.</summary>
    public IReadOnlyList<PdfPortfolioField> Fields { get; internal init; } = [];

    /// <summary>Gets the fields the members are sorted by, the first deciding first; none for the order of their keys.</summary>
    public IReadOnlyList<PdfPortfolioSort> Sort { get; internal init; } = [];

    /// <summary>Gets how a viewer first shows the members.</summary>
    public PdfPortfolioView View { get; internal init; }

    /// <summary>
    /// Gets the member a viewer opens first; null where the portfolio names none, or one it does not hold.
    /// </summary>
    public PdfPortfolioMember? InitialMember { get; internal init; }

    /// <summary>
    /// Gets the folders at the top, by name. The one folder that holds them all, which the file writes and which stands for the
    /// portfolio itself, is not one of them: a member it holds directly is in no folder.
    /// </summary>
    public IReadOnlyList<PdfPortfolioFolder> Folders { get; internal init; } = [];

    /// <summary>
    /// Gets every member in the collection's order: those in no folder, then each folder's own and those of the folders below
    /// it, the folders by name; within a folder, by <see cref="Sort"/>, a member that gives nothing for a field after those that
    /// do, and members it does not tell apart in the order of their keys.
    /// </summary>
    /// <remarks>Texts and names compare by their characters, whatever their case, and by no language's rules, so that the order is the same everywhere.</remarks>
    public IReadOnlyList<PdfPortfolioMember> Members { get; internal init; } = [];

    /// <summary>Gets what it holds, as <see cref="PdfReaderLimits.MaxPortfolioLength"/> counts it.</summary>
    internal long Weight { get; init; }
}
