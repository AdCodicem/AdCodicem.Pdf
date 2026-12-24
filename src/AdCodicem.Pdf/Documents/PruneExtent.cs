using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>How far the pages of a part left unused resources behind (<see cref="PdfResourceUsage"/>) when it was measured.</summary>
/// <param name="Pages">How many of its first pages did.</param>
/// <param name="Why">What ended it there, in words.</param>
/// <param name="Id">The object that did, if one.</param>
internal sealed record PruneExtent(int Pages, string Why, PdfObjectId? Id)
{
    /// <summary>Every page did, and the part was measured to its end: writing it searches no more than that.</summary>
    public static readonly PruneExtent Whole = new(int.MaxValue, "nothing ended it", null);
}
