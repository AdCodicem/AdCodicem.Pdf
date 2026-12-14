namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The label of one page, materialized (M06, *Page labels*): its style, its prefix and its number, which labels follow pages
/// by as they move, before the ranges are compressed again.
/// </summary>
/// <param name="Style">How the number is written.</param>
/// <param name="Prefix">The text before the number, empty for none.</param>
/// <param name="Number">The number, 1 at least; always 1 under <see cref="PdfPageLabelStyle.None"/>, which writes none.</param>
internal readonly record struct PageLabel(PdfPageLabelStyle Style, string Prefix, long Number)
{
    /// <summary>The empty label: no prefix and no number, what a page before a document's first range shows.</summary>
    public static readonly PageLabel Empty = new(PdfPageLabelStyle.None, string.Empty, 1);

    /// <summary>
    /// Gives the label of a page <paramref name="offset"/> pages into a range that starts with this label: the number past
    /// <see cref="long.MaxValue"/> stays there, which only a <c>/St</c> no real document writes reaches.
    /// </summary>
    public PageLabel After(long offset) =>
        Style == PdfPageLabelStyle.None ? this : this with { Number = Number > long.MaxValue - offset ? long.MaxValue : Number + offset };

    /// <summary>
    /// Gets a value indicating whether a range whose last page is labeled <paramref name="previous"/> labels the page after it
    /// so: the same style and prefix, and the next number where the style writes one.
    /// </summary>
    public bool Continues(PageLabel previous) =>
        Style == previous.Style
        && string.Equals(Prefix, previous.Prefix, StringComparison.Ordinal)
        && (Style == PdfPageLabelStyle.None || (previous.Number < long.MaxValue && Number == previous.Number + 1));
}
