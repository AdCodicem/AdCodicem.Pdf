namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document made of parts is written under beyond the save's options (M06): the policies of the catalog's merges,
/// which the assembly service fills from its options and its plan. Extraction writes under <see cref="Default"/>.
/// </summary>
internal sealed record AssemblySettings
{
    /// <summary>Gets the settings every policy takes by default under.</summary>
    public static AssemblySettings Default { get; } = new();

    /// <summary>
    /// Gets what becomes of the parts' logical structure (<see cref="StructureMerge"/>): by default, each tagged part's under a
    /// <c>Part</c> element of the <c>Document</c> element.
    /// </summary>
    public PdfStructurePolicy Structure { get; init; }
}
