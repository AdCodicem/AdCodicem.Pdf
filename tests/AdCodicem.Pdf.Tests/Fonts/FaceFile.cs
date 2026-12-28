using static AdCodicem.Pdf.Tests.Fonts.FontFile;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>Fonts of a few characters, each with the name and the style a test asks, for what a registry chooses among.</summary>
internal static class FaceFile
{
    /// <summary>Gives a font whose glyph for its first character is 1, for the second 2 and so on, each 500 units wide and its number more, of 1,000.</summary>
    /// <param name="family">The name of its family.</param>
    /// <param name="characters">The characters it draws, those of a <c>cmap</c> of format 12.</param>
    /// <param name="weight">Its weight.</param>
    /// <param name="width">Its width, from 1 to 9.</param>
    /// <param name="selection">Its <c>fsSelection</c>: 1 for an italic, 0x20 for a bold, 0x200 for an oblique.</param>
    /// <param name="style">Its <c>macStyle</c>: 1 for a bold, 2 for an italic.</param>
    /// <param name="type">Its <c>fsType</c>: 2 for one no document may embed.</param>
    public static FontFile Of(string family, string characters, int weight = 400, int width = 5, int selection = 0, int style = 0, int type = 0) => Sound()
        .With("head", Head(1000, style))
        .With("OS/2", Os2(weight: weight, width: width, selection: selection, type: type))
        .With("name", Name((3, 1, 0x409, 1, family)))
        .With("cmap", Cmap((3, 10, Characters(characters))));

    /// <summary>Gives a format 12 subtable that maps characters to the glyphs 1, 2 and so on.</summary>
    public static byte[] Characters(string characters) =>
        Groups(12, null, [.. characters.EnumerateRunes().Select((rune, index) => ((long)rune.Value, (long)rune.Value, index + 1L)).OrderBy(group => group.Item1)]);

    /// <summary>Gives a collection of fonts, one after another.</summary>
    public static byte[] Collection(params FontFile[] fonts)
    {
        var header = 12 + (4 * fonts.Length);
        var faces = new List<byte>();
        var places = new List<long>();

        foreach (var font in fonts)
        {
            places.Add(header + faces.Count);
            faces.AddRange(font.ToArray(start: header + faces.Count));
        }

        return [.. "ttcf"u8, .. Longs(0x10000, fonts.Length), .. Longs([.. places]), .. faces];
    }
}
