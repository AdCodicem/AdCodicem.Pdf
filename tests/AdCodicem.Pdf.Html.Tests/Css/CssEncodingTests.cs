using System.Text;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>How a stylesheet's bytes are decoded (CSS Syntax 3, section 3.2), beside what css-parsing-tests asserts.</summary>
public class CssEncodingTests
{
    [Fact]
    public void A_byte_order_mark_goes_before_every_label()
    {
        CssEncoding.Decode([0xEF, 0xBB, 0xBF, 0xC3, 0xA9], "windows-1252").Should().Be("é");
        CssEncoding.Decode([0xFE, 0xFF, 0x00, 0xE9], "utf-8").Should().Be("é");
        CssEncoding.Decode([0xFF, 0xFE, 0xE9, 0x00], "utf-8").Should().Be("é");
    }

    [Fact]
    public void Half_a_byte_order_mark_is_none()
    {
        CssEncoding.Decode([0xFE, 0x61], "windows-1252").Should().Be("þa");
        CssEncoding.Decode([0xFF, 0x61], "windows-1252").Should().Be("ÿa");
        CssEncoding.Decode([0xFE], "windows-1252").Should().Be("þ");
    }

    [Fact]
    public void The_protocol_goes_before_the_declaration_which_goes_before_the_document()
    {
        var declared = Encoding.Latin1.GetBytes("@charset \"iso-8859-5\";\u00B0");

        CssEncoding.Decode(declared, "windows-1252", "koi8-r").Should().EndWith("°");
        CssEncoding.Decode(declared, "", "koi8-r").Should().EndWith("А");
        CssEncoding.Decode(declared, "no such label", "koi8-r").Should().EndWith("А");
        CssEncoding.Decode([0xC1], "", "koi8-r").Should().Be("а");
        CssEncoding.Decode([0xC3, 0xA9]).Should().Be("é");
        CssEncoding.Decode([0xC3]).Should().Be("\uFFFD");
        CssEncoding.Decode([]).Should().BeEmpty();
    }

    [Theory]
    [InlineData("@charset \"windows-1252\";", true)]
    [InlineData("@charset \" Windows-1252\t\";", true)]
    [InlineData("@charset 'windows-1252';", false)]
    [InlineData("@CHARSET \"windows-1252\";", false)]
    [InlineData("@charset  \"windows-1252\";", false)]
    [InlineData(" @charset \"windows-1252\";", false)]
    [InlineData("@charset \"windows-1252\" ;", false)]
    [InlineData("@charset \"windows-1252", false)]
    [InlineData("@charset \"windows-1252\"", false)]
    [InlineData("@charset \"utf-16le\";", false)]
    [InlineData("@charset \"utf-16be\";", false)]
    [InlineData("@charset \"windows-1252\0\";", false)]
    public void A_declaration_is_its_exact_first_bytes(string text, bool isRead) =>
        CssEncoding.Decode([.. Encoding.Latin1.GetBytes(text), 0xE9]).Should().Be(text + (isRead ? "é" : "\uFFFD"));

    [Fact]
    public void A_declaration_is_looked_for_in_the_first_1024_bytes()
    {
        const string start = "@charset \"";
        const string end = "windows-1252\";";

        // The label is trimmed, so the declaration is as long as the white space in it.
        Decoded(1024).Should().EndWith("é");
        Decoded(1025).Should().EndWith("\uFFFD");

        static string Decoded(int length) => CssEncoding.Decode([.. Encoding.ASCII.GetBytes(start + new string(' ', length - start.Length - end.Length) + end), 0xE9]);
    }

