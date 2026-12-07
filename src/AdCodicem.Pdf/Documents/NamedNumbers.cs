namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The object numbers a file names, as <see cref="ReferencedNumbers.Scan"/> found them: what new objects are numbered from,
/// and the numbers they skip (#654, #662).
/// </summary>
/// <param name="Highest">The highest number counted: new numbers start above it.</param>
/// <param name="LeftOutFrom">The least number named past the window; <see cref="long.MaxValue"/> for none.</param>
/// <param name="LeftOutTo">The highest number named past the window; 0 for none.</param>
internal readonly record struct NamedNumbers(long Highest, long LeftOutFrom = long.MaxValue, long LeftOutTo = 0)
{
    /// <summary>
    /// Gives the number to give for <paramref name="candidate"/>, the next one up: past the highest number left out when it
    /// lies among those left out, so that no number the file names is given — the range is skipped whole, since the numbers
    /// inside it the file names are not kept.
    /// </summary>
    public long Next(long candidate) => candidate >= LeftOutFrom && candidate <= LeftOutTo ? LeftOutTo + 1L : candidate;
}
