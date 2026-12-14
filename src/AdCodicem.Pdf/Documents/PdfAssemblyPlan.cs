namespace AdCodicem.Pdf.Documents;

/// <summary>The plan <see cref="PdfAssembler.Analyze"/> makes: what it found of each part, and the pages each gives, in order.</summary>
internal sealed class PdfAssemblyPlan : IPdfAssemblyPlan
{
    private readonly System.Collections.ObjectModel.ReadOnlyCollection<PdfAssemblyPartPlan> _parts;

    /// <summary>Initializes a plan of <paramref name="parts"/>, part <c>i</c> giving the pages <paramref name="pages"/>[i].</summary>
    public PdfAssemblyPlan(PdfAssemblyPartPlan[] parts, int[][] pages, int pageCount)
    {
        _parts = Array.AsReadOnly(parts);
        Pages = pages;
        PageCount = pageCount;
    }

    /// <inheritdoc/>
    public IReadOnlyList<PdfAssemblyPartPlan> Parts => _parts;

    /// <inheritdoc/>
    public int PageCount { get; }

    /// <summary>Gets the pages each part gives, in order, counted from 0 in its document.</summary>
    public int[][] Pages { get; }
}
