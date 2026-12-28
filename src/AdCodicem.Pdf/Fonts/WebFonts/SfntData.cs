namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>A font, or a collection of fonts, as the OpenType specification lays it out.</summary>
/// <param name="Bytes">The bytes of the file.</param>
internal sealed record SfntData(ReadOnlyMemory<byte> Bytes);
