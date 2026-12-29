using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what the library reads of the font programs the corpus embeds to what FreeType and fontTools read of them.</summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusFontTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly FontReferee _fonts = new(referee, output);

    [Fact]
    public async Task Every_embedded_font_program_reports_the_advances_freetype_reads()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var fonts = Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Origin != "remote")
            .SelectMany(file => EmbeddedFonts.Of(file, "FontFile2").Concat(EmbeddedFonts.Of(file, "FontFile3")))
            .ToList();
        fonts.Should().HaveCountGreaterThan(390);

        var answers = await _fonts.ReadAsync([.. fonts.Select(font => (font.Bytes, 0))]);

        foreach (var (font, answer) in fonts.Zip(answers))
        {
            var diagnostics = new PdfDiagnostics();
            using var source = PdfFileSource.FromMemory(font.Bytes);
            var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics);
            var face = program.ReadFace();

            answer.Refused.Should().BeNull(font.Name);
            FontComparison.Advances(program).Should().Equal(answer.Advances, font.Name);

            if (answer.Boxes.Length > 0)
            {
                FontComparison.Boxes(program).Select(FontComparison.Text).Should().Equal(answer.Boxes.Select(FontComparison.Text), font.Name);
            }

            if (program.Outlines is CffFont)
            {
                // What fontTools refuses of one is told by Cff_programs_fonttools_refuses_are_sound.
                diagnostics.Should().NotContain(entry => entry.Severity == PdfDiagnosticSeverity.Warning && entry.Code != PdfDiagnosticCode.FontProgramTableMissing, font.Name);
                continue;
            }

            if (answer.Problem is not null)
            {
                // What fontTools refuses is told, by Damaged_font_programs_are_read_as_far_as_they_go.
                diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.FontProgramTableTruncated, $"fontTools says of {font.Name}: {answer.Problem}");
                continue;
            }

            diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.FontProgramTableTruncated, font.Name);
            FontComparison.Mappings(program, answer.Maps!.Length).Should().BeEquivalentTo(answer.Maps, options => options.WithStrictOrdering(), font.Name);

            // Without a subtable of Unicode, FreeType makes one from the names of the glyphs, which the library does not.
            if (answer.Maps.Any(map => (map.Platform, map.Encoding) is (3, 1 or 10) or (0, not 5)))
            {
                FontComparison.Characters(program, face.Coverage).Should().Equal(answer.Unicode, font.Name);
            }
        }
    }

    [Theory]
    [InlineData("distiller3-dea-cfr-damaged.pdf", 10)]
    [InlineData("distiller952-pscript5-kb-pdf-risk-inventory.pdf", 156)]
    public async Task Cff_programs_fonttools_refuses_are_sound(string document, int number)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var file = Corpus.PathsWhere(entry => entry.File.EndsWith(document, StringComparison.Ordinal)).Single();
        var font = EmbeddedFonts.Of(file, "FontFile3").Single(font => font.Name.EndsWith($"-{number}", StringComparison.Ordinal));

        var answer = (await _fonts.ReadAsync([(font.Bytes, 0)])).Single();

        // The fault is fontTools': a Top DICT without a charset means the predefined one, ISOAdobe, and fontTools looks for the entry.
        var diagnostics = new PdfDiagnostics();
        var program = PdfFontProgram.Open(PdfFileSource.FromMemory(font.Bytes), PdfLimitGuard.Default, diagnostics);
        answer.Problem.Should().Be("AttributeError: charset");
        FontComparison.Advances(program).Should().Equal(answer.Advances);
        (program.Outlines is CffFont cff ? cff.CharacterOf(1) : 0).Should().Be(1, "the set's first glyph is the space");
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("vendor/opf-format-corpus/pdfmaker5-distiller5-va-select-agents.pdf", 24, 1)]
    [InlineData("vendor/opf-format-corpus/distiller505-va-portland-adjuvant-guidelines.pdf", 0)]
    [InlineData("vendor/opf-format-corpus/distiller505-va-portland-animal-care-guidelines.pdf", 0)]
    public async Task Damaged_font_programs_are_read_as_far_as_they_go(string file, params int[] characters)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var fonts = EmbeddedFonts.Of(file, "FontFile2").ToList();

        var answers = await _fonts.ReadAsync([.. fonts.Select(font => (font.Bytes, 0))]);

        var refused = fonts.Zip(answers).Where(pair => pair.Second.Problem is not null).ToList();
        refused.Should().HaveSameCount(characters);
        foreach (var ((font, answer), count) in refused.Zip(characters))
        {
            var diagnostics = new PdfDiagnostics();
            using var source = PdfFileSource.FromMemory(font.Bytes);
            var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics);

            // The length the subtable states is six bytes too long, and its runs are whole: the characters counted by hand in its bytes are there,
            // twice, for these are fonts of symbols, whose codes of one byte draw them too.
            answer.Problem.Should().StartWith("TTLibError: cmap subtable is truncated", font.Name);
            program.ReadCoverage().Count.Should().Be(2 * count, font.Name);
            FontComparison.Advances(program).Should().Equal(answer.Advances, font.Name);
            diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.FontProgramTableTruncated).Which.Message.Should().Contain("format 4");
        }
    }

    /// <remarks>
    /// Where fontTools reads no outline of a font, one glyph of which is misplaced, FreeType measures them. It draws nothing of a font cut within
    /// its outlines, of which the library reads those before the cut, nor of a contour of one point, which has a box here.
    /// </remarks>
    [Theory]
    [InlineData("remote/pdfjs/outside-in-pdfa1a-broken-loca-issue17671.pdf", "font-program.glyph-malformed")]
    [InlineData("remote/pdfjs/arcmap-cff-fdselect-bug1146106.pdf", "font-program.table-truncated")]
    [InlineData("remote/pdfjs/typeset-sh-corrupt-flate-issue11651.pdf", null)]
    public async Task Damaged_font_programs_of_the_remote_corpus_are_read_as_far_as_they_go(string file, string? code)
    {
        Assert.SkipUnless(Corpus.Paths.Contains(file), $"{file} is a remote document this machine did not fetch");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var fonts = EmbeddedFonts.Of(file, "FontFile2").Concat(EmbeddedFonts.Of(file, "FontFile3")).ToList();

        var answers = await _fonts.ReadAsync([.. fonts.Select(font => (font.Bytes, 0))]);

        var diagnostics = new PdfDiagnostics();
        var drawn = 0;
        foreach (var (font, answer) in fonts.Zip(answers))
        {
            using var source = PdfFileSource.FromMemory(font.Bytes);

            try
            {
                var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics);
                _ = program.ReadFace();

                // FreeType gives no advance of a glyph it cannot load.
                var read = FontComparison.Advances(program).Zip(answer.Advances).Where(pair => pair.Second is not null).ToList();
                read.Select(pair => pair.First).Should().Equal(read.Select(pair => pair.Second), font.Name);

                var stated = answer.Boxes.Length > 0;
                (stated ? answer.Boxes.Length : program.GlyphCount).Should().Be(program.GlyphCount, font.Name);
                var boxes = FontComparison.Boxes(program).Zip(stated ? answer.Boxes : answer.Drawn)
                    .Where(pair => pair.Second is not null || (stated && pair.First is [var left, var bottom, var right, var top] && (left != right || bottom != top))).ToList();
                boxes.Select(pair => FontComparison.Text(pair.First)).Should().Equal(boxes.Select(pair => FontComparison.Text(pair.Second)), font.Name);
                drawn += boxes.Count;
            }
            catch (PdfFontFormatException)
            {
                answer.Refused.Should().NotBeNull($"{font.Name} is no font for FreeType either");
            }
        }

        fonts.Should().NotBeEmpty();
        (drawn > 0 || code is null).Should().BeTrue($"FreeType draws glyphs of {file}");
        code.Should().Match(expected => expected == null || diagnostics.Any(entry => entry.Code.Value == expected));
    }

    /// <summary>
    /// The widths of Times and Helvetica that producers wrote are Adobe's, which the library has, to a unit, but for the codes named here.
    /// FineReader took the signs macron, plus-minus, mu and division (175, 177, 181, 247) from another font, and gives the codes
    /// WinAnsiEncoding leaves unused the width of a glyph it calls none, where ISO 32000 has them show a bullet. The multifunction
    /// printer's fonts are from before the euro (128), and give what is none of its characters another width (160, 173).
    /// </summary>
    [Theory]
    [InlineData("vendor/opf-format-corpus/groff-distiller405-mac-usgs-gps-noise-spectra.pdf", "Times Helvetica")]
    [InlineData("vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf", "Times", 127, 129, 141, 143, 144, 157, 175, 177, 181, 247)]
    [InlineData("vendor/us-federal/hp-mfp-acrobat-ocr-nih-report.pdf", "Times", 128, 160, 173)]
    [InlineData("vendor/opf-format-corpus/distiller6-pscript5-va-bariatric-bibliography.pdf", "Times")]
    public void Standard_14_widths_are_the_producers_widths(string file, string families, params int[] others)
    {
        var widths = StandardFontWidth.Of(file);

        widths.Select(width => width.Font.Split('-')[0]).Distinct().Should().BeEquivalentTo(families.Split(' '));
        widths.Should().HaveCountGreaterThan(50);
        widths.Where(width => Math.Abs(width.Theirs - width.Ours) > 1).Select(width => width.Code).Distinct().Should().BeEquivalentTo(others);
    }
}
