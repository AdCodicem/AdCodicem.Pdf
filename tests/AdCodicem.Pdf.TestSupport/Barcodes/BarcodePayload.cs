using System.Text;
using System.Text.Json;

namespace AdCodicem.Pdf.TestSupport.Barcodes;

/// <summary>A content of the reference payload set, <c>reference-payloads.json</c>, which independent decoders read back from a page.</summary>
/// <param name="Id">What names it in a failure.</param>
/// <param name="Symbology">The code it is encoded in: <c>code128</c>, <c>ean13</c>, <c>ean8</c>, <c>upca</c>, <c>upce</c>, <c>pdf417</c>, <c>qr</c>, <c>datamatrix</c>, <c>gs1-128</c>, <c>gs1-qr</c> or <c>gs1-datamatrix</c>.</param>
/// <param name="Text">The content; null where <paramref name="Hex"/> says it.</param>
/// <param name="Hex">The content, bytes in hexadecimal; null where <paramref name="Text"/> says it.</param>
/// <param name="Reading">
/// What a decoder gives where it is not the content: a UPC is read as the thirteen digits of its article, its check
/// digit among them, and GS1 data as its element string.
/// </param>
/// <param name="Level">The level of correction asked, 0 to 8 for a PDF417, 0 to 3 for a QR Code's L, M, Q and H; null for the default.</param>
/// <param name="Version">The least version asked of a QR Code; null for the default.</param>
/// <param name="Columns">The columns asked of a PDF417; null for the encoder's choice.</param>
/// <param name="Compact">Whether the compact kind of a PDF417 is asked.</param>
/// <param name="Rectangle">Whether a Data Matrix is a rectangle.</param>
/// <param name="DeclareEncoding">Whether a text past ASCII says that it is in UTF-8.</param>
/// <param name="Times">How many times the content is repeated.</param>
/// <param name="Narrowing">The part of a module its bars are narrowed by.</param>
// Each symbology's slice adds its own payloads to the file, and here what they need beside a text: options, bytes.
public sealed record BarcodePayload(
    string Id,
    string Symbology,
    string? Text,
    string? Hex = null,
    string? Reading = null,
    int? Level = null,
    int? Version = null,
    int? Columns = null,
    bool Compact = false,
    bool Rectangle = false,
    bool DeclareEncoding = true,
    int Times = 1,
    double Narrowing = 0)
{
    /// <summary>Gets the content where it is a text, repeated; null where it is bytes.</summary>
    public string? Content => Text is null ? null : string.Concat(Enumerable.Repeat(Text, Times));

    /// <summary>Gets the bytes a decoder gives back: those of the text in UTF-8, or those given.</summary>
    public byte[] Bytes => (Reading ?? Content) is { } content ? Encoding.UTF8.GetBytes(content) : Convert.FromHexString(string.Concat(Enumerable.Repeat(Hex!, Times)));

    /// <summary>Gets the set, in the order of the file.</summary>
    public static IReadOnlyList<BarcodePayload> All { get; } = Read();

    private static BarcodePayload[] Read()
    {
        using var stream = typeof(BarcodePayload).Assembly.GetManifestResourceStream("reference-payloads.json")!;
        return JsonSerializer.Deserialize<BarcodePayload[]>(stream, JsonSerializerOptions.Web)!;
    }
}
