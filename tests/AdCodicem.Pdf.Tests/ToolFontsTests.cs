using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Tests.Fonts;

namespace AdCodicem.Pdf.Tests;

/// <summary><c>adpdf fonts</c>: which fonts it lists, and what it says of each.</summary>
public class ToolFontsTests
{
    private const string Header = "%!PS-AdobeFont-1.0";

    [Fact]
    public void The_fonts_are_listed_by_object_with_what_each_embeds()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Page("/A 5 0 R /B 6 0 R /C 7 0 R")
            .WithObject(5, "<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Lato /Encoding /WinAnsiEncoding /FontDescriptor 10 0 R /ToUnicode 12 0 R >>")
            .WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .WithObject(7, "<< /Type /Font /Subtype /Type3 /Encoding << /Differences [32 /space] >> /CharProcs << >> >>")
            .WithObject(10, "<< /Type /FontDescriptor /FontFile2 11 0 R >>")
            .Stream(11, "", TestFonts.Read(TestFonts.NotoSansLatin))
            .Stream(12, "", "")
            .BuildClassic(rootNumber: 1));

        var run = ToolRun.Of("fonts", input);

        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        run.Output.Should().Be(
            "NAME         TYPE              ENCODING  EMB SUB UNI  OBJECT     PROGRAM\n" +
            "ABCDEF+Lato  TrueType          WinAnsi   yes yes yes  5 0        TrueType, 361 glyphs\n" +
            "Helvetica    Type 1            Builtin   no  no  no   6 0        -\n" +
            "[none]       Type 3            Custom    yes no  no   7 0        -\n" +
            "\n" +
            "3 fonts, 1 not embedded\n");
    }

    [Theory]
    [InlineData("/Subtype /Type1", "/FontFile", Header, "Type 1", "Type 1")]
    [InlineData("/Subtype /MMType1", "/FontFile", Header, "Type 1", "Type 1")]
    [InlineData("/Subtype /Type1", "/FontFile", "\u0080\u0001", "Type 1", "Type 1")]
    [InlineData("/Subtype /Type1", "/FontFile3", "\u0001\u0000\u0004\u0001", "Type 1C", "CFF")]
    [InlineData("/Subtype /Type1", "/FontFile3", "OTTO", "Type 1C (OT)", "OpenType (CFF)")]
    [InlineData("/Subtype /TrueType", "/FontFile2", "true", "TrueType", "TrueType")]
    [InlineData("/Subtype /Type1", "/FontFile", "\u0000\u0001\u0000\u0000", "TrueType", "TrueType")]
    [InlineData("/Subtype /TrueType", "/FontFile2", "nothing", "TrueType", "unknown")]
    [InlineData("/Subtype /Type7", "/FontFile2", "nothing", "unknown", "unknown")]
    [InlineData("/Subtype /Type1", "/FontFile3", "\u0002\u0000\u0004\u0001", "Type 1", "unknown")]
    [InlineData("/Subtype /Type1", "/FontFile3", "\u0001\u0000\u0003\u0001", "Type 1", "unknown")]
    [InlineData("/Subtype /Type1", "/FontFile3", "\u0001\u0000\u0004\u0000", "Type 1", "unknown")]
    [InlineData("/Subtype /Type1", "/FontFile3", "\u0001\u0000\u0004\u0005", "Type 1", "unknown")]
    [InlineData("/Subtype /Type0", "/FontFile2", "ttcf", "CID TrueType", "TrueType")]
    [InlineData("/Subtype /Type0", "/FontFile3", "\u0001\u0000\u0004\u0002", "CID Type 0C", "CFF")]
    [InlineData("/Subtype /Type0", "/FontFile3", "OTTO", "CID Type 0C (OT)", "OpenType (CFF)")]
    [InlineData("/Subtype /Type0", "/FontFile", Header, "unknown", "Type 1")]
    public void The_type_is_what_the_program_is_whatever_the_entry_that_names_it_says(string subtype, string entry, string program, string type, string format)
    {
        var descriptor = subtype == "/Subtype /Type0" ? "/DescendantFonts [<< /Type /Font /Subtype /CIDFontType0 /FontDescriptor 10 0 R >>]" : "/FontDescriptor 10 0 R";
        var font = Single(Page("/A 5 0 R")
            .WithObject(5, $"<< /Type /Font {subtype} /BaseFont /Lato {descriptor} >>")
            .WithObject(10, $"<< /Type /FontDescriptor {entry} 11 0 R >>")
            .Stream(11, "", program));

        font.GetProperty("type").GetString().Should().Be(type);
        font.GetProperty("embedded").GetBoolean().Should().BeTrue();
        font.GetProperty("program").GetProperty("format").GetString().Should().Be(format);
        font.GetProperty("program").GetProperty("object").GetProperty("number").GetInt32().Should().Be(11);
    }

    [Theory]
    [InlineData("/Subtype /Type0 /DescendantFonts [<< /Subtype /CIDFontType0 >>]", "CID Type 0")]
    [InlineData("/Subtype /Type0 /DescendantFonts [<< /Subtype /CIDFontType2 >>]", "CID TrueType")]
    [InlineData("/Subtype /Type0 /DescendantFonts []", "CID Type 0")]
    [InlineData("/Subtype /Type0 /DescendantFonts [7]", "CID Type 0")]
    [InlineData("/Subtype /TrueType /FontDescriptor << /FontFile2 99 0 R >>", "TrueType")]
    [InlineData("/Subtype /Type1 /FontDescriptor << /FontFile (not a stream) >>", "Type 1")]
    [InlineData("/Subtype /Type3 /FontDescriptor 10 0 R", "Type 3")]
    [InlineData("", "unknown")]
    public void A_font_without_a_program_is_what_its_dictionary_says(string entries, string type)
    {
        var font = Single(Page("/A 5 0 R").WithObject(5, $"<< /Type /Font /BaseFont /Lato {entries} >>")
            .WithObject(10, "<< /Type /FontDescriptor /FontFile2 11 0 R >>")
            .Stream(11, "", "true"));

        font.GetProperty("type").GetString().Should().Be(type);
        font.GetProperty("embedded").GetBoolean().Should().Be(type == "Type 3");
        font.TryGetProperty("program", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("/Subtype /Type3 /FontDescriptor << /FontName /ABCDEF+Lato >>", "ABCDEF+Lato", true)]
    [InlineData("/Subtype /Type3 /FontDescriptor << /FontName /Lato >>", "Lato", false)]
    [InlineData("/Subtype /Type3 /BaseFont /Lato /FontDescriptor << /FontName /ABCDEF+Other >>", "Lato", false)]
    [InlineData("/Subtype /Type3 /FontDescriptor << /FontName (Lato) >>", null, false)]
    [InlineData("/Subtype /Type3 /BaseFont / /FontDescriptor << /FontName /ABCDEF+Lato >>", "ABCDEF+Lato", true)]
    [InlineData("/Subtype /Type3 /FontDescriptor << /FontName / >>", null, false)]
    [InlineData("/Subtype /Type3 /FontDescriptor << /Type /FontDescriptor >>", null, false)]
    [InlineData("/Subtype /Type3 /FontDescriptor 99 0 R", null, false)]
    [InlineData("/Subtype /Type3", null, false)]
    [InlineData("/Subtype /TrueType /FontDescriptor << /FontName /ABCDEF+Lato >>", "ABCDEF+Lato", true)]
    [InlineData("/Subtype /Type0 /DescendantFonts [<< /Subtype /CIDFontType2 /FontDescriptor << /FontName /ABCDEF+Lato >> >>]", "ABCDEF+Lato", true)]
    public void A_font_without_a_name_of_its_own_has_its_descriptors(string entries, string? name, bool subset)
    {
        var font = Single(Page("/A 5 0 R").WithObject(5, $"<< /Type /Font {entries} >>"));

        (font.TryGetProperty("name", out var said) ? said.GetString() : null).Should().Be(name);
        font.GetProperty("subset").GetBoolean().Should().Be(subset);
    }

    [Theory]
    [InlineData("/Subtype /TrueType /Encoding /MacRomanEncoding", "MacRoman")]
    [InlineData("/Subtype /TrueType /Encoding << /BaseEncoding /WinAnsiEncoding >>", "WinAnsi")]
    [InlineData("/Subtype /TrueType /Encoding << /BaseEncoding /WinAnsiEncoding /Differences [32 /space] >>", "Custom")]
    [InlineData("/Subtype /TrueType /Encoding << /Differences [] >>", "Builtin")]
    [InlineData("/Subtype /TrueType /Encoding /Identity-H", "Builtin")]
    [InlineData("/Subtype /Type1 /Encoding /StandardEncoding", "Standard")]
    [InlineData("/Subtype /TrueType", "Builtin")]
    [InlineData("/Subtype /Type0 /Encoding /Identity-H", "Identity-H")]
    [InlineData("/Subtype /Type0 /Encoding 8 0 R", "Adobe-Own")]
    [InlineData("/Subtype /Type0 /Encoding 9 0 R", "Custom")]
    [InlineData("/Subtype /Type0", "Unknown")]
    public void The_encoding_is_the_one_the_dictionary_names(string entries, string encoding)
    {
        var font = Single(Page("/A 5 0 R")
            .WithObject(5, $"<< /Type /Font /BaseFont /Lato {entries} >>")
            .Stream(8, "/CMapName /Adobe-Own", "")
            .Stream(9, "", ""));

        font.GetProperty("encoding").GetString().Should().Be(encoding);
    }

    [Theory]
    [InlineData("ABCDEF+Lato", true)]
    [InlineData("ABCDEF+", true)]
    [InlineData("ABCDEF", false)]
    [InlineData("ABCDeF+Lato", false)]
    [InlineData("ABCDE+Lato", false)]
    [InlineData("ABCDEFG+Lato", false)]
    public void A_subset_is_told_by_the_tag_of_its_name(string name, bool subset)
    {
        var font = Single(Page("/A 5 0 R").WithObject(5, $"<< /Type /Font /Subtype /TrueType /BaseFont /{name} >>"));

        font.GetProperty("subset").GetBoolean().Should().Be(subset);
    }

    [Fact]
    public void A_font_written_in_place_is_named_by_the_object_that_holds_it()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Page("/A << /Type /Font /Subtype /Type1 /BaseFont /Courier >>").BuildClassic(rootNumber: 1));

        ToolRun.Of("fonts", input).Output.Should().Contain("\nCourier  Type 1            Builtin   no  no  no   3 0 /A     -\n");
        using var json = JsonDocument.Parse(ToolRun.Of("fonts", input, "--json").Output);
        var font = json.RootElement.GetProperty("fonts")[0];
        font.GetProperty("object").GetProperty("number").GetInt32().Should().Be(3);
        font.GetProperty("key").GetString().Should().Be("A");
    }

    [Fact]
    public void The_fonts_the_interactive_form_alone_names_are_left_out()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] /DR << /Font << /Helv 5 0 R >> >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>")
            .WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .BuildClassic(rootNumber: 1));

        ToolRun.Of("fonts", input).Output.Should().Be("0 fonts, 0 not embedded\n");
    }

    [Fact]
    public void A_font_that_is_no_dictionary_is_left_out()
    {
        Listed(Page("/A 5 0 R /B 6 0 R").WithObject(5, "7").WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"))
            .Select(font => font.Name).Should().Equal("Courier");
    }

    [Fact]
    public void A_font_that_a_rebuild_makes_no_dictionary_while_the_fonts_are_read_is_left_out()
    {
        // The descriptor of the first font is said to be past the end of the file, which has the reader rebuild its index: the
        // second font is then its last definition, a number.
        var text = Encoding.Latin1.GetString(Page("/A 5 0 R /B 6 0 R")
            .WithObject(5, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor 7 0 R >>")
            .WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>\nendobj\n6 0 obj\n42")
            .WithObject(7, "<< /Type /FontDescriptor >>")
            .BuildClassic(rootNumber: 1));
        var place = text.IndexOf("7 0 obj", StringComparison.Ordinal).ToString("D10", CultureInfo.InvariantCulture);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text.Replace(place, "0000999999", StringComparison.Ordinal)));

        DocumentFonts.List(document).Select(font => font.Name).Should().Equal("Lato");
        document.WasRepaired.Should().BeTrue();
    }

    [Fact]
    public void Fonts_written_in_place_are_read_in_the_object_that_holds_them()
    {
        var fonts = Listed(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 9 9] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << /Font << /A << /Type /Font /Subtype /Type1 /BaseFont /First >> >> >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Resources << /Font << /A << /Type /Font /Subtype /Type1 /BaseFont /Second >> >> >> >>"));

        fonts.Select(font => (font.Name, font.Object.Number)).Should().Equal(("First", 3), ("Second", 4));
    }

    [Fact]
    public void Listing_stops_where_it_is_canceled()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        using var empty = new PdfReader().Open(Page("").BuildClassic(rootNumber: 1));
        FluentActions.Invoking(() => DocumentFonts.List(empty, canceled.Token)).Should().Throw<OperationCanceledException>();

        // Canceled by the first thing the listing reads, the font, which the streams keep far from what opening reads.
        using var later = new CancellationTokenSource();
        var source = new CancelingSource(Page("/A 5 0 R").Stream(4, "", new byte[1_000_000]).WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>").Stream(6, "", new byte[1_000_000]).BuildClassic(rootNumber: 1), later, 0);
        using var document = new PdfReader().Open(source, ownsSource: true);
        source.CancelAtRead = source.Reads + 1;
        FluentActions.Invoking(() => DocumentFonts.List(document, later.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_name_that_holds_an_escape_or_is_very_long_neither_drives_the_terminal_nor_widens_the_table()
    {
        using var directory = new TempDirectory();
        var name = new string('L', 60);
        var input = ToolRun.WriteFile(directory, Page("/A 5 0 R /B 6 0 R")
            .WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /La#1Bto >>")
            .WithObject(6, $"<< /Type /Font /Subtype /Type0 /BaseFont /{name} /Encoding /{name} >>")
            .BuildClassic(rootNumber: 1));

        var output = ToolRun.Of("fonts", input).Output;

        output.Should().StartWith("NAME" + new string(' ', 44) + "  TYPE              ENCODING" + new string(' ', 40) + "  EMB").And.Contain("\nLa\\u001bto ").And.Contain($"\n{name}  CID Type 0        {name}  no ");
    }

    [Fact]
    public void What_reading_a_program_met_is_told_under_its_font_which_two_fonts_may_share()
    {
        using var directory = new TempDirectory();
        var input = ToolRun.WriteFile(directory, Page("/A 5 0 R /B 6 0 R")
            .WithObject(5, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor 10 0 R >>")
            .WithObject(6, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor 10 0 R /Encoding /WinAnsiEncoding >>")
            .WithObject(10, "<< /Type /FontDescriptor /FontFile2 11 0 R >>")
            .Stream(11, "/Filter /ASCIIHexDecode", Convert.ToHexString(TestFonts.Read(TestFonts.NotoSansLatin)))
            .BuildClassic(rootNumber: 1));

        var text = ToolRun.Of("fonts", input).Output;
        using var json = JsonDocument.Parse(ToolRun.Of("fonts", input, "--json").Output);

        text.Split('\n').Count(line => line.Contains("filter.", StringComparison.Ordinal)).Should().Be(2);
        json.RootElement.GetProperty("fonts").EnumerateArray()
            .Select(font => font.GetProperty("program").GetProperty("diagnostics").GetArrayLength()).Should().Equal(1, 1);
    }

    [Fact]
    public void A_program_that_two_fonts_name_is_read_once()
    {
        var fonts = Listed(Page("/A 5 0 R /B 6 0 R")
            .WithObject(5, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor << /FontFile2 11 0 R >> >>")
            .WithObject(6, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor << /FontFile2 11 0 R >> >>")
            .Stream(11, "", TestFonts.Read(TestFonts.NotoSansLatin)));

        fonts[1].Program.Should().BeSameAs(fonts[0].Program);
    }

    [Fact]
    public void The_advances_of_a_program_are_read_for_what_is_wrong_with_them()
    {
        var program = TestFonts.Read(TestFonts.NotoSansLatin);
        var entry = program.AsSpan().IndexOf("hmtx"u8);
        program[BinaryPrimitives.ReadInt32BigEndian(program.AsSpan(entry + 8))] ^= 1;

        Listed(Embedding(program)).Should().ContainSingle().Which.Program!.Diagnostics.Should()
            .ContainSingle(entry => entry.Code == PdfDiagnosticCode.FontProgramChecksumMismatch && entry.Message.Contains("hmtx"));
    }

    [Fact]
    public void A_cff_program_embedded_as_it_is_has_a_count_of_glyphs()
    {
        var cff = new CffFile { Glyphs = [CffFile.Code("endchar"), CffFile.Code("endchar"), CffFile.Code("endchar")], PredefinedSet = 0 }.ToArray();
        var program = Single(Embedding(cff)).GetProperty("program");

        program.GetProperty("format").GetString().Should().Be("CFF");
        program.GetProperty("glyphs").GetInt32().Should().Be(3);
        program.GetProperty("diagnostics").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public void The_charstrings_of_a_cff_program_are_not_run()
    {
        // The one glyph runs past what a charstring may, which reading its advance would report.
        var cff = new CffFile { Glyphs = [CffFile.Code("10 10 callsubr")] }.ToArray();

        Single(Embedding(cff)).GetProperty("program").GetProperty("diagnostics").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public void A_program_that_holds_no_face_has_no_count_of_glyphs()
    {
        var program = Single(Embedding("ttcf\0\u0001\0\0\0\0\0\0"u8.ToArray())).GetProperty("program");

        program.GetProperty("format").GetString().Should().Be("TrueType");
        program.TryGetProperty("glyphs", out _).Should().BeFalse();
        program.GetProperty("diagnostics").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public void A_program_whose_face_starts_past_the_guard_is_reported_and_refused_where_the_guards_throw()
    {
        // A collection of one face, at offset 16, of which 16 bytes are read.
        var file = Embedding([.. "ttcf\0\u0001\0\0\0\0\0\u0001\0\0\0\u0010"u8, .. new byte[12]]).BuildClassic(rootNumber: 1);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxFontLength = 16 } };
        using var document = new PdfReader(options).Open(file);
        using var throwing = new PdfReader(options with { ThrowOnLimit = true }).Open(file);

        var program = DocumentFonts.List(document).Should().ContainSingle().Which.Program!;

        program.GlyphCount.Should().BeNull();
        program.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);
        FluentActions.Invoking(() => DocumentFonts.List(throwing)).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_very_long_name_is_cut_before_it_is_escaped()
    {
        using var directory = new TempDirectory();
        var name = string.Concat(Enumerable.Repeat("#1b", 100_000));
        var input = ToolRun.WriteFile(directory, Page($"/{name} << /Type /Font /Subtype /Type0 /BaseFont /{name} /Encoding /{name} >>").BuildClassic(rootNumber: 1));
        var cut = new string('\u001b', 256) + "…";
        var escaped = string.Concat(Enumerable.Repeat("\\u001b", 256)) + "…";

        ToolRun.Of("fonts", input).Output.Should().Contain($"\n{escaped}  CID Type 0        {escaped}  no  no  no   3 0 /{escaped}  -\n");
        using var json = JsonDocument.Parse(ToolRun.Of("fonts", input, "--json").Output);
        var font = json.RootElement.GetProperty("fonts")[0];
        font.GetProperty("name").GetString().Should().Be(cut);
        font.GetProperty("encoding").GetString().Should().Be(cut);
        font.GetProperty("key").GetString().Should().Be(cut);
    }

    [Fact]
    public void Json_longer_than_what_is_held_is_written_whole()
    {
        using var directory = new TempDirectory();
        var fonts = string.Concat(Enumerable.Range(0, 1_000).Select(font => $"/F{font} << /Type /Font /Subtype /Type1 /BaseFont /Courier{font} >> "));
        using var json = JsonDocument.Parse(ToolRun.Of("fonts", ToolRun.WriteFile(directory, Page(fonts).BuildClassic(rootNumber: 1)), "--json").Output);

        json.RootElement.GetProperty("fonts").GetArrayLength().Should().Be(1_000);
        json.RootElement.GetProperty("notEmbedded").GetInt32().Should().Be(1_000);
    }

    [Fact]
    public void Json_is_written_as_the_fonts_are_described()
    {
        using var directory = new TempDirectory();
        var fonts = string.Concat(Enumerable.Range(0, 1_000).Select(font => $"/F{font} << /Type /Font /Subtype /Type1 /BaseFont /Courier{font} >> "));
        var input = ToolRun.WriteFile(directory, Page(fonts).BuildClassic(rootNumber: 1));
        using var output = new LargestWrite();

        using (var console = new ToolConsole(output, Stream.Null))
        {
            ToolApplication.CreateDefault().Run(["fonts", input, "--json"], console, TestContext.Current.CancellationToken).Should().Be(ToolExitCode.Success);
        }

        output.Length.Should().BeGreaterThan(200_000);
        output.Largest.Should().BeLessThan(80_000);
    }

    [Theory]
    [InlineData("abc", 3, "abc")]
    [InlineData("abcd", 3, "abc…")]
    [InlineData("ab\ud83d\ude00", 3, "ab…")]
    public void A_text_is_shortened_between_characters(string text, int length, string shortened)
    {
        text.Shortened(length).Should().Be(shortened);
    }

    [Fact]
    public void Programs_past_what_may_be_decoded_are_left_unread()
    {
        // Three programs of the same bytes: a bound of what one takes, read and decoded, leaves the others; one byte more reads two.
        var program = TestFonts.Read(TestFonts.NotoSansLatin);
        var file = Page("/A 5 0 R /B 6 0 R /C 7 0 R")
            .WithObject(5, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor << /FontFile2 11 0 R >> >>")
            .WithObject(6, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor << /FontFile2 12 0 R >> >>")
            .WithObject(7, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor << /FontFile2 13 0 R >> >>")
            .Stream(11, "/Filter /ASCIIHexDecode", Convert.ToHexString(program) + ">")
            .Stream(12, "/Filter /ASCIIHexDecode", Convert.ToHexString(program) + ">")
            .Stream(13, "/Filter /ASCIIHexDecode", Convert.ToHexString(program) + ">")
            .BuildClassic(rootNumber: 1);
        using var unbounded = new PdfReader().Open(file);
        DocumentFonts.List(unbounded).Select(font => font.Program!.GlyphCount).Should().AllBeEquivalentTo(361);
        var one = (3 * program.Length) + 1;

        var (counts, reported) = Within(one);
        counts.Should().Equal(361, null, null);
        reported.Should().ContainSingle().Which.Message.Should().StartWith("The font programs read and decoded take ").And.EndWith("Raise PdfReaderLimits.MaxContentCheckLength to read past it.");
        Within(one + 1).Counts.Should().Equal(361, 361, null);

        using var throwing = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxContentCheckLength = one } }).Open(file);
        FluentActions.Invoking(() => DocumentFonts.List(throwing)).Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);

        (List<int?> Counts, List<PdfDiagnostic> Reported) Within(int bound)
        {
            using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = bound } }).Open(file);
            var counted = DocumentFonts.List(document).Select(font => font.Program!.GlyphCount).ToList();
            return (counted, [.. document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck)]);
        }
    }

    [Fact]
    public void A_program_counts_for_no_more_than_is_read_of_it()
    {
        // Two programs of 100,000 bytes, of which a thousand are read.
        var program = new byte[100_000];
        "true"u8.CopyTo(program);
        var file = Page("/A 5 0 R /B 6 0 R")
            .WithObject(5, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor << /FontFile2 11 0 R >> >>")
            .WithObject(6, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor << /FontFile2 12 0 R >> >>")
            .Stream(11, "", program).Stream(12, "", program).BuildClassic(rootNumber: 1);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxStreamLength = 1_000, MaxContentCheckLength = 3_000 } }).Open(file);

        DocumentFonts.List(document).Select(font => font.Program!.Format).Should().Equal(FontProgramFormat.TrueType, FontProgramFormat.TrueType);
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        ToolRun.Of("fonts", Corpus.PathOf(Corpus.PathsWhere(document => document.Expect.Encrypted && document.Origin != "remote")[0]))
            .ExitCode.Should().Be(ToolExitCode.Unreadable);
    }

    /// <summary>A document of one page, object 3, whose resources name <paramref name="fonts"/>.</summary>
    private static TestPdfBuilder Page(string fonts) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /Font << {fonts} >> >> >>");

    /// <summary>A document of one TrueType font, which embeds <paramref name="program"/>.</summary>
    private static TestPdfBuilder Embedding(byte[] program) => Page("/A 5 0 R")
        .WithObject(5, "<< /Type /Font /Subtype /TrueType /BaseFont /Lato /FontDescriptor 10 0 R >>")
        .WithObject(10, "<< /Type /FontDescriptor /FontFile2 11 0 R >>")
        .Stream(11, "", program);

    private static IReadOnlyList<DocumentFont> Listed(TestPdfBuilder document)
    {
        using var opened = new PdfReader().Open(document.BuildClassic(rootNumber: 1));
        return DocumentFonts.List(opened);
    }

    /// <summary>Gives the one font the tool lists of a document, as its JSON.</summary>
    private static JsonElement Single(TestPdfBuilder document)
    {
        using var directory = new TempDirectory();
        var run = ToolRun.Of("fonts", ToolRun.WriteFile(directory, document.BuildClassic(rootNumber: 1)), "--json");
        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        return json.RootElement.GetProperty("fonts").EnumerateArray().Should().ContainSingle().Which.Clone();
    }

    /// <summary>Keeps how long the longest write was.</summary>
    private sealed class LargestWrite : MemoryStream
    {
        public int Largest { get; private set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Largest = Math.Max(Largest, count);
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer) => Write(buffer.ToArray(), 0, buffer.Length);
    }
}
