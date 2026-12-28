using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What the library reads of a font program, in the shape the referees answer in.</summary>
internal static class FontComparison
{
    /// <summary>Gives every glyph's advance.</summary>
    public static IEnumerable<int?> Advances(PdfFontProgram program) => Enumerable.Range(0, program.GlyphCount).Select(glyph => (int?)program.AdvanceOf(glyph));

    /// <summary>Gives the subtables of <c>cmap</c>, a format 14 one without its sequences.</summary>
    public static List<RefereeCharacterMap> Mappings(PdfFontProgram program, int count)
    {
        var maps = new List<RefereeCharacterMap>();

        for (var i = 0; i < count; i++)
        {
            var characters = program.ReadCharacterMap(i, out var platform, out var encoding, out var format);
            var mapping = new List<int>();

            foreach (var range in characters?.MappedTo(program.GlyphCount) ?? [])
            {
                for (var code = range.First; code <= range.Last; code++)
                {
                    mapping.Add(code);
                    mapping.Add(characters!.GlyphOf(code));
                }
            }

            maps.Add(new RefereeCharacterMap(platform, encoding, format, [.. mapping]));
        }

        return maps;
    }

    /// <summary>Gives the characters <paramref name="coverage"/> says the font covers, each with its glyph.</summary>
    public static int[] Characters(PdfFontProgram program, PdfFontCoverage coverage) =>
        [.. coverage.Ranges.SelectMany(range => Enumerable.Range(range.First, range.Last - range.First + 1)).SelectMany(character => (int[])[character, program.GlyphOf(character)])];

    /// <summary>Holds what a face states to what its tables say.</summary>
    public static void Holds(PdfFontFace face, RefereeFaceNumbers expected, string name)
    {
        face.UnitsPerEm.Should().Be(expected.UnitsPerEm, name);
        face.GlyphCount.Should().Be(expected.GlyphCount, name);
        new[] { face.Ascender, face.Descender, face.LineGap }.Should().Equal(expected.Line, name);
        new[] { face.BoundingBox.Left, face.BoundingBox.Bottom, face.BoundingBox.Right, face.BoundingBox.Top }.Should().Equal(expected.Box, name);
        ((int)face.Weight).Should().Be(expected.Weight, name);
        new[] { face.StrikeoutPosition, face.StrikeoutThickness }.Should().Equal(expected.Strikeout, name);
        new[] { face.UnderlinePosition, face.UnderlineThickness }.Should().Equal(expected.Underline, name);
        new int?[] { face.XHeight, face.CapHeight }.Should().Equal(expected.Heights!.Select(height => (int?)height), name);
        face.ItalicAngle.Should().Be(expected.Angle, name);
        face.FamilyNames.Select(family => family.Value).Should().BeEquivalentTo(expected.Families.Distinct(StringComparer.OrdinalIgnoreCase), name);
        face.StyleNames.Should().BeEquivalentTo(expected.Styles.Distinct(), name);
        expected.PostScript.Should().Contain(face.PostScriptName, name);
    }
}
