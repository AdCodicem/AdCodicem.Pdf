using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SignatureDictionaryInObjectStream"/>: a signature dictionary has bytes of its own in the
/// file.
/// </summary>
/// <remarks>
/// <para>
/// A byte range leaves out the signature's <c>/Contents</c> by offset, which only a dictionary written in the file's own bytes
/// has: one in an object stream, compressed with others, or written direct where no key leads to it from an object of the
/// file is reported (ISO 32000-2, 12.8.1: the signature dictionary shall be an indirect object written in the file). The
/// newest definition is judged, which every reader takes: one a later revision moved into an object stream is reported though
/// the coverage is decided where the signed revision wrote it (#744).
/// </para>
/// <para>
/// The document reads as written; no byte range can cover what the signature means to, and a reader of the newest definition
/// takes its coverage as malformed: a warning (ADR 45).
/// </para>
/// </remarks>
internal sealed class SignatureDictionaryInObjectStreamRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SignatureDictionaryInObjectStream;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var signature in context.Signatures)
        {
            var where = signature.PlaceDefect switch
            {
                SignatureCoverageDefect.InObjectStream => "lies in an object stream",
                SignatureCoverageDefect.WrittenApart => "is written where no key of the file leads to it",
                _ => null,
            };

            if (where is not null)
            {
                context.Report(
                    this,
                    SignatureFindings.LocationOf(signature),
                    $"{SignatureFindings.NameOf(signature)}'s dictionary {where}: it has no bytes of its own a byte range could leave its /Contents out of.",
                    "Write the signature dictionary as an indirect object outside any object stream, and sign again.");
            }
        }
    }
}
