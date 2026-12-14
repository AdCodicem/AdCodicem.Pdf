namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document made of parts is written under beyond the save's options (M06): the policies of the catalog's merges,
/// which the assembly service fills from its options and its plan. Extraction writes under <see cref="Default"/>.
/// </summary>
internal sealed record AssemblySettings
{
    /// <summary>Gets the settings every policy takes by default under.</summary>
    public static AssemblySettings Default { get; } = new();

    /// <summary>Gets the page-label plan (<see cref="PageLabelsMerge"/>): each page's own label by default.</summary>
    public PdfPageLabelPlan PageLabels { get; init; } = PdfPageLabelPlan.Keep;

    /// <summary>
    /// Gets the prefix of each part's labels under <see cref="PdfPageLabelPlan.PerPart"/>, by the part's place in the plan; a
    /// part past the list has none.
    /// </summary>
    public IReadOnlyList<string> PageLabelPrefixes { get; init; } = [];
}
