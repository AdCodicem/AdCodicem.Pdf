namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The widths of the columns of a table, whose cells are not kept: what they ask for is all there is of them (CSS Tables 3, section 4).</summary>
/// <param name="count">How many columns there are.</param>
/// <param name="spacing">What is between two columns, before the first and after the last.</param>
internal closed class ColumnWidths(int count, LayoutUnit spacing)
{
    /// <summary>Gets how many columns there are.</summary>
    internal int Count { get; } = count;

    /// <summary>Gets what is between two columns, before the first and after the last.</summary>
    internal LayoutUnit Spacing { get; } = spacing;

    /// <summary>Takes what columns ask for themselves.</summary>
    /// <param name="start">The first.</param>
    /// <param name="span">How many.</param>
    /// <param name="demand">What each asks for.</param>
    internal abstract void AddColumns(int start, int span, in ColumnDemand demand);

    /// <summary>Takes what a cell asks for.</summary>
    /// <param name="start">Its first column.</param>
    /// <param name="span">How many it takes.</param>
    /// <param name="demand">What it asks for.</param>
    internal abstract void AddCell(int start, int span, in ColumnDemand demand);

    /// <summary>Gives the widths of the table that depend on nothing around it, what is between its columns in.</summary>
    /// <param name="holdsShares">Whether a column that asks for a share makes the table as wide as what it is a share of.</param>
    /// <returns>The widths.</returns>
    internal abstract IntrinsicSizes Measure(bool holdsShares = true);

    /// <summary>Gives each column its width.</summary>
    /// <param name="width">The width of the table without its border and its padding: no less than the least of <see cref="Measure"/>.</param>
    /// <returns>The columns.</returns>
    internal ColumnPlaces PlacesFor(LayoutUnit width)
    {
        var used = UsedCount;
        var between = used == 0 ? 0 : Spacing.Pixels * (used + 1);
        var widths = new double[Count];
        Share(Math.Max(width.Pixels - between, 0), widths);

        var starts = new LayoutUnit[Count + 1];
        var at = used == 0 ? LayoutUnit.Zero : Spacing;
        var last = -1;
        var sum = 0.0;

        for (var column = 0; column < Count; column++)
        {
            starts[column] = at;
            sum += widths[column];

            if (IsUsed(column))
            {
                at += LayoutUnit.Of(widths[column]) + Spacing;
                last = column;
            }
        }

        // What the columns before lost to whole counts is the last one's.
        var left = last < 0 ? LayoutUnit.Zero : LayoutUnit.Of(sum + between) - at;

        for (var column = last + 1; column <= Count; column++)
        {
            starts[column] = at + left;
        }

        return new ColumnPlaces(starts, Spacing);
    }

    /// <summary>Gets how many columns have a width: one that no cell starts in, and that asks for nothing, is a part of the one before.</summary>
    protected abstract int UsedCount { get; }

    /// <summary>Gives whether a column has a width.</summary>
    /// <param name="column">The column.</param>
    /// <returns>Whether it has.</returns>
    protected abstract bool IsUsed(int column);

    /// <summary>Shares a width between the columns.</summary>
    /// <param name="width">The width, without what is between the columns.</param>
    /// <param name="widths">Receives those of the columns.</param>
    protected abstract void Share(double width, Span<double> widths);
}

/// <summary>Where the columns of a table are.</summary>
/// <param name="starts">Where each starts, from the left of the first; then where one after the last would.</param>
/// <param name="spacing">What is between two of them.</param>
internal sealed class ColumnPlaces(LayoutUnit[] starts, LayoutUnit spacing)
{
    /// <summary>Gives where a column starts.</summary>
    /// <param name="column">The column.</param>
    /// <returns>Where it does.</returns>
    internal LayoutUnit StartOf(int column) => starts[column];

    /// <summary>Gives the width of a cell.</summary>
    /// <param name="start">Its first column.</param>
    /// <param name="span">How many it takes.</param>
    /// <returns>The width.</returns>
    internal LayoutUnit WidthOf(int start, int span) => LayoutUnit.Longer(starts[start + span] - starts[start] - spacing, LayoutUnit.Zero);
}
