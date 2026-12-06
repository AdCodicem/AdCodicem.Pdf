namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>veraPDF's verdict on a document's PDF/A claim (<see cref="VeraPdfReferee.VerdictAsync"/>).</summary>
/// <param name="Claim">The level claimed and checked, as the manifest's <c>claimsConformance</c> writes it: <c>PDF/A-2b</c>.</param>
/// <param name="IsCompliant">Whether veraPDF upholds the claim.</param>
public sealed record VeraPdfVerdict(string Claim, bool IsCompliant);
