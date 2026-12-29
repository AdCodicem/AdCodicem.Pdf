using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The <c>font</c> family of M02's fourth slice: each rule on a font that breaks it, a sound font, and a font that is
/// unusual and legal; and the census that finds the fonts wherever a <c>/Font</c> resource dictionary names them.
/// </summary>
public class FontRuleTests
{
    /// <summary>A sound, embedded TrueType font's entries, but its descriptor's, its program in object 9.</summary>
    private const string TrueType =
        "/Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Lato /FirstChar 32 /LastChar 34 /Widths [250 300 350] /Encoding /WinAnsiEncoding /FontDescriptor 6 0 R";

    /// <summary>The descriptor of <see cref="TrueType"/>.</summary>
    private const string Descriptor =
        "<< /Type /FontDescriptor /FontName /ABCDEF+Lato /Flags 32 /FontBBox [0 0 1000 1000] /ItalicAngle 0 /Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 /FontFile2 9 0 R >>";

    [Fact]
    public void A_sound_embedded_font_earns_no_font_finding()
    {
        Fonts(Validate(WithFont("<< " + TrueType + " >>"))).Should().BeEmpty();
    }

    [Theory]
    [InlineData("<< /Type /Font /BaseFont /Helvetica >>", "has no /Subtype, which tells a font's kinds apart; readers draw its text as they guess.")]
    [InlineData("<< /Type /Font /Subtype /Type7 /BaseFont /Helvetica >>", "has /Subtype /Type7, which names no font a resource dictionary may name; readers draw its text as they guess.")]
    [InlineData("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Lato >>", "has /Subtype /CIDFontType2, which names no font a resource dictionary may name; readers draw its text as they guess.")]
    [InlineData("<< /Type /Font /Subtype 7 /BaseFont /Helvetica >>", "has a /Subtype that is a number, not the name of a kind of font; readers draw its text as they guess.")]
    public void A_font_whose_subtype_names_no_font_is_a_warning_judged_by_that_alone(string font, string fault)
    {
        var report = Validate(WithFont(font));

        var finding = Fonts(report).Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleId.FontSubtypeInvalid);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(5));
        finding.Message.Should().Be("The font in object 5 0 " + fault);
    }

    [Theory]
    [InlineData("/Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Lato /FontDescriptor 6 0 R", "lacks /FirstChar, /LastChar and /Widths, which a TrueType font must give;")]
    [InlineData("/Type /Font /Subtype /Type1 /BaseFont /Garamond /FirstChar 32 /LastChar 32 /Widths [250]", "lacks /FontDescriptor, which a Type1 font must give;")]
    [InlineData("/Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /CharProcs << >> /Encoding << /Differences [32 /space] >> /Widths [1]", "lacks /FirstChar and /LastChar, which a Type3 font must give;")]
    public void A_simple_font_without_its_metrics_is_a_warning(string entries, string fault)
    {
        var finding = Single(Validate(WithFont("<< " + entries + " >>")), PdfValidationRuleIds.FontMetricsMissing);

        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().StartWith("The font in object 5 0 " + fault);
    }

    [Theory]
    [InlineData("/Type /Font /Subtype /Type1 /BaseFont /Helvetica")]
    [InlineData("/Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats")]
    [InlineData("/Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /CharProcs << >> /Encoding << /Differences [32 /space] >> /FirstChar 32 /LastChar 32 /Widths [1]")]
    public void A_standard_14_font_and_a_type_3_font_without_a_descriptor_need_no_more(string entries)
    {
        Validate(WithFont("<< " + entries + " >>")).Contains(PdfValidationRuleId.FontMetricsMissing).Should().BeFalse();
    }

    [Theory]
    [InlineData("[250 300]", "has 2 widths for the 3 codes /FirstChar 32 to /LastChar 34 names; the codes past them have no width.")]
    [InlineData("[250 300 350 400]", "has 4 widths for the 3 codes /FirstChar 32 to /LastChar 34 names; the widths past them name no code.")]
    public void Widths_of_another_count_than_the_codes_are_a_warning(string widths, string fault)
    {
        var font = "<< " + TrueType.Replace("[250 300 350]", widths, StringComparison.Ordinal) + " >>";

        Single(Validate(WithFont(font)), PdfValidationRuleIds.FontWidthsMismatch).Message.Should().Be("The font in object 5 0 " + fault);
    }

    [Theory]
    [InlineData("/FirstChar 32 /LastChar 32 /Widths [250]")]
    [InlineData("/FirstChar 0 /LastChar 2 /Widths [0 0 0]")]
    public void Widths_as_many_as_the_codes_however_few_or_all_zero_raise_nothing(string metrics)
    {
        // One code given one width, and codes whose widths are all zero, are unusual but legal (9.6.2.1).
        var font = "<< " + TrueType.Replace("/FirstChar 32 /LastChar 34 /Widths [250 300 350]", metrics, StringComparison.Ordinal) + " >>";

        Validate(WithFont(font)).Contains(PdfValidationRuleId.FontWidthsMismatch).Should().BeFalse();
    }

    [Fact]
    public void A_first_code_past_the_last_gives_no_code_a_width()
    {
        var font = "<< " + TrueType.Replace("/FirstChar 32 /LastChar 34", "/FirstChar 40 /LastChar 34", StringComparison.Ordinal) + " >>";

        Single(Validate(WithFont(font)), PdfValidationRuleIds.FontWidthsMismatch).Message.Should()
            .Be("The font in object 5 0 has /FirstChar 40 past its /LastChar 34: no code has a width.");
    }

    [Theory]
    [InlineData("/Lato", "has /BaseFont /ABCDEF+Lato, but its descriptor's /FontName is /Lato;")]
    [InlineData("/GHIJKL+Lato", "has /BaseFont /ABCDEF+Lato, but its descriptor's /FontName is /GHIJKL+Lato;")]
    public void A_descriptor_that_names_the_font_otherwise_is_a_warning_its_subset_tag_compared(string name, string fault)
    {
        var report = Validate(WithFont("<< " + TrueType + " >>", Descriptor.Replace("/FontName /ABCDEF+Lato", "/FontName " + name, StringComparison.Ordinal)));

        Single(report, PdfValidationRuleIds.FontDescriptorMismatch).Message.Should().StartWith("The font in object 5 0 " + fault);
    }

    [Theory]
    [InlineData(
        "/Type /Font /Subtype /Type3 /BaseFont /Glyphs /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /CharProcs << >> /Encoding << /Differences [32 /space] >> /FirstChar 32 /LastChar 32 /Widths [1] /FontDescriptor 6 0 R",
        "/Ornaments")]
    [InlineData("/Type /Font /Subtype /TrueType /BaseFont /Lato,Bold /FirstChar 32 /LastChar 34 /Widths [250 300 350] /FontDescriptor 6 0 R", "/Lato,Bold")]
    public void A_descriptor_a_type_3_font_names_otherwise_or_one_that_names_a_style_as_the_font_does_raises_nothing(string entries, string fontName)
    {
        // A Type 3 font's /BaseFont, which Table 112 does not define, names nothing a reader looks the font up by, so its
        // descriptor may name it otherwise; a descriptor that names the font with its style as the font names it agrees with
        // it, however unusual the name. A Type 3 font's descriptor embeds no program.
        var descriptor = Descriptor.Replace("/FontName /ABCDEF+Lato", "/FontName " + fontName, StringComparison.Ordinal);
        descriptor = entries.Contains("/Type3", StringComparison.Ordinal) ? descriptor.Replace(" /FontFile2 9 0 R", string.Empty, StringComparison.Ordinal) : descriptor;

        Validate(WithFont("<< " + entries + " >>", descriptor)).Contains(PdfValidationRuleId.FontDescriptorMismatch).Should().BeFalse();
    }

    [Theory]
    [InlineData("/Encoding << /Differences [32 /space] >>")]
    [InlineData("/Encoding << /Differences [128 /Euro 32 /space /exclam] >>")]
    [InlineData("/Encoding << /BaseEncoding /MacExpertEncoding /Differences [] >>")]
    public void An_encoding_of_differences_alone_out_of_order_or_empty_raises_nothing(string encoding)
    {
        // /BaseEncoding may be left out, the font's own encoding standing for it; the runs of /Differences need not ascend,
        // and may be none (Table 114).
        var font = "<< " + TrueType.Replace("/Encoding /WinAnsiEncoding", encoding, StringComparison.Ordinal) + " >>";

        Validate(WithFont(font)).Contains(PdfValidationRuleId.FontEncodingInvalid).Should().BeFalse();
    }

    [Theory]
    [InlineData("/Encoding /StandardEncodin", "has /Encoding /StandardEncodin, which names none of MacRomanEncoding, MacExpertEncoding and WinAnsiEncoding; readers take the font's own encoding.")]
    [InlineData("/Encoding << /BaseEncoding /Latin1 >>", "has an encoding whose /BaseEncoding /Latin1 names none of MacRomanEncoding, MacExpertEncoding and WinAnsiEncoding.")]
    [InlineData("/Encoding << /Differences [/space 32] >>", "has an encoding whose /Differences does not start with a code: the names before one take no code.")]
    [InlineData("/Encoding << /Differences [32 (space)] >>", "has an encoding whose /Differences holds a string at element 1, neither a code nor a character's name.")]
    [InlineData("/Encoding 12", "has an /Encoding that is a number, neither the name of an encoding nor an encoding dictionary.")]
    public void A_simple_font_encoding_that_names_no_encoding_is_a_warning(string encoding, string fault)
    {
        var font = "<< " + TrueType.Replace("/Encoding /WinAnsiEncoding", encoding, StringComparison.Ordinal) + " >>";

        Single(Validate(WithFont(font)), PdfValidationRuleIds.FontEncodingInvalid).Message.Should().Be("The font in object 5 0 " + fault);
    }

    [Fact]
    public void A_to_unicode_that_is_no_stream_maps_nothing()
    {
        var font = "<< " + TrueType.Replace("/Encoding /WinAnsiEncoding", "/Encoding << /Differences [32 /g7] >> /ToUnicode /Identity-H", StringComparison.Ordinal) + " >>";

        Single(Validate(WithFont(font)), PdfValidationRuleIds.FontUnicodeUnmapped);
    }

    [Theory]
    [InlineData("/Encoding /Wingdings-H", "has /Encoding /Wingdings-H, which names no predefined CMap; its codes select no glyph a reader can tell.")]
    [InlineData("", "has no /Encoding, which a Type0 font must give, a predefined CMap's name or an embedded CMap.")]
    public void A_type_0_font_whose_encoding_is_no_cmap_is_a_warning(string encoding, string fault)
    {
        var report = Validate(WithFont(Composite(encoding, "/Registry (Adobe) /Ordering (Japan1) /Supplement 6")));

        Single(report, PdfValidationRuleIds.FontEncodingInvalid).Message.Should().Be("The font in object 5 0 " + fault);
    }

    [Fact]
    public void A_font_that_embeds_no_program_and_is_not_one_of_the_standard_14_is_information()
    {
        var report = Validate(WithFont("<< " + TrueType + " >>", Descriptor.Replace(" /FontFile2 9 0 R", string.Empty, StringComparison.Ordinal)));

        var finding = Single(report, PdfValidationRuleIds.FontNotEmbedded);
        finding.Severity.Should().Be(PdfValidationSeverity.Information);
        finding.Message.Should().Be("The font in object 5 0, /ABCDEF+Lato, embeds no program and is not one of the standard 14: readers draw its text with a font of their own.");
    }

    [Theory]
    [InlineData("/Type /Font /Subtype /Type1 /BaseFont /Times-Roman")]
    [InlineData("/Type /Font /Subtype /TrueType /BaseFont /Courier /FirstChar 32 /LastChar 32 /Widths [600] /FontDescriptor 6 0 R")]
    public void A_font_named_exactly_as_one_of_the_standard_14_is_not_reported_unembedded(string entries)
    {
        var report = Validate(WithFont("<< " + entries + " >>", Descriptor.Replace(" /FontFile2 9 0 R", string.Empty, StringComparison.Ordinal)));

        report.Contains(PdfValidationRuleId.FontNotEmbedded).Should().BeFalse();
    }

    [Fact]
    public void A_name_close_to_one_of_the_standard_14_is_not_one()
    {
        Single(Validate(WithFont("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica,Bold >>")), PdfValidationRuleIds.FontNotEmbedded);
    }

    [Fact]
    public void A_simple_font_whose_differences_name_no_known_character_is_unmapped_information()
    {
        var font = "<< " + TrueType.Replace("/Encoding /WinAnsiEncoding", "/Encoding << /Differences [32 /space /g7 /quotedbl] >>", StringComparison.Ordinal) + " >>";

        var finding = Single(Validate(WithFont(font)), PdfValidationRuleIds.FontUnicodeUnmapped);
        finding.Severity.Should().Be(PdfValidationSeverity.Information);
        finding.Message.Should().Be("The font in object 5 0 has no /ToUnicode, and its encoding's /Differences names /g7, outside the standard Latin set and the Symbol font: its text does not map to Unicode, and cannot be extracted or searched.");
    }

    [Theory]
    [InlineData("/Encoding << /Differences [32 /space /g7] >> /ToUnicode 7 0 R", Descriptor)]
    [InlineData("/Encoding << /Differences [32 /space /g7] >>", "<< /Type /FontDescriptor /FontName /ABCDEF+Lato /Flags 4 /FontFile2 9 0 R >>")]
    [InlineData("/Encoding << /Differences [32 /space /.notdef /alpha] >>", Descriptor)]
    [InlineData("", Descriptor)]
    public void A_simple_font_mapped_by_its_to_unicode_its_names_or_symbolic_is_not_reported_unmapped(string encoding, string descriptor)
    {
        var font = "<< " + TrueType.Replace("/Encoding /WinAnsiEncoding", encoding, StringComparison.Ordinal) + " >>";

        Validate(WithFont(font, descriptor)).Contains(PdfValidationRuleId.FontUnicodeUnmapped).Should().BeFalse();
    }

    [Theory]
    [InlineData("/Encoding /Identity-H", "/Registry (Adobe) /Ordering (Identity) /Supplement 0", true)]
    [InlineData("/Encoding /Identity-H", "/Registry (Adobe) /Ordering (Japan1) /Supplement 6", false)]
    [InlineData("/Encoding /UniJIS-UTF16-H", "/Registry (Adobe) /Ordering (Identity) /Supplement 0", false)]
    public void A_type_0_font_maps_by_a_predefined_cmap_or_an_adobe_collection(string encoding, string info, bool unmapped)
    {
        Validate(WithFont(Composite(encoding, info))).Contains(PdfValidationRuleId.FontUnicodeUnmapped).Should().Be(unmapped);
    }

    [Fact]
    public void Fonts_are_found_in_forms_type_3_resources_appearances_and_the_interactive_forms_resources()
    {
        // The page draws a form whose resources name font 20; a Type 3 font of the page names font 21 in its own resources;
        // an annotation's appearance names font 22; the interactive form's default resources name font 23. Each lacks its
        // /Subtype, and is found.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] /DR << /Font << /F 23 0 R >> >> >> >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /X 10 0 R >> /Font << /T3 11 0 R >> >> /Contents 4 0 R /Annots [12 0 R] >>"),
            [4] = file.Object(4, "<< /Length 0 >>\nstream\n\nendstream"),
            [10] = file.Object(10, "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /Font << /F 20 0 R >> >> /Length 0 >>\nstream\n\nendstream"),
            [11] = file.Object(11, "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /CharProcs << >> /Encoding << /Differences [32 /space] >> /FirstChar 32 /LastChar 32 /Widths [1] /Resources << /Font << /F 21 0 R >> >> >>"),
            [12] = file.Object(12, "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /AP << /N 13 0 R >> >>"),
            [13] = file.Object(13, "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /Font << /F 22 0 R >> >> /Length 0 >>\nstream\n\nendstream"),
        };

        for (var number = 20; number <= 23; number++)
        {
            rows[number] = file.Object(number, "<< /Type /Font /BaseFont /Helvetica >>");
        }

        file.Table(24, rows, "/Size 24 /Root 1 0 R");

        Validate(file.Bytes).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.FontSubtypeInvalid)
            .Select(finding => finding.Location.Object!.Value.Number).Should().Equal(20, 21, 22, 23);
    }

    [Theory]
    [InlineData("5 0 R")]
    [InlineData("1 0 R")]
    public void Fonts_are_found_in_what_the_page_tree_lists_as_a_page_too(string kid)
    {
        // The page's resources, or the catalog, whose interactive form has resources of its own, are a kid of the page tree's root.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] /DR << /Font << /F 21 0 R >> >> >> >>"),
            [2] = file.Object(2, $"<< /Type /Pages /Kids [3 0 R {kid}] /Count 2 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources 5 0 R >>"),
            [5] = file.Object(5, "<< /Font << /F 20 0 R >> >>"),
            [20] = file.Object(20, "<< /Type /Font /BaseFont /Helvetica >>"),
            [21] = file.Object(21, "<< /Type /Font /BaseFont /Helvetica >>"),
        };
        file.Table(22, rows, "/Size 22 /Root 1 0 R");

        Validate(file.Bytes).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.FontSubtypeInvalid)
            .Select(finding => finding.Location.Object!.Value.Number).Should().Equal(20, 21);
    }

    [Fact]
    public void A_font_written_in_a_page_s_own_resources_is_found_and_placed_at_its_page()
    {
        // The font is written in the page's dictionary: a finding about it is about the page, and gives the page, as a
        // finding of the object-shape rules on the same object does.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F0 << /Type /Font /Subtype /Type7 /BaseFont /Helvetica >> >> >> >>"),
        };
        file.Table(4, rows, "/Size 4 /Root 1 0 R");

        var finding = Single(Validate(file.Bytes), PdfValidationRuleIds.FontSubtypeInvalid);
        finding.Location.Object.Should().Be(new PdfObjectId(3));
        finding.Location.PageIndex.Should().Be((PdfPageIndex)0);
        finding.Message.Should().StartWith("The font /F0 written in object 3 0 has /Subtype /Type7");
    }

    [Fact]
    public void A_resource_dictionary_pages_share_is_read_once_and_its_fonts_placed_where_they_are_written()
    {
        // 200 pages share resources 4, whose /Font writes 50 fonts without /Subtype in place; their /XObject and the pages'
        // /Annots name objects 5 and 6 each time: one finding a font, at object 4, and every shared object read once.
        var file = new HandWrittenFile();
        var kids = string.Join(" ", Enumerable.Range(100, 200).Select(number => number + " 0 R"));
        var fonts = string.Join(" ", Enumerable.Range(0, 50).Select(index => "/F" + index + " << /Type /Font /BaseFont /Helvetica >>"));
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [" + kids + "] /Count 200 >>"),
            [4] = file.Object(4, "<< /Font << " + fonts + " >> /XObject << /Im 5 0 R >> >>"),
            [5] = file.Object(5, "<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray /Length 1 >>\nstream\n\0\nendstream"),
            [6] = file.Object(6, "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /AP << /N 7 0 R >> >>"),
            [7] = file.Object(7, "<< /On 8 0 R /Off 8 0 R >>"),
            [8] = file.Object(8, "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /Font << /G 9 0 R >> >> /Length 0 >>\nstream\n\nendstream"),
            [9] = file.Object(9, "<< /Type /Font /BaseFont /Courier >>"),
        };

        for (var number = 100; number < 300; number++)
        {
            rows[number] = file.Object(number, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources 4 0 R /Annots [6 0 R 6 0 R] >>");
        }

        file.Table(300, rows, "/Size 300 /Root 1 0 R");

        var findings = Validate(file.Bytes).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.FontSubtypeInvalid).ToList();

        findings.Should().HaveCount(51);
        findings.Take(1).Select(finding => finding.Location.Object).Should().Equal(new PdfObjectId(9));
        findings.Skip(1).Should().OnlyContain(finding => finding.Location.Object == new PdfObjectId(4));
        findings.Should().OnlyContain(finding => finding.Location.PageIndex == null, "resources written as an object are no page's own");
        findings[1].Message.Should().StartWith("The font /F0 written in object 4 0 ");
    }

    [Fact]
    public void A_font_dictionary_written_as_an_object_places_the_fonts_it_writes_there()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font 4 0 R >> >>"),
            [4] = file.Object(4, "<< /F0 << /Type /Font /Subtype /Type7 /BaseFont /Helvetica >> >>"),
        };
        file.Table(5, rows, "/Size 5 /Root 1 0 R");

        Single(Validate(file.Bytes), PdfValidationRuleIds.FontSubtypeInvalid).Message.Should().StartWith("The font /F0 written in object 4 0 has /Subtype /Type7");
    }

    [Fact]
    public void Codes_past_what_a_long_spans_give_widths_of_another_count()
    {
        var font = "<< " + TrueType.Replace("/FirstChar 32 /LastChar 34", "/FirstChar -9223372036854775808 /LastChar 9223372036854775807", StringComparison.Ordinal) + " >>";

        Single(Validate(WithFont(font)), PdfValidationRuleIds.FontWidthsMismatch).Message.Should().Contain("for the 18446744073709551616 codes");
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void A_shared_resource_dictionary_is_read_whole_whichever_role_meets_it_first(bool typeThreeFirst, bool fontDictionary)
    {
        // Resources 10 write a font without /Subtype in place; one page names them through a Type 3 font it writes in place,
        // the other as its own: the font is found, and placed at object 10, whichever page is read first.
        var file = new HandWrittenFile();
        // Or object 10 is the /Font dictionary itself, which both name as their /Font.
        var shared = fontDictionary ? "<< /Font 10 0 R >>" : "10 0 R";
        var viaType3 = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /T << /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /CharProcs << >> /Encoding << /Differences [32 /space] >> /FirstChar 32 /LastChar 32 /Widths [1] /Resources " + shared + " >> >> >> >>";
        var direct = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources " + shared + " >>";
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            [3] = file.Object(3, typeThreeFirst ? direct : viaType3),
            [4] = file.Object(4, typeThreeFirst ? viaType3 : direct),
            [10] = file.Object(10, fontDictionary ? "<< /F0 << /Type /Font /BaseFont /Helvetica >> >>" : "<< /Font << /F0 << /Type /Font /BaseFont /Helvetica >> >> >>"),
        };
        file.Table(11, rows, "/Size 11 /Root 1 0 R");

        Single(Validate(file.Bytes), PdfValidationRuleIds.FontSubtypeInvalid).Location.Object.Should().Be(new PdfObjectId(10));
    }

    [Fact]
    public void An_object_named_first_in_a_role_that_holds_no_resources_is_read_in_the_one_that_does()
    {
        // Type 3 font 11 is named first under /XObject, where it is no form, then under /Font: its resources name font 12.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /T 11 0 R >> >> >>"),
            [4] = file.Object(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /X 11 0 R >> >> >>"),
            [11] = file.Object(11, "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /CharProcs << >> /Encoding << /Differences [32 /space] >> /FirstChar 32 /LastChar 32 /Widths [1] /Resources << /Font << /F 12 0 R >> >> >>"),
            [12] = file.Object(12, "<< /Type /Font /BaseFont /Helvetica >>"),
        };
        file.Table(13, rows, "/Size 13 /Root 1 0 R");

        Single(Validate(file.Bytes), PdfValidationRuleIds.FontSubtypeInvalid).Location.Object.Should().Be(new PdfObjectId(12));
    }

    [Theory]
    [InlineData("/Font << /F 11 1 R >>", "/Font << /F 11 0 R >>")]
    [InlineData("/XObject << /X 11 1 R >>", "/XObject << /X 11 0 R >>")]
    public void A_reference_under_a_generation_its_object_does_not_carry_hides_no_other(string stale, string sound)
    {
        // The page read first names object 11 under generation 1, which reads as null; the other names it as written.
        var file = new HandWrittenFile();
        var font = stale.StartsWith("/Font", StringComparison.Ordinal);
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << " + sound + " >> >>"),
            [4] = file.Object(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << " + stale + " >> >>"),
            [11] = file.Object(11, font
                ? "<< /Type /Font /BaseFont /Helvetica >>"
                : "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /Font << /F 12 0 R >> >> /Length 0 >>\nstream\n\nendstream"),
            [12] = file.Object(12, "<< /Type /Font /BaseFont /Helvetica >>"),
        };
        file.Table(13, rows, "/Size 13 /Root 1 0 R");

        Single(Validate(file.Bytes), PdfValidationRuleIds.FontSubtypeInvalid).Location.Object.Should().Be(new PdfObjectId(font ? 11 : 12));
    }

    [Fact]
    public void Only_a_type_3_fonts_resources_are_read_and_a_font_written_inside_one_written_in_place_is_not_recorded()
    {
        // TrueType font 5 writes /Resources, which only a Type 3 font has: they are not read, and font 6 is not judged. Type 3
        // font /T, written in place, writes in its own resources a font under the same key, lacking its /Subtype: that one
        // has no object to be found again from, and the outer font is judged once.
        var file = new HandWrittenFile();
        var type3 = "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] /CharProcs << >> /Encoding << /Differences [32 /space] >> /LastChar 32 /Widths [1] /Resources << /Font << /T << /Type /Font /BaseFont /Helvetica >> >> >> >>";
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /T " + type3 + " /S 5 0 R >> >> >>"),
            [5] = file.Object(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Resources << /Font << /X 6 0 R >> >> >>"),
            [6] = file.Object(6, "<< /Type /Font /BaseFont /Helvetica >>"),
        };
        file.Table(7, rows, "/Size 7 /Root 1 0 R");

        var report = Validate(file.Bytes);

        report.Contains(PdfValidationRuleId.FontSubtypeInvalid).Should().BeFalse(string.Join("; ", report.Findings));
        Single(report, PdfValidationRuleIds.FontMetricsMissing).Message.Should().StartWith("The font /T written in object 3 0 lacks /FirstChar");
    }

    [Fact]
    public void A_form_that_draws_itself_is_read_once()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /XObject << /X 10 0 R >> >> >>"),
            [10] = file.Object(10, "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject << /X 10 0 R /Y 11 0 R >> >> /Length 0 >>\nstream\n\nendstream"),
            [11] = file.Object(11, "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject << /X 10 0 R >> /Font << /F 12 0 R >> >> /Length 0 >>\nstream\n\nendstream"),
            [12] = file.Object(12, "<< /Type /Font /BaseFont /Helvetica >>"),
        };
        file.Table(13, rows, "/Size 13 /Root 1 0 R");

        Single(Validate(file.Bytes), PdfValidationRuleIds.FontSubtypeInvalid).Location.Object.Should().Be(new PdfObjectId(12));
    }

    /// <summary>A one-page document whose page names font 5, written as <paramref name="font"/>, and its descriptor 6.</summary>
    private static byte[] WithFont(string font, string descriptor = Descriptor)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> >>"),
            [5] = file.Object(5, font),
            [6] = file.Object(6, descriptor),
            [7] = file.Object(7, "<< /Length 0 >>\nstream\n\nendstream"),
            [8] = file.Object(8, "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Lato /CIDSystemInfo 10 0 R /FontDescriptor 6 0 R /W [] >>"),
            [9] = file.Object(9, "<< /Length 4 >>\nstream\n\0\0\0\0\nendstream"),
        };
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>A Type 0 font of <paramref name="encoding"/>, whose CIDFont's collection is <paramref name="info"/>, its descriptor embedding a program.</summary>
    private static string Composite(string encoding, string info) =>
        "<< /Type /Font /Subtype /Type0 /BaseFont /Lato " + encoding + " /DescendantFonts [<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Lato /CIDSystemInfo << " + info + " >> /FontDescriptor 6 0 R >>] >>";

    private static IEnumerable<PdfValidationFinding> Fonts(PdfValidationReport report) =>
        report.Findings.Where(finding => finding.RuleId.Value.StartsWith("font.", StringComparison.Ordinal));

    private static PdfValidationFinding Single(PdfValidationReport report, string ruleId)
    {
        report.Findings.Where(finding => finding.RuleId.Value == ruleId).Should().ContainSingle(string.Join("; ", report.Findings));
        return report.Findings.Single(finding => finding.RuleId.Value == ruleId);
    }

    private static PdfValidationReport Validate(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        return new PdfValidator().Validate(document);
    }
}
