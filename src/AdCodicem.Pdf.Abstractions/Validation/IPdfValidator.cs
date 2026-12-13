using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Validates documents against a profile, and says what is wrong with them — separately from whether they could be read at
/// all.
/// </summary>
/// <remarks>
/// <see cref="IPdfValidator"/> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton.
/// </remarks>
public interface IPdfValidator
{
    /// <summary>Gets how this validator validates.</summary>
    PdfValidatorOptions Options { get; }

    /// <summary>Validates a document against the profile of <see cref="Options"/>.</summary>
    /// <param name="document">A document the caller opened, and keeps: it is left open.</param>
    /// <param name="progress">Where the validation reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the validation.</param>
    /// <returns>What the profile found, which is empty for a sound document.</returns>
    PdfValidationReport Validate(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
