using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What the library reads of a font program, in the shape the referees answer in.</summary>
internal static class FontComparison
{
    /// <summary>Gives every glyph's advance.</summary>
    public static IEnumerable<int?> Advances(PdfFontProgram program) => Enumerable.Range(0, program.GlyphCount).Select(glyph => (int?)program.AdvanceOf(glyph));

    /// <summary>Gives every glyph's box, in the four numbers of its corners; null for a glyph without outline.</summary>
    public static IEnumerable<int[]?> Boxes(PdfFontProgram program) => Enumerable.Range(0, program.GlyphCount)
        .Select(glyph => program.BoxOf(glyph) is { } box ? (int[])[Floor(box.Left), Floor(box.Bottom), Floor(box.Right), Floor(box.Top)] : null);

    /// <summary>Gives a box as text, to compare many quickly.</summary>
    public static string Text(int[]? box) => box is null ? "none" : string.Join(' ', box);

    /// <summary>Gives the glyphs each glyph of <c>glyf</c> is made of, as its data names them; nothing for a font without one.</summary>
    public static IEnumerable<int[]> Components(PdfFontProgram program)
    {
        if (program.Outlines is not GlyfTable outlines)
        {
            yield break;
        }

        for (var glyph = 0; glyph < program.GlyphCount; glyph++)
        {
            var parts = new List<int>();
            var reader = new GlyfComponentReader(outlines.DataOf(glyph).Span);

            while (reader.Next(out var part))
            {
                parts.Add(part.Glyph);
            }

            yield return [.. parts];
        }
    }

    // FreeType keeps the whole units of a point a charstring places between two.
    private static int Floor(double value) => (int)Math.Floor(value);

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

    /// <summary>Gives a line of a face, its position and its thickness; none for null.</summary>
    private static int[] Line(PdfFontLine? line) => line is null ? [] : [line.Position, line.Thickness];

    /// <summary>Gives a line the tables state, which one without a thickness is not.</summary>
    private static int[] Stated(int[]? line) => line is [_, > 0] ? line : [];

    /// <summary>Holds what a face states to what its tables say.</summary>
    public static void Holds(PdfFontFace face, RefereeFaceNumbers expected, string name)
    {
        face.UnitsPerEm.Should().Be(expected.UnitsPerEm, name);
        face.GlyphCount.Should().Be(expected.GlyphCount, name);
        new[] { face.Ascender, face.Descender, face.LineGap }.Should().Equal(expected.Line, name);
        new[] { face.BoundingBox.Left, face.BoundingBox.Bottom, face.BoundingBox.Right, face.BoundingBox.Top }.Should().Equal(expected.Box, name);
        ((int)face.Weight).Should().Be(expected.Weight, name);
        Line(face.Strikeout).Should().Equal(Stated(expected.Strikeout), name);
        Line(face.Underline).Should().Equal(Stated(expected.Underline), name);
        new int?[] { face.XHeight, face.CapHeight }.Should().Equal(expected.Heights!.Select(height => (int?)height), name);
        face.ItalicAngle.Should().Be(expected.Angle, name);
        face.FamilyNames.Select(family => family.Value).Should().BeEquivalentTo(expected.Families.Distinct(StringComparer.OrdinalIgnoreCase), name);
        face.StyleNames.Should().BeEquivalentTo(expected.Styles.Distinct(), name);
        expected.PostScript.Should().Contain(face.PostScriptName, name);
    }
}
