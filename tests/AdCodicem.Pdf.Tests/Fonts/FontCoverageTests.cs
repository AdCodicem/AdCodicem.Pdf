using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary><see cref="PdfFontCoverage"/>, the characters a face has a glyph for.</summary>
public class FontCoverageTests
{
    [Fact]
    public void A_character_is_covered_where_a_run_holds_it()
    {
        var coverage = new PdfFontCoverage([new(32, 126), new(0xA0, 0xA0), new(0x1F600, 0x1F64F)]);

        coverage.Count.Should().Be(95 + 1 + 80);
        coverage.Ranges.Should().HaveCount(3);
        List<int> covered = [32, 126, 0xA0, 0x1F600, 0x1F64F];
        List<int> others = [-1, 31, 127, 0x9F, 0xA1, 0x1F5FF, 0x1F650, 0x110000, int.MaxValue, int.MinValue];
        covered.Should().OnlyContain(character => coverage.Covers(character));
        others.Should().OnlyContain(character => !coverage.Covers(character));
    }

    [Fact]
    public void A_face_without_characters_covers_none()
    {
        var coverage = new PdfFontCoverage([]);

        (coverage.Count, coverage.Ranges.Count, coverage.Covers('A')).Should().Be((0, 0, false));
    }
}
