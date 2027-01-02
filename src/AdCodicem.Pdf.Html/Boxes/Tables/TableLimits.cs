using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>How much tables may have, and what is told where one has more.</summary>
/// <param name="MaxColumns">How many columns a table may have: those past them are left out.</param>
/// <param name="MaxSlots">How many places of the tables of a document, all together, may have no cell of their own: those that a cell of a row above goes through, and those that only a column is in. The rows past them are left out.</param>
/// <param name="TooWide">Called with the element of a table that has more columns.</param>
/// <param name="TooLong">Called with that of one whose rows are left out.</param>
internal sealed record TableLimits(int MaxColumns, int MaxSlots, Action<IElement> TooWide, Action<IElement> TooLong)
{
    /// <summary>Gets what bounds nothing.</summary>
    internal static TableLimits None { get; } = new(int.MaxValue, int.MaxValue, static _ => { }, static _ => { });
}
