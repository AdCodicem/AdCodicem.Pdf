namespace AdCodicem.Pdf.Fonts.Standard;

/// <summary>The Adobe Glyph List 2.0: the characters a glyph's name stands for.</summary>
internal static partial class AdobeGlyphList
{
    /// <summary>What <see cref="Values"/> holds from is a place in <see cref="Sequences"/>, not a character: the surrogates, which no name stands for.</summary>
    private const int FirstSequence = 0xD800;

    /// <summary>Gets how many names the list has.</summary>
    public static int Count => Values.Length;

    /// <summary>Gives the characters <paramref name="name"/> stands for, or null where the list does not have it.</summary>
    /// <param name="name">A glyph's name, as a font or an encoding gives it.</param>
    public static string? Find(ReadOnlySpan<char> name)
    {
        var index = new NameTable(Names, NameStarts).IndexOf(name);

        if (index < 0)
        {
            return null;
        }

        var value = Values[index];

        if (value is < FirstSequence or >= 0xE000)
        {
            return ((char)value).ToString();
        }

        var start = value - FirstSequence;
        return string.Create(Sequences[start], start + 1, static (text, from) =>
        {
            for (var i = 0; i < text.Length; i++)
            {
                text[i] = (char)Sequences[from + i];
            }
        });
    }
}
