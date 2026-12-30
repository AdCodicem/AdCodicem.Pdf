using System.Text;
using System.Text.Json;

namespace AdCodicem.Pdf.TestSupport.Barcodes;

/// <summary>A content of the reference payload set, <c>reference-payloads.json</c>, which independent decoders read back from a page.</summary>
/// <param name="Id">What names it in a failure.</param>
/// <param name="Symbology">The code it is encoded in: <c>code128</c>, <c>pdf417</c>.</param>
/// <param name="Text">The content; null where <paramref name="Hex"/> says it.</param>
/// <param name="Hex">The content, bytes in hexadecimal; null where <paramref name="Text"/> says it.</param>
/// <param name="Level">The level of correction asked; null for the encoder's choice.</param>
/// <param name="Columns">The columns asked; null for the encoder's choice.</param>
/// <param name="Compact">Whether the compact kind is asked.</param>
/// <param name="DeclareEncoding">Whether a text past ASCII says that it is in UTF-8.</param>
// Each symbology's slice adds its own payloads to the file, and here what they need beside a text: options, bytes.
public sealed record BarcodePayload(string Id, string Symbology, string? Text, string? Hex = null, int? Level = null, int? Columns = null, bool Compact = false, bool DeclareEncoding = true)
{
    /// <summary>Gets the bytes a decoder gives back: those of the text in UTF-8, or those given.</summary>
    public byte[] Bytes => Text is null ? Convert.FromHexString(Hex!) : Encoding.UTF8.GetBytes(Text);

    /// <summary>Gets the set, in the order of the file.</summary>
    public static IReadOnlyList<BarcodePayload> All { get; } = Read();

    private static BarcodePayload[] Read()
    {
        using var stream = typeof(BarcodePayload).Assembly.GetManifestResourceStream("reference-payloads.json")!;
        return JsonSerializer.Deserialize<BarcodePayload[]>(stream, JsonSerializerOptions.Web)!;
    }
}