    /// <summary>One label of each encoding of the Encoding Standard .NET has a decoder for.</summary>
    [Theory]
    [InlineData("utf-8", "é", new byte[] { 0xC3, 0xA9 })]
    [InlineData("866", "А", new byte[] { 0x80 })]
    [InlineData("latin2", "Ą", new byte[] { 0xA1 })]
    [InlineData("latin3", "Ħ", new byte[] { 0xA1 })]
    [InlineData("latin4", "Ą", new byte[] { 0xA1 })]
    [InlineData("cyrillic", "Ё", new byte[] { 0xA1 })]
    [InlineData("arabic", "،", new byte[] { 0xAC })]
    [InlineData("greek", "Α", new byte[] { 0xC1 })]
    [InlineData("hebrew", "א", new byte[] { 0xE0 })]
    [InlineData("logical", "א", new byte[] { 0xE0 })]
    [InlineData("iso-8859-13", "”", new byte[] { 0xA1 })]
    [InlineData("l9", "€", new byte[] { 0xA4 })]
    [InlineData("koi8-r", "ю", new byte[] { 0xC0 })]
    [InlineData("koi8-u", "є", new byte[] { 0xA4 })]
    [InlineData("macintosh", "Ä", new byte[] { 0x80 })]
    [InlineData("tis-620", "ก", new byte[] { 0xA1 })]
    [InlineData("windows-1250", "€", new byte[] { 0x80 })]
    [InlineData("windows-1251", "Ђ", new byte[] { 0x80 })]
    [InlineData("iso-8859-1", "€", new byte[] { 0x80 })]
    [InlineData("windows-1253", "€", new byte[] { 0x80 })]
    [InlineData("latin5", "Ğ", new byte[] { 0xD0 })]
    [InlineData("windows-1255", "א", new byte[] { 0xE0 })]
    [InlineData("windows-1256", "پ", new byte[] { 0x81 })]
    [InlineData("windows-1257", "Ą", new byte[] { 0xC0 })]
    [InlineData("windows-1258", "₫", new byte[] { 0xFE })]
    [InlineData("x-mac-cyrillic", "А", new byte[] { 0x80 })]
    [InlineData("gbk", "啊", new byte[] { 0xB0, 0xA1 })]
    [InlineData("big5", "一", new byte[] { 0xA4, 0x40 })]
    [InlineData("euc-jp", "亜", new byte[] { 0xB0, 0xA1 })]
    [InlineData("iso-2022-jp", "亜", new byte[] { 0x1B, 0x24, 0x42, 0x30, 0x21, 0x1B, 0x28, 0x42 })]
    [InlineData("shift_jis", "亜", new byte[] { 0x88, 0x9F })]
    [InlineData("euc-kr", "가", new byte[] { 0xB0, 0xA1 })]
    [InlineData("utf-16be", "é", new byte[] { 0x00, 0xE9 })]
    [InlineData("UTF-16", "é", new byte[] { 0xE9, 0x00 })]
    public void A_label_of_the_protocol_names_its_encoding(string label, string text, byte[] bytes) =>
        CssEncoding.Decode(bytes, label).Should().Be(text);

    [Theory]
    [InlineData("")]
    [InlineData("utf-7")]
    [InlineData("iso-8859-10")]
    [InlineData("x-user-defined")]
    [InlineData("replacement")]
    [InlineData("\u212Aoi8-r")]
    [InlineData("hz-gb-2312")]
    [InlineData("a-label-of-one-character-too-many")]
    [InlineData("a label of more than the thirty-two characters one may have")]
    public void A_label_that_names_none_there_is_a_decoder_for_leaves_the_next_source_to_answer(string label)
    {
        CssEncoding.Find(label).Should().BeNull();
        CssEncoding.Decode([0xE9], label, "windows-1252").Should().Be("é");
    }

