namespace AdCodicem.Pdf.Html.Style;

/// <summary>Numbers that follow each other, which a counter style writes (CSS Counter Styles 3, section 3.5).</summary>
/// <param name="Least">The least.</param>
/// <param name="Most">The most.</param>
internal readonly record struct CounterRange(int Least, int Most)
{
    /// <summary>Gets every number.</summary>
    internal static CounterRange All => new(int.MinValue, int.MaxValue);

    /// <summary>Gets zero and the numbers above.</summary>
    internal static CounterRange NotNegative => new(0, int.MaxValue);

    /// <summary>Gets the numbers above zero.</summary>
    internal static CounterRange Positive => new(1, int.MaxValue);

    /// <summary>Puts ranges in order, those that touch in one, so that a number is looked for in few steps however many a style has.</summary>
    /// <param name="ranges">The ranges.</param>
    /// <returns>The ranges, from the least numbers.</returns>
    internal static CounterRange[] Merge(List<CounterRange> ranges)
    {
        List<CounterRange> joined = [];

        foreach (var range in ranges.OrderBy(range => range.Least))
        {
            if (joined is [.., var last] && last.Most >= range.Least)
            {
                joined[^1] = last with { Most = Math.Max(last.Most, range.Most) };
            }
            else
            {
                joined.Add(range);
            }
        }

        return [.. joined];
    }

    /// <summary>Gives whether a number is in one of several ranges.</summary>
    /// <param name="ranges">The ranges, as <see cref="Merge"/> gives them.</param>
    /// <param name="value">The number.</param>
    /// <returns>Whether it is.</returns>
    internal static bool AnyHas(CounterRange[] ranges, int value)
    {
        var (low, high) = (0, ranges.Length);

        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = ranges[middle].Most < value ? (middle + 1, high) : (low, middle);
        }

        return low < ranges.Length && ranges[low].Least <= value;
    }
}
