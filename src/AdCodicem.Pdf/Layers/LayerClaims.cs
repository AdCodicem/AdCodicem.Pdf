using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>
/// Says why a layer added to a document breaks what it claims: PDF/A has none in its first part (ISO 19005-1, 6.1.13), and asks in the others that a
/// configuration that orders layers order them all, and in all but the fourth that none apply usages (ISO 19005-2 and -3, 6.9; ISO 19005-4, 6.10), which PDF/UA forbids too
/// (ISO 14289-1, 7.10; ISO 14289-2, 8.7).
/// </summary>
internal static class LayerClaims
{
    private const string Usages = "viewers know where the layer is seen by usages they are told to apply (/AS), which the claim forbids";

    /// <summary>Gives why a layer added with <paramref name="options"/> breaks a PDF/A claim, and the clause; null where it does not.</summary>
    public static (string Reason, string Clause)? PdfABreak(ConformanceClaims claims, PdfLayerOptions options) => claims.PdfAPart switch
    {
        0 => null,
        1 => ("PDF/A-1 has no layers", "6.1.13"),
        2 or 3 when options.Visibility != PdfVisibility.EverywhereAlike => (Usages, "6.9"),
        var part when !options.IsListedInPanel => ("a viewer's panel is to list every layer where it lists any", ClauseOf(part)),
        _ => null,
    };

    /// <summary>Gives why a layer added with <paramref name="options"/> breaks a PDF/UA claim, and the clause; null where it does not.</summary>
    public static (string Reason, string Clause)? PdfUABreak(ConformanceClaims claims, PdfLayerOptions options) =>
        claims.PdfUAPart == 0 || options.Visibility == PdfVisibility.EverywhereAlike ? null : (Usages, claims.PdfUAPart == 2 ? "8.7" : "7.10");

    private static string ClauseOf(int part) => part > 3 ? "6.10" : "6.9";
}
