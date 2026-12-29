namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What becomes of each box of a page (<see cref="IPdfPageGeometry.SetBoxes"/>): kept, unless it is given or removed. Immutable, and safe
/// to share.
/// </summary>
/// <remarks>Boxes are in the page's own units and coordinates. The media box is never removed: a page has one.</remarks>
public sealed record PdfPageBoxChanges
{
    /// <summary>Gets the change that keeps every box.</summary>
    public static PdfPageBoxChanges Default { get; } = new();

    /// <summary>Gets what becomes of the media box, <c>/MediaBox</c>: the sheet.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value removes the box.</exception>
    public PdfBoxChange Media
    {
        get;
        init => field = value switch
        {
            null => throw new ArgumentNullException(nameof(Media)),
            PdfRemovedBox => throw new ArgumentException("A page has a media box: it is kept or given, never removed.", nameof(Media)),
            PdfKeptBox or PdfGivenBox => value,
        };
    } = PdfBoxChange.Keep;

    /// <summary>Gets what becomes of the crop box, <c>/CropBox</c>: what viewers show and print.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfBoxChange Crop { get; init => field = value ?? throw new ArgumentNullException(nameof(Crop)); } = PdfBoxChange.Keep;

    /// <summary>Gets what becomes of the bleed box, <c>/BleedBox</c>: what a printer trims from.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfBoxChange Bleed { get; init => field = value ?? throw new ArgumentNullException(nameof(Bleed)); } = PdfBoxChange.Keep;

    /// <summary>Gets what becomes of the trim box, <c>/TrimBox</c>: the finished page.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfBoxChange Trim { get; init => field = value ?? throw new ArgumentNullException(nameof(Trim)); } = PdfBoxChange.Keep;

    /// <summary>Gets what becomes of the art box, <c>/ArtBox</c>: the page's meaningful content.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfBoxChange Art { get; init => field = value ?? throw new ArgumentNullException(nameof(Art)); } = PdfBoxChange.Keep;

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfPageBoxChangesBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these changes, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfPageBoxChangesBuilder ToBuilder() => new(this);
}
