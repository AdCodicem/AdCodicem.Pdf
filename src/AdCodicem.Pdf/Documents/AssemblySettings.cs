namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document made of parts is written under beyond the save's options (M06): the policies of the catalog's merges,
/// which the assembly service fills from its options and its plan. Extraction writes under <see cref="Default"/>.
/// </summary>
internal sealed record AssemblySettings
{
    /// <summary>Gets the settings every policy takes by default under.</summary>
    public static AssemblySettings Default { get; } = new();

    /// <summary>Gets what a merge does with form fields of two parts whose names collide: rename, by default.</summary>
    public PdfFieldCollisionPolicy FieldCollision { get; init; }

    /// <summary>
    /// Gets the name of the field each part's fields go under when <see cref="FieldCollision"/> is
    /// <see cref="PdfFieldCollisionPolicy.Nest"/>, by the part's index; <c>part-1</c>, <c>part-2</c>… where it is null, or
    /// where a part has none.
    /// </summary>
    public IReadOnlyList<string?>? FieldGroupNames { get; init; }
}
