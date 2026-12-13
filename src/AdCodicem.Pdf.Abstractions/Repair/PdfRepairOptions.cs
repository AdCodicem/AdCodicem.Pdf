using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Repair;

/// <summary>How <see cref="IPdfRepairer"/> applies a plan: immutable, and safe to share.</summary>
public sealed record PdfRepairOptions
{
    /// <summary>Gets the options a repair applies when none are given: conservative, refusing to invalidate a signature.</summary>
    public static PdfRepairOptions Default { get; } = new();

    /// <summary>Gets how the repaired file is written; <see cref="PdfRepairMode.Conservative"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfRepairMode"/>'s.</exception>
    public PdfRepairMode Mode
    {
        get;
        init
        {
            if (value is not (PdfRepairMode.Conservative or PdfRepairMode.Rebuild))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The mode is Conservative or Rebuild.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether a repair that would invalidate a signature goes on, each loss reported as
    /// <see cref="Diagnostics.PdfDiagnosticCodes.WriteSignatureInvalidated"/>, rather than throwing
    /// <see cref="Diagnostics.PdfSignatureInvalidationException"/>: a rebuild of a signed document, or a conservative
    /// repair whose remedies a signature's permissions forbid. Defaults to false.
    /// </summary>
    public bool AllowInvalidatingSignatures { get; init; }

    /// <summary>
    /// Gets the file identifier to write, or null — the default — to keep the document's permanent identifier and derive the
    /// changing one from the bytes written, as <see cref="PdfDocumentId"/> says: a document with no <c>/ID</c> gets one
    /// derived deterministically.
    /// </summary>
    public PdfDocumentId? DocumentId { get; init; }
}
