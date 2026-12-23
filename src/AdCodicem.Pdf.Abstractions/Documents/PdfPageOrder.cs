namespace AdCodicem.Pdf.Documents;

/// <summary>
/// In which order a document made of parts lists their pages (<see cref="PdfAssemblyOptions.PageOrder"/>): one part after the
/// other (<see cref="PdfSequentialPageOrder"/>), groups of each in turn (<see cref="PdfCollatedPageOrder"/>), or the fronts and
/// the backs of sheets scanned one side at a time (<see cref="PdfDuplexPageOrder"/>). Immutable.
/// </summary>
/// <remarks>
/// Only the pages' places change: what the parts bring — outlines, labels, fields, structure — is merged as for parts that
/// follow one another, each page keeping its own.
/// </remarks>
public closed record PdfPageOrder
{
    /// <summary>Gets the order that lists each part's pages after those of the part before it. The default.</summary>
    public static PdfSequentialPageOrder Sequential { get; } = new();

    /// <summary>Gives the order that takes <paramref name="groupSize"/> pages of each part in turn.</summary>
    /// <param name="groupSize">How many pages of a part come before the next part's turn.</param>
    /// <returns>The order.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="groupSize"/> is less than 1.</exception>
    public static PdfCollatedPageOrder Collate(int groupSize = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(groupSize, 1);
        return new PdfCollatedPageOrder(groupSize);
    }

    /// <summary>Gives the order of a two-sided document scanned one side at a time, the fronts then the backs.</summary>
    /// <param name="reverseBacks">
    /// Whether the backs were scanned from the last sheet to the first, as a feeder gives them when the pile is turned over: the
    /// default.
    /// </param>
    /// <returns>The order, which an assembly of any other number of parts than two refuses.</returns>
    public static PdfDuplexPageOrder Duplex(bool reverseBacks = true) => new(reverseBacks);
}
