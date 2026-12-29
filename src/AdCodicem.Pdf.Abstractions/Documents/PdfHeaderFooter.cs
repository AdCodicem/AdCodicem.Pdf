using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A header, a footer, or both, on the pages of an existing document: one line at the top and one at the bottom, each with a text on the
/// left, in the center and on the right. Immutable, compared by what it holds, and built by <see cref="CreateBuilder"/>.
/// </summary>
/// <remarks>
/// <para>
/// They stand and read upright as the page's reader sees it, within the margins, whatever the page's rotation, unit and origin; sizes are
/// in points on paper. Texts too wide to stand side by side are scaled down together, to the width of the page between its margins.
/// </para>
/// <para>
/// What the page shows already is neither looked for nor moved: a page with a footer of its own needs margins that clear it. Odd and even
/// pages that differ are two marks, each with its identifier and its pages.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var numbered = PdfHeaderFooter.CreateBuilder()
///     .Header(header => header.Left("{title}"))
///     .Footer(footer => footer.Center("{label}").Right("{page} / {pages}"))
///     .SkipFirstPage()
///     .Build();
/// </code>
/// </example>
public sealed record PdfHeaderFooter : PdfMark
{
    /// <summary>Initializes a header and a footer, on every page.</summary>
    /// <param name="header">What the header says; <see cref="PdfHeaderFooterSlots.Empty"/> for no header.</param>
    /// <param name="footer">What the footer says; <see cref="PdfHeaderFooterSlots.Empty"/> for no footer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="header"/> or <paramref name="footer"/> is null.</exception>
    /// <exception cref="ArgumentException">Both say nothing.</exception>
    public PdfHeaderFooter(PdfHeaderFooterSlots header, PdfHeaderFooterSlots footer)
        : base(PdfMarkId.HeaderFooter)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(footer);

        if (header.IsEmpty && footer.IsEmpty)
        {
            throw new ArgumentException("The header and the footer both say nothing.", nameof(footer));
        }

        (Header, Footer) = (header, footer);
    }

    /// <summary>Gets what the header says; nothing where there is none.</summary>
    public PdfHeaderFooterSlots Header { get; }

    /// <summary>Gets what the footer says; nothing where there is none.</summary>
    public PdfHeaderFooterSlots Footer { get; }

    /// <summary>Gets how the texts look; <see cref="PdfTextStyle.Default"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfTextStyle Style
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Style));
            field = value;
        }
    } = PdfTextStyle.Default;

    /// <summary>
    /// Gets how far the texts stay from the left and right edges of the visible page, in points; 24 by default. Margins that leave no
    /// room between them are not kept.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative, or no finite number a reader holds.</exception>
    public double SideMargin
    {
        get;
        init => field = MarginOf(value, nameof(SideMargin));
    } = 24;

    /// <summary>
    /// Gets how far the header stays from the top edge of the visible page, and the footer from its bottom edge, in points; 24 by default.
    /// Each keeps to its half of the page: where the page is too low, the margin is smaller, down to none, then the texts are.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative, or no finite number a reader holds.</exception>
    public double EdgeMargin
    {
        get;
        init => field = MarginOf(value, nameof(EdgeMargin));
    } = 24;

    /// <summary>
    /// Gets whether the document's first page is left without, a cover most often, though <see cref="Pages"/> name it; false by default. The pages
    /// after it keep their numbers.
    /// </summary>
    public bool SkipFirstPage { get; init; }

    /// <summary>Gets the pages the header and the footer are put on; every page by default. Where they name none of a document's, they are put on none.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value holds no item.</exception>
    public PdfPageSelection Pages
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Pages));
            field = value.Items.Count > 0
                ? value
                : throw new ArgumentException("No page is named: a header or a footer goes on one page at least.", nameof(Pages));
        }
    } = PdfPageSelection.EveryPage;

    /// <summary>Starts a header and a footer that say nothing yet.</summary>
    /// <returns>The builder.</returns>
    public static PdfHeaderFooterBuilder CreateBuilder() => new();

    /// <summary>Starts a header and a footer from these.</summary>
    /// <returns>A builder that holds what these hold.</returns>
    public PdfHeaderFooterBuilder ToBuilder() => new(this);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Header, Footer, Style, SideMargin, EdgeMargin, SkipFirstPage, Pages);

    private static double MarginOf(double value, string name) =>
        value >= 0 && ContentNumber.IsWritable(value) ? value : throw new ArgumentOutOfRangeException(name, value, "A margin is 0 points or more, and no more than a reader holds.");
}
