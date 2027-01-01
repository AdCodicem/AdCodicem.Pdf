using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M11's eleventh slice, its filter: what sections of marked content paint is taken out of content, and the rest is drawn as it was, in the
/// same state and at the same place (<see cref="EditedContent"/> says which sections, and holds each result to a viewer's).
/// </summary>
public class ContentEditorTests
{
    [Fact]
    public void A_content_edited_again_and_again_is_made_from_the_last_one_kept_whole()
    {
        var bytes = new byte[2000];
        new Random(1).NextBytes(bytes);
        var guard = new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false);
        var edited = new PdfStream([], PdfStreamData.FromMemory(bytes));
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var edit = 0; edit < 1000; edit++)
        {
            var segments = new PdfContentSegments(bytes.Length);
            segments.Keep(0, bytes.Length);
            edited = PatchedContent.Stream(edited.Dictionary, edited, segments.ToPatch(), guard);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100_000_000);
        PdfContentSequence.Join(edited, guard, null, new PdfDiagnostics()).ToArray().Should().Equal(bytes);
    }

    [Theory]
    [InlineData(16, 1, true, "a few small edits are what is kept, and not the content")]
    [InlineData(17, 1, false, "but not without end")]
    [InlineData(1, 3000, true, "nor is it kept where it is larger than an edit that is not small")]
    [InlineData(1, 60_000, false, "it is where the edit is the larger")]
    public void An_edit_keeps_the_smaller_of_what_it_changed_and_what_it_gave(int edits, int pieces, bool isEdit, string because)
    {
        const int Length = 120_000;
        var bytes = new byte[Length];
        new Random(1).NextBytes(bytes);
        var guard = new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false);
        var edited = new PdfStream([], PdfStreamData.FromMemory(bytes));

        for (var edit = 0; edit < edits; edit++)
        {
            var segments = new PdfContentSegments(Length);

            var apart = Length / pieces;

            for (var piece = 0; piece < pieces; piece++)
            {
                segments.Keep(piece * apart, pieces == 1 ? Length : ((piece + 1) * apart) - 1);
            }

            edited = PatchedContent.Stream(edited.Dictionary, edited, segments.ToPatch(), guard);
        }

        (edited.Data is PatchedContent).Should().Be(isEdit, because);
    }

    [Fact]
    public void A_content_edited_thousands_of_times_is_read_back()
    {
        var guard = new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false);
        var edited = new PdfStream([], PdfStreamData.FromMemory("f"u8.ToArray()));

        for (var edit = 0; edit < 300_000; edit++)
        {
            var segments = new PdfContentSegments(1);
            segments.Keep(0, 1);
            edited = PatchedContent.Stream(edited.Dictionary, edited, segments.ToPatch(), guard);
        }

        PdfContentSequence.Join(edited, guard, null, new PdfDiagnostics()).ToArray().Should().Equal("f"u8.ToArray());
    }

    [Theory]
    [InlineData("q /OC /R BDC 0 0 9 9 re f EMC Q", "q| Q", "a path goes with what paints it")]
    [InlineData("/OC /R BDC 2 0 0 2 0 0 cm 1 g /G gs q Q EMC 0 0 1 1 re f", "2 0 0 2 0 0 cm|1 g|/G gs| 0 0 1 1 re f", "the state it sets stays")]
    [InlineData("/OC /R BDC q 2 0 0 2 0 0 cm /G gs 0 0 1 1 re W n q 1 g Q 0 0 1 1 re f Q 2 w EMC 0 0 1 1 re f", "2 w| 0 0 1 1 re f", "unless it is restored")]
    [InlineData("q /OC /R BDC 1 g Q 1 g q EMC 0 0 1 1 re f Q", "q|1 g|Q|1 g|q| 0 0 1 1 re f Q", "but not with a state saved before it, nor restored after it")]
    [InlineData("/OC /R BDC q W Q b EMC 0 0 1 1 re f", "q|W|Q|n| 0 0 1 1 re f", "nor where it leaves a clip to come")]
    [InlineData("/OC /R BDC BT q 1 0 0 1 5 5 Tm Q ET EMC 0 0 1 1 re f", "BT|q|1 0 0 1 5 5 Tm|Q|ET| 0 0 1 1 re f", "nor in text, whose place no state holds")]
    [InlineData("/OC /R BDC 0 0 5 5 re W f EMC /Im Do", "0 0 5 5 re|W|n| /Im Do", "a clip stays, unpainted")]
    [InlineData("/OC /R BDC 0 0 5 5 re W n EMC /Im Do", "0 0 5 5 re|W|n| /Im Do")]
    [InlineData("/OC /R BDC W 0 0 5 5 re f EMC /Im Do", "W|0 0 5 5 re|n| /Im Do", "however early it is asked for")]
    [InlineData("/OC /R BDC 0 0 5 5 re n EMC /Im Do", " /Im Do")]
    [InlineData("/OC /R BDC n f EMC /Im Do", "n|n| /Im Do")]
    [InlineData("/OC /R BDC 0 0 m 1 w 5 5 l S EMC /Im Do", "0 0 m|1 w|5 5 l|n| /Im Do", "a state set among a path's operators stays")]
    [InlineData("/OC /R BDC /Sh sh /Im Do BI /W 1 /H 1 /BPC 8 /CS /G ID x EI /T MP /T /P DP EMC q", " q")]
    [InlineData("/OC /R BDC q q EMC Q /Im Do", "q|q| Q /Im Do", "a state saved in it is restored after it")]
    [InlineData("/OC /R BDC /T BMC /Im Do EMC /OC /U BDC /Im Do EMC /Im Do EMC q", " q", "what is in it goes, whatever it says of itself")]
    [InlineData("/OC /U BDC /Im Do EMC /Im Do", " /Im Do| /Im Do")]
    [InlineData("/Gone Do /Im Do", " /Im Do")]
    [InlineData("/OC /R BDC BX 1 2 nosuch EX EMC BX 3 nosuch EX", "BX|EX| BX 3 nosuch EX", "an operator the library does not know may paint")]
    [InlineData("/OC /R BDC % secret\n1 w % more\nEMC q", "1 w| q", "a comment in it goes")]
    [InlineData("/OC /R BDC /Im Do", "", "a section nothing ends goes on to the end")]
    [InlineData("/OC /R BDC /Im Do 1 2 3", "", "and what no operator follows with it")]
    [InlineData("q EMC /OC /R BDC EMC EMC Q 1", "q EMC| EMC Q 1", "an end that answers nothing ends nothing")]
    [InlineData("50 0 d0 /OC /R BDC 50 0 0 0 9 9 d1 EMC", "50 0 d0|50 0 0 0 9 9 d1")]
    [InlineData("/OC /R BDC (secret) 1 w 7 1 0 0 rg EMC q", "1|w|1|0|0|rg| q", "an operand its operator does not take goes")]
    [InlineData("/OC /R BDC 1 % secret\n 0 0 rg /G% secret\ngs EMC q", "1|0|0|rg|/G|gs| q", "and a comment before one")]
    [InlineData("/OC /R BDC (secret) g 1 (secret) w EMC q", "g|w| q", "one of another kind sets nothing")]
    [InlineData("/OC /R BDC [3 (secret) 2.5 % secret\n] 1 d EMC q", "[3 2.5 ]|1|d| q", "and nothing but lengths is in a dash pattern")]
    [InlineData("/OC /R BDC [0.00004 0.33333333] 0 d EMC q", "[0.00004 0.33333333 ]|0|d| q", "each as it was")]
    [InlineData("/OC /R BDC (x) 0.5 /P scn 1 2 3 4 5 (x) 6 7 re W n EMC q", "0.5|/P|scn|5|6|7|re|W|n| q")]
    [InlineData("/OC /R BDC 9 BT 9 T* (x) ET EMC q", "BT|T*|ET| q")]
    [InlineData("/OC /R BDC (secret) (secret) (a) \" EMC q", "T*| q")]
    [InlineData("/OC /R BDC (secret) 1 (a) \" EMC q", "T*| q")]
    [InlineData("/OC /R BDC 1 (secret) (a) \" EMC q", "T*| q")]
    public void What_a_section_paints_goes_and_the_rest_stays(string content, string expected, string because = "")
    {
        Written(content).Should().Be(expected, because);
    }

    /// <summary>A length past what a number holds is no length: the pattern is written without it.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("-")]
    public void A_dash_longer_than_any_number_goes(string sign) =>
        Written($"/OC /R BDC [{sign}{new string('9', 400)}.5 2] 0 d EMC q").Should().Be("[2 ]|0|d| q");

    [Theory]
    [InlineData("(ab) Tj", "[-1100] TJ")]
    [InlineData("<6162> Tj", "[-1100] TJ")]
    [InlineData("[(a) 250 (b) -100 (z)] TJ", "[-1650] TJ", "the moves an array has count, and a code past the widths has the missing one")]
    [InlineData("(a) Tj (b) Tj", "[-1100] TJ", "text taken out in several pieces moves once")]
    [InlineData("1 Tc (ab) Tj", "1 Tc|[-1300] TJ")]
    [InlineData("1 Tc 2 Tw (a b) Tj", "1 Tc|2 Tw|[-1850] TJ", "a space takes both spacings")]
    [InlineData("50 Tz (ab) Tj", "50 Tz|[-1100] TJ", "the scaling moves both alike")]
    [InlineData("(ab) Tj 20 Tf", "20 Tf|[-1100] TJ", "a size with no font sets nothing")]
    [InlineData("(ab) Tj /F1 20 Tf", "/F1 20 Tf|[-550] TJ", "the distance is that of the size it was shown in")]
    [InlineData("/F2 10 Tf (ab  c) Tj", "/F2 10 Tf|[-1350] TJ", "two bytes a code, and a last one alone")]
    [InlineData("/F2 10 Tf 5 Tw (  ) Tj", "/F2 10 Tf|5 Tw|[-50] TJ", "a space of two bytes takes no word spacing")]
    [InlineData("/T3 10 Tf (aab) Tj", "/T3 10 Tf|[-1200] TJ", "a Type 3 font's widths go through its matrix")]
    [InlineData("/GF gs (a) Tj", "/GF gs|[-500] TJ", "a graphics state sets a font too")]
    [InlineData("q /F2 10 Tf Q (ab) Tj", "q|/F2 10 Tf|Q|[-1100] TJ")]
    [InlineData("q q 1 Tc q Q Q (a) Tj Q (a) Tj", "q|q|1 Tc|q|Q|Q|Q|[-1000] TJ")]
    [InlineData("() Tj [] TJ 5 Tj", "")]
    [InlineData("(a) Tj [-500 500 500] TJ", "", "what moves back moves nothing")]
    [InlineData("(b) ' (a) Tj", "T*|[-1100] TJ")]
    [InlineData("3 1 (a b) \"", "3 Tw 1 Tc|T*|[-1950] TJ")]
    [InlineData("(a) \"", "T*|[-500] TJ", "without its spacings, it sets none")]
    public void Text_taken_out_moves_what_follows_it_on_its_line_as_it_did(string hidden, string expected, string because = "")
    {
        Written($"BT /F1 10 Tf /OC /R BDC {hidden} EMC (b) Tj ET").Should().Be($"BT /F1 10 Tf|{(expected.Length > 0 ? expected + "|" : "")} (b) Tj ET", because);
    }

    [Theory]
    [InlineData("BT /F1 10 Tf /OC /R BDC (ab) Tj EMC 0 -12 Td (b) Tj ET", "BT /F1 10 Tf| 0 -12 Td (b) Tj ET")]
    [InlineData("BT /F1 10 Tf /OC /R BDC (ab) Tj EMC (b) ' ET", "BT /F1 10 Tf| (b) ' ET")]
    [InlineData("BT /F1 10 Tf /OC /R BDC (ab) Tj EMC ET BT (b) Tj ET", "BT /F1 10 Tf| ET BT (b) Tj ET")]
    [InlineData("BT /F1 10 Tf /OC /R BDC (a) Tj EMC /F1 0 Tf (a) Tj /F1 10 Tf (b) Tj ET", "BT /F1 10 Tf| /F1 0 Tf (a) Tj /F1 10 Tf|[-500] TJ| (b) Tj ET", "a text with no size is not seen where it is")]
    [InlineData("BT /F1 10 Tf /OC /R BDC (a) Tj EMC 5 Td 1 0 0 1 /X 3 Tm (b) Tj ET", "BT /F1 10 Tf| 5 Td 1 0 0 1 /X 3 Tm|[-500] TJ| (b) Tj ET", "a place that lacks a number is none")]
    [InlineData("BT /V 10 Tf /OC /R BDC (abzz) Tj EMC (b) Tj ET", "BT /V 10 Tf|[<>1200] TJ| (b) Tj ET", "a font that writes down moves down")]
    [InlineData("BT /F1 10 Tf /OC /R BDC [0.0000001] TJ EMC (b) Tj ET", "BT /F1 10 Tf| (b) Tj ET", "a distance no number says is none")]
    [InlineData("BT /V 10 Tf 50 Tz 1 Tc /OC /R BDC (ab) Tj EMC (b) Tj ET", "BT /V 10 Tf 50 Tz 1 Tc|[<>200] TJ| (b) Tj ET", "which no horizontal scaling changes")]
    [InlineData("BT /V 10 Tf /OC /R BDC (ab) Tj EMC /F1 10 Tf (b) Tj ET", "BT /V 10 Tf|[<>300] TJ| /F1 10 Tf (b) Tj ET", "and has moved before another writes across")]
    public void Text_taken_out_moves_nothing_past_the_next_place_the_content_gives(string content, string expected, string because = "")
    {
        Written(content).Should().Be(expected, because);
    }

    [Fact]
    public void Content_that_names_nothing_to_take_out_is_not_written_again()
    {
        EditedContent.Edit("/P <</MCID 0>> BDC BT /F1 9 Tf (a) Tj ET EMC /OC /Other BDC /Im Do EMC Q 5").Should().BeSameAs(PdfContentEdited.Unchanged.Instance);
        EditedContent.Edit("").Should().BeSameAs(PdfContentEdited.Unchanged.Instance);
    }

    [Fact]
    public void An_image_s_data_is_neither_a_section_nor_the_end_of_one()
    {
        Written("/OC /R BDC BI /W 9 /H 1 /BPC 8 /CS /G ID  EMC q Q EI EMC /Im Do").Should().Be(" /Im Do");
        Written("BI /W 9 /H 1 /BPC 8 /CS /G ID  EMC q Q EI /Gone Do").Should().Be("BI /W 9 /H 1 /BPC 8 /CS /G ID  EMC q Q EI");
    }

    [Theory]
    [InlineData("/OC /R BDC BI /W 9 /H 1 /CS /C ID abc EI EMC q", "it is taken out, and where it ends is a guess")]
    [InlineData("BI /W 9 /H 1 /CS /C ID a /OC /R BDC EI /Im Do", "it may have been a section")]
    [InlineData("BI /W 9 /H 1 /CS /C ID a EMC EI /Im Do", "it may have ended one")]
    [InlineData("BI /W 9 /H 1 /CS /C ID a /T BMC EI /Im Do", "it may have started one")]
    public void Content_is_left_alone_where_a_guess_would_tell_what_goes(string content, string because)
    {
        EditedContent.Edit(content).Should().BeSameAs(PdfContentEdited.Uncertain.Instance, because);
    }

    /// <summary>Data that says where it ends, by the filter that is read first, is no guess: hexadecimal here, but for the text ones.</summary>
    public static TheoryData<string, string, bool> Endings => new()
    {
        { "/AHx", Text("0AB>"), true },
        { "[/AHx /Fl]", Text("0A B > \n"), true },
        { "/ASCIIHexDecode", Text("0AB"), false },
        { "/A85", Text("ab EMC !>~>"), true },
        { "/ASCII85Decode", Text("ab EMC ~ \n> "), true },
        { "/A85", Text("ab~x>"), false },
        { "/A85", Text("ab~"), false },
        { "/A85", Text("ab>"), false },
        { "/Fl", Deflated(5000, CompressionLevel.Optimal), true },
        { "/FlateDecode", Deflated(5000, CompressionLevel.NoCompression), true },
        { "/Fl", Deflated(3, CompressionLevel.Optimal), true },
        { "/Fl", Deflated(0, CompressionLevel.Optimal), true },
        { "/Fl", Deflated(5000, CompressionLevel.Optimal)[..^4], false },
        { "/Fl", Deflated(5000, CompressionLevel.Optimal)[..^20], false },
        { "/Fl", Deflated(5000, CompressionLevel.Optimal) + "2A", false },
        { "/Fl", "79" + Deflated(5000, CompressionLevel.Optimal)[2..], false },
        { "/Fl", "7821" + Deflated(5000, CompressionLevel.Optimal)[4..], false },
        { "/Fl", "789D" + Deflated(5000, CompressionLevel.Optimal)[4..], false },
        { "/Fl", "78", false },
        { "/Fl", "7918" + Deflated(5000, CompressionLevel.Optimal)[4..], false },
        { "/Fl", "7820" + Deflated(5000, CompressionLevel.Optimal)[4..], false },
        { "/Fl", "7801" + "010000FFFF00000001", true },
        { "/Fl", "7801" + "000000FFFF" + "010000FFFF00000001", false },
        { "/Fl", "7801" + "004000BFFF" + new string('0', 128) + "010000FFFF00000001", true },
        { "/Fl", "7801" + "004000BFFF" + new string('0', 128) + "000000FFFF" + "010000FFFF00000001", false },
        { "/DCT", "FFD8 FFE0000400EE FFDA0002 1234FF00FFD0EEFFFF00 FFC40003AA FFDA0002 56 FFFFD9", true },
        { "/DCTDecode", "FFD8 FFD9", true },
        { "/DCT", "FFD8 FFE00004FFD9 FFD9", true },
        { "/DCT", "FFD8 FFDA0002 1234", false },
        { "/DCT", "FFD8 FFDA0002 1234FFFF", false },
        { "/DCT", "FFD8 FFDA0002 1234FFD9 AA", false },
        { "/DCT", "FFD8 AA FFD9", false },
        { "/DCT", "FFD8 FFE00001 FFD9", false },
        { "/DCT", "FFD8 FFE00005 FFD9", false },
        { "/DCT", "FFD8 FFE000", false },
        { "/DCT", "FFD8 FF00 FFD9", false },
        { "/DCT", "FFD8", false },
        { "/DCT", "FFD9", false },
        { "/DCT", "1234 FFD9", false },
        { "/DCT", "FFD8 FFDA0003D9", false },
        { "/DCT", "FFD8 FFDA0001 FFD9", false },
        { "/RL", "02 808080 FF80 80", true },
        { "/RunLengthDecode", "80 0A", true },
        { "/RL", "02 808080 FF80", false },
        { "/RL", "05 80", false },
        { "/RL", "80 41", false },
        { "/CCF", "26A0 001001", true },
        { "/CCITTFaxDecode", "26A0 0008008000 0A", true },
        { "/CCF", "26A0 001001001001001001", true },
        { "/CCF", "26A0 001C0070", false },
        { "/CCF", "26A0 001001C0040040", false },
        { "/CCF", "26A0 001800C00600300180", true },
        { "/CCF", "26A0 001C00C0", false },
        { "/CCF", "26A0 00100101", false },
        { "/CCF", "26A0 001001 41", false },
        { "/CCF", "26A0 001001 41 001001", false },
        { "/CCF", "26A0 001 41 001 41", false },
        { "/CCF", "26A0", false },
        { "/CCF", "26A0 0010", false },
        { "/CCF", "26A1 002004", false },
        { "/CCF", "26F0 01001C", false },
        { "/LZW", "800B6050220C0C8501", false },
        { "null", "80", false },
    };

    [Theory]
    [MemberData(nameof(Endings))]
    public void An_image_whose_data_says_where_it_ends_goes_with_its_section(string filter, string data, bool isSure)
    {
        byte[] content = [.. Bytes($"/OC /R BDC BI /W 9 /H 9 /F {filter} ID "), .. Convert.FromHexString(data.Replace(" ", "", StringComparison.Ordinal)), .. Bytes("\nEI EMC /Im Do")];

        var edited = EditedContent.Edit(content);

        if (isSure)
        {
            EditedContent.Difference(content, edited).Should().BeNull();
            ((PdfContentEdited.Rewritten)edited).Should().NotBeNull();
        }
        else
        {
            edited.Should().BeSameAs(PdfContentEdited.Uncertain.Instance);
        }
    }

    [Fact]
    public void An_image_that_says_where_it_ends_holds_no_section()
    {
        Written("BI /W 9 /H 1 /F /RL ID \u0002EMC\u0080 EI /Gone Do").Should().Be("BI /W 9 /H 1 /F /RL ID \u0002EMC\u0080 EI");
        EditedContent.Edit("BI /W 9 /H 1 /F /RL ID\r\n\u0080 EMC EI /Gone Do").Should().BeSameAs(PdfContentEdited.Uncertain.Instance);
        EditedContent.Edit("/OC /R BDC BI /W 9 /H 1 /F /RL ID\r\n\u0080 EI EMC").Should().BeSameAs(PdfContentEdited.Uncertain.Instance, "the line feed may be the first length");
        EditedContent.Edit("/OC /R BDC BI /W 9 /H 1 /F /RL ID \u0080").Should().BeSameAs(PdfContentEdited.Uncertain.Instance, "nothing ends it");
        EditedContent.Edit("/OC /R BDC BI /W 9 /H 1 /F /RL ID ").Should().BeSameAs(PdfContentEdited.Uncertain.Instance);
        EditedContent.Edit("/OC /R BDC BI /W 9 /H 1 /F /Fl ID EI EMC").Should().BeSameAs(PdfContentEdited.Uncertain.Instance);
        EditedContent.Edit("/OC /R BDC BI /W 9 /H 1 /F /A85 ID ab~A EI EMC").Should().BeSameAs(PdfContentEdited.Uncertain.Instance);
        EditedContent.Edit("/OC /R BDC BI /W 1 /H 1 /F /Fl ID \u0078\u0001\u0001\u0001\0\u00FE\u00FF\u001F\0 \0 EI EMC").Should().BeOfType<PdfContentEdited.Rewritten>("the last byte of the sum is the space before the EI");
        EditedContent.Edit("/OC /R BDC BI /W 9 /H 1 /F /RL ID EI EMC").Should().BeSameAs(PdfContentEdited.Uncertain.Instance);
    }

    private static string Text(string text) => Convert.ToHexString(Bytes(text));

    private static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);

    private static string Deflated(int length, CompressionLevel level)
    {
        var data = new byte[length];
        new Random(1).NextBytes(data.AsSpan(0, length / 2));
        var output = new MemoryStream();

        using (var deflate = new ZLibStream(output, level))
        {
            deflate.Write(data);
        }

        return Convert.ToHexString(output.ToArray());
    }

    [Fact]
    public void A_guess_that_touches_nothing_taken_out_stops_nothing() =>
        Written("BI /W 9 /H 1 /CS /C ID abc EI /Gone Do q").Should().Be("BI /W 9 /H 1 /CS /C ID abc EI| q");

    [Theory]
    [InlineData("/P <</MCID 3>> BDC /OC /R BDC /Im Do EMC EMC", "", 3)]
    [InlineData("/P <</MCID 3>> BDC 1 w /OC /R BDC /Im Do EMC EMC", " 1 w", 3)]
    [InlineData("/OC /R BDC /P <</MCID 3>> BDC /Im Do EMC /P /K7 BDC EMC EMC", "", 3, 7)]
    [InlineData("/P <</MCID 3>> BDC /OC /R BDC /Im Do EMC /Im Do EMC", "/P <</MCID 3>> BDC| /Im Do EMC")]
    [InlineData("/P <</MCID 3>> BDC /Gone Do EMC /P <</MCID 3>> BDC /Im Do EMC", " /P <</MCID 3>> BDC /Im Do EMC")]
    [InlineData("/P <</MCID 3>> BDC EMC /Gone Do", "/P <</MCID 3>> BDC EMC")]
    [InlineData("/P /K4 BDC /Gone Do EMC /T BMC /Gone Do EMC", "", 4)]
    [InlineData("/OC /N BDC /Gone Do EMC", "")]
    [InlineData("/P <</MCID 3>> BDC /Gone Do", "", 3)]
    [InlineData("/P <</MCID 5>> BDC /Gone Do EMC /P <</MCID 2>> BDC /Gone Do EMC", "", 2, 5)]
    [InlineData("/P <</A <</MCID 9>> /MCID /X /MCID 6 /B [1]>> BDC /Gone Do EMC", "", 6)]
    [InlineData("/P <</MCID -1>> BDC /Gone Do EMC", "")]
    public void A_section_nothing_painted_is_left_in_goes_and_is_told(string content, string expected, params int[] emptied)
    {
        Written(content).Should().Be(expected);
        ((PdfContentEdited.Rewritten)EditedContent.Edit(content)).EmptiedMarks.Should().Equal(emptied);
    }

    [Theory]
    [InlineData("BT /Missing 10 Tf /OC /R BDC (a) Tj EMC (b) Tj ET", true)]
    [InlineData("BT /Missing 10 Tf /OC /R BDC () Tj EMC (b) Tj ET", false)]
    [InlineData("BT /Missing 10 Tf /OC /R BDC (a) Tj EMC ET", false)]
    [InlineData("BT /Missing 10 Tf /OC /R BDC (a) Tj EMC T* (b) Tj ET", false)]
    [InlineData("BT /Missing 10 Tf /OC /R BDC (a) Tj EMC (b) ' ET", false)]
    [InlineData("BT /V 10 Tf /OC /R BDC (ab) Tj /V 0 Tf EMC /F1 10 Tf (b) Tj ET", true)]
    [InlineData("BT /F1 1000000000 Tf /OC /R BDC (ab) Tj EMC (b) Tj ET", false)]
    [InlineData("BT /F1 0.0000000001 Tf 99999999999999999999999999999999999999 Tc /OC /R BDC (ab) Tj EMC (b) Tj ET", true)]
    public void Text_that_stays_after_text_no_font_measures_is_told_apart(string content, bool isGuessed) =>
        ((PdfContentEdited.Rewritten)EditedContent.Edit(content)).IsTextGuessed.Should().Be(isGuessed);

    [Theory]
    [InlineData("q BT /F1 9 Tf 7 Tr /OC /R BDC (a) Tj EMC ET /Im Do Q", true)]
    [InlineData("q BT /F1 9 Tf 7 Tr /OC /R BDC (a) Tj EMC ET Q /Im Do", false)]
    [InlineData("q BT /F1 9 Tf 3 Tr /OC /R BDC (a) Tj EMC ET /Im Do Q", false)]
    [InlineData("q BT /F1 9 Tf 7 Tr (a) Tj ET /Gone Do /Im Do Q", false)]
    [InlineData("q BT /F1 9 Tf 7 Tr /OC /R BDC (a) Tj EMC ET 0 0 1 1 re n Q", false)]
    public void What_text_taken_out_clipped_is_told(string content, bool isWidened) =>
        ((PdfContentEdited.Rewritten)EditedContent.Edit(content)).IsClipWidened.Should().Be(isWidened);

    [Fact]
    public void A_section_that_starts_in_one_stream_ends_in_another()
    {
        PdfStream[] streams = [.. "q /OC /R BDC /Im|Do 0 0 9|9 re f EMC /Im Do Q".Split('|').Select(part => new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes(part))))];
        var content = PdfContentSequence.Join(new PdfArray(streams), PdfLimitGuard.Default, reader: null, new PdfDiagnostics());
        Written(Encoding.Latin1.GetString(content.Span)).Should().Be("q| /Im Do Q");
    }

    [Fact]
    public void Every_operator_of_the_standard_is_known_and_no_other()
    {
        const string standard = " b B b* B* BDC BI BMC BT BX c cm CS cs d d0 d1 Do DP EMC ET EX f F f* G g gs h i j J K k l m M MP n q Q re RG rg ri s S SC sc SCN scn sh T* Tc Td TD Tf Tj TJ TL Tm Tr Ts Tw Tz v w W W* y ' \" ";
        var operators = standard.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var letters = Enumerable.Range(33, 94).Select(code => (char)code).ToArray();
        var names = from first in letters
                    from rest in letters.Select(letter => $"{letter}").Prepend("").Concat(["DC", "MC", "CN", "cn"])
                    select $"{first}{rest}";

        names.Where(name => PdfContentOperators.KindOf(Encoding.ASCII.GetBytes(name)) != PdfContentOperatorKind.Unknown).Should().BeEquivalentTo(operators);
        PdfContentOperators.KindOf("BDC1"u8).Should().Be(PdfContentOperatorKind.Unknown);
        PdfContentOperators.KindOf([]).Should().Be(PdfContentOperatorKind.Unknown);
    }

    [Fact]
    public void Any_content_paints_what_a_viewer_showed_of_it()
    {
        // Balanced or not: what a file may hold.
        string[] pieces =
        [
            "/OC /R BDC", "/OC /R BDC", "/OC /U BDC", "/OC /N BDC", "/P <</MCID 1>> BDC", "/P <</MCID 2>> BDC", "/T BMC", "EMC", "EMC", "EMC", "EMC", "q", "Q", "q", "Q",
            "1 0 0 1 3 4 cm", "0.5 g", "/G gs", "2 w", "0 0 m", "5 5 l", "1 1 4 4 re", "h", "W", "W*", "n", "S", "f*", "b", "/Sh sh", "/Im Do", "/Gone Do",
            "BI /W 3 /H 1 /BPC 8 /CS /G ID EMC EI", "BT", "BT", "ET", "ET", "/F1 10 Tf", "/F1 7 Tf", "/F2 8 Tf", "/V 9 Tf", "/T3 4 Tf", "/F1 0 Tf", "/F1 -6 Tf", "/Missing 5 Tf",
            "1.5 Tc", "-0.7 Tw", "80 Tz", "0 Tz", "12 TL", "2 Ts", "5 -12 Td", "3 -9 TD", "0.5 0.1 -0.1 2 30 40 Tm", "T*", "(a b) Tj", "(ab c) Tj", "[(a) -120 (bc) 33.3] TJ", "(ab) '",
            "0.4 0.2 (a c) \"", "(ab) Tj", "BX", "EX", "1 nosuch", "/T MP", "7", "% c\n", "(a", ")", "[1 (EMC) ", "Tj",
        ];
        var contents = from count in Gen.Choose(1, 60)
                       from drawn in Gen.ArrayOf(Gen.Elements(pieces), count)
                       select drawn;

        var (tests, rewritten) = (PropertyTests.Settings.MaxTest * 20, 0);
        Check.One(PropertyTests.Settings.WithMaxTest(tests), Prop.ForAll(Arb.From(contents, Shorter), drawn =>
        {
            var content = Encoding.Latin1.GetBytes(string.Join(' ', drawn));
            var edited = EditedContent.Edit(content);
            rewritten += edited is PdfContentEdited.Rewritten ? 1 : 0;
            var difference = EditedContent.Difference(content, edited);
            return (difference is null).Label(difference ?? "");
        }));

        // What is left as it is, or not understood, is compared with nothing.
        rewritten.Should().BeGreaterThan(tests / 2);
    }

    [Fact]
    public void Content_edited_once_has_nothing_left_to_take_out()
    {
        for (var seed = 0; seed < 200; seed++)
        {
            var script = ContentScript.Run(seed, 200);
            var content = Encoding.Latin1.GetBytes($"/OC /R BDC {Encoding.Latin1.GetString(script.Content.Span)} EMC /Im Do");
            var edited = (PdfContentEdited.Rewritten)EditedContent.Edit(content);

            EditedContent.Edit(edited.Patch.Apply(content)).Should().BeSameAs(PdfContentEdited.Unchanged.Instance);
            ContentLines.Of(edited.Patch.Apply(content), new PdfDiagnostics()).Should().NotContain(line => line.EndsWith(" Tj", StringComparison.Ordinal) || line.EndsWith(" BI", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("q 1 w /OC /R BDC /Im Do EMC Q", 5, 2, " /OC /R BDC /Im Do EMC", "")]
    [InlineData("q /OC /U BDC /Im Do EMC Q", 1, 2, " /OC /U BDC /Im Do EMC", "/Im Do")]
    [InlineData("/OC /R BDC /Im Do EMC Q", 0, 1, "/OC /R BDC /Im Do EMC", "")]
    public void What_an_edit_left_alone_at_the_start_and_the_end_can_be_left_out(string content, int start, int end, string changed, string expected)
    {
        var bytes = Encoding.Latin1.GetBytes(content);
        var patch = ((PdfContentEdited.Rewritten)EditedContent.Edit(bytes)).Patch;
        var at = content.IndexOf(changed, StringComparison.Ordinal);

        Encoding.Latin1.GetString(patch.Without(start, end)!.Apply(bytes).Span).Trim().Should().Be(expected);
        patch.Without(at + changed.Length - 1, end).Should().BeNull("a section starts there");
        patch.Without(start, content.Length).Should().BeNull("or ends");
    }

    [Fact]
    public void Sections_nested_without_end_are_taken_out()
    {
        const int depth = 100_000;
        var content = Encoding.ASCII.GetBytes($"q {string.Concat(Enumerable.Repeat("/OC /R BDC ", depth))}/Im Do {string.Concat(Enumerable.Repeat("EMC ", depth))}Q");

        var edited = EditedContent.Edit(content).Should().BeOfType<PdfContentEdited.Rewritten>().Subject;

        ContentLines.Of(edited.Patch.Apply(content), new PdfDiagnostics()).Should().Equal("q", "Q");
    }

    [Fact]
    public void What_an_edit_made_is_not_made_of_another_content()
    {
        var patch = ((PdfContentEdited.Rewritten)EditedContent.Edit("/OC /R BDC EMC q")).Patch;

        var apply = () => patch.Apply("q"u8);

        apply.Should().Throw<InvalidDataException>();
    }

    private static IEnumerable<string[]> Shorter(string[] pieces) => pieces.Select((_, at) => pieces.Where((_, index) => index != at).ToArray());

    /// <summary>Gives what is written, each run on its own, once it is held to what a viewer shows.</summary>
    private static string Written(string content)
    {
        var bytes = Encoding.Latin1.GetBytes(content);
        var edited = EditedContent.Edit(bytes).Should().BeOfType<PdfContentEdited.Rewritten>().Subject;
        EditedContent.Difference(bytes, edited).Should().BeNull();
        return Encoding.Latin1.GetString(edited.Patch.Apply(bytes).Span).TrimEnd('\n').Replace("\n", "|", StringComparison.Ordinal);
    }
}
