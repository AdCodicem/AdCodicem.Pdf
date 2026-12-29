using System.Buffers;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M08's third slice: content read as operators with their operands, inline images whose data nothing delimits for certain
/// included, and content that is damaged, or made to harm, read as far as it goes.
/// </summary>
public class ContentReaderTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("q Q", "q|Q")]
    [InlineData("1 0 0 1 0 0 cm/F1 12 Tf", "1 0 0 1 0 0 cm|/F1 12 Tf")]
    [InlineData("% (comment\n(a)Tj", "(a) Tj")]
    [InlineData("[(a) -20 <41>] TJ", "[(a) -20 <41>] TJ")]
    [InlineData("/Span <</MCID 0 /A [1 <<>>]>> BDC", "/Span <</MCID 0 /A [1 <<>>]>> BDC")]
    [InlineData("true false null x", "true false null x")]
    [InlineData("BX 1 2 nosuch EX", "BX|1 2 nosuch|EX")]
    [InlineData("0 0 1 rg f* T* '", "0 0 1 rg|f*|T*|'")]
    [InlineData("4.0 5. .5 -.5 +3 w", "4.0 5. .5 -.5 +3 w")]
    [InlineData("0 0 mBT", "0 0 mBT", "an operator is a token, however others split it")]
    public void Content_is_a_sequence_of_operators_with_their_operands(string content, string operations, string because = "")
    {
        Read(content, out var diagnostics).Should().Be(operations, because);
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("] q", "q", "syntax.unexpected-token", 0)]
    [InlineData("1 ) w", "1 w", "syntax.unexpected-token", 2)]
    [InlineData("{ 1 } w >> q", "1 w|q", "syntax.unexpected-token", 0)]
    [InlineData("[(a) (b) Tj ET", "[(a) (b)  Tj|ET", "syntax.unexpected-token", 9, "an operator ends the array it comes inside")]
    [InlineData("/P <</MCID 0 BDC", "/P <</MCID 0  BDC", "syntax.unexpected-token", 13)]
    [InlineData("/P <</Self 7 0 R /MCID 0>> BDC", "/P <</Self 7 0 R /MCID 0>> BDC", "syntax.unexpected-token", 15, "a reference is read, and leads to nothing")]
    [InlineData("q 1 2 3", "q", "syntax.truncated-object", 2)]
    [InlineData("q (abc", "q", "syntax.truncated-object", 2)]
    [InlineData("q <41", "q", "syntax.truncated-object", 2)]
    [InlineData("q [1 [2] 3", "q", "syntax.truncated-object", 2)]
    [InlineData("1 BI /W 1 /H 1 /BPC 8 /CS /G ID a EI q", "BI a|q", "syntax.unexpected-token", 2)]
    [InlineData("BI /W 1 Q", "BI |Q", "syntax.unexpected-token", 0, "an image with no data is one with none")]
    [InlineData("BI /W 1 (a) Tj", "BI |Tj", "syntax.unexpected-token", 8, "what is no entry is passed over")]
    [InlineData("BI /W 2 /H 5 0 R /BPC 8 /CS /G ID a( EI Q", "BI a(|Q", "syntax.unexpected-token", 13)]
    [InlineData("BI /W 2 /H /BPC 8 /CS /G ID a( EI Q", "BI a(|Q", "syntax.unexpected-token", 16)]
    [InlineData("BI /W 2 /H 1 >> ID a( EI Q", "BI a(|Q", "syntax.unexpected-token", 13)]
    [InlineData("BI /W 2 /H >> ID a( EI Q", "BI a(|Q", "syntax.unexpected-token", 8)]
    [InlineData("BI /F /Fl [/W 3] true null ID a( EI Q", "BI a(|Q", "syntax.unexpected-token", 10)]
    [InlineData("BI /W 2 /H ID a( EI Q", "BI a(|Q", "syntax.unexpected-token", 8)]
    [InlineData("BI /F /Fl IDabc EI Q", "BI |IDabc|EI|Q", "syntax.unexpected-token", 0, "data that is not text is separated from ID")]
    [InlineData("1 0 0 1 5 5cm Q", "1 0 0 1 5 5cm|Q", "syntax.unexpected-token", 10, "a number is not taken out of a token")]
    [InlineData("-x", "-x", "syntax.unexpected-token", 0)]
    [InlineData("BI", "BI ", "syntax.unexpected-token", 0)]
    [InlineData("BI /W", "BI ", "syntax.unexpected-token", 3)]
    [InlineData("BI /F /Fl ID abc", "BI abc", "syntax.truncated-object", 0)]
    [InlineData("BI /F /Fl ID", "BI ", "syntax.truncated-object", 0)]
    public void What_content_cannot_hold_is_passed_over_and_reported(string content, string operations, string code, int at, string because = "")
    {
        Read(content, out var diagnostics).Should().Be(operations, because);
        diagnostics.Should().Contain(diagnostic => diagnostic.Code.Value == code && diagnostic.Severity == PdfDiagnosticSeverity.Warning
            && diagnostic.Position == -1 && diagnostic.Message.EndsWith($"first at byte {at} of the decoded content.", StringComparison.Ordinal));
    }

    [Fact]
    public void A_reference_in_a_property_list_resolves_to_null()
    {
        using var reader = new PdfContentReader("/P <</Self 7 0 R /MCID 0>> BDC"u8.ToArray(), new PdfDiagnostics());
        reader.Read().Should().BeTrue();

        var properties = (PdfDictionary)reader.ToObject(reader.Operands[1]);

        properties.GetRaw(PdfName.Get("Self")).Should().BeOfType<PdfReference>().Which.Resolve().Should().BeSameAs(PdfNull.Instance);
        properties.GetInteger(PdfName.Get("MCID")).Should().Be(0);
    }

    [Fact]
    public void Each_kind_of_report_comes_once()
    {
        _ = Read("] ] ) q [1 q [1 q", out var diagnostics);

        diagnostics.Should().ContainSingle();
    }

    [Fact]
    public void A_number_too_large_is_null_and_reported()
    {
        var number = new string('9', 400) + ".0";
        using var reader = new PdfContentReader(Encoding.Latin1.GetBytes($"{number} [{number}] w"), new PdfDiagnostics());

        reader.Read().Should().BeTrue();

        reader.Operands.Length.Should().Be(2);
        reader.Operands[0].Kind.Should().Be(PdfContentOperandKind.Null);
        reader.ToObject(reader.Operands[0]).Should().BeSameAs(PdfNull.Instance);
        _ = Read($"{number} w", out var diagnostics);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.SyntaxNumberOutOfRange);
    }

    [Fact]
    public void Operands_past_the_bound_are_dropped_and_reported()
    {
        var content = string.Join(' ', Enumerable.Range(0, 257)) + " x 1 w";
        var diagnostics = new PdfDiagnostics();
        using var reader = new PdfContentReader(Encoding.Latin1.GetBytes(content), diagnostics);

        reader.Read().Should().BeTrue();

        reader.Operands.Length.Should().Be(PdfContentReader.MaxOperands);
        reader.Operands[^1].Number.Should().Be(255);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.ContentOperandsDropped);
        reader.Read().Should().BeTrue();
        reader.Operands.Length.Should().Be(1);
    }

    [Fact]
    public void As_many_operands_as_the_bound_are_kept_with_no_report()
    {
        Read(string.Join(' ', Enumerable.Repeat("1", 256)) + " x", out var diagnostics).Should().EndWith("1 x");
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_operand_says_its_kind_its_place_and_its_number()
    {
        using var reader = new PdfContentReader(Encoding.Latin1.GetBytes(" 1 2.5 true false null /N (s) <41> [1] <<>> x"), new PdfDiagnostics());

        reader.Read().Should().BeTrue();

        reader.Operands.ToArray().Select(operand => operand.Kind).Should().Equal(
            PdfContentOperandKind.Integer, PdfContentOperandKind.Real, PdfContentOperandKind.Boolean, PdfContentOperandKind.Boolean, PdfContentOperandKind.Null,
            PdfContentOperandKind.Name, PdfContentOperandKind.String, PdfContentOperandKind.String, PdfContentOperandKind.Array, PdfContentOperandKind.Dictionary);
        reader.Operands.ToArray().Take(4).Select(operand => operand.Number).Should().Equal(1, 2.5, 1, 0);
        reader.Operands[0].Start.Should().Be(1);
        reader.Operands[1].Start.Should().Be(3);
        reader.Operands[1].End.Should().Be(6);
        reader.Position.Should().Be(44);
        reader.Read().Should().BeFalse();
        reader.Operands.IsEmpty.Should().BeTrue();
        reader.Operator.IsEmpty.Should().BeTrue();
        reader.Read().Should().BeFalse("the end stays the end");
    }

    [Theory]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G /L 4 ID a EI EI Q", "a EI", "the length it gives")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G /Length 4 ID a EI EI Q", "a EI")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G /L 9 /Length 4 ID a EI EI Q", "a EI", "the full name counts")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G /Length 4 /L 9 ID a EI EI Q", "a EI")]
    [InlineData("BI /F /Fl /L 4 ID\r\na EI EI Q", "a EI", "a line ending is one separator")]
    [InlineData("BI /F /Fl /L 4 ID\r\na EIEI Q", "a EI")]
    [InlineData("BI /F /Fl /L 5 ID\r\na EI EI Q", "\na EI", "or two bytes, the second the data's")]
    [InlineData("BI /W 4 /H 1 /BPC 8 /CS /G ID a EI EI Q", "a EI", "the length its dimensions make")]
    [InlineData("BI /W 4 /H 1 /BPC 8 /CS /DeviceGray /F null ID a EI EI Q", "a EI")]
    [InlineData("BI /W 4 /H 1 /BPC 8 /CS /DeviceGray /F [] ID a EI EI Q", "a EI")]
    [InlineData("BI /W 2 /H 2 /BPC 8 /CS /I ID a EI Q", "a", "a space it does not know has no length")]
    [InlineData("BI /W 4 /H 1 /BPC 8 /CS [/I /RGB 1 <000000FFFFFF>] ID a EI EI Q", "a EI")]
    [InlineData("BI /W 4 /H 1 /BPC 8 /CS [/Indexed /RGB 1 <000000FFFFFF>] ID a EI EI Q", "a EI")]
    [InlineData("BI /W 1 /H 2 /BPC 8 /CS /RGB ID aa EI  EI Q", "aa EI ")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /CMYK ID a EI EI Q", "a EI")]
    [InlineData("BI /W 32 /H 1 /IM true ID a EI EI Q", "a EI", "a mask has a bit a sample")]
    [InlineData("BI /W 25 /H 1 /IM true /BPC 8 /CS /RGB ID a EI EI Q", "a EI")]
    [InlineData("BI /Width 2 /Height 2 /BitsPerComponent 8 /ColorSpace /DeviceGray /ImageMask false ID a EI EI Q", "a EI")]
    [InlineData("BI /W 1 /H 4 /BPC 1 /CS /G ID a EI EI Q", "a EI", "a row is whole bytes")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G ID aEI Q", "a", "nothing need separate the data from EI")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G ID a\r\nEI", "a")]
    [InlineData("BI /L 0 ID EI Q", "")]
    [InlineData("BI /W 4 /H 1 /BPC 8 /CS /G /L 99999999999 ID a EI EI Q", "a EI", "a length no content has is none, and its dimensions make one")]
    [InlineData("BI /W 4 /H 1 /BPC 8 /CS /G /L -1 ID a EI EI Q", "a EI")]
    public void An_inline_image_whose_length_is_known_holds_any_bytes(string content, string data, string because = "")
    {
        Read(content, out var diagnostics).Split('|')[0].Should().Be("BI " + data, because);
        diagnostics.Where(diagnostic => diagnostic.Code != PdfDiagnosticCode.SyntaxKeyRepeated && !(because.StartsWith("a space", StringComparison.Ordinal) && diagnostic.Code == PdfDiagnosticCode.ContentInlineImageEndGuessed))
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData("BI /F /Fl ID abc\nEI Q", "abc|Q")]
    [InlineData("BI /W 0 /H 1 /BPC 8 /CS /G ID EI \u00ffb EI Q", "EI \u00ffb|Q", "no width makes no length, not one of 0")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /Fancy ID EI \u00ffb EI Q", "EI \u00ffb|Q")]
    [InlineData("BI /W 2305843009213693952 /H 1 /BPC 8 /CS /CMYK ID EI \u00ffb EI Q", "EI \u00ffb|Q", "nor does a row of 2^64 bytes, 0 in 64 bits")]
    [InlineData("BI /W 1824726041 /H 1263665316 /BPC 16 /CS /CMYK ID a EI bbbbbbbbbbbbbbbbbbbbbbbbbbb EI Q", "a|bbbbbbbbbbbbbbbbbbbbbbbbbbb|EI|Q", "nor 2^64 + 32 bytes, 32 in 64 bits")]
    [InlineData("BI /F /Fl ID aEIb EIc \nEI\nQ", "aEIb EIc |Q", "EI is a token")]
    [InlineData("BI /F /Fl ID a\u0080EI Q", "a\u0080|Q", "nothing need separate it from the data")]
    [InlineData("BI /F /Fl ID a\u0080EI/G gs", "a\u0080|/G gs")]
    [InlineData("BI /F /Fl ID a EI \u00ff(\u0081b EI Q (a) Tj", "a EI \u00ff(\u0081b|Q|(a) Tj", "text follows an operator")]
    [InlineData("BI /F /Fl ID aEI 1234567890123\u00ff EI Q", "aEI 1234567890123\u00ff|Q")]
    [InlineData("BI /F /Fl ID aEI 12345678901234\u00ff\nEI Q", "a|12345678901234\u00ff|EI|Q", "fifteen bytes are looked at")]
    [InlineData("BI /F /Fl ID a EI (\u00ff) Tj", "a|(\u00ff) Tj", "a string holds any byte")]
    [InlineData("BI /F /Fl ID a EI %\u00ff\nQ", "a|Q", "and so does a comment")]
    [InlineData("BI /F /Fl ID aEI (\u00ff b EI Q", "aEI (\u00ff b|Q", "unless nothing separates EI either")]
    [InlineData("BI /F /Fl ID a EI \u00ffb\nEI \u00ff", "a|\u00ffb|EI|\u00ff", "where text follows none, the first between white space ends it")]
    [InlineData("BI /F /Fl ID\r\na EI Q", "a|Q", "a line ending is one separator")]
    [InlineData("BI /F /AHx ID 00ff>EI Q", "00ff>|Q")]
    [InlineData("BI /F /AHx ID00ff> EI Q", "00ff>|Q", "nothing need separate text from ID")]
    [InlineData("BI /F /ASCIIHexDecode ID\n00ff> EI Q", "00ff>|Q")]
    [InlineData("BI /F [/A85 /Fl] ID<~abc~>EI Q", "<~abc~>|Q")]
    [InlineData("BI /F /ASCII85Decode ID abcEI\nabcdefghijklmnopqrst~>\nEI Q", "abcEI\nabcdefghijklmnopqrst~>|Q", "a line of text may end in EI")]
    [InlineData("BI /F /A85 ID abc\nEI(7cURD]abcdefghijk\nEI~>\nEI Q", "abc\nEI(7cURD]abcdefghijk\nEI~>|Q", "or start so, and every delimiter is a digit")]
    [InlineData("BI /F /A85 ID a>EI/bcdefghijklmnopq\n~> \n EI Q", "a>EI/bcdefghijklmnopq\n~> \n|Q")]
    [InlineData("BI /F /A85 ID abc~>EIx~>EI Q", "abc~>EIx~>|Q", "EI is a token")]
    [InlineData("BI /F /AHx ID 00>EIx>EI Q", "00>EIx>|Q")]
    [InlineData("BI /F /A85 ID abc\nEI Q", "abc|Q", "without the marker, the first between white space ends it")]
    [InlineData("BI /F /A85 ID abc~\n>\nEI Q BI /F /A85 ID d~>\nEI Q", "abc~\n>|Q|BI d~>|Q", "a line ending may part the marker")]
    [InlineData("BI /F /A85 ID abc~\r\n>EI Q", "abc~\r\n>|Q")]
    [InlineData("BI /F /A85 ID a~   >EIb EI Q", "a~   >EIb|Q")]
    [InlineData("BI /F /A85 ID abc\nEI Q BI /F /A85 ID d~>\nEI Q", "abc|Q|BI d~>|Q", "the next image's marker is not its own")]
    [InlineData("BI /F /A85 ID >EI/ EI Q", ">EI/|Q")]
    [InlineData("BI /F /A85 ID~>EI Q", "~>|Q")]
    [InlineData("BI /F /A85 ID abc~   >EI/G EI Q", "abc~   >EI/G|Q", "no more than a line ending parts the marker")]
    [InlineData("BI /F /A85 ID a~xEI/G EI Q", "a~xEI/G|Q")]
    [InlineData("BI /F /AHx ID 0EI/G EI Q", "0EI/G|Q")]
    [InlineData("BI /F /Fl ID a~>EI/\u00ff EI \u00ff", "a~>EI/\u00ff|\u00ff", "the marker ends text alone")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G ID a EIx EI Q", "a EIx|Q", "a length that leads to a longer token is not one")]
    [InlineData("BI /F /AHx ID EI Q", "|Q")]
    [InlineData("BI /F /Fl ID a\nEI Q BT /\u00cb\u00ce 12 Tf ET BI /F /Fl ID b EI Q", "a|Q|BT|/\u00cb\u00ce 12 Tf|ET|BI b|Q", "a name holds any byte")]
    [InlineData("BI /F /Fl ID a\nEI\0Q BI /F /Fl ID b EI Q", "a|Q|BI b|Q", "NUL is white space")]
    [InlineData("BI /F /Fl ID a EI\0\0b EI Q", "a EI\0\0b|Q", "and one of many is data")]
    [InlineData("BI /F [/A85 /Fl] ID abc EI", "abc|")]
    [InlineData("BI /F /Fl ID EI Q", "|Q", "the data may be none")]
    [InlineData("BI /F /Fl ID  EI Q", "|Q")]
    [InlineData("BI /F /Fl /L 2 ID abc EI Q", "abc|Q", "a length that leads to no EI is not one")]
    [InlineData("BI /F /Fl /L 200 ID abc EI Q", "abc|Q")]
    [InlineData("BI /F /Fl /L -1 ID abc EI Q", "abc|Q")]
    [InlineData("BI /F /Fl /L 2.5 ID abc EI Q", "abc|Q")]
    [InlineData("BI /F /Fl /L 99999999999 ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 3 /H 1 /BPC 8 /CS /Fancy ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 3 /H 1 /BPC 8 /CS [/Lab] ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 3 /H 1 /BPC 7 /CS /G ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 3 /H 1 /CS /G ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 3 /H 1 /BPC 8 ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 0 /H 1 /BPC 8 /CS /G ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 3 /H 0 /BPC 8 /CS /G ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 3 /BPC 8 /CS /G ID abc EI Q", "abc|Q")]
    [InlineData("BI /H 3 /BPC 8 /CS /G ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 2147483647 /H 2147483647 /BPC 16 /CS /CMYK ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 99999999999 /H 1 /BPC 8 /CS /G ID abc EI Q", "abc|Q")]
    [InlineData("BI /W 1 /H 99999999999 /BPC 8 /CS /G ID abc EI Q", "abc|Q")]
    public void An_inline_image_of_unknown_length_ends_at_the_EI_text_follows(string content, string rest, string because = "")
    {
        Read(content, out var diagnostics).Should().Be("BI " + rest.TrimEnd('|'), because);
        diagnostics.Where(diagnostic => diagnostic.Code != PdfDiagnosticCode.SyntaxUnexpectedToken).Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.ContentInlineImageEndGuessed);
    }

    [Fact]
    public void Images_no_text_follows_are_not_each_searched_for_to_the_end()
    {
        // Each ends at the first EI between white space, and none has text after it: searched apart, the last would be looked for from each.
        var binary = string.Concat(Enumerable.Repeat("BI /F /Fl ID a EI \u00ff ", 40_000));
        var text = string.Concat(Enumerable.Repeat("BI /F /AHx ID a EI \u00ff BI /F /A85 ID a EI \u00ff ", 40_000));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        Read(binary + text, out _).Split('|').Count(operation => operation == "BI a").Should().Be(120_000);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "a search from each image to the end reads some eighty billion bytes");
    }

    [Fact]
    public void White_space_past_what_separates_an_image_from_its_EI_is_the_datas()
    {
        var spaces = new string(' ', 100);

        Read($"BI /F /Fl /L 1 ID a{spaces}EI Q", out var diagnostics).Should().Be($"BI a{spaces[1..]}|Q");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.ContentInlineImageEndGuessed);
        Read($"BI /F /Fl /L 1 ID a{spaces[..65]}EI Q", out diagnostics).Should().Be($"BI a{spaces[..64]}|Q");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.ContentInlineImageEndGuessed);
        Read($"BI /F /Fl /L 1 ID a{spaces[..64]}EI Q", out diagnostics).Should().Be("BI a|Q");
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_inline_images_entries_are_an_image_XObjects()
    {
        const string content = "BI /W 2 /H 3 /BPC 8 /CS /RGB /F [/AHx /A85 /LZW /Fl /RL /CCF /DCT /Own] /DP [null] /D [0 1] /IM false /I true /L 1 /Mine 4 ID a EI "
            + "BI /CS [/I /G 1 <00FF>] /F /Fl ID a EI BI /CS /CMYK /F /FlateDecode ID a EI BI /CS 4 ID a EI";

        Entries(content).Should().Equal(
            "/BitsPerComponent 8 /ColorSpace /DeviceRGB /Decode [0 1] /DecodeParms [null] /Filter [/ASCIIHexDecode /ASCII85Decode /LZWDecode /FlateDecode /RunLengthDecode /CCITTFaxDecode /DCTDecode /Own] "
                + "/Height 3 /ImageMask false /Interpolate true /Length 1 /Mine 4 /Width 2",
            "/ColorSpace [/Indexed /DeviceGray 1 <00FF>] /Filter /FlateDecode",
            "/ColorSpace /DeviceCMYK /Filter /FlateDecode",
            "/ColorSpace 4");
    }

    [Theory]
    [InlineData("/W 1 /Width 2", "/Width 2")]
    [InlineData("/Width 2 /W 1", "/Width 2")]
    [InlineData("/W 1 /W 2", "/Width 2")]
    [InlineData("/Width 1 /Width 2", "/Width 2")]
    public void An_entry_given_twice_has_what_its_full_name_gives_last_and_is_reported(string entries, string kept)
    {
        var content = $"BI {entries} /F /Fl ID a EI";

        Entries(content).Should().Equal("/Filter /FlateDecode " + kept);
        _ = Read(content, out var diagnostics);
        diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.SyntaxKeyRepeated);
    }

    [Fact]
    public void An_operand_nested_past_the_bound_is_read_as_far_as_the_bound()
    {
        var diagnostics = new PdfDiagnostics();
        using var reader = new PdfContentReader(Encoding.Latin1.GetBytes($"{new string('[', 100_000)}{new string(']', 100_000)} x q"), diagnostics, maxDepth: 10);

        reader.Read().Should().BeTrue();
        reader.Operands.Length.Should().Be(1);
        diagnostics.Should().BeEmpty("passing over it counts, and does not nest");
        _ = reader.ToObject(reader.Operands[0]);
        diagnostics.Should().NotBeEmpty();
        reader.Read().Should().BeTrue();
        Encoding.Latin1.GetString(reader.Operator).Should().Be("q");

        diagnostics = new PdfDiagnostics();
        using var shallow = new PdfContentReader(Encoding.Latin1.GetBytes($"{new string('[', 20)}{new string(']', 20)} x"), diagnostics, maxDepth: 10);
        shallow.Read().Should().BeTrue();
        _ = shallow.ToObject(shallow.Operands[0]);
        diagnostics.Should().NotBeEmpty("the bound is the one given, not the parser's own");
    }

    [Fact]
    public void A_reader_disposed_twice_gives_back_its_operands_once()
    {
        var disposed = new PdfContentReader("1 x"u8.ToArray(), new PdfDiagnostics());
        disposed.Dispose();
        disposed.Dispose();
        using var one = new PdfContentReader("1 x"u8.ToArray(), new PdfDiagnostics());
        using var other = new PdfContentReader("2 x"u8.ToArray(), new PdfDiagnostics());

        (one.Read() && other.Read()).Should().BeTrue();

        one.Operands[0].Number.Should().Be(1, "no other reader has its operands");
    }

    [Fact]
    public void Content_is_read_with_nothing_allocated()
    {
        var content = Encoding.Latin1.GetBytes(string.Concat(Enumerable.Repeat("q 1 0 0 1 2 3 cm BT /F1 12 Tf [(a) -20 (b)] TJ ET /P <</MCID 0>> BDC EMC BI /W 1 /H 1 /BPC 8 /CS /G ID a EI Q\n", 200)));
        var diagnostics = new PdfDiagnostics();

        Allocations.Least(
            () =>
            {
                using var reader = new PdfContentReader(content, diagnostics);
                var count = 0;

                while (reader.Read())
                {
                    count += 1 + reader.Operands.Length;
                }

                return count;
            },
            out var read).Should().Be(0);
        read.Should().Be(200 * 21);
    }

    [Fact]
    public void Operands_dropped_by_the_thousand_cost_one_report()
    {
        var content = Encoding.Latin1.GetBytes(new string('/', 100_000));

        Allocations.Least(
            () =>
            {
                var diagnostics = new PdfDiagnostics();
                using var reader = new PdfContentReader(content, diagnostics);

                while (reader.Read())
                {
                }

                return diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.ContentOperandsDropped);
            },
            out var reports).Should().BeLessThan(16 * 1024);
        reports.Should().Be(1);
    }

    [Fact]
    public void Any_bytes_are_read_to_their_end_and_every_read_advances()
    {
        var pieces = Gen.Elements(
            "BI", "ID", "EI", " ", "\n", "\r\n", "/W", "/L", "/F", "/CS", "/H", "/BPC", "1", "99999999999", "-", "2.", "[", "]", "<<", ">>", "<", ">", "(", ")", "\\", "{", "}",
            "%", "q", "Q", "null", "true", "R", "/", "#", "\0", "\u00ff", "/G", "/RGB", "ET", "BT", "BDC", "EMC", "cm");

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(3000).WithReplay(0x3C08_0001UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true),
            Prop.ForAll(Gen.ArrayOf(pieces).ToArbitrary(), parts =>
            {
                var content = Encoding.Latin1.GetBytes(string.Concat(parts));
                var diagnostics = new PdfDiagnostics();
                using var reader = new PdfContentReader(content, diagnostics);
                var before = -1;

                while (reader.Read())
                {
                    reader.Position.Should().BeGreaterThan(before);
                    before = reader.Position;
                    (reader.Operator.Length > 0).Should().BeTrue();

                    foreach (var operand in reader.Operands)
                    {
                        (operand.Start < operand.End && operand.End <= content.Length).Should().BeTrue();
                        _ = reader.ToObject(operand);
                    }

                    if (reader.Operator.SequenceEqual("BI"u8))
                    {
                        var image = reader.Image;
                        (image.DictionaryStart <= image.DictionaryEnd && image.DictionaryEnd <= image.DataStart && image.DataStart <= image.DataEnd && image.DataEnd <= content.Length)
                            .Should().BeTrue();
                        _ = reader.ToDictionary(image);
                    }
                }

                _ = PdfContentBalance.Of(content, diagnostics);
            }));
    }

    /// <summary>Reads content, each operation as its operands' text and its operator; an inline image as its data.</summary>
    private static string Read(string content, out PdfDiagnostics diagnostics)
    {
        diagnostics = new PdfDiagnostics();
        var bytes = Encoding.Latin1.GetBytes(content);
        using var reader = new PdfContentReader(bytes, diagnostics);
        var operations = new List<string>();

        while (reader.Read())
        {
            var operation = Encoding.Latin1.GetString(reader.Operator);

            if (operation == "BI")
            {
                operations.Add("BI " + Encoding.Latin1.GetString(bytes[reader.Image.DataStart..reader.Image.DataEnd]));
                continue;
            }

            var words = new List<string>();

            foreach (var operand in reader.Operands)
            {
                words.Add(content[operand.Start..operand.End]);
            }

            operations.Add(string.Join(' ', [.. words, operation]));
        }

        return string.Join('|', operations);
    }

    /// <summary>Gives each inline image's entries, in the order of their names.</summary>
    private static List<string> Entries(string content)
    {
        using var reader = new PdfContentReader(Encoding.Latin1.GetBytes(content), new PdfDiagnostics());
        var images = new List<string>();

        while (reader.Read())
        {
            images.Add(string.Join(' ', reader.ToDictionary(reader.Image).Select(entry => $"/{entry.Key.Value} {Text(entry.Value)}").Order(StringComparer.Ordinal)));
        }

        return images;
    }

    private static string Text(PdfObject value)
    {
        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer().Write(value, output);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }
}
