namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document made of parts is written under beyond the save's options (M06): the policies of the catalog's merges,
/// which the assembly service fills from its options and its plan. Extraction, and the assembly service until its options
/// carry the policies, write under <see cref="For"/>'s.
/// </summary>
internal sealed record AssemblySettings
{
    /// <summary>Gets the settings every policy takes by default under.</summary>
    public static AssemblySettings Default { get; } = new();

    /// <summary>Gets what a part whose signature fields hold signatures becomes: carried unsigned by default.</summary>
    public PdfSignedPartPolicy SignedParts { get; init; }

    /// <summary>Gets what a certified part becomes: refused by default.</summary>
    public PdfCertifiedPartPolicy CertifiedParts { get; init; }

    /// <summary>
    /// Gives the settings of a copy of pages under <paramref name="options"/>: the defaults, a certified part copied when
    /// <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is set, as a page edit saved on it would be.
    /// </summary>
    public static AssemblySettings For(PdfSaveOptions? options) =>
        options is { AllowInvalidatingSignatures: true } ? Default with { CertifiedParts = PdfCertifiedPartPolicy.Insist } : Default;
}
