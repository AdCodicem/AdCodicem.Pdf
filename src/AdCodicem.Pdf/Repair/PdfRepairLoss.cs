namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Something a repair lost, or found already lost: loss is never implicit (ADR 62). A page whose content could not be
/// recovered is reported as such, never written blank in silence.
/// </summary>
public sealed class PdfRepairLoss
{
    internal PdfRepairLoss(PdfRepairLossKind kind, string description, long? position = null, int? pageIndex = null)
    {
        Kind = kind;
        Description = description;
        Position = position;
        PageIndex = pageIndex;
    }

    /// <summary>Gets what was lost.</summary>
    public PdfRepairLossKind Kind { get; }

    /// <summary>Gets what was lost and where, in English, for people: it may be reworded.</summary>
    public string Description { get; }

    /// <summary>Gets the byte offset in the damaged file the loss relates to, or null when it relates to no position.</summary>
    public long? Position { get; }

    /// <summary>
    /// Gets the zero-based index of the page whose content the loss touches — its content stream cut short, not decoding, or
    /// named by a reference to nothing, a resource it draws with likewise; for a page a new root gathers, the file having lost
    /// its page tree's, the index that root gives it —, or the first page a kid of the page tree held
    /// that the tree derived again leaves out, as the damaged document's page tree lists its pages — a kid that names no page
    /// counted as one, a page or a node listed again counted again —, a content stream several pages draw counted on the
    /// first; null when the loss touches no single page.
    /// </summary>
    public int? PageIndex { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Kind}: {Description}";
}
