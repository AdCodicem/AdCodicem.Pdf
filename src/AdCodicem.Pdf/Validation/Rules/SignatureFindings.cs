using System.Globalization;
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

    /// <summary>Names <paramref name="signature"/> for a message: by its field, or as <c>/Perms</c> holds it.</summary>
    public static string NameOf(PdfSignatureInfo signature) => signature switch
    {
        { FieldName: { } name } => string.Create(CultureInfo.InvariantCulture, $"The signature of field \"{name}\""),
        { Kind: PdfSignatureKind.UsageRights } => "The usage-rights signature",
        { Kind: PdfSignatureKind.Certification } => "The certification",
        _ => "A signature",
    };
}
