using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One item of a <see cref="PdfPageSelection"/>: what an element of its collection expression converts to — an index, a
/// range, a <see cref="PdfPageRange"/> —, or an item of its text.
/// </summary>
/// <remarks>The default is the first page.</remarks>
public readonly record struct PdfPageSelectionItem
{
    /// <summary>Gets what the item names its pages by.</summary>
    internal PageSelectionTarget Target { get; init; }

    /// <summary>Gets the first page a <see cref="PageSelectionTarget.Pages"/> item names, or where a <see cref="PageSelectionTarget.Range"/> starts.</summary>
    internal Index First { get; init; }

    /// <summary>
    /// Gets the last page a <see cref="PageSelectionTarget.Pages"/> item names, before the first where it runs backward, or
    /// where a <see cref="PageSelectionTarget.Range"/> ends, excluded.
    /// </summary>
    internal Index Last { get; init; }

    /// <summary>Gets the label, the first label of a run, or the titles that lead to the bookmark the item names, its escapes kept; null for the others.</summary>
    internal string? Name { get; init; }

    /// <summary>Gets the last label of a run, its escapes kept; null for a label alone and for the others.</summary>
    internal string? LastName { get; init; }

    /// <summary>Gets which of the pages the item keeps, by their numbers counted from 1.</summary>
    internal PageSelectionParity Parity { get; init; }

    /// <summary>Gets a value indicating whether the pages are taken out of those the items before it named.</summary>
    internal bool Excluded { get; init; }

    /// <summary>Gives the item that names one page, counted from 0.</summary>
    /// <param name="page">The page's index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is negative.</exception>
    public static implicit operator PdfPageSelectionItem(int page) => (Index)page;

    /// <summary>Gives the item that names one page, counted from 0, or from the end: <c>^1</c> is the last page.</summary>
    /// <param name="page">The page's index.</param>
    public static implicit operator PdfPageSelectionItem(Index page) => new() { First = page, Last = page };

    /// <summary>
    /// Gives the item that names the pages of a range as C# reads it: counted from 0, the end excluded, <c>^1</c> the last page.
    /// </summary>
    /// <param name="pages">The range; an empty one names no page.</param>
    public static implicit operator PdfPageSelectionItem(Range pages) =>
        new() { Target = PageSelectionTarget.Range, First = pages.Start, Last = pages.End };

    /// <summary>Gives the item that names one page.</summary>
    /// <param name="page">The page.</param>
    public static implicit operator PdfPageSelectionItem(PdfPageIndex page) => (int)page;

    /// <summary>Gives the item that names the pages of <paramref name="pages"/>, its last included.</summary>
    /// <param name="pages">The pages.</param>
    public static implicit operator PdfPageSelectionItem(PdfPageRange pages) => new() { First = (int)pages.First, Last = (int)pages.Last };

    /// <summary>
    /// Gives the item as a selection's text writes it, pages counted from 1; a C# range, which the text has no form for where
    /// it is empty, as C# writes it. An index no document has a page at, <c>^0</c> or <see cref="int.MaxValue"/>, gives a text
    /// no selection reads.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        if (Target == PageSelectionTarget.Range)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{First}..{Last}");
        }

        var target = Target switch
        {
            PageSelectionTarget.Label => PageSelectionParser.Label + (LastName is null ? Name : $"{Name}..{LastName}"),
            PageSelectionTarget.Outline => PageSelectionParser.Outline + Name,
            _ => First.Equals(Last) ? Page(First) : $"{Page(First)}-{Page(Last)}",
        };
        var parity = Parity switch
        {
            PageSelectionParity.Odd => PageSelectionParser.Odd,
            PageSelectionParity.Even => PageSelectionParser.Even,
            _ => string.Empty,
        };
        return (Excluded ? "!" : string.Empty) + target + parity;
    }

    private static string Page(Index page) =>
        !page.IsFromEnd ? (page.Value + 1L).ToString(CultureInfo.InvariantCulture)
        : page.Value == 1 ? "z"
        : string.Create(CultureInfo.InvariantCulture, $"r{page.Value}");
}
