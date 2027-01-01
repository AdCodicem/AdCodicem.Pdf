namespace AdCodicem.Pdf.Html;

/// <summary>What a render made (<see cref="IPdfRenderer.RenderAsync"/>).</summary>
public sealed class PdfRenderResult
{
    /// <summary>Initializes a result: what a render returns, and what a caller's test builds for the substitute of a renderer to return.</summary>
    /// <param name="pageCount">The pages written.</param>
    /// <param name="layoutPasses">How many times the document was laid out.</param>
    /// <param name="resources">The resources asked for, which are copied in their order.</param>
    /// <param name="report">What was found.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageCount"/> or <paramref name="layoutPasses"/> is under 1.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="resources"/> or <paramref name="report"/> is null, or a resource is.</exception>
    public PdfRenderResult(int pageCount, int layoutPasses, IEnumerable<HtmlResourceUse> resources, PdfRenderReport report)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(layoutPasses, 1);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(report);
        HtmlResourceUse[] copied = [.. resources];

        foreach (var resource in copied)
        {
            ArgumentNullException.ThrowIfNull(resource, nameof(resources));
        }

        (PageCount, LayoutPasses, Resources, Report) = (pageCount, layoutPasses, Array.AsReadOnly(copied), report);
    }

    /// <summary>Gets how many pages were written: one at least, blank where the document has nothing to show.</summary>
    public int PageCount { get; }

    /// <summary>Gets how many times the document was laid out: once, unless a page shows what only a later one tells.</summary>
    public int LayoutPasses { get; }

    /// <summary>Gets the resources the document asked for, each once, in the order they were met, and what became of each.</summary>
    /// <remarks>
    /// One asked for as two kinds is there twice. What a <c>data:</c> address holds is asked of nobody, and is not there; nor is what comes past
    /// <see cref="PdfRenderLimits.MaxResourceCount"/>, nor what is written as no <see cref="HtmlResourceAddress"/>, which <see cref="Report"/> alone says.
    /// </remarks>
    public IReadOnlyList<HtmlResourceUse> Resources { get; }

    /// <summary>Gets what the PDF does not show as the document asks, and what is worth knowing of it.</summary>
    public PdfRenderReport Report { get; }
}
