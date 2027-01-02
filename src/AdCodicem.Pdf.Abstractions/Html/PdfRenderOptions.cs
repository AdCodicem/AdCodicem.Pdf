using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Html;

/// <summary>How HTML documents are rendered. Immutable, and safe to share.</summary>
/// <remarks>
/// <para>What a document says of its own pages and styles wins over what is said here.</para>
/// <para>In progress: a document is laid out as blocks and lines. Images and links are not drawn, and nothing reports these.</para>
/// </remarks>
public sealed record PdfRenderOptions
{
    /// <summary>Gets the options a renderer takes when given none.</summary>
    public static PdfRenderOptions Default { get; } = new();

    /// <summary>Gets where the images, the stylesheets and the fonts of documents may come from; nowhere by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public HtmlResourceOptions Resources
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Resources));
    } = HtmlResourceOptions.Default;

    /// <summary>Gets the stylesheets applied to every document, in order, before its own; none by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">One of the stylesheets is null.</exception>
    public IReadOnlyList<HtmlStylesheet> Stylesheets
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Stylesheets));
            HtmlStylesheet[] stylesheets = [.. value];
            field = Array.TrueForAll(stylesheets, stylesheet => stylesheet is not null)
                ? Array.AsReadOnly(stylesheets)
                : throw new ArgumentException("One of the stylesheets is null.", nameof(Stylesheets));
        }
    } = [];

    /// <summary>Gets the size of the pages; <see cref="PdfPageSize.A4"/> by default. The <c>size</c> that an <c>@page</c> rule of the document gives a page wins over it, and nothing reports it.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfPageSize PageSize
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(PageSize));
    } = PdfPageSize.A4;

    /// <summary>Gets what is kept blank on the sides of the pages; 2 cm on each by default. The margins that an <c>@page</c> rule of the document gives a page win over them, and nothing reports it. A renderer refuses margins that leave no room on a page of <see cref="PageSize"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfPageMargins Margins
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Margins));
    } = new(56.693);

    /// <summary>Gets the resolution the media queries of documents are answered with; 300 dots per inch by default, a printer's.</summary>
    /// <exception cref="ArgumentException">The value is the default one, which is no resolution.</exception>
    public PdfResolution Resolution
    {
        get;
        init => field = value.Value > 0 ? value : throw new ArgumentException("The value is the default one, which is no resolution.", nameof(Resolution));
    } = (PdfResolution)300;

    /// <summary>
    /// Gets what cuts the words of the text a document asks it for, by <c>hyphens: auto</c>; null by default, where the options name none. Such a text is then cut at
    /// its soft hyphens alone. <see cref="PdfRenderOptionsBuilder.HyphenateNothing"/> names one that cuts no word.
    /// </summary>
    public IPdfHyphenator? Hyphenator { get; init; }

    /// <summary>
    /// Gets how many digits the margins of the pages have room for where they say how many pages there are, by <c>counter(pages)</c>; 4 by default. That is known once the
    /// last page is laid out, when the others are written: a wider number is narrowed to fit, and reported (<c>layout.reserved-width-exceeded</c>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 1 to 10.</exception>
    public int ReservedCounterDigits
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(ReservedCounterDigits));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 10, nameof(ReservedCounterDigits));
            field = value;
        }
    } = 4;

    /// <summary>Gets how the PDF is written; <see cref="PdfGenerationOptions.Default"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfGenerationOptions Generation
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Generation));
    } = PdfGenerationOptions.Default;

    /// <summary>Gets the most findings a report keeps; 1,000 by default. Those past it are counted (<see cref="PdfRenderReport.SuppressedCount"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int FindingCapacity
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(FindingCapacity));
            field = value;
        }
    } = 1000;

    /// <summary>Gets the engine's guards; <see cref="PdfRenderLimits.Default"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfRenderLimits Limits
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(Limits));
    } = PdfRenderLimits.Default;

    /// <summary>
    /// Gets a value indicating whether reaching one of the <see cref="Limits"/> throws a <see cref="Diagnostics.PdfLimitExceededException"/> rather than
    /// keeping what fits and reporting it; false by default.
    /// </summary>
    public bool ThrowOnLimit { get; init; }

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfRenderOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfRenderOptionsBuilder ToBuilder() => new(this);
}
