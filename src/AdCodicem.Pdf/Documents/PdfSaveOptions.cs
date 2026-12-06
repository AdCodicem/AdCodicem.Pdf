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
