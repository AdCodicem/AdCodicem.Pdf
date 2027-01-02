namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a cell, or a column, asks of the width of the columns it takes (CSS Tables 3, section 4.2), its border and its padding in.</summary>
/// <param name="Least">What it cannot do with less than.</param>
/// <param name="Most">What it takes where there is room: the width that is given, or that of what it holds.</param>
/// <param name="Share">The share of the table it asks for, in hundredths; null where it asks for none.</param>
/// <param name="IsGiven">Whether a width is given, which what it holds does not make longer than it has to.</param>
internal readonly record struct ColumnDemand(LayoutUnit Least, LayoutUnit Most, double? Share, bool IsGiven)
{
    /// <summary>Gives what two cells one under the other ask for.</summary>
    /// <param name="other">What the other asks for.</param>
    /// <returns>What suits both.</returns>
    internal ColumnDemand With(in ColumnDemand other)
    {
        var least = LayoutUnit.Longer(Least, other.Least);
        var most = IsGiven == other.IsGiven ? LayoutUnit.Longer(Most, other.Most) : IsGiven ? Most : other.Most;

        return new ColumnDemand(
            least,
            LayoutUnit.Longer(least, most),
            Share is { } one && other.Share is { } two ? Math.Max(one, two) : Share ?? other.Share,
            IsGiven || other.IsGiven);
    }
}
