using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>The names an inline image may abbreviate (ISO 32000-1, Tables 93 and 94), in full.</summary>
internal static class PdfInlineImageNames
{
    private static readonly Dictionary<PdfName, PdfName> Keys = Table(
        ("BPC", "BitsPerComponent"), ("CS", "ColorSpace"), ("D", "Decode"), ("DP", "DecodeParms"), ("F", "Filter"), ("H", "Height"),
        ("IM", "ImageMask"), ("I", "Interpolate"), ("L", "Length"), ("W", "Width"));

    private static readonly Dictionary<PdfName, PdfName> Spaces = Table(("G", "DeviceGray"), ("RGB", "DeviceRGB"), ("CMYK", "DeviceCMYK"), ("I", "Indexed"));

    private static readonly Dictionary<PdfName, PdfName> Filters = Table(
        ("AHx", "ASCIIHexDecode"), ("A85", "ASCII85Decode"), ("LZW", "LZWDecode"), ("Fl", "FlateDecode"), ("RL", "RunLengthDecode"), ("CCF", "CCITTFaxDecode"), ("DCT", "DCTDecode"));

    /// <summary>Gives an entry's name in full.</summary>
    public static PdfName Key(PdfName name) => Keys.GetValueOrDefault(name, name);

    /// <summary>Gives the value of the entry <paramref name="key"/>, a color space or a filter it names given in full.</summary>
    public static PdfObject Value(PdfName key, PdfObject value) =>
        key == PdfName.Filter ? Named(Filters, value)
        : key.Value == "ColorSpace" ? Named(Spaces, value)
        : value;

    private static PdfObject Named(Dictionary<PdfName, PdfName> table, PdfObject value) => value switch
    {
        PdfName name => table.GetValueOrDefault(name, name),
        PdfArray array => new PdfArray(array.Select(element => element is PdfName name ? table.GetValueOrDefault(name, name) : element)),
        _ => value,
    };

    private static Dictionary<PdfName, PdfName> Table(params ReadOnlySpan<(string Short, string Full)> names)
    {
        var table = new Dictionary<PdfName, PdfName>(names.Length);

        foreach (var (abbreviated, full) in names)
        {
            table.Add(PdfName.Get(abbreviated), PdfName.Get(full));
        }

        return table;
    }
}
