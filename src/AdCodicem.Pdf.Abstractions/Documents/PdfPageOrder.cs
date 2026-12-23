namespace AdCodicem.Pdf.Documents;

/// <summary>
/// In which order a document made of parts lists their pages (<see cref="PdfAssemblyOptions.PageOrder"/>): one part after the
/// other, groups of each in turn, or the fronts and the backs of sheets scanned one side at a time. Immutable.
/// </summary>
/// <remarks>
/// Only the pages' places change: what the parts bring — outlines, labels, fields, structure — is merged as for parts that
/// follow one another, each page keeping its own.
/// </remarks>
public sealed record PdfPageOrder
{
    private PdfPageOrder(PdfPageOrderKind kind, int groupSize, bool reverseBacks)
    {
        Kind = kind;
        GroupSize = groupSize;
        ReverseBacks = reverseBacks;
    }

    /// <summary>Gets the order that lists each part's pages after those of the part before it. The default.</summary>
    public static PdfPageOrder Sequential { get; } = new(PdfPageOrderKind.Sequential, 1, false);

    /// <summary>Gets which order this is.</summary>
    public PdfPageOrderKind Kind { get; }

    /// <summary>Gets how many pages of a part come before the next part's turn; 1 but where <see cref="Collate"/> gives another.</summary>
    public int GroupSize { get; }

    /// <summary>Gets a value indicating whether <see cref="Duplex"/> takes the backs from the last to the first; false for the other orders.</summary>
    public bool ReverseBacks { get; }

    /// <summary>
    /// Gives the order that takes <paramref name="groupSize"/> pages of each part in turn. A part that runs out is passed over,
    /// the others going on, and the report says that the counts differ (<see cref="PdfOperationCode.PageCountsUneven"/>).
    /// </summary>
    /// <param name="groupSize">How many pages of a part come before the next part's turn.</param>
    /// <returns>The order.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="groupSize"/> is less than 1.</exception>
    public static PdfPageOrder Collate(int groupSize = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(groupSize, 1);
        return new PdfPageOrder(PdfPageOrderKind.Collate, groupSize, false);
    }

    /// <summary>
    /// Gives the order of a two-sided document scanned one side at a time: the fronts, the first of two parts, each followed by
    /// its back, from the second. Where one part has more pages, they come last, and the report says so
    /// (<see cref="PdfOperationCode.PageCountsUneven"/>).
    /// </summary>
    /// <param name="reverseBacks">
    /// Whether the backs were scanned from the last sheet to the first, as a feeder gives them when the pile is turned over: the
    /// default.
    /// </param>
    /// <returns>The order, which an assembly of any other number of parts refuses.</returns>
    public static PdfPageOrder Duplex(bool reverseBacks = true) => new(PdfPageOrderKind.Duplex, 1, reverseBacks);
}
