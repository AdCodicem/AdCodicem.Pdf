using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what the library reads of the test fonts to what FreeType and fontTools read of them.</summary>
[Collection(PythonRefereeCollection.Name)]
public class FreeTypeRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly FontReferee _fonts = new(referee, output);

    [Fact]
    public async Task Every_face_of_the_test_fonts_has_the_advances_the_characters_and_the_numbers_the_referees_read()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var answers = await _fonts.ReadAsync([.. TestFonts.Faces.Select(face => (TestFonts.Read(face.File), face.Face))]);

        foreach (var ((file, index), answer) in TestFonts.Faces.Zip(answers))
        {
            var name = $"{file} {index}";
            var diagnostics = new PdfDiagnostics();
            using var source = PdfFileSource.FromFile(TestFonts.PathOf(file));
            var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics, index);

            answer.Refused.Should().BeNull(name);
            answer.Problem.Should().BeNull(name);
            FontComparison.Advances(program).Should().Equal(answer.Advances, name);
            FontComparison.Boxes(program).Select(FontComparison.Text).Should().Equal(answer.Boxes.Select(FontComparison.Text), name);
            (program.Glyphs is null ? [] : FontComparison.Components(program)).Select(FontComparison.Text).Should().Equal(answer.Components.Select(FontComparison.Text), name);
            FontComparison.Mappings(program, answer.Maps!.Length).Should().BeEquivalentTo(answer.Maps, options => options.WithStrictOrdering(), name);

            var face = program.ReadFace();
            var characters = FontComparison.Characters(program, face.Coverage);
            characters.Should().Equal(answer.Unicode, name);
            face.Coverage.Count.Should().Be(characters.Length / 2, name);

            for (var i = 0; i < answer.Variations.Length; i += 3)
            {
                var (character, selector, glyph) = (answer.Variations[i], answer.Variations[i + 1], answer.Variations[i + 2]);
                program.GlyphOf(character, selector).Should().Be(glyph == 0 ? program.GlyphOf(character) : glyph, name);
            }

            FontComparison.Holds(face, answer.Face!, name);
            diagnostics.Should().BeEmpty(name);
        }

        answers.Sum(answer => answer.Variations.Length).Should().BePositive("a test font has variation sequences");
    }
}
