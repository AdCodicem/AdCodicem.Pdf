namespace AdCodicem.Pdf.Fonts;

/// <summary>The character sets and encodings a CFF font names rather than holds (Adobe TN 5176, appendices B and C), by string identifiers.</summary>
internal static class CffCharacterSets
{
    /// <summary>How many strings the format defines: identifiers from here on are the font's own.</summary>
    public const int StandardStringCount = 391;

    /// <summary>The Expert set, the first identifier and the last of each of its runs.</summary>
    private static ReadOnlySpan<ushort> Expert =>
    [
        0, 1, 229, 238, 13, 15, 99, 99, 239, 248, 27, 28, 249, 266, 109, 110, 267, 318, 158, 158, 155, 155, 163, 163, 319, 326, 150, 150, 164, 164, 169, 169,
        327, 378,
    ];

    /// <summary>The Expert Subset set, as <see cref="Expert"/>.</summary>
    private static ReadOnlySpan<ushort> ExpertSubset =>
    [
        0, 1, 231, 232, 235, 238, 13, 15, 99, 99, 239, 248, 27, 28, 249, 251, 253, 266, 109, 110, 267, 270, 272, 272, 300, 302, 305, 305, 314, 315,
        158, 158, 155, 155, 163, 163, 320, 326, 150, 150, 164, 164, 169, 169, 327, 346,
    ];

    /// <summary>The Standard encoding: runs of a code, the identifier it stands for, and how many follow.</summary>
    private static ReadOnlySpan<ushort> StandardCodes =>
    [
        32, 1, 95, 161, 96, 15, 177, 111, 4, 182, 115, 8, 191, 123, 1, 193, 124, 8, 202, 132, 2, 205, 134, 4, 225, 138, 1, 227, 139, 1, 232, 140, 4,
        241, 144, 1, 245, 145, 1, 248, 146, 4,
    ];

    /// <summary>The Expert encoding, as <see cref="StandardCodes"/>.</summary>
    private static ReadOnlySpan<ushort> ExpertCodes =>
    [
        32, 1, 1, 33, 229, 2, 36, 231, 8, 44, 13, 3, 47, 99, 1, 48, 239, 10, 58, 27, 2, 60, 249, 4, 65, 253, 5, 73, 258, 1, 76, 259, 4, 82, 263, 3,
        86, 266, 1, 87, 109, 2, 89, 267, 3, 93, 270, 34, 161, 304, 3, 166, 307, 5, 172, 312, 1, 175, 313, 1, 178, 314, 2, 182, 316, 3, 188, 158, 1,
        189, 155, 1, 190, 163, 1, 191, 319, 7, 200, 326, 1, 201, 150, 1, 202, 164, 1, 203, 169, 1, 204, 327, 52,
    ];

    /// <summary>Writes the identifier of each glyph of a predefined character set, 0 for those past its last.</summary>
    /// <param name="set">0 for ISOAdobe, 1 for Expert, 2 for Expert Subset.</param>
    /// <param name="glyphs">The glyphs' identifiers.</param>
    public static void Fill(int set, Span<ushort> glyphs)
    {
        ReadOnlySpan<ushort> isoAdobe = [0, 228];
        var runs = set switch { 0 => isoAdobe, 1 => Expert, _ => ExpertSubset };
        var glyph = 0;

        for (var i = 0; i < runs.Length; i += 2)
        {
            for (var identifier = runs[i]; identifier <= runs[i + 1] && glyph < glyphs.Length; identifier++)
            {
                glyphs[glyph++] = identifier;
            }
        }
    }

    /// <summary>Gives the identifier <paramref name="code"/> stands for in the Standard encoding, or the Expert one; 0 where it stands for none.</summary>
    public static int IdentifierOf(int code, bool isExpert = false)
    {
        var runs = isExpert ? ExpertCodes : StandardCodes;

        for (var i = 0; i < runs.Length; i += 3)
        {
            if (code >= runs[i] && code < runs[i] + runs[i + 2])
            {
                return runs[i + 1] + code - runs[i];
            }
        }

        return 0;
    }
}
