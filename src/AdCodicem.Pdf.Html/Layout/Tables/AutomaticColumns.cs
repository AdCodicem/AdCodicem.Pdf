using System.Runtime.InteropServices;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Columns as wide as what their cells hold asks for (<c>table-layout: auto</c>).</summary>
/// <remarks>
/// The specification leaves the layout open (CSS 2.2, section 17.5.2.2), and the draft of CSS Tables 3 writes what browsers do. Where it says less than they do, what
/// Chromium does was measured.
/// </remarks>
/// <param name="count">How many columns there are.</param>
/// <param name="spacing">What is between two columns, before the first and after the last.</param>
internal sealed class AutomaticColumns(int count, LayoutUnit spacing) : ColumnWidths(count, spacing)
{
    private readonly Column[] _columns = new Column[count];

    /// <summary>What the cells that take many columns ask for, one demand for all those that take the same: one more for those of a given width, which spare other columns. A place is how many, then the first.</summary>
    private readonly Dictionary<(long Place, bool IsGiven), ColumnDemand> _spans = new(SeededComparer.Instance);

    private bool _isComplete;

    /// <inheritdoc/>
    protected override int UsedCount => _columns.Count(static column => column.IsUsed);

    /// <inheritdoc/>
    internal override void AddColumns(int start, int span, in ColumnDemand demand)
    {
        if (!demand.IsGiven && demand.Share is null && demand.Least == LayoutUnit.Zero)
        {
            return;
        }

        foreach (ref var column in _columns.AsSpan(start, span))
        {
            column.Add(demand);
        }
    }

    /// <inheritdoc/>
    internal override void AddCell(int start, int span, in ColumnDemand demand)
    {
        if (span == 1)
        {
            _columns[start].Add(demand);

            return;
        }

        _columns[start].IsUsed = true;
        ref var known = ref CollectionsMarshal.GetValueRefOrAddDefault(_spans, (((long)span << 32) | (uint)start, demand.IsGiven), out var isKnown);
        known = isKnown ? known.With(demand) : demand;
    }

    /// <inheritdoc/>
    internal override IntrinsicSizes Measure(bool holdsShares = true)
    {
        Complete();
        double least = 0, most = 0, rest = 0, shares = 0, largest = 0;

        foreach (ref readonly var column in _columns.AsSpan())
        {
            least += column.Least;
            most += column.Most;

            if (column.Share is { } share)
            {
                shares += share;

                // The table of which its share is as wide as it asks for.
                largest = column.Most > 0 ? Math.Max(largest, column.Most * 100 / share) : largest;
            }
            else
            {
                rest += column.Most;
            }
        }

        largest = !holdsShares ? 0 : rest > 0 ? Math.Max(largest, rest * 100 / Math.Max(100 - shares, 0)) : largest;
        var used = UsedCount;
        var between = used == 0 ? 0 : Spacing.Pixels * (used + 1);

        return new IntrinsicSizes(LayoutUnit.Of(least + between), LayoutUnit.Of(Math.Max(most, largest) + between));
    }

    /// <inheritdoc/>
    protected override bool IsUsed(int column) => _columns[column].IsUsed;

    /// <inheritdoc/>
    protected override void Share(double width, Span<double> widths)
    {
        Complete();
        Share(width, _columns, sparesGiven: false, widths);
    }

    /// <summary>Has the columns suit the cells that take many of them, and no more than all of the table be asked for.</summary>
    private void Complete()
    {
        if (_isComplete)
        {
            return;
        }

        _isComplete = true;
        var widths = new double[_spans.Keys.Select(static cell => (int)(cell.Place >> 32)).DefaultIfEmpty().Max()];

        // The narrow ones first: what they come to is there for those around them.
        foreach (var ((place, _), demand) in _spans.OrderBy(static cell => cell.Key))
        {
            var (start, span) = ((int)place, (int)(place >> 32));
            Spread(demand, _columns.AsSpan(start, span), widths.AsSpan(0, span));
        }

        var left = 100.0;

        foreach (ref var column in _columns.AsSpan())
        {
            if (column.Share is { } share)
            {
                column.Share = Math.Min(share, left);
                left -= column.Share.Value;
            }
        }
    }

    /// <summary>Has columns suit a cell that takes them all.</summary>
    private void Spread(in ColumnDemand demand, Span<Column> columns, Span<double> widths)
    {
        var used = 0;
        var (isAnyFree, isAnyGiven) = (demand.IsGiven, false);

        foreach (ref readonly var column in columns)
        {
            used += column.IsUsed ? 1 : 0;
            isAnyFree |= column is { IsUsed: true, IsGiven: false, Share: null };
            isAnyGiven |= column is { IsGiven: true, Share: null };
        }

        if (demand.Share is { } share)
        {
            SpreadShare(share, columns);
        }

        var between = Spacing.Pixels * (used - 1);
        Share(Math.Max(demand.Least.Pixels - between, 0), columns, sparesGiven: false, widths);

        // What it asks for at most is found from what the columns were before.
        Span<double> least = widths.Length <= 64 ? stackalloc double[widths.Length] : new double[widths.Length];
        widths.CopyTo(least);

        if (isAnyFree || !isAnyGiven)
        {
            Share(Math.Max(demand.Most.Pixels - between, 0), columns, sparesGiven: !demand.IsGiven, widths);
        }

        for (var index = 0; index < columns.Length; index++)
        {
            ref var column = ref columns[index];
            column.Least = Math.Max(column.Least, least[index]);
            column.Most = Math.Max(Math.Max(column.Most, widths[index]), column.Least);
        }
    }

