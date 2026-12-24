namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where a split starts each part (<see cref="PdfSplitOptions.Strategy"/>): at the pages the caller names
/// (<see cref="PdfRangeSplitStrategy"/>), every so many pages (<see cref="PdfPageCountSplitStrategy"/>), where the page
/// labels change (<see cref="PdfLabelSplitStrategy"/>), where the bookmarks lead (<see cref="PdfOutlineSplitStrategy"/>),
/// before a part is too long a file (<see cref="PdfSizeSplitStrategy"/>), or after a page that separates two documents
/// (<see cref="PdfSeparatorSplitStrategy"/>). Immutable.
/// </summary>
/// <remarks>
/// Under every strategy but the ranges, a page object the page tree lists again starts another part where the part before
/// holds it already (<see cref="PdfOperationCode.PageRepeated"/>); a range that names one twice is refused.
/// </remarks>
public closed record PdfSplitStrategy
{
    /// <summary>Gives the strategy that makes a part of each of <paramref name="selections"/>, in order.</summary>
    /// <param name="selections">
    /// The pages of each part, one part at least. A page may be in several parts, or in none, which the plan's report says.
    /// </param>
    /// <returns>The strategy.</returns>
    /// <exception cref="ArgumentException"><paramref name="selections"/> is empty.</exception>
    /// <exception cref="ArgumentNullException">A selection is null.</exception>
    public static PdfRangeSplitStrategy ByRanges(params ReadOnlySpan<PdfPageSelection> selections)
    {
        if (selections.IsEmpty)
        {
            throw new ArgumentException("No selection is given: a split by ranges makes a part of each, one at least.", nameof(selections));
        }

        foreach (var selection in selections)
        {
            ArgumentNullException.ThrowIfNull(selection, nameof(selections));
        }

        return new PdfRangeSplitStrategy(selections.ToArray());
    }

    /// <summary>Gives the strategy that starts a part every <paramref name="pagesPerPart"/> pages; the last may be shorter.</summary>
    /// <param name="pagesPerPart">How many pages each part has.</param>
    /// <returns>The strategy.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pagesPerPart"/> is less than 1.</exception>
    public static PdfPageCountSplitStrategy ByPageCount(int pagesPerPart)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pagesPerPart, 1);
        return new PdfPageCountSplitStrategy(pagesPerPart);
    }

    /// <summary>Gives the strategy that starts a part wherever the style or the prefix of the page labels changes.</summary>
    /// <returns>The strategy.</returns>
    public static PdfLabelSplitStrategy ByLabels() => PdfLabelSplitStrategy.Instance;

    /// <summary>Gives the strategy that puts in each part the pages a file of <paramref name="maxPartLength"/> bytes holds.</summary>
    /// <param name="maxPartLength">How many bytes each part's file has at most, unless it is of one page.</param>
    /// <returns>The strategy.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxPartLength"/> is less than 1.</exception>
    public static PdfSizeSplitStrategy BySize(long maxPartLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPartLength, 1);
        return new PdfSizeSplitStrategy(maxPartLength);
    }

    /// <summary>Gives the strategy that starts a part at each page a bookmark of <paramref name="level"/> leads to.</summary>
    /// <param name="level">The level of the bookmarks, counted from 1, the top one, the default.</param>
    /// <returns>The strategy.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is less than 1.</exception>
    public static PdfOutlineSplitStrategy ByOutline(int level = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        return new PdfOutlineSplitStrategy(level);
    }

    /// <summary>Gives the strategy that starts a part after each page blank by its content.</summary>
    /// <returns>The strategy.</returns>
    public static PdfSeparatorSplitStrategy BySeparator() => new(new PdfBlankPageSeparator());

    /// <summary>Gives the strategy that starts a part after each page <paramref name="isSeparator"/> takes for a separator.</summary>
    /// <param name="isSeparator">
    /// Gives whether a page is a separator. The analysis calls it once for each page, in order, on its own thread. It may read the
    /// document, and must not edit it. What it throws ends the analysis, and reaches the caller as it is.
    /// </param>
    /// <returns>The strategy.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="isSeparator"/> is null.</exception>
    public static PdfSeparatorSplitStrategy BySeparator(Func<PdfPage, bool> isSeparator)
    {
        ArgumentNullException.ThrowIfNull(isSeparator);
        return new PdfSeparatorSplitStrategy(new PdfChosenPageSeparator(isSeparator));
    }
}
