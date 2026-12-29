namespace AdCodicem.Pdf.Documents;

/// <summary>Changes pages under options built in place, by the methods of <see cref="IPdfPageGeometry"/> that take them.</summary>
public static class PdfPageGeometryExtensions
{
    /// <summary>Fits each page to a size as <see cref="IPdfPageGeometry.FitTo"/> does, under the options <paramref name="configure"/> builds.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="size">The size.</param>
    /// <param name="configure">Sets the options, from <see cref="PdfPageFitOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/>, <paramref name="size"/> or <paramref name="configure"/> is null.</exception>
    public static void FitTo(this IPdfPageGeometry pages, PdfPageSize size, Action<PdfPageFitOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(configure);
        pages.FitTo(size, PdfPageFitOptionsBuilder.Apply(PdfPageFitOptions.Default, configure));
    }

    /// <summary>Changes the boxes of each page as <see cref="IPdfPageGeometry.SetBoxes"/> does, by the changes <paramref name="configure"/> builds.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="configure">Sets what becomes of each box, from <see cref="PdfPageBoxChanges.Default"/>, which keeps them all.</param>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> or <paramref name="configure"/> is null.</exception>
    public static void SetBoxes(this IPdfPageGeometry pages, Action<PdfPageBoxChangesBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(configure);
        pages.SetBoxes(PdfPageBoxChangesBuilder.Apply(PdfPageBoxChanges.Default, configure));
    }
}
