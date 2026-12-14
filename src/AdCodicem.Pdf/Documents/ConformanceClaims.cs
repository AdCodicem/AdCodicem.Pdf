using System.Globalization;
using AdCodicem.Pdf.Metadata;

namespace AdCodicem.Pdf.Documents;

/// <summary>The PDF/A and PDF/UA claims of an XMP packet: the parts and the PDF/A conformance level its identification schemas give.</summary>
/// <param name="PdfAPart">The <c>pdfaid:part</c> claimed, 0 for none.</param>
/// <param name="PdfAConformance">The <c>pdfaid:conformance</c>, upper case — <c>A</c>, <c>B</c>, <c>U</c> —, or null where none is given.</param>
/// <param name="PdfUAPart">The <c>pdfuaid:part</c> claimed, 0 for none.</param>
internal sealed record ConformanceClaims(int PdfAPart, string? PdfAConformance, int PdfUAPart)
{
    /// <summary>Gets the claims of a document that makes none.</summary>
    public static ConformanceClaims None { get; } = new(0, null, 0);

    /// <summary>Gets the PDF/A claim as a person reads it — <c>PDF/A-2a</c> —, or null.</summary>
    public string? PdfA => PdfAPart > 0 ? string.Create(CultureInfo.InvariantCulture, $"PDF/A-{PdfAPart}{PdfAConformance?.ToLowerInvariant()}") : null;

    /// <summary>Gets the PDF/UA claim as a person reads it — <c>PDF/UA-1</c> —, or null.</summary>
    public string? PdfUA => PdfUAPart > 0 ? string.Create(CultureInfo.InvariantCulture, $"PDF/UA-{PdfUAPart}") : null;

    /// <summary>Gets a value indicating whether the PDF/A claim asks for a tagged document: level <c>a</c>.</summary>
    public bool PdfANeedsTags => PdfAConformance == "A";

    /// <summary>Reads the claims a packet makes: the first value of each property, a part that is no positive number none.</summary>
    public static ConformanceClaims Of(XmpPacket packet)
    {
        string? pdfAPart = null;
        string? conformance = null;
        string? pdfUAPart = null;

        foreach (var claim in packet.Claims)
        {
            switch (claim.Namespace, claim.Name)
            {
                case (XmpPropertyInfo.PdfAIdentification, "part"):
                    pdfAPart ??= claim.Value;
                    break;
                case (XmpPropertyInfo.PdfAIdentification, "conformance"):
                    conformance ??= claim.Value;
                    break;
                case (XmpPropertyInfo.PdfUAIdentification, "part"):
                    pdfUAPart ??= claim.Value;
                    break;
            }
        }

        var level = conformance?.Trim();
        return new ConformanceClaims(Part(pdfAPart), string.IsNullOrEmpty(level) ? null : level.ToUpperInvariant(), Part(pdfUAPart));
    }

    private static int Part(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var part) && part > 0 ? part : 0;
}
