namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document made of parts is written under beyond the save's options (M06): the policies of the catalog's merges,
/// which the assembly service fills from its options and its plan. Extraction writes under <see cref="Default"/>.
/// </summary>
internal sealed record AssemblySettings
{
    /// <summary>Gets the settings every policy takes by default under.</summary>
    public static AssemblySettings Default { get; } = new();

    /// <summary>Gets the viewer preferences that replace the base's, each one set; null to keep the base's as they are.</summary>
    public PdfViewerPreferences? ViewerPreferences { get; init; }

    /// <summary>Gets the page mode that replaces the base's; null to keep the base's.</summary>
    public PdfPageMode? PageMode { get; init; }

    /// <summary>Gets the page layout that replaces the base's; null to keep the base's.</summary>
    public PdfPageLayout? PageLayout { get; init; }
}
