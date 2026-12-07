namespace AdCodicem.Pdf.Documents;

/// <summary>Controls how a document is saved.</summary>
public sealed record PdfSaveOptions
{
    /// <summary>The options used when none are supplied.</summary>
    public static PdfSaveOptions Default { get; } = new();

    /// <summary>Gets how the document is written. Defaults to <see cref="PdfSaveMode.FullRewrite"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one <see cref="PdfSaveMode"/> defines.</exception>
    public PdfSaveMode Mode
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(Mode), value, "The value is not a save mode.");
            }

            field = value;
        }
    } = PdfSaveMode.FullRewrite;

    /// <summary>
    /// Gets the version of PDF to write, or null — the default — for the version the document declares: the later of its
    /// header's and its catalog's <c>/Version</c>, and 1.7 for a document that declares none.
    /// </summary>
    /// <remarks>
    /// The version written is the later of this one and the minimum the document needs — the version it declares, the base
    /// version of each developer extension its catalog's <c>/Extensions</c> names, and each feature the minimum versions
    /// list —: a document is never written below the version it declares, and each raise is reported as
    /// <see cref="Diagnostics.PdfDiagnosticCodes.WriteVersionRaised"/>. <see cref="PdfSaveResult.Version"/> gives the
    /// version written.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not null nor one <see cref="PdfOutputVersion"/> defines.</exception>
    public PdfOutputVersion? Version
    {
        get;
        init
        {
            if (value is { } version && !Enum.IsDefined(version))
            {
                throw new ArgumentOutOfRangeException(nameof(Version), value, "The value is not an output version.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets the file identifier to write, or null — the default — to keep the input's permanent identifier and compute the
    /// changing one from the bytes written, as <see cref="PdfDocumentId"/> says.
    /// </summary>
    public PdfDocumentId? DocumentId { get; init; }

    /// <summary>
    /// Gets a value indicating whether a save that would invalidate the document's signatures goes on, each loss reported as
    /// <see cref="Diagnostics.PdfDiagnosticCodes.WriteSignatureInvalidated"/>, rather than throwing
    /// <see cref="Diagnostics.PdfSignatureInvalidationException"/>. Defaults to false.
    /// </summary>
    public bool AllowInvalidatingSignatures { get; init; }
}
