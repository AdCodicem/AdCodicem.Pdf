namespace AdCodicem.Pdf.Html.Style;

/// <summary>A table that is filled for one element after the other.</summary>
internal static class ReusedTable
{
    /// <summary>The places a table keeps whatever it held: to empty so many takes no time.</summary>
    private const int Kept = 64;

    /// <summary>
    /// Empties a table for the next element, and gives back the room that the last one did not need: a table is emptied place by place, so that one element with
    /// very many entries would have each one after it pay for them.
    /// </summary>
    /// <typeparam name="TKey">What its entries are found by.</typeparam>
    /// <typeparam name="TValue">What they hold.</typeparam>
    /// <param name="table">The table.</param>
    internal static void Empty<TKey, TValue>(this Dictionary<TKey, TValue> table)
        where TKey : notnull
    {
        var isTooLarge = table.Capacity > Kept && table.Capacity / 8 > table.Count;
        table.Clear();

        if (isTooLarge)
        {
            table.TrimExcess();
        }
    }
}
