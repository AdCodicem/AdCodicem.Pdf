namespace AdCodicem.Pdf.IO;

/// <summary>Where the trailers a rebuild merges lie, as the scan for objects meets them, and where the classic tables start.</summary>
/// <param name="sectionBound">
/// How many sections a rebuild reads for what later updates deleted (<see cref="Documents.PdfReaderLimits.MaxXRefSectionCount"/>):
/// <see cref="Tables"/> keeps the newest of them and one more at least, twice as many at most.
/// </param>
internal sealed class ScannedTrailers(int sectionBound)
{
    /// <summary>How many of the newest tables <see cref="Tables"/> keeps at least: the bound's, and the newest it leaves out.</summary>
    private readonly long _tablesKept = (long)sectionBound + 1;

    /// <summary>Gets where the dictionary after each <c>trailer</c> keyword starts: right past the keyword.</summary>
    public List<long> Keywords { get; } = [];

    /// <summary>Gets where the header of each cross-reference stream starts.</summary>
    public List<long> Streams { get; } = [];

    /// <summary>
    /// Gets where the <c>xref</c> keyword of each classic table starts, in the order of the file: the newest the bound reads
    /// and the newest it leaves out at least, twice as many at most — the older ones are let go in halves as the scan meets
    /// more (<see cref="AddTable"/>), so that a file of keywords by the million keeps at most 32 KB of them at the default
    /// bound, in a list trimmed once the scan ends.
    /// </summary>
    public List<long> Tables { get; } = [];

    /// <summary>Notes the <c>xref</c> keyword the scan met at <paramref name="position"/>, past every one it noted before.</summary>
    public void AddTable(long position)
    {
        if (Tables.Count == 2 * _tablesKept)
        {
            Tables.RemoveRange(0, (int)_tablesKept);
        }

        Tables.Add(position);
    }
}
