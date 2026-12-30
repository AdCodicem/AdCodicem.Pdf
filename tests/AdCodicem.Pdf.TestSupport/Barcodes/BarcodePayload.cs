using System.Text.Json;

namespace AdCodicem.Pdf.TestSupport.Barcodes;

/// <summary>A content of the reference payload set, <c>reference-payloads.json</c>, which independent decoders read back from a page.</summary>
/// <param name="Id">What names it in a failure.</param>
/// <param name="Symbology">The code it is encoded in: <c>code128</c>.</param>
/// <param name="Text">The content.</param>
// Each symbology's slice adds its own payloads to the file, and here what they need beside a text: options, bytes.
public sealed record BarcodePayload(string Id, string Symbology, string Text)
{
    /// <summary>Gets the set, in the order of the file.</summary>
    public static IReadOnlyList<BarcodePayload> All { get; } = Read();

    private static BarcodePayload[] Read()
    {
        using var stream = typeof(BarcodePayload).Assembly.GetManifestResourceStream("reference-payloads.json")!;
        return JsonSerializer.Deserialize<BarcodePayload[]>(stream, JsonSerializerOptions.Web)!;
    }
}
