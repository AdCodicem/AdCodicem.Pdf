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
            from tail in Bytes(400) select (byte[])[1, 0, 4, 2, .. tail],
            from start in Gen.Choose(0, Cff.Length) from tail in Bytes(60) select (byte[])[.. Cff.AsSpan(0, start), .. tail],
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

    [Fact]
    public void Any_bytes_are_a_charstring_that_ends()
    {
        var charstrings = Gen.OneOf(
            Bytes(100),
            Gen.Elements((byte[])[139], [140], [28, 0, 100], [255, 0, 1, 128, 0], [10], [29], [11], [14], [21], [5], [6], [8], [18], [19], [24], [25], [26], [27], [30], [31], [12, 22], [12, 30], [12, 34], [12, 37])
                .ListOf().Select(parts => parts.SelectMany(part => part).ToArray()));

        Check.QuickThrowOnFailure(Prop.ForAll(charstrings.ToArbitrary(), code =>
        {
            // The bytes are the glyph and the first subroutine it may call, itself too.
            var font = CffFont.Read(new CffFile { Glyphs = [code], Global = [code], Local = [[code]] }.ToArray())!;
            var result = new CharstringInterpreter(font, 1000).Run(0, new CffSubroutineUse(font));

            return double.IsFinite(result.Width)
                && (result.Box is not { } box || (box.Left <= box.Right && box.Bottom <= box.Top && double.IsFinite(box.Width) && double.IsFinite(box.Height)));
        }));
    }

    private static readonly byte[] Cff = new CffFile
    {
        Glyphs = [CffFile.Code("endchar"), CffFile.Code("0 hmoveto -107 callsubr 1 2 rlineto endchar")],
        Global = [CffFile.Code("1 1 rlineto return")],
        Local = [[CffFile.Code("2 2 rlineto return")], []],
        Widths = [(1, 2), (3, 4)],
        Set = [2, .. FontFile.Words(1, 0)],
        Encoding = [0, 1, 65],
        Select = [3, .. FontFile.Words(1, 0), 0, .. FontFile.Words(2)],
    }.ToArray();

    private static Gen<byte[]> Bytes(int most) => from length in Gen.Choose(0, most) from bytes in Gen.Choose(0, 255).ArrayOf(length) select Array.ConvertAll(bytes, value => (byte)value);
}
