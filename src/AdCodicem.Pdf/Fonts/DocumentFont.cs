using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>A font of a document, as its dictionary describes it and its embedded program is.</summary>
/// <param name="Name">The font's <c>/BaseFont</c>, or its descriptor's <c>/FontName</c> where it has none, as a Type 3 font; null for a font neither names.</param>
/// <param name="Type">What the font is.</param>
/// <param name="Encoding">The encoding's name, as <see cref="DocumentFonts"/> writes it.</param>
/// <param name="HasUnicodeMap">Whether the font has a <c>/ToUnicode</c> CMap.</param>
/// <param name="Object">The font's object, or, with a <paramref name="Key"/>, the object that holds the dictionary the font is written in.</param>
/// <param name="Key">The font's name in the resource dictionary that writes it in place; null for a font that is an object of its own.</param>
/// <param name="Program">The program the font embeds; null for a font that embeds none.</param>
internal sealed record DocumentFont(
    string? Name, DocumentFontType Type, string Encoding, bool HasUnicodeMap, PdfObjectId Object, PdfName? Key, DocumentFontProgram? Program)
{
    /// <summary>The letters of a subset's tag, before its <c>+</c> (ISO 32000-1, 9.6.4).</summary>
    private const int TagLength = 6;

    /// <summary>Gets a value indicating whether the file holds the font's glyphs: a program, or a Type 3 font's own streams.</summary>
    public bool IsEmbedded => Type == DocumentFontType.Type3 || Program is not null;

    /// <summary>Gets a value indicating whether the name starts with a subset's tag, six capital letters and a <c>+</c>.</summary>
    public bool IsSubset => Name is { Length: > TagLength } name && name[TagLength] == '+' &&
        !name.AsSpan(0, TagLength).ContainsAnyExceptInRange('A', 'Z');
}
