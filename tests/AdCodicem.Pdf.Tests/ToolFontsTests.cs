using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;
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
    [InlineData("/Subtype /Type0 /DescendantFonts []", "unknown")]
    [InlineData("/Subtype /Type0 /DescendantFonts [7]", "unknown")]
    [InlineData("/Subtype /Type0 /DescendantFonts [99 0 R]", "unknown")]
    [InlineData("/Subtype /Type0 /DescendantFonts [<< /Subtype /TrueType >>]", "unknown")]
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

    /// <remarks>The first is what a hand-made file of the iPRES 2017 set does: its page tree lists the page's resources as a page.</remarks>
    [Theory]
    [InlineData("the page's resources listed as a page", "<< /Kids [3 0 R 5 0 R] >>", "/Resources 5 0 R", "<< /Font << /A 9 0 R >> >>")]
    [InlineData("a font dictionary listed as a page", "<< /Kids [3 0 R 5 0 R] >>", "/Resources << /Font 5 0 R >>", "<< /A 9 0 R >>")]
    [InlineData("a dictionary of forms listed as a page", "<< /Kids [3 0 R 5 0 R] >>", "/Resources << /XObject 5 0 R >>", "<< /F 6 0 R >>")]
    [InlineData("one dictionary for the fonts and the forms", "<< /Kids [3 0 R] >>", "/Resources << /Font 5 0 R /XObject 5 0 R >>", "<< /A 10 0 R /F 6 0 R >>")]
    [InlineData("one dictionary for the forms and the patterns", "<< /Kids [3 0 R] >>", "/Resources << /XObject 5 0 R /Pattern 5 0 R >>", "<< /P 7 0 R /F 6 0 R >>")]
    [InlineData("resources that are their own forms", "<< /Kids [3 0 R] >>", "/Resources 5 0 R", "<< /XObject 5 0 R /F 6 0 R >>")]
    [InlineData("annotations that are resources", "<< /Kids [3 0 R] >>", "/Resources 5 0 R /Annots [5 0 R]", "<< /AP << /N 6 0 R >> >>")]
    [InlineData("an annotation that is its appearance", "<< /Kids [3 0 R] >>", "/Annots [5 0 R]", "<< /AP 5 0 R /N 6 0 R >>")]
    [InlineData("an appearance that is its states", "<< /Kids [3 0 R] >>", "/Annots [<< /AP 5 0 R >>]", "<< /N 5 0 R /On 6 0 R >>")]
    [InlineData("annotations listed as a page", "<< /Kids [3 0 R 5 0 R] >>", "/Annots [5 0 R]", "<< /AP << /N 6 0 R >> >>")]
    [InlineData("an annotation another page has for its annotations", "<< /Kids [3 0 R 4 0 R] >>", "/Annots [5 0 R]", "<< /AP << /N 6 0 R >> >>")]
    [InlineData("a form another page has for its annotations", "<< /Kids [3 0 R 5 0 R] >>", "/Resources << /XObject << /F 6 0 R >> >>", "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Annots 6 0 R >>")]
    public void An_object_the_file_names_for_two_things_is_read_as_each(string what, string node, string entries, string shared)
    {
        var fonts = Listed(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, node)
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {entries} >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Annots 5 0 R >>")
            .WithObject(5, shared)
            .Stream(6, "/Subtype /Form /BBox [0 0 9 9] /Resources << /Font << /B 9 0 R >> >>", "")
            .Stream(7, "/PatternType 1 /BBox [0 0 9 9] /Resources << /Font << /B 9 0 R /C 10 0 R >> >>", "")
            .WithObject(9, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>")
            .WithObject(10, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"));

        fonts.Select(font => font.Name).Should().Equal(shared.Contains("/P ", StringComparison.Ordinal) || shared.Contains("10 0 R", StringComparison.Ordinal) ? ["Courier", "Helvetica"] : ["Courier"], what);
    }

    /// <remarks>
    /// Each object names the next in a Type 3 font it writes in place, as its resources or as their fonts; those of the last case are read as
    /// each in turn, the last object naming the first again.
    /// </remarks>
    [Theory]
    [InlineData("/Resources 10 0 R", "<< /Font << /T << /Subtype /Type3 /Resources {0} 0 R >> >> >>", "<< /Font << /F << /BaseFont /Last >> >> >>")]
    [InlineData("/Resources << /Font 10 0 R >>", "<< /T << /Subtype /Type3 /Resources << /Font {0} 0 R >> >> >>", "<< /F << /BaseFont /Last >> >>")]
    [InlineData("/Resources 10 0 R", "<< /Font << /T << /Subtype /Type3 /Resources {0} 0 R >> >> /T << /Subtype /Type3 /Resources << /Font {0} 0 R >> >> >>", "<< /Font 10 0 R /F << /BaseFont /Last >> >>")]
    public void Type_3_fonts_written_in_the_resources_of_one_another_are_listed_however_many_they_are(string resources, string link, string last)
    {
        const int Many = 20_000;
        var document = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {resources} >>")
            .WithObject(10 + Many, last);

        for (var number = 10; number < 10 + Many; number++)
        {
            document.WithObject(number, link.Replace("{0}", (number + 1).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        }

        var fonts = Listed(document);

        fonts.Count(font => font.Type == DocumentFontType.Type3).Should().Be(last.Contains("10 0 R", StringComparison.Ordinal) ? 2 * Many : Many);
        fonts.Count(font => font.Name == "Last").Should().Be(1);
    }

    /// <remarks>
    /// Twenty pages come to the same object: were it read again for each, or what it names, a file of a few megabytes would have a page tree of
    /// thousands walk thousands of entries each. A page between two of them has more entries read than the least cache holds, so that the object,
    /// asked for again, would be read again where it starts.
    /// </remarks>
    [Theory]
    [InlineData("resources", "/Resources 10 0 R", "<< /Font << /A 20 0 R >> >>")]
    [InlineData("fonts", "/Resources << /Font 10 0 R >>", "<< /A 20 0 R >>")]
    [InlineData("forms", "/Resources << /XObject 10 0 R >>", "<< /F 11 0 R >>")]
    [InlineData("patterns", "/Resources << /Pattern 10 0 R >>", "<< /P 12 0 R >>")]
    [InlineData("a form", "/Resources << /XObject << /F 10 0 R >> >>", null)]
    [InlineData("annotations", "/Annots 10 0 R", "[<< /AP << /N 11 0 R >> >>]")]
    [InlineData("an annotation", "/Annots [10 0 R]", "<< /AP << /N 11 0 R >> >>")]
    [InlineData("an appearance", "/Annots [<< /AP 10 0 R >>]", "<< /N 11 0 R >>")]
    [InlineData("states", "/Annots [<< /AP << /N 10 0 R >> >>]", "<< /On 11 0 R >>")]
    [InlineData("an object under another generation", "/Resources << /Font << /A 20 0 R >> /XObject 10 1 R >>", "<< /F 11 0 R >>")]
    [InlineData("a font under other generations", "/Resources << /Font << /A 20 0 R /B 10 # R >> >>", "<< >>")]
    [InlineData("a chain", "/Resources << /Font << /A 20 0 R >> /XObject 10 0 R >>", "11 0 R")]
    public void An_object_the_pages_share_is_read_once_for_all(string what, string entries, string? shared)
    {
        const int Between = 80;

        // Once for the walk of the page tree, which may look at a page's resources, and once here.
        Reads(20).Should().BeLessThanOrEqualTo(2, what);

        int Reads(int pages)
        {
            var document = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(100, 2 * pages).Select(number => $"{number} 0 R"))}] >>")
                .Stream(11, "/Subtype /Form /BBox [0 0 9 9] /Resources << /Font << /A 20 0 R >> >>", "")
                .Stream(12, "/PatternType 1 /BBox [0 0 9 9] /Resources << /Font << /A 20 0 R >> >>", "")
                .WithObject(20, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>");
            _ = shared is null ? document.Stream(10, "/Subtype /Form /BBox [0 0 9 9] /Resources << /Font << /A 20 0 R >> >>", "") : document.WithObject(10, shared);

            for (var page = 0; page < pages; page++)
            {
                var others = Enumerable.Range(1_000 + (page * Between), Between).ToList();
                document.WithObject(100 + (2 * page), $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {entries.Replace("#", $"{page + 1}", StringComparison.Ordinal)} >>")
                    .WithObject(101 + (2 * page), $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Resources << /Font << {string.Concat(others.Select(number => $"/O{number} {number} 0 R "))}>> >> >>");
                others.ForEach(number => document.WithObject(number, "0"));
            }

            var bytes = document.BuildClassic(rootNumber: 1);
            var place = Encoding.Latin1.GetString(bytes).IndexOf("\n10 0 obj", StringComparison.Ordinal);
            using var source = new OffsetCountingSource(bytes);
            using var opened = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0 }).Open(source, ownsSource: false);
            source.Reads.Clear();

            DocumentFonts.List(opened).Select(font => font.Name).Should().Equal(["Courier"], what);
            source.Reads.Should().ContainKey(place, what);
            return source.Reads[place];
        }
    }

    /// <remarks>Each page leads to object 10 through one of its own: its fonts written in place would be as many times as many as the pages.</remarks>
    [Theory]
    [InlineData("/Resources {0} 0 R", "<< /Font << /A << /Subtype /Type1 /BaseFont /Courier >> /B << /Subtype /Type1 /BaseFont /Helvetica >> >> >>")]
    [InlineData("/Resources << /Font {0} 0 R >>", "<< /A << /Subtype /Type1 /BaseFont /Courier >> /B << /Subtype /Type1 /BaseFont /Helvetica >> >>")]
    public void Fonts_written_in_what_many_objects_lead_to_are_listed_once_where_they_are(string entries, string shared)
    {
        var document = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(100, 30).Select(number => $"{number} 0 R"))}] >>")
            .WithObject(10, shared);

        for (var page = 0; page < 30; page++)
        {
            document.WithObject(100 + page, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {entries.Replace("{0}", (200 + page).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)} >>")
                .WithObject(200 + page, page % 2 == 0 ? "10 0 R" : $"{199 + page} 0 R");
        }

        Listed(document).Select(font => (font.Name, font.Object.Number)).Should().Equal(("Courier", 10), ("Helvetica", 10));
    }

    /// <remarks>Each annotation leads to one dictionary of states through an object of its own: walked for each, it would be so 400 million times.</remarks>
    [Fact]
    public void Appearance_states_many_objects_lead_to_are_walked_once()
    {
        const int Many = 20_000;
        var document = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Annots [{string.Concat(Enumerable.Range(100, Many).Select(number => $"<< /AP << /N {number} 0 R >> >>"))}] >>")
            .WithObject(10, $"<< {string.Concat(Enumerable.Range(0, Many).Select(state => $"/S{state} 11 0 R "))}>>")
            .Stream(11, "/Subtype /Form /BBox [0 0 9 9] /Resources << /Font << /A 12 0 R >> >>", "")
            .WithObject(12, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>");

        for (var number = 100; number < 100 + Many; number++)
        {
            document.WithObject(number, "10 0 R");
        }

        var bytes = document.BuildClassic(rootNumber: 1);
        var before = ThreadCpuTime.Used;

        using (var opened = new PdfReader().Open(bytes))
        {
            DocumentFonts.List(opened).Select(font => font.Name).Should().Equal("Courier");
        }

        (ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    /// <remarks>
    /// Objects 201 to 240 lead one to the next, the last to object 10: from the first nine, the chain is longer than the 32 objects a reference
    /// is resolved through, and is cut at an object that leads to it still, which another page names.
    /// </remarks>
    [Theory]
    [InlineData("/Resources {0} 0 R", "<< /Font << /A << /Subtype /Type1 /BaseFont /Courier >> /B << /Subtype /Type1 /BaseFont /Helvetica >> >> >>")]
    [InlineData("/Resources << /Font {0} 0 R >>", "<< /A << /Subtype /Type1 /BaseFont /Courier >> /B << /Subtype /Type1 /BaseFont /Helvetica >> >>")]
    public void Fonts_at_the_end_of_a_chain_are_listed_where_a_reference_resolves_to_them(string entries, string shared)
    {
        int[] cut = [.. Enumerable.Range(201, 9)];

        Named(cut).Should().BeEmpty();
        Named([210]).Should().Equal(("Courier", 10), ("Helvetica", 10));
        Named([.. cut, .. Enumerable.Range(232, 9)]).Should().Equal(("Courier", 10), ("Helvetica", 10));
        Named([.. Enumerable.Range(232, 9), .. cut]).Should().Equal(("Courier", 10), ("Helvetica", 10));

        IEnumerable<(string? Name, int Holder)> Named(int[] numbers)
        {
            var document = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', numbers.Select((_, page) => $"{100 + page} 0 R"))}] >>")
                .WithObject(10, shared);

            for (var page = 0; page < numbers.Length; page++)
            {
                document.WithObject(100 + page, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {entries.Replace("{0}", numbers[page].ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)} >>");
            }

            for (var number = 201; number <= 240; number++)
            {
                document.WithObject(number, number == 240 ? "10 0 R" : $"{number + 1} 0 R");
            }

            return Listed(document).Select(font => (font.Name, font.Object.Number));
        }
    }

    /// <remarks>
    /// Object 5 carries generation 2. The annotation is not where its row says, which has the reader rebuild its index between the page naming its
    /// resources and their being read; an object stream, whose object 6 replaces the one before it, then has it let go of the generations it met.
    /// </remarks>
    [Fact]
    public void Resources_of_another_generation_than_0_are_read_after_a_rebuild()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Resources 5 2 R /Annots [7 0 R] >>"),
            [5] = file.Object(5, "<< /Font << /A << /Subtype /Type1 /BaseFont /Courier >> /B 9 0 R >> >>", generation: 2),
            [6] = file.Object(6, "41"),
            [8] = file.Object(8, "<< /Type /ObjStm /N 1 /First 4 /Length 7 >>\nstream\n6 0 42 \nendstream"),
            [9] = file.Object(9, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
        };
        _ = file.Object(7, "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] >>");
        rows[7] = 999_999;
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        DocumentFonts.List(document).Select(font => (font.Name, font.Object)).Should().Equal(("Helvetica", new PdfObjectId(9)), ("Courier", new PdfObjectId(5, 2)));
        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectGenerationMismatch);
    }

    /// <remarks>
    /// The pages are read from the last: whichever names object 5 under a generation it does not carry, itself or through object 11, leaves it to
    /// the other. Object 10 leads to it.
    /// </remarks>
    [Theory]
    [InlineData("/Resources {0}", "<< /Font << /A 9 0 R >> >>")]
    [InlineData("/Resources << /Font {0} >>", "<< /A 9 0 R >>")]
    [InlineData("/Resources << /XObject {0} >>", "<< /F 6 0 R >>")]
    [InlineData("/Resources << /Pattern {0} >>", "<< /P 7 0 R >>")]
    [InlineData("/Annots {0}", "[<< /AP << /N 6 0 R >> >>]")]
    [InlineData("/Annots [{0}]", "<< /AP << /N 6 0 R >> >>")]
    [InlineData("/Annots [<< /AP {0} >>]", "<< /N 6 0 R >>")]
    [InlineData("/Annots [<< /AP << /N {0} >> >>]", "<< /On 6 0 R >>")]
    public void An_object_is_read_whichever_reference_leads_to_it(string entries, string shared)
    {
        foreach (var (first, last) in new[] { ("5 1 R", "5 0 R"), ("5 0 R", "5 1 R"), ("11 0 R", "5 0 R"), ("5 0 R", "11 0 R"), ("10 0 R", "10 0 R"), ("11 0 R", "10 0 R") })
        {
            Listed(new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>")
                .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {entries.Replace("{0}", first, StringComparison.Ordinal)} >>")
                .WithObject(4, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {entries.Replace("{0}", last, StringComparison.Ordinal)} >>")
                .WithObject(5, shared)
                .Stream(6, "/Subtype /Form /BBox [0 0 9 9] /Resources << /Font << /A 9 0 R >> >>", "")
                .Stream(7, "/PatternType 1 /BBox [0 0 9 9] /Resources << /Font << /A 9 0 R >> >>", "")
                .WithObject(9, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>")
                .WithObject(10, "5 0 R")
                .WithObject(11, "5 1 R")).Select(font => font.Name).Should().Equal(["Courier"], $"{first} and {last}");
        }
    }

    /// <remarks>Objects 5 and 6 write their font in place: read twice, they would give it twice.</remarks>
    [Theory]
    [InlineData("a form, and the appearance of an annotation", "/Resources << /XObject << /F 6 0 R >> >> /Annots [<< /AP << /N 6 0 R >> >>]")]
    [InlineData("a form, and a state of the appearance", "/Resources << /XObject << /F 6 0 R >> >> /Annots [<< /AP << /N << /On 6 0 R >> >> >>]")]
    [InlineData("an appearance, and a state of another", "/Annots [<< /AP << /N 6 0 R /D << /On 6 0 R >> >> >>]")]
    [InlineData("a form and a pattern", "/Resources << /XObject << /F 6 0 R >> /Pattern << /P 6 0 R >> >>")]
    [InlineData("a Type 3 font, and a page", "/Resources << /Font << /F 5 0 R >> >>", " 5 0 R")]
    public void An_object_that_holds_resources_gives_its_fonts_once_whatever_names_it(string what, string entries, string kid = "")
    {
        var fonts = Listed(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R{kid}] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {entries} >>")
            .WithObject(5, "<< /Type /Page /Subtype /Type3 /Parent 2 0 R /MediaBox [0 0 9 9] /Resources << /Font << /A << /Type /Font /Subtype /Type1 /BaseFont /Courier >> >> >> >>")
            .Stream(6, "/Subtype /Form /PatternType 1 /BBox [0 0 9 9] /Resources << /Font << /A << /Type /Font /Subtype /Type1 /BaseFont /Courier >> >> >>", ""));

        fonts.Count(font => font.Name == "Courier").Should().Be(1, what);
    }

    [Fact]
    public void Fonts_of_one_key_in_what_is_resources_and_a_font_dictionary_are_told_apart()
    {
        var fonts = Listed(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 9 9] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources 5 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Resources << /Font 5 0 R >> >>")
            .WithObject(5, "<< /A << /Subtype /Type1 /BaseFont /Third >> /B << /Subtype /Type1 /BaseFont /Fourth >> /Font << /A << /Subtype /Type1 /BaseFont /First >> /B << /Subtype /Type1 /BaseFont /Second >> >> >>"));

        fonts.Select(font => (font.Key?.Value, font.Name)).Should().StartWith([("A", "First"), ("B", "Second"), ("A", "Third"), ("B", "Fourth")]);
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

        output.Should().StartWith("NAME" + new string(' ', 44) + "  TYPE              ENCODING" + new string(' ', 40) + "  EMB").And.Contain("\nLa\\u001bto ").And.Contain($"\n{name}  unknown           {name}  no ");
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

        ToolRun.Of("fonts", input).Output.Should().Contain($"\n{escaped}  unknown           {escaped}  no  no  no   3 0 /{escaped}  -\n");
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
