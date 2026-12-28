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
    [InlineData("", "unknown")]
    public void A_font_without_a_program_is_what_its_dictionary_says(string entries, string type)
    {
        var font = Single(Page("/A 5 0 R").WithObject(5, $"<< /Type /Font /BaseFont /Lato {entries} >>"));

        font.GetProperty("type").GetString().Should().Be(type);
        font.GetProperty("embedded").GetBoolean().Should().BeFalse();
        font.TryGetProperty("program", out _).Should().BeFalse();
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
    public void A_name_that_holds_an_escape_or_is_very_long_neither_drives_the_terminal_nor_widens_the_table()
    {
        using var directory = new TempDirectory();
        var name = new string('L', 60);
        var input = ToolRun.WriteFile(directory, Page("/A 5 0 R /B 6 0 R")
            .WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /La#1Bto >>")
            .WithObject(6, $"<< /Type /Font /Subtype /Type1 /BaseFont /{name} >>")
            .BuildClassic(rootNumber: 1));

        var output = ToolRun.Of("fonts", input).Output;

        output.Should().StartWith("NAME" + new string(' ', 44) + "  TYPE").And.Contain("\nLa\\u001bto ").And.Contain($"\n{name}  Type 1 ");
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

    /// <summary>Gives the one font the tool lists of a document, as its JSON.</summary>
    private static JsonElement Single(TestPdfBuilder document)
    {
        using var directory = new TempDirectory();
        var run = ToolRun.Of("fonts", ToolRun.WriteFile(directory, document.BuildClassic(rootNumber: 1)), "--json");
        run.ExitCode.Should().Be(ToolExitCode.Success, run.Error);
        using var json = JsonDocument.Parse(run.Output);
        return json.RootElement.GetProperty("fonts").EnumerateArray().Should().ContainSingle().Which.Clone();
    }
}
