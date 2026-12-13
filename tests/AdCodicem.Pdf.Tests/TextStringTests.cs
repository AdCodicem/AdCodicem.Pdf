using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// How a string reads as text and how a text is written as a string: PDFDocEncoding, UTF-16 and UTF-8 behind their byte
/// order marks, and the language escapes (ISO 32000-2 7.9.2.2, Annex D).
/// </summary>
public sealed class TextStringTests
{
    /// <summary>
    /// The characters of PDFDocEncoding's codes 0x18 to 0x1F and 0x80 to 0x9E, then 0xA0, transcribed from ISO 32000-2
    /// Table D.2: where it is not Latin-1.
    /// </summary>
    public const string PdfDocEncodingOutsideLatin1 =
        "\u02D8\u02C7\u02C6\u02D9\u02DD\u02DB\u02DA\u02DC"
        + "\u2022\u2020\u2021\u2026\u2014\u2013\u0192\u2044\u2039\u203A\u2212\u2030\u201E\u201C\u201D\u2018"
        + "\u2019\u201A\u2122\uFB01\uFB02\u0141\u0152\u0160\u0178\u017D\u0131\u0142\u0153\u0161\u017E"
        + "\u20AC";

    /// <summary>Says whether Table D.2 gives <paramref name="character"/> a defined code.</summary>
    public static bool HasPdfDocEncodingCode(char character) =>
        character is '\t' or '\n' or '\r' or (>= ' ' and <= '~') or (>= '\u00A1' and <= '\u00FF' and not '\u00AD')
        || PdfDocEncodingOutsideLatin1.Contains(character, StringComparison.Ordinal);

