using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What the parser is given for a font file: the file itself, or the font a web font decodes to.</summary>
public class WebFontSourceTests
{
    [Theory]
    [InlineData(TestFonts.NotoSansLatinWoff, TestFonts.NotoSansLatin)]
    [InlineData(TestFonts.NotoSansLatinWoff2, TestFonts.NotoSansLatin)]
    [InlineData(TestFonts.NotoSansLatinMetricsWoff2, TestFonts.NotoSansLatin)]
    [InlineData(TestFonts.NotoSansCollectionWoff2, TestFonts.NotoSansCollection)]
    [InlineData(TestFonts.NotoSansCjkWoff2, TestFonts.NotoSansCjk)]
    public void A_web_font_reads_as_the_font_it_was_made_from(string file, string original)
    {
        var diagnostics = new PdfDiagnostics();
        using var source = PdfFileSource.FromFile(TestFonts.PathOf(file));
        using var decoded = WebFontSource.Open(source, PdfLimitGuard.Default, diagnostics)!;
        using var expected = PdfFileSource.FromFile(TestFonts.PathOf(original));
        PdfFontProgram.CountFaces(decoded).Should().Be(PdfFontProgram.CountFaces(expected));

        for (var face = 0; face < PdfFontProgram.CountFaces(expected); face++)
        {
            var program = PdfFontProgram.Open(decoded, PdfLimitGuard.Default, diagnostics, face);
            var made = PdfFontProgram.Open(expected, PdfLimitGuard.Default, new PdfDiagnostics(), face);

            program.ReadFace().Should().BeEquivalentTo(made.ReadFace());
            program.GlyphCount.Should().Be(made.GlyphCount);
            Enumerable.Range(0, made.GlyphCount).Should().OnlyContain(glyph => program.AdvanceOf(glyph) == made.AdvanceOf(glyph));
            Enumerable.Range(0, 0x10000).Should().OnlyContain(character => program.GlyphOf(character) == made.GlyphOf(character));
        }

        diagnostics.Should().BeEmpty("the checksums are those of the tables as they were made again");
    }

    [Theory]
    [InlineData(TestFonts.NotoSansLatin)]
    [InlineData(TestFonts.NotoSansCollection)]
    public void A_font_that_is_no_web_font_is_read_where_it_lies(string file)
    {
        using var source = PdfFileSource.FromFile(TestFonts.PathOf(file));

        WebFontSource.Open(source, PdfLimitGuard.Default, new PdfDiagnostics()).Should().BeSameAs(source);
    }

    [Fact]
    public void A_source_too_short_for_a_signature_is_no_web_font()
    {
        using var source = new StrictSource("wOF"u8.ToArray());

        WebFontSource.Open(source, PdfLimitGuard.Default, new PdfDiagnostics()).Should().BeSameAs(source);
    }

    [Fact]
    public void A_web_font_that_decodes_to_more_than_the_guard_is_refused()
    {
        var length = TestFonts.Read(TestFonts.NotoSansLatinWoff2).Length;

        Opening(TestFonts.NotoSansLatinWoff2, length).Should().Throw<PdfLimitExceededException>()
            .WithMessage("The web font decodes to more than * bytes. Raise PdfReaderLimits.MaxFontLength to read past it.")
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);
        Opening(TestFonts.NotoSansLatinWoff2, length - 1).Should().Throw<PdfLimitExceededException>()
            .WithMessage("The source holds a web font longer than * bytes. *");
    }

    [Fact]
    public void A_web_font_that_does_not_follow_its_format_is_no_font()
    {
        using var source = PdfFileSource.FromMemory(TestFonts.Read(TestFonts.NotoSansLatinWoff2).AsMemory(0, 1000));

        FluentActions.Invoking(() => WebFontSource.Open(source, PdfLimitGuard.Default, new PdfDiagnostics())).Should().Throw<PdfFontFormatException>()
            .WithMessage("The web font ends before the data it announces.");
    }

    [Fact]
    public void A_source_of_a_signature_alone_is_a_web_font_cut_short()
    {
        using var source = PdfFileSource.FromMemory("wOFF"u8.ToArray());

        FluentActions.Invoking(() => WebFontSource.Open(source, PdfLimitGuard.Default, new PdfDiagnostics())).Should().Throw<PdfFontFormatException>()
            .WithMessage("The web font ends before the data it announces.");
    }

    [Fact]
    public void A_web_font_the_runtime_cannot_decompress_is_reported()
    {
        var diagnostics = new PdfDiagnostics();
        using var source = PdfFileSource.FromMemory(TestFonts.Read(TestFonts.NotoSansLatinWoff2));

        WebFontSource.Open(source, PdfLimitGuard.Default, diagnostics, (_, _) => throw new PlatformNotSupportedException()).Should().BeNull();

        var reported = diagnostics.Should().ContainSingle().Which;
        reported.Code.Should().Be(PdfDiagnosticCode.FontProgramUnsupported);
        reported.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        reported.Message.Should().Be("The web font is compressed by Brotli, which this runtime does not have; it is not read.");
    }

    /// <summary>A source that refuses a read past its length, as one may.</summary>
    private sealed class StrictSource(byte[] data) : PdfFileSource
    {
        public override long Length => data.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(offset + buffer.Length, data.Length, nameof(buffer));
            data.AsSpan((int)offset, buffer.Length).CopyTo(buffer);
            return buffer.Length;
        }
    }

    private static Action Opening(string file, int maxLength) => () =>
    {
        using var source = PdfFileSource.FromMemory(TestFonts.Read(file));
        WebFontSource.Open(source, new PdfLimitGuard(PdfReaderLimits.Default with { MaxFontLength = maxLength }, throwOnLimit: false), new PdfDiagnostics());
    };
}
