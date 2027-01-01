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
}
