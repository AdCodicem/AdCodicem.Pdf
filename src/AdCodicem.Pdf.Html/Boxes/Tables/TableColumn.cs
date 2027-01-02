using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Columns side by side that one <c>col</c> speaks of, or a <c>colgroup</c> that has none.</summary>
/// <param name="Start">The first.</param>
/// <param name="Count">How many.</param>
/// <param name="Style">Their style; null where the group alone speaks of them.</param>
/// <param name="Group">The group they are in; null where they are in none.</param>
internal readonly record struct TableColumn(int Start, int Count, ComputedStyle? Style, TableColumnGroup? Group)
{
    /// <summary>Gets the column after the last.</summary>
    internal int End => Start + Count;
}

/// <summary>A group of columns.</summary>
/// <param name="Style">Its style.</param>
/// <param name="Start">Its first column.</param>
/// <param name="Count">How many it has.</param>
internal sealed record TableColumnGroup(ComputedStyle Style, int Start, int Count);