    [Fact]
    public void Every_PDFDocEncoding_code_reads_as_Table_D_2_gives_it_and_an_undefined_one_as_its_own_number()
    {
        var bytes = new byte[256];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)i;
        }

        var text = new PdfString(bytes).ToText();

        for (var code = 0; code < 256; code++)
        {
            var expected = code switch
            {
                >= 0x18 and <= 0x1F => PdfDocEncodingOutsideLatin1[code - 0x18],
                >= 0x80 and <= 0x9E => PdfDocEncodingOutsideLatin1[8 + code - 0x80],
                0xA0 => '\u20AC',
                _ => (char)code,
            };

            text[code].Should().Be(expected, $"code 0x{code:X2} reads as Table D.2 gives it");
        }
    }

    [Fact]
    public void A_text_PDFDocEncoding_holds_is_written_a_byte_per_character()
    {
        const string text = "Caf\u00E9 \u2022 12\u20AC\u2122\tfin\r\n\u0152uvre \uFB01l";
        var written = PdfString.FromText(text);

        written.IsHexadecimal.Should().BeFalse();
        written.Bytes.ToArray().Should().Equal(
            [.. "Caf"u8, 0xE9, 0x20, 0x80, 0x20, .. "12"u8, 0xA0, 0x92, 0x09, .. "fin"u8, 0x0D, 0x0A, 0x96, .. "uvre "u8, 0x93, (byte)'l']);
        written.ToText().Should().Be(text);
    }

    [Theory]
    [InlineData("\u03A9mega")]
    [InlineData("\u00A0")]
    [InlineData("soft\u00ADhyphen")]
    [InlineData("bell\u0007")]
    [InlineData("\u0080")]
    [InlineData("\u009F")]
    [InlineData("\u02D8\U0001F600")]
    public void A_text_PDFDocEncoding_lacks_a_character_of_is_written_in_UTF_16BE_behind_its_mark(string text)
    {
        var written = PdfString.FromText(text);

        written.IsHexadecimal.Should().BeTrue();
        written.Bytes.ToArray().Should().Equal([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)]);
        written.ToText().Should().Be(text);
    }

    [Theory]
    [InlineData("\u00FE\u00FFab")]
    [InlineData("\u00FF\u00FEab")]
    [InlineData("\u00EF\u00BB\u00BFab")]
    public void A_text_that_would_start_with_a_byte_order_mark_is_written_in_UTF_16BE(string text)
    {
        var written = PdfString.FromText(text);

        written.Bytes.Span[..2].ToArray().Should().Equal(0xFE, 0xFF);
        written.ToText().Should().Be(text);
    }

    [Theory]
    [InlineData("\u00FEab")]
    [InlineData("\u00EF\u00BBab")]
    [InlineData("a\u00FE\u00FF")]
    public void A_text_whose_first_bytes_are_no_whole_mark_stays_in_PDFDocEncoding(string text)
    {
        var written = PdfString.FromText(text);

        written.Length.Should().Be(text.Length);
        written.ToText().Should().Be(text);
    }

    [Fact]
    public void An_empty_text_is_an_empty_string()
    {
        var written = PdfString.FromText(string.Empty);

        written.Length.Should().Be(0);
        written.ToText().Should().BeEmpty();
        written.ToString().Should().Be("\"\"");
    }

    [Fact]
    public void A_UTF_8_string_reads_past_its_mark()
    {
        var text = new PdfString((byte[])[0xEF, 0xBB, 0xBF, .. "Caf\u00E9 \u20AC \U0001F600"u8]);

        text.ToText().Should().Be("Caf\u00E9 \u20AC \U0001F600");
        text.ToString().Should().Be("\"Caf\\u00E9 \\u20AC \\uD83D\\uDE00\"");
    }

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0xC3, 0x62 }, "a\uFFFDb")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0xFF, 0xFE }, "a\uFFFD\uFFFD")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0xE2, 0x82 }, "a\uFFFD")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0xED, 0xA0, 0x80 }, "\uFFFD\uFFFD\uFFFD")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0xC0, 0xAF }, "\uFFFD\uFFFD")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF }, "")]
    public void An_invalid_UTF_8_sequence_reads_as_a_replacement_character_for_each_maximal_part(byte[] bytes, string expected)
    {
        new PdfString(bytes).ToText().Should().Be(expected);
    }

    [Theory]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x61, 0x00 }, "a\uFFFD")]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x61, 0x00, 0x62 }, "a\uFFFD")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0xD8, 0x3D, 0x00, 0x61 }, "\uFFFDa")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0xDE, 0x00, 0x00, 0x61 }, "\uFFFDa")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0xD8, 0x3D }, "\uFFFD")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0xD8, 0x3D, 0xDE }, "\uFFFD\uFFFD")]
    [InlineData(new byte[] { 0xFE, 0xFF }, "")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0xFE }, "\uFFFD")]
    public void A_dangling_byte_or_a_lone_surrogate_of_UTF_16_reads_as_a_replacement_character(byte[] bytes, string expected)
    {
        new PdfString(bytes).ToText().Should().Be(expected);
    }

    [Theory]
    [InlineData("\u001Bfr\u001BBonjour", "Bonjour")]
    [InlineData("\u001BfrCA\u001BBonjour", "Bonjour")]
    [InlineData("Hello \u001Ben\u001Bworld \u001Bde\u001BWelt", "Hello world Welt")]
    [InlineData("\u001Bx\u001B", "")]
    [InlineData("\u001B\u001B", "\u001B\u001B")]
    [InlineData("a\u001Bfr", "a\u001Bfr")]
    [InlineData("\u001Ben\u001Bb\u001Bfr", "b\u001Bfr")]
    [InlineData("\u001B[1mBold\u001B[0m", "\u001B[1mBold\u001B[0m")]
    [InlineData("\u001Benglish\u001Btext", "\u001Benglish\u001Btext")]
    [InlineData("\u001B\u001Ben\u001Bz", "\u001Bz")]
    public void A_language_escape_of_one_to_four_code_units_is_removed_from_UTF_16_and_UTF_8_text_and_any_other_kept(string written, string read)
    {
        new PdfString((byte[])[0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(written)]).ToText().Should().Be(read);
        new PdfString((byte[])[0xFF, 0xFE, .. Encoding.Unicode.GetBytes(written)]).ToText().Should().Be(read);
        new PdfString((byte[])[0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(written)]).ToText().Should().Be(read);
        PdfString.FromText(written).ToText().Should().Be(read);
    }

    [Theory]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x1B, 0x65, 0x6E, 0x00, 0x1B, 0x00, 0x61 }, "a")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x1B, 0x65, 0x6E, 0x55, 0x53, 0x00, 0x1B, 0x00, 0x61 }, "a")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x1B, 0x00, 0x61, 0x00, 0x62, 0x00, 0x63, 0x00, 0x64, 0x00, 0x65, 0x00, 0x1B }, "\u001Babcde\u001B")]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x1B, 0x00, 0x61, 0x00 }, "\u001Ba\uFFFD")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x1B, 0x65, 0x6E, 0x55, 0x53, 0x1B, 0x61 }, "a")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x1B, 0x65, 0x6E, 0x55, 0x53, 0x58, 0x1B, 0x61 }, "\u001BenUSX\u001Ba")]
    public void A_language_escape_is_told_by_the_code_units_between_its_marks(byte[] bytes, string read)
    {
        new PdfString(bytes).ToText().Should().Be(read);
    }

    [Fact]
    public void A_language_escape_is_not_described_either()
    {
        var text = PdfString.FromText("\u001Ben\u001BTitle");

        text.ToString().Should().Be("\"Title\"");
    }

    [Fact]
    public void A_UTF_16_code_unit_whose_low_byte_is_an_escape_opens_none()
    {
        // U+011B and U+1B00 hold the byte 1B; only the code unit 001B is an escape.
        new PdfString((byte[])[0xFE, 0xFF, 0x01, 0x1B, 0x1B, 0x00, 0x00, 0x61]).ToText().Should().Be("\u011B\u1B00a");
    }

    [Fact]
    public void In_PDFDocEncoding_the_code_1B_is_the_dot_above_and_opens_no_escape()
    {
        new PdfString("a\u001Bfr\u001Bb"u8.ToArray()).ToText().Should().Be("a\u02D9fr\u02D9b");
    }

    [Fact]
    public void A_corpus_document_s_info_reads_its_accented_title()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("documents/report/libreoffice-report-fr.pdf"));
        var info = document.Trailer.GetDictionary(PdfName.Get("Info")).Required();

        info.GetText(PdfName.Get("Title")).Should().Be("Audit de la cha\u00EEne documentaire \u2014 rapport de synth\u00E8se");
    }

    [Theory]
    [InlineData("a", 0xD800, "b", "U+D800 at character 1")]
    [InlineData("", 0xDE00, "", "U+DE00 at character 0")]
    [InlineData("caf\u00E9", 0xD83D, "", "U+D83D at character 4")]
    [InlineData("", 0xDE00, "\uD83D\uDE00", "U+DE00 at character 0")]
    public void A_text_string_is_not_built_from_text_holding_a_lone_surrogate_as_a_name_is_not(string before, int lone, string after, string where)
    {
        // Built here: an attribute's string loses a lone surrogate when it is compiled.
        var text = before + (char)lone + after;

        // Refused, not replaced by U+FFFD: no text changes on its way to a string, as none does on its way to a name.
        FluentActions.Invoking(() => PdfString.FromText(text)).Should().Throw<ArgumentException>()
            .WithMessage($"The text holds a lone surrogate, {where}, which UTF-16 does not encode.*").And.ParamName.Should().Be("text");
        FluentActions.Invoking(() => PdfName.FromText(text)).Should().Throw<ArgumentException>();

        // A pair is text.
        PdfString.FromText("\uD83D\uDE00").ToText().Should().Be("\uD83D\uDE00");
    }

    [Fact]
    public void A_corpus_document_s_info_reads_its_registered_sign()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("documents/invoice/word-invoice-fr.pdf"));
        var info = document.Trailer.GetDictionary(PdfName.Get("Info")).Required();

        info.GetText(PdfName.Get("Producer")).Should().Be("Microsoft\u00AE Word for Microsoft 365");
    }

    [Fact]
    public void A_corpus_document_s_outline_titles_read_their_accented_text()
    {
        using var document = new PdfReader().Open(Corpus.PathOf("documents/report/libreoffice-report-fr.pdf"));
        var outlines = document.Catalog.Required().GetDictionary(PdfName.Get("Outlines")).Required();
        var top = outlines.GetDictionary(PdfName.Get("First")).Required();

        top.GetText(PdfName.Get("Title")).Should().Be("Audit de la cha\u00EEne documentaire");

        var titles = new List<string?>();
        for (var item = top.GetDictionary(PdfName.Get("First")); item is not null && titles.Count < 20; item = item.GetDictionary(PdfName.Get("Next")))
        {
            titles.Add(item.GetText(PdfName.Get("Title")));
        }

        titles.Should().Equal(
            "Sommaire",
            "1. P\u00E9rim\u00E8tre de la mission",
            "2. M\u00E9thode",
            "3. Constats sur la g\u00E9n\u00E9ration documentaire",
            "4. Constats sur l'archivage",
            "5. Recommandations",
            "6. Trajectoire propos\u00E9e",
            "7. Tableau des mesures",
            "8. Annexe \u2014 note de lecture");
    }
}
