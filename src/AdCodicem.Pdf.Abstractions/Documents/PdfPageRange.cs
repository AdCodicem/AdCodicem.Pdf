namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A run of pages of one document, from <see cref="First"/> to <see cref="Last"/> inclusive, counted from 0: never empty, never
/// reversed.
/// </summary>
/// <remarks>Whether the document has those pages is for the operation that reads it to say.</remarks>
public readonly record struct PdfPageRange
{
    /// <summary>Initializes a range from <paramref name="first"/> to <paramref name="last"/>, both included.</summary>
    /// <param name="first">The range's first page.</param>
    /// <param name="last">The range's last page, <paramref name="first"/> or later.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="last"/> comes before <paramref name="first"/>, or is <see cref="int.MaxValue"/>, which no document's page
    /// count reaches past.
    /// </exception>
    public PdfPageRange(PdfPageIndex first, PdfPageIndex last)
    {
        if ((int)last < first)
        {
            throw new ArgumentOutOfRangeException(nameof(last), (int)last, $"The range's last page comes before its first, {(int)first}.");
        }

        // A document's pages are counted in an int: the last index one can have is int.MaxValue - 1, and the count of a range
        // stays an int.
        ArgumentOutOfRangeException.ThrowIfEqual((int)last, int.MaxValue, nameof(last));

        First = first;
        Last = last;
    }

    /// <summary>Gets the range's first page.</summary>
    public PdfPageIndex First { get; }

    /// <summary>Gets the range's last page, included.</summary>
    public PdfPageIndex Last { get; }

    /// <summary>Gets how many pages the range names.</summary>
    public int Count => Last - First + 1;

    /// <summary>Gives the range of one page, <paramref name="page"/>.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The range from <paramref name="page"/> to itself.</returns>
    public static PdfPageRange Of(PdfPageIndex page) => new(page, page);
}
