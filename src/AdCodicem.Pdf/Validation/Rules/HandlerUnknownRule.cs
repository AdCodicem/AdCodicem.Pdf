using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.SecurityHandlerUnknown"/>: the encryption dictionary names a security handler ISO 32000
/// defines.
/// </summary>
/// <remarks>
/// ISO 32000-1 defines two security handlers: the standard one, <c>/Filter /Standard</c> (7.6.3), and the public-key one,
/// told by its <c>/SubFilter</c> — <c>/adbe.pkcs7.s3</c>, <c>/adbe.pkcs7.s4</c> or <c>/adbe.pkcs7.s5</c> —, its
/// <c>/Filter</c> naming whatever handler its writer preferred (7.6.4). Any other is a handler of its own, which a reader
/// may lack: the document is legal, and only a reader that has the handler decrypts it, as information. Its dictionary is
/// judged by Table 20 alone, Table 21 being the standard handler's. A <c>/Filter</c> absent, or not a name, is the
/// Arlington model's.
/// </remarks>
internal sealed class HandlerUnknownRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.SecurityHandlerUnknown;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Information;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        if (EncryptionDictionary.Find(context) is not { Handler: { } handler, IsStandard: false } encryption ||
            encryption.Name(EncryptionDictionary.SubFilter) is { Value: "adbe.pkcs7.s3" or "adbe.pkcs7.s4" or "adbe.pkcs7.s5" })
        {
            return;
        }

        context.Report(
            this,
            encryption.Location,
            $"{encryption.Subject} names the security handler {IO.FileQuote.Name(handler)}, which ISO 32000 does not define: only a reader that has it can decrypt the document.",
            remedy: null);
    }
}
