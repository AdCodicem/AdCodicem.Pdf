namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Finds where the parts of a split by size end: each takes the pages that fit by estimate and is measured, then gives pages
/// back to the next one while it is too long, or takes more where it is far too short.
/// </summary>
/// <remarks>
/// <para>
/// A part too long gives back the pages that cover what is too much, one at least; a part less than nine tenths full takes
/// those that would fill it: the measures say how many bytes an estimated byte comes to. The third time a part is too long, or
/// where it is past twice the bound, so that how much is too much is not known, what is tried is halfway to the longest part
/// known to fit. A part of <c>n</c> pages is thus measured <c>HalvedFrom + MostGrowths + 1 + log2(n)</c> times at most,
/// and a measure writes twice the bound at most.
/// </para>
/// <para>
/// What the estimate missed of a part — the catalog, what the pages have in common, copies of one resource the writer keeps
/// once, how far values compress — is taken into account for the next one, whose first measure then mostly fits.
/// </para>
/// </remarks>
/// <param name="count">How many pages the document has.</param>
/// <param name="most">How many bytes a part has at most.</param>
/// <param name="lengths">Estimates what each page adds to a part.</param>
/// <param name="measure">
/// Writes the pages from the first given up to the second, excluded, as the part of the index given, and gives its length, or a
/// longer one than the last value given where it is past that.
/// </param>
internal sealed class SplitPacker(int count, long most, PageLengths lengths, Func<int, int, int, long, long> measure)
{
    /// <summary>The failure, of those whose excess is known, from which what is tried is halfway to what fits.</summary>
    internal const int HalvedFrom = 3;

    /// <summary>How many times a part that fits is tried longer.</summary>
    internal const int MostGrowths = 3;

    /// <summary>The fewest bytes an estimated byte is taken for when a part starts: a part's first pages are then few times too many at worst.</summary>
    private const double LeastSlope = 1.0 / 64;

    /// <summary>The estimated length of the part's first pages: of none, of one, and so on, as far as they were looked at.</summary>
    private readonly List<double> _sums = [];

    /// <summary>What a part comes to: so many bytes, and so many for each estimated one.</summary>
    private (double Fixed, double Slope) _line = (0, 1);

    /// <summary>Gets what gives, by the page a part starts with, the page it ends before at the latest: the end of the document by default.</summary>
    public Func<int, int> End { get; init; } = _ => count;

    /// <summary>Gets whether the whole document is tried first: its file is no longer than a part may be.</summary>
    public bool WholeFirst { get; init; }

    /// <summary>Gives the pages of each part, the first and the one after the last, and whether the part is longer than the bound.</summary>
    public IEnumerable<(int Start, int End, bool Over)> Pack()
    {
        var part = 0;

        for (var start = 0; start < count; part++)
        {
            var fits = Longest(start, part);
            var end = start + Math.Max(1, fits);
            yield return (start, end, fits == 0);
            start = end;
        }
    }

    /// <summary>Gives how many pages from <paramref name="start"/> on part <paramref name="part"/> has: 0 where one alone is too long.</summary>
    private int Longest(int start, int part)
    {
        var twice = most > long.MaxValue / 2 ? long.MaxValue : most * 2;
        lengths.Start();
        _sums.Clear();
        _sums.Add(0);

        // The longest part known to fit, and the shortest known not to.
        var (fits, over) = (0, End(start) - start + 1);
        var (failed, grown) = (0, 0);
        (double Estimated, double Measured)? before = null;
        var line = _line;
        var tried = Fitting(start, WholeFirst && part == 0 ? double.PositiveInfinity : (most - _line.Fixed) / _line.Slope, 1, over - 1);

        while (true)
        {
            // A page alone is not cut: that it is too long is all there is to know.
            var measured = measure(start, start + tried, part, tried == 1 ? most : twice);
            var estimated = _sums[tried];
            var known = measured <= twice;
            double? slope = null;

            if (known)
            {
                if (before is { } other && (measured - other.Measured) / (estimated - other.Estimated) is > 0 and < double.PositiveInfinity and var between)
                {
                    slope = between;
                }

                // What one measure tells is taken for the fixed part; nothing is fixed that would double what a part tries.
                var steep = Math.Max(LeastSlope, slope ?? line.Slope);
                line = (Math.Max(-most, measured - (steep * estimated)), steep);
                before = (estimated, measured);
            }

            if (measured <= most)
            {
                fits = tried;

                if (measured >= most * 0.9 || grown++ == MostGrowths)
                {
                    break;
                }

                // A little under the bound, so that it need not be tried again.
                tried = Fitting(start, estimated + (((most * 0.95) - measured) / (slope ?? (Math.Max(1, measured) / estimated))), fits, over - 1);

                // The page after may hold a copy of what the part has already, which only a measure tells.
                if (tried == fits && measured < most * 0.75)
                {
                    tried = Math.Min(fits + 1, over - 1);
                }
            }
            else
            {
                over = tried;

                tried = known && ++failed < HalvedFrom
                    ? Fitting(start, estimated - ((measured - most) / (slope ?? Math.Max(1, measured / estimated))), fits, over - 1)
                    : (fits + over) / 2;
                tried = Math.Max(tried, Math.Min(fits + 1, over - 1));
            }

            if (tried == fits)
            {
                break;
            }
        }

        _line = line;
        return fits;
    }

    /// <summary>
    /// Gives how many pages from <paramref name="start"/> on come to <paramref name="estimate"/> at most, no fewer than
    /// <paramref name="least"/> nor more than <paramref name="limit"/>.
    /// </summary>
    private int Fitting(int start, double estimate, int least, int limit)
    {
        var pages = Math.Min(least, limit);

        while (_sums.Count <= pages)
        {
            Look(start);
        }

        while (pages < limit)
        {
            if (_sums.Count == pages + 1)
            {
                Look(start);
            }

            if (_sums[pages + 1] > estimate)
            {
                break;
            }

            pages++;
        }

        return pages;
    }

    private void Look(int start) => _sums.Add(_sums[^1] + lengths.Add(start + _sums.Count - 1));
}
