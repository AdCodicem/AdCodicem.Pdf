namespace AdCodicem.Pdf.Unicode;

/// <summary>The direction of each character (UAX #9).</summary>
internal static class UnicodeBidi
{
    /// <summary>Gives the Bidi_Class of <paramref name="codePoint"/>: a code point no character has yet is of its block's direction.</summary>
    /// <param name="codePoint">The code point, from 0 to 0x10FFFF.</param>
    public static BidiClass ClassOf(int codePoint) => (BidiClass)UnicodeBidiData.Values[(UnicodeBidiData.Blocks[codePoint >> 8] << 8) | (codePoint & 0xFF)];
}
