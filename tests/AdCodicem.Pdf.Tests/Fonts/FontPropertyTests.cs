using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What holds of a font program over any bytes, and of its character maps against a reading of each code by itself.</summary>
public class FontPropertyTests
{
    [Fact]
    public void Any_bytes_are_a_face_or_no_font()
    {
        // Half of them follow a sound start, so that they are read as tables rather than refused at once.
        var fonts = Gen.OneOf(
            Bytes(200),
            from tail in Bytes(400) select (byte[])[0, 1, 0, 0, 0, 10, 0, 0, 0, 0, 0, 0, .. tail],
            from start in Gen.Choose(0, 1000) from tail in Bytes(600) select (byte[])[.. FontFile.Sound().ToArray().AsSpan(0, start), .. tail]);

        Check.QuickThrowOnFailure(Prop.ForAll(fonts.ToArbitrary(), font =>
        {
            try
            {
                FontPrograms.ReadAll(FontPrograms.Open(font).Program);
                return true;
            }
            catch (PdfFontFormatException)
            {
                return true;
            }
        }));
    }

    [Fact]
    public void Each_code_has_the_glyph_of_the_first_group_that_holds_it()
    {
        var groups = from first in Gen.Choose(0, 60) from length in Gen.Choose(-2, 30) from glyph in Gen.Choose(0, 50) select (First: (long)first, Last: (long)Math.Max(0, first + length), Glyph: (long)glyph);
        var tables = from format in Gen.Elements(12, 13) from list in groups.ListOf() select (Format: format, Groups: list.ToArray());

        Check.QuickThrowOnFailure(Prop.ForAll(tables.ToArbitrary(), table =>
        {
            var map = FontCharacterMap.Read(FontFile.Groups(table.Format, null, table.Groups), 0)!;
            var covered = new PdfFontCoverage([.. map.MappedTo(65_536)]);

            for (var code = 0; code < 100; code++)
            {
                var owner = Array.FindIndex(table.Groups, group => group.First <= code && code <= group.Last);
                var expected = owner < 0 ? 0 : (int)(table.Groups[owner].Glyph + (table.Format == 12 ? code - table.Groups[owner].First : 0));

                if (map.GlyphOf(code) != expected || covered.Covers(code) != (expected != 0))
                {
                    return false;
                }
            }

            for (var i = 1; i < map.Segments.Length; i++)
            {
                if (map.Segments[i].First <= map.Segments[i - 1].Last)
                {
                    return false;
                }
            }

            return true;
        }));
    }

    private static Gen<byte[]> Bytes(int most) => from length in Gen.Choose(0, most) from bytes in Gen.Choose(0, 255).ArrayOf(length) select Array.ConvertAll(bytes, value => (byte)value);
}
