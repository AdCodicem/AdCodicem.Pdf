namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Makes the rows of a table higher, for a cell that takes many or for the table (CSS Tables 3, section 4.6), as browsers do: what Chromium does was measured.</summary>
internal static class RowHeights
{
    /// <summary>What is shared between rows.</summary>
    private enum Kind
    {
        /// <summary>The rows, other than the first, that a cell going on in the next starts in.</summary>
        Starting,

        /// <summary>Those that have some height, and are given none.</summary>
        Free,

        /// <summary>Those that have none, and are given none.</summary>
        Empty,

        /// <summary>Those that have some height.</summary>
        Full,

        /// <summary>All.</summary>
        Any,

        /// <summary>The last.</summary>
        Last,
    }

    /// <summary>Makes the rows of a cell as high as it is.</summary>
    /// <param name="rows">The rows.</param>
    /// <param name="height">The height of the cell, without what is between its rows.</param>
    internal static void Suit(Span<RowSize> rows, LayoutUnit height)
    {
        var extra = height - SumOf(rows);

        if (extra > LayoutUnit.Zero)
        {
            Share(rows, extra, [Kind.Starting, Kind.Free, Kind.Full, Kind.Last], sharesAside: false);
        }
    }

    /// <summary>Makes the rows of a table as high as it is.</summary>
    /// <param name="rows">All its rows.</param>
    /// <param name="height">Its height, without its border, its padding and what is between its rows.</param>
    /// <param name="whole">What the shares the rows ask for are of.</param>
    internal static void Fill(Span<RowSize> rows, LayoutUnit height, LayoutUnit whole)
    {
        var extra = height - SumOf(rows);

        if (extra <= LayoutUnit.Zero)
        {
            return;
        }

        extra -= ShareAsked(rows, extra, whole);

        if (extra > LayoutUnit.Zero)
        {
            Share(rows, extra, [Kind.Free, Kind.Empty, Kind.Full, Kind.Any], sharesAside: true);
        }
    }

    /// <summary>Gives the rows that ask for a share of the table what they lack of it, and no more in all than a whole.</summary>
    /// <returns>What they took.</returns>
    private static LayoutUnit ShareAsked(Span<RowSize> rows, LayoutUnit extra, LayoutUnit whole)
    {
        var left = 100.0;
        var lacking = 0.0;

        for (var index = 0; index < rows.Length; index++)
        {
            if (rows[index].Share is { } share)
            {
                rows[index] = rows[index] with { Share = Math.Min(share, left) };
                left = Math.Max(left - share, 0);
                lacking += LackOf(rows[index]);
            }
        }

        var part = Math.Min(extra.Pixels / lacking, 1);
        var taken = LayoutUnit.Zero;

        for (var index = 0; index < rows.Length; index++)
        {
            var more = LayoutUnit.Of(LackOf(rows[index]) * part);
            rows[index] = Higher(rows[index], more);
            taken += more;
        }

        return taken;

        double LackOf(in RowSize row) => Math.Max((whole.Pixels * (row.Share ?? 0) / 100) - row.Height.Pixels, 0);
    }

    /// <summary>Shares a height between the rows of the first kind there is, as they are high.</summary>
    private static void Share(Span<RowSize> rows, LayoutUnit extra, ReadOnlySpan<Kind> kinds, bool sharesAside)
    {
        foreach (var kind in kinds)
        {
            var (count, sum, last) = (0, 0.0, 0);

            for (var index = 0; index < rows.Length; index++)
            {
                if (Is(kind, rows, index, sharesAside))
                {
                    (count, sum, last) = (count + 1, sum + rows[index].Height.Pixels, index);
                }
            }

            if (count == 0)
            {
                continue;
            }

            var left = extra;

            for (var index = 0; index < last; index++)
            {
                if (Is(kind, rows, index, sharesAside))
                {
                    var more = LayoutUnit.Of(extra.Pixels * (sum > 0 ? rows[index].Height.Pixels / sum : 1.0 / count));
                    rows[index] = Higher(rows[index], more);
                    left -= more;
                }
            }

            rows[last] = Higher(rows[last], left);

            return;
        }
    }

    private static bool Is(Kind kind, ReadOnlySpan<RowSize> rows, int index, bool sharesAside)
    {
        ref readonly var row = ref rows[index];
        var isHigh = row.Height > LayoutUnit.Zero;

        // A height asked for in shares is none that is given, and no share of a height that is not known is anything.
        var isFree = (row.Share is not null || !row.IsGiven) && !(sharesAside && row.Share is not null);

        return kind switch
        {
            Kind.Starting => index > 0 && row.StartsCells,
            Kind.Free => isHigh && isFree,
            Kind.Empty => !isHigh && isFree,
            Kind.Full => isHigh,
            Kind.Any => true,
            _ => index == rows.Length - 1,
        };
    }

    private static RowSize Higher(in RowSize row, LayoutUnit more) => row with { Height = row.Height + more };

    private static LayoutUnit SumOf(ReadOnlySpan<RowSize> rows)
    {
        var sum = LayoutUnit.Zero;

        foreach (ref readonly var row in rows)
        {
            sum += row.Height;
        }

        return sum;
    }
}
