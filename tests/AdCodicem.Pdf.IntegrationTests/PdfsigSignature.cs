namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>One signature as poppler's <c>pdfsig</c> reports it (<see cref="PdfsigReferee.VerifyAsync"/>).</summary>
/// <param name="Field">The signature field's name.</param>
/// <param name="Validation">The verdict as printed: <c>Signature is Valid.</c>, <c>Signature has not yet been verified.</c>
/// for a kind it cannot check, a document timestamp among them.</param>
/// <param name="SignedRanges">Each signed range's first byte and the byte after its last, as printed; empty when the byte
/// range is not one pdfsig accepts.</param>
/// <param name="CoversWholeDocument">Whether the ranges reach the end of the file; null when pdfsig does not say.</param>
public sealed record PdfsigSignature(string Field, string Validation, IReadOnlyList<(long Start, long End)> SignedRanges, bool? CoversWholeDocument)
{
    /// <summary>Gets a value indicating whether pdfsig calls the signature valid.</summary>
    public bool IsValid => Validation == "Signature is Valid.";
}
