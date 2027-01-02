namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Columns whose widths what they hold has no part in (<c>table-layout: fixed</c>; CSS 2.2, section 17.5.2.1): those asked for by the columns, then by the cells of the first row.</summary>
/// <param name="count">How many columns there are.</param>
/// <param name="spacing">What is between two columns, before the first and after the last.</param>
/// <param name="isShare">Whether the table asks for a share of what it is in, which it then has be as wide as can be.</param>
internal sealed class FixedColumns(int count, LayoutUnit spacing, bool isShare) : ColumnWidths(count, spacing)
{
    /// <summary>What each has: a width; or a share, and what comes on top of it; or neither.</summary>
    private readonly (double? Width, double? Share, double More)[] _columns = new (double?, double?, double)[count];

    /// <inheritdoc/>
    protected override int UsedCount => Count;

    /// <inheritdoc/>
    internal override void AddColumns(int start, int span, in ColumnDemand demand)
    {
        if (demand.IsGiven || demand.Share is not null)
        {
            _columns.AsSpan(start, span).Fill((demand.IsGiven ? demand.Most.Pixels : null, demand.IsGiven ? null : demand.Share, 0));
        }
    }

    /// <summary>Takes what a cell of the first row asks for. What it needs comes on top of a share: its border and its padding, where its width is that of what it holds.</summary>
    /// <inheritdoc/>
    internal override void AddCell(int start, int span, in ColumnDemand demand)
    {
        (double?, double?, double) each = demand.IsGiven
            ? (Math.Max(demand.Most.Pixels - (Spacing.Pixels * (span - 1)), 0) / span, null, 0)
            : (null, demand.Share / span, demand.Least.Pixels / span);

        foreach (ref var column in _columns.AsSpan(start, span))
        {
            column = column is (null, null, _) ? each : column;
        }
    }

    /// <inheritdoc/>
    internal override IntrinsicSizes Measure(bool holdsShares = true)
    {
        var least = LayoutUnit.Of(_columns.Sum(static column => column.Width ?? 0) + (Count == 0 ? 0 : Spacing.Pixels * (Count + 1)));

        return new IntrinsicSizes(least, isShare ? LayoutUnit.Max : least);
    }

    /// <inheritdoc/>
    protected override bool IsUsed(int column) => true;

    /// <inheritdoc/>
    protected override void Share(double width, Span<double> widths)
    {
        double given = 0, shares = 0;
        int free = 0, owners = 0;

        foreach (var (own, share, more) in _columns)
        {
            owners += own is null ? 0 : 1;
            given += own ?? 0;
            shares += share is null ? 0 : AskedFor(share.Value, more);
            free += own is null && share is null ? 1 : 0;
        }

        // What is asked for in shares is held to what the widths leave.
        var shared = Math.Min(shares, Math.Max(width - given, 0));
        var left = Math.Max(width - given - shared, 0);

        for (var index = 0; index < widths.Length; index++)
        {
            widths[index] = _columns[index] switch
            {
                (Width: { } own, _, _) => free > 0 ? own : given > 0 ? own * (given + left) / given : shares > 0 ? 0 : left / owners,
                (_, Share: { } share, var more) => shares <= 0 ? 0 : AskedFor(share, more) / shares * (free > 0 || given > 0 ? shared : shared + left),
                _ => left / free,
            };
        }

        double AskedFor(double share, double more) => (width * share / 100) + more;
    }
}
