using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>What the rules of the <c>signature</c> family say of a signature: where it lies, and how a message names it.</summary>
internal static class SignatureFindings
{
    /// <summary>Gets where <paramref name="signature"/>'s dictionary, or the object it is written in, lies.</summary>
    public static PdfValidationLocation LocationOf(PdfSignatureInfo signature) =>
        signature.Id is { } id ? PdfValidationLocation.OfObject(id, signature.Position >= 0 ? signature.Position : null)
        : signature.Position >= 0 ? PdfValidationLocation.AtPosition(signature.Position)
        : default;

    /// <summary>
    /// Names <paramref name="signature"/> for a message by its kind, its location naming its object: a field's name is a
    /// string of the file, content a message never quotes (<see cref="IO.FileQuote"/>).
    /// </summary>
    public static string NameOf(PdfSignatureInfo signature) => signature.Kind switch
    {
        PdfSignatureKind.Certification => "The certification",
        PdfSignatureKind.UsageRights => "The usage-rights signature",
        PdfSignatureKind.DocumentTimestamp => "The document time stamp",
        _ => "The approval signature",
    };
}