    /// <summary>Gives the columns that ask for no share what is left of the one a cell asks for.</summary>
    private static void SpreadShare(double share, Span<Column> columns)
    {
        double most = 0;
        var free = 0;

        foreach (ref readonly var column in columns)
        {
            share -= column.Share ?? 0;

            if (column is { IsUsed: true, Share: null })
            {
                most += column.Most;
                free++;
            }
        }

        if (share <= 0)
        {
            return;
        }

        for (var index = 0; index < columns.Length; index++)
        {
            ref var column = ref columns[index];

            if (column is { IsUsed: true, Share: null })
            {
                column.Share = share * (most > 0 ? column.Most / most : 1.0 / free);
            }
        }
    }

    /// <summary>
    /// Shares a width: each column has what it needs, then those that ask for a share get nearer to it, then those with a width to theirs, then the others to what
    /// they hold, each as far as there is for all of its kind. What is left goes to the last kind there is.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="columns">The columns.</param>
    /// <param name="sparesGiven">Whether those with a width are left with it, whatever is left.</param>
    /// <param name="widths">Receives the widths.</param>
    private static void Share(double width, ReadOnlySpan<Column> columns, bool sparesGiven, Span<double> widths)
    {
        var sums = default(Steps);
        var kinds = default(Kinds);

        foreach (ref readonly var column in columns)
        {
            if (column.IsUsed)
            {
                sums += column.StepsIn(width);
                kinds.Add(column);
            }
        }

        var step = width <= sums.Least ? 0 : width <= sums.Shares ? 1 : width <= sums.Given ? 2 : width <= sums.Most ? 3 : 4;
        var (from, to) = (sums[step - 1], sums[step]);
        var part = step is > 0 and < 4 ? (width - from) / (to - from) : 0;

        for (var index = 0; index < columns.Length; index++)
        {
            ref readonly var column = ref columns[index];

            if (!column.IsUsed)
            {
                widths[index] = 0;
                continue;
            }

            var steps = column.StepsIn(width);
            widths[index] = step < 4
                ? steps[step - 1] + ((steps[step] - steps[step - 1]) * part)
                : steps.Most + ((width - sums.Most) * kinds.PartOf(column, sparesGiven));
        }
    }

    /// <summary>A column.</summary>
    private struct Column
    {
        public double Least;
        public double Most;
        public double? Share;
        public bool IsGiven;

        /// <summary>Whether a cell starts in it, or it asks for something.</summary>
        public bool IsUsed;

        public void Add(in ColumnDemand demand)
        {
            var all = new ColumnDemand(LayoutUnit.Of(Least), LayoutUnit.Of(Most), Share, IsGiven).With(demand);
            (Least, Most, Share, IsGiven, IsUsed) = (all.Least.Pixels, all.Most.Pixels, all.Share, all.IsGiven, true);
        }

        /// <summary>Gives how wide it is at each step of a width that is shared.</summary>
        public readonly Steps StepsIn(double width)
        {
            if (Share is { } share)
            {
                var asked = Math.Max(Least, width * share / 100);

                return new Steps(Least, asked, asked, asked);
            }

            return new Steps(Least, Least, IsGiven ? Most : Least, Most);
        }
    }

    /// <summary>Widths, each no less than the one before.</summary>
    private readonly record struct Steps(double Least, double Shares, double Given, double Most)
    {
        /// <summary>Gets one of them, that before the first being the first.</summary>
        public double this[int step] => step switch
        {
            <= 0 => Least,
            1 => Shares,
            2 => Given,
            _ => Most,
        };

        public static Steps operator +(Steps one, Steps other) => new(one.Least + other.Least, one.Shares + other.Shares, one.Given + other.Given, one.Most + other.Most);
    }

    /// <summary>How many columns of each kind there are, and what they come to, for what is left of a width.</summary>
    private struct Kinds
    {
        private int _free;
        private int _given;
        private int _shares;
        private double _freeMost;
        private double _givenMost;
        private double _share;

        public void Add(in Column column)
        {
            if (column.Share is { } share)
            {
                _shares++;
                _share += share;
            }
            else if (column.IsGiven)
            {
                _given++;
                _givenMost += column.Most;
            }
            else
            {
                _free++;
                _freeMost += column.Most;
            }
        }

        public readonly double PartOf(in Column column, bool sparesGiven) => column switch
        {
            { Share: null, IsGiven: false } => Of(column.Most, _freeMost, _free),
            { Share: null } => _free > 0 || sparesGiven ? 0 : Of(column.Most, _givenMost, _given),
            { Share: { } share } => _free > 0 || (_given > 0 && !sparesGiven) ? 0 : Of(share, _share, _shares),
        };

        private static double Of(double one, double all, int count) => all > 0 ? one / all : 1.0 / count;
    }
}