    [Theory]
    [InlineData(65001, "unicode-1-1-utf-8 unicode11utf8 unicode20utf8 utf-8 utf8 x-unicode20utf8")]
    [InlineData(866, "866 cp866 csibm866 ibm866")]
    [InlineData(28592, "csisolatin2 iso-8859-2 iso-ir-101 iso8859-2 iso88592 iso_8859-2 iso_8859-2:1987 l2 latin2")]
    [InlineData(28593, "csisolatin3 iso-8859-3 iso-ir-109 iso8859-3 iso88593 iso_8859-3 iso_8859-3:1988 l3 latin3")]
    [InlineData(28594, "csisolatin4 iso-8859-4 iso-ir-110 iso8859-4 iso88594 iso_8859-4 iso_8859-4:1988 l4 latin4")]
    [InlineData(28595, "csisolatincyrillic cyrillic iso-8859-5 iso-ir-144 iso8859-5 iso88595 iso_8859-5 iso_8859-5:1988")]
    [InlineData(28596, "arabic asmo-708 csiso88596e csiso88596i csisolatinarabic ecma-114 iso-8859-6 iso-8859-6-e iso-8859-6-i iso-ir-127 iso8859-6 iso88596 iso_8859-6 iso_8859-6:1987")]
    [InlineData(28597, "csisolatingreek ecma-118 elot_928 greek greek8 iso-8859-7 iso-ir-126 iso8859-7 iso88597 iso_8859-7 iso_8859-7:1987 sun_eu_greek")]
    [InlineData(28598, "csiso88598e csisolatinhebrew hebrew iso-8859-8 iso-8859-8-e iso-ir-138 iso8859-8 iso88598 iso_8859-8 iso_8859-8:1988 visual")]
    [InlineData(38598, "csiso88598i iso-8859-8-i logical")]
    [InlineData(28603, "iso-8859-13 iso8859-13 iso885913")]
    [InlineData(28605, "csisolatin9 iso-8859-15 iso8859-15 iso885915 iso_8859-15 l9")]
    [InlineData(20866, "cskoi8r koi koi8 koi8-r koi8_r")]
    [InlineData(21866, "koi8-ru koi8-u")]
    [InlineData(10000, "csmacintosh mac macintosh x-mac-roman")]
    [InlineData(874, "dos-874 iso-8859-11 iso8859-11 iso885911 tis-620 windows-874")]
    [InlineData(1250, "cp1250 windows-1250 x-cp1250")]
    [InlineData(1251, "cp1251 windows-1251 x-cp1251")]
    [InlineData(1252, "ansi_x3.4-1968 ascii cp1252 cp819 csisolatin1 ibm819 iso-8859-1 iso-ir-100 iso8859-1 iso88591 iso_8859-1 iso_8859-1:1987 l1 latin1 us-ascii windows-1252 x-cp1252")]
    [InlineData(1253, "cp1253 windows-1253 x-cp1253")]
    [InlineData(1254, "cp1254 csisolatin5 iso-8859-9 iso-ir-148 iso8859-9 iso88599 iso_8859-9 iso_8859-9:1989 l5 latin5 windows-1254 x-cp1254")]
    [InlineData(1255, "cp1255 windows-1255 x-cp1255")]
    [InlineData(1256, "cp1256 windows-1256 x-cp1256")]
    [InlineData(1257, "cp1257 windows-1257 x-cp1257")]
    [InlineData(1258, "cp1258 windows-1258 x-cp1258")]
    [InlineData(10017, "x-mac-cyrillic x-mac-ukrainian")]
    [InlineData(54936, "chinese csgb2312 csiso58gb231280 gb2312 gb_2312 gb_2312-80 gbk iso-ir-58 x-gbk gb18030")]
    [InlineData(950, "big5 big5-hkscs cn-big5 csbig5 x-x-big5")]
    [InlineData(51932, "cseucpkdfmtjapanese euc-jp x-euc-jp")]
    [InlineData(50220, "csiso2022jp iso-2022-jp")]
    [InlineData(932, "csshiftjis ms932 ms_kanji shift-jis shift_jis sjis windows-31j x-sjis")]
    [InlineData(949, "cseuckr csksc56011987 euc-kr iso-ir-149 korean ks_c_5601-1987 ks_c_5601-1989 ksc5601 ksc_5601 windows-949")]
    [InlineData(1201, "unicodefffe utf-16be")]
    [InlineData(1200, "csunicode iso-10646-ucs-2 ucs-2 unicode unicodefeff utf-16 utf-16le")]
    public void Every_label_of_the_standard_names_its_encoding_and_one_misspelled_does_not(int codePage, string labels)
    {
        var table = labels.Split(' ');

        foreach (var label in table)
        {
            CodePageOf(label).Should().Be(codePage, label);
            Misspelled.Of(label, table).Select(CodePageOf).Should().NotContain(codePage, label);
        }

        static int? CodePageOf(string label) => CssEncoding.Find(label)?.CodePage;
    }
}
