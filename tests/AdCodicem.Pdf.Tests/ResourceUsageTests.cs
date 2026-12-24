using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's second slice: pages copied leave behind the resources their content does not name, and never one it may reach —
/// through a form, a pattern, a font, a mask, an appearance, a color space —, nor any where the content is not known whole.
/// </summary>
public class ResourceUsageTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    /// <summary>The resources a one-page document gives, by the content that names them; what is kept, by category and name.</summary>
    [Theory]
    [InlineData("/A Tf", "Font/A")]
    [InlineData("(/A) Tj", "Font/A", "a name written in a string is kept, for nothing")]
    [InlineData("% /A\n", "Font/A")]
    [InlineData("(unbalanced /A Tf", "Font/A")]
    [InlineData("BX /A nosuchoperator EX", "Font/A")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /A ID \u0001 EI", "Font/A")]
    [InlineData("BI /W 1 /H 1 /BPC 8 /CS /G ID x/A EI Q", "Font/A")]
    [InlineData("/#41 Tf", "Font/A", "the name is the one its escapes spell")]
    [InlineData("/A", "Font/A", "content may end in a name")]
    [InlineData("/A/B Tf", "Font/A Font/B XObject/B")]
    [InlineData("/B Do", "Font/B XObject/B", "a name is kept in every category")]
    [InlineData("/AB Tf A B", "", "a name is whole, and starts at a solidus")]
    [InlineData("/ Tf", "")]
    public void A_page_keeps_the_resources_its_content_names(string content, string kept, string because = "")
    {
        using var document = Page(content, "/Font << /A 5 0 R /B 5 0 R /C 5 0 R >> /XObject << /B 6 0 R /D 6 0 R >>", Font, Form("q Q"));

        Kept(document).Should().Be(kept, because);
    }

    [Fact]
    public void A_name_longer_than_any_resource_selects_the_one_it_spells()
    {
        var name = new string('n', 200);
        using var document = Page($"/{name} Tf", $"/Font << /{name} 5 0 R /B 5 0 R >>", Font);

        Kept(document).Should().Be($"Font/{name}");
    }

    [Fact]
    public void Entries_no_name_selects_from_are_written_as_they_are_and_an_emptied_category_is_not()
    {
        using var document = Page("q Q", "/ProcSet [/PDF /Text] /Font << /A 5 0 R >> /Vendor << /X 1 >>", Font);

        using var extracted = Extract(document);

        var resources = Resources(extracted);
        resources.GetArray(PdfName.Get("ProcSet"))!.Count.Should().Be(2);
        resources.GetDictionary(PdfName.Get("Vendor"))!.GetInteger(PdfName.Get("X")).Should().Be(1);
        resources.GetRaw(PdfName.Font).Should().BeNull();
    }

    [Theory]
    [InlineData("/F Do", "XObject/F")]
    [InlineData("/P scn", "Pattern/P")]
    [InlineData("/T Tf", "Font/T")]
    [InlineData("/G gs", "ExtGState/G")]
    [InlineData("/H scn", "Pattern/H")]
    public void What_content_leads_to_without_resources_of_its_own_keeps_the_pages(string content, string leader)
    {
        using var document = Page(
            content,
            "/Font << /A 5 0 R /B 5 0 R /T 8 0 R >> /XObject << /F 6 0 R >> /Pattern << /P 7 0 R /H 11 0 R >> /ExtGState << /G 9 0 R >>",
            Font,
            Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "/A 1 Tf"),
            Stream("/PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 1 1] /XStep 1 /YStep 1", "/A 1 Tf"),
            "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /CharProcs << /a 10 0 R >> >>",
            "<< /SMask << /S /Luminosity /G 6 0 R >> >>",
            Stream("", "/A 1 Tf"),
            "<< /PatternType 2 /ExtGState 9 0 R >>");

        Kept(document).Split(' ').Should().BeEquivalentTo("Font/A", leader);
    }

    [Theory]
    [InlineData("<< /N 6 0 R >>")]
    [InlineData("<< /D << /On 6 0 R /Off 5 0 R >> >>")]
    public void An_annotations_appearance_without_resources_keeps_the_pages(string appearance)
    {
        using var document = Page(
            "q Q",
            "/Font << /A 5 0 R /B 5 0 R >>",
            " /Annots [<< /Type /Annot /Subtype /Stamp /Rect [0 0 1 1] /AP " + appearance + " >>]",
            Font,
            Form("/A 1 Tf", resources: null));

        Kept(document).Should().Be("Font/A");
    }

    [Fact]
    public void A_name_a_form_does_not_give_is_kept_wherever_it_is_met()
    {
        // The form gives A and not B: some readers take B from the page.
        using var document = Page("/F Do", "/Font << /A 5 0 R /B 5 0 R >> /XObject << /F 6 0 R >>", Font, Form("/A 1 Tf /B 1 Tf", "/Font << /A 5 0 R /C 5 0 R >>"));

        using var extracted = Extract(document);

        Names(Resources(extracted)).Should().Be("Font/B XObject/F");
        var form = (PdfStream)Resources(extracted).GetDictionary(PdfName.XObject)!.Get(PdfName.Get("F"))!;
        Names((PdfDictionary)form.Dictionary.Get(PdfName.Resources)!).Should().Be("Font/A", "a form is pruned by its own content");
    }

    [Theory]
    [InlineData("/T Tf", "Font", "T", "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /CharProcs << /a 7 0 R >> /Resources << /Font << /A 5 0 R /C 5 0 R >> >> >>")]
    [InlineData("/T scn", "Pattern", "T", "<< /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 1 1] /XStep 1 /YStep 1 /Resources << /Font << /A 5 0 R /C 5 0 R >> >> /Length 7 >>\nstream\n/A 1 Tf\nendstream")]
    public void A_font_or_a_pattern_is_pruned_by_its_own_content(string content, string category, string name, string holder)
    {
        using var document = Page(content, $"/{category} << /{name} 6 0 R >>", Font, holder, Stream("", "/A 1 Tf"));

        using var extracted = Extract(document);

        var written = Resources(extracted).GetDictionary(PdfName.Get(category))!.Get(PdfName.Get(name))!;
        var own = ((written as PdfStream)?.Dictionary ?? (PdfDictionary)written).GetDictionary(PdfName.Resources)!;
        Names(own).Should().Be("Font/A");
    }

    [Fact]
    public void A_font_written_direct_in_its_resources_keeps_its_own()
    {
        using var document = Page(
            "/T Tf",
            "/Font << /B 5 0 R /T << /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /CharProcs << /a 6 0 R >> /Resources << /Font << /A 5 0 R /C 5 0 R >> >> >> >>",
            Font,
            Stream("", "/A 1 Tf"));

        using var extracted = Extract(document);

        Names(Resources(extracted)).Should().Be("Font/T");
        Names(Resources(extracted).GetDictionary(PdfName.Font)!.GetDictionary(PdfName.Get("T"))!.GetDictionary(PdfName.Resources)!).Should().Be("Font/A Font/C");
    }

    [Fact]
    public void A_font_a_graphics_state_sets_is_followed()
    {
        using var document = Page(
            "/G gs",
            "/Font << /A 5 0 R /B 5 0 R >> /ExtGState << /G << /Font [6 0 R 1] >> >>",
            Font,
            "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /CharProcs << /a 7 0 R >> >>",
            Stream("", "/A 1 Tf"));

        Kept(document).Should().Be("ExtGState/G Font/A");
    }

    [Fact]
    public void A_forms_group_that_names_a_color_space_keeps_it()
    {
        using var document = Page(
            "/F Do",
            "/ColorSpace << /T /DeviceRGB /U /DeviceRGB >> /XObject << /F 5 0 R >>",
            Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Group << /S /Transparency /CS /T >>", "q Q"));

        Kept(document).Should().Be("ColorSpace/T XObject/F");
    }

    [Theory]
    [InlineData("5 0 R", "[/Pattern 5 0 R]")]
    [InlineData("5 0 R", "6 0 R")]
    public void A_color_space_that_leads_back_to_itself_ends(string space, string value)
    {
        using var document = Page("/S cs", $"/ColorSpace << /S {space} /U /DeviceRGB >>", value, "5 0 R");

        using var extracted = Extract(document);

        (Resources(extracted).GetDictionary(PdfName.Get("ColorSpace"))?.ContainsKey(PdfName.Get("U")) ?? false).Should().BeFalse();
    }

    [Fact]
    public void Content_a_guard_cuts_keeps_every_resource()
    {
        var builder = Builder(Catalog, Tree, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents 4 0 R /Resources << /Font << /A 5 0 R /B 5 0 R >> >> >>");
        builder.Stream(4, "/Filter /FlateDecode", Deflate(Encoding.ASCII.GetBytes("/A 1 Tf" + new string(' ', 5000) + "/B 1 Tf"))).WithObject(5, Font);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxDecodedStreamLength = 1000 } }).Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, out var report);

        Names(Resources(extracted)).Should().Be("Font/A Font/B");
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept);
    }

    [Fact]
    public void Content_whose_checksum_alone_is_wrong_is_known_whole()
    {
        var data = Deflate("/A 1 Tf"u8.ToArray());
        data[^1] ^= 0xFF;
        var builder = Builder(Catalog, Tree, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents 4 0 R /Resources << /Font << /A 5 0 R /B 5 0 R >> >> >>");
        builder.Stream(4, "/Filter /FlateDecode", data).WithObject(5, Font);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        Kept(document).Should().Be("Font/A");
    }

    [Fact]
    public void A_name_met_late_is_kept_in_a_form_scanned_before()
    {
        // Outer gives B and does not name it; Inner, which Outer draws, names B and gives nothing.
        using var document = Page(
            "/Outer Do",
            "/XObject << /Outer 6 0 R >>",
            Font,
            Form("/Inner Do", "/XObject << /Inner 7 0 R >> /Font << /B 5 0 R /C 5 0 R >>"),
            Form("/B 1 Tf", resources: null));

        using var extracted = Extract(document);

        var outer = (PdfStream)Resources(extracted).GetDictionary(PdfName.XObject)!.Get(PdfName.Get("Outer"))!;
        Names((PdfDictionary)outer.Dictionary.Get(PdfName.Resources)!).Should().Be("Font/B XObject/Inner");
    }

    [Theory]
    [InlineData("/ColorSpace << /S [/Indexed /T 1 <0000>] /T [/ICCBased 5 0 R] /U /DeviceRGB >>", "/S cs", "ColorSpace/S ColorSpace/T")]
    [InlineData("/ColorSpace << /S [/Pattern /T] /T /DeviceRGB /U /DeviceRGB >>", "/S cs", "ColorSpace/S ColorSpace/T")]
    [InlineData("/ColorSpace << /S [/Separation /Spot /T 5 0 R] /T /DeviceRGB /U /DeviceRGB /Spot /DeviceRGB >>", "/S cs", "ColorSpace/S ColorSpace/T")]
    [InlineData("/ColorSpace << /S [/ICCBased 6 0 R] /T /DeviceRGB /U /DeviceRGB >>", "/S cs", "ColorSpace/S ColorSpace/T")]
    [InlineData("/ColorSpace << /T /DeviceRGB /U /DeviceRGB >> /XObject << /I 7 0 R >>", "/I Do", "ColorSpace/T XObject/I")]
    [InlineData("/ColorSpace << /T /DeviceRGB /U /DeviceRGB >> /Shading << /I 8 0 R >>", "/I sh", "ColorSpace/T Shading/I")]
    [InlineData("/ColorSpace << /T /DeviceRGB /U /DeviceRGB >> /Pattern << /I 9 0 R >>", "/I scn", "ColorSpace/T Pattern/I")]
    [InlineData("/ColorSpace << /DefaultGray /T /DefaultRGB /T /DefaultCMYK /T /U /DeviceRGB >>", "q Q", "ColorSpace/DefaultCMYK ColorSpace/DefaultGray ColorSpace/DefaultRGB")]
    public void A_color_space_that_names_another_keeps_it(string resources, string content, string kept)
    {
        using var document = Page(
            content,
            resources,
            Font,
            Stream("/N 3 /Alternate /T", "icc"),
            Stream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /T", "abc"),
            "<< /ShadingType 2 /ColorSpace /T >>",
            "<< /PatternType 2 /Shading 8 0 R >>");

        Kept(document).Should().Be(kept);
    }

    [Fact]
    public void A_group_that_names_a_color_space_keeps_it()
    {
        using var document = Page("q Q", "/ColorSpace << /T /DeviceRGB /U /DeviceRGB >>", " /Group << /S /Transparency /CS /T >>");

        Kept(document).Should().Be("ColorSpace/T");
    }

    [Fact]
    public void Forms_that_draw_each_other_are_read_once()
    {
        using var document = Page(
            "/F Do",
            "/Font << /A 5 0 R /B 5 0 R >> /XObject << /F 6 0 R /G 7 0 R >>",
            Font,
            Form("/G Do", "/XObject << /G 7 0 R /F 6 0 R >>"),
            Form("/F Do /A 1 Tf", "/XObject << /G 7 0 R /F 6 0 R >>"));

        Kept(document).Should().Be("Font/A XObject/F");
    }

    [Theory]
    [InlineData("/A", " 1 Tf", "Font/A")]
    [InlineData("/A", "B 1 Tf", "Font/A Font/AB Font/C", "some readers join the streams, others do not")]
    [InlineData("/A", "", "Font/A")]
    public void A_name_cut_between_two_content_streams_loses_nothing(string first, string second, string kept, string because = "")
    {
        using var document = Open(
            Catalog,
            Tree,
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents [4 0 R null 6 0 R] /Resources << /Font << /A 5 0 R /AB 5 0 R /C 5 0 R >> >> >>",
            Stream("", first),
            Font,
            Stream("", second));

        Kept(document).Should().Be(kept, because);
    }

    [Theory]
    [InlineData("/Contents 4 0 R", "/Filter /DCTDecode", "/A 1 Tf")]
    [InlineData("/Contents 4 0 R", "/Filter /NoSuchFilter", "/A 1 Tf")]
    [InlineData("/Contents 4 0 R", "/Filter /FlateDecode", "/A 1 Tf")]
    [InlineData("/Contents 5 0 R", "", "")]
    [InlineData("/Contents [4 0 R 12]", "", "/A 1 Tf")]
    public void Content_not_known_whole_keeps_every_resource_and_is_reported(string contents, string filter, string data)
    {
        using var document = Open(
            Catalog,
            Tree,
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] {contents} /Resources << /Font << /A 5 0 R /B 5 0 R >> >> >>",
            Stream(filter, data),
            Font);

        using var extracted = Extract(document, out var report);

        Names(Resources(extracted)).Should().Be("Font/A Font/B");
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which.PageIndex.Should().Be((PdfPageIndex)0);
    }

    [Fact]
    public void Truncated_content_keeps_every_resource()
    {
        var whole = Deflate(Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(0, 400).Select(i => $"{i * 7919 % 1000} 0 m ")) + "/B 1 Tf"));
        var builder = Builder(Catalog, Tree, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents 4 0 R /Resources << /Font << /A 5 0 R /B 5 0 R >> >> >>");
        builder.Stream(4, "/Filter /FlateDecode", whole[..(whole.Length / 2)]).WithObject(5, Font);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, out var report);

        Names(Resources(extracted)).Should().Be("Font/A Font/B");
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/Font << /C 5 0 R >>")]
    public void A_form_not_known_whole_may_name_what_the_page_gives(string own)
    {
        using var document = Page(
            "/F Do",
            "/Font << /A 5 0 R >> /XObject << /F 6 0 R >>",
            Font,
            Stream($"/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Filter /NoSuchFilter /Resources << {own} >>", "/A 1 Tf"));

        using var extracted = Extract(document, out var report);

        Names(Resources(extracted)).Should().Be("Font/A XObject/F");
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which.ObjectId!.Value.Number.Should().Be(6);
    }

    [Theory]
    [InlineData("/DA (/A 12 Tf 0 g)", "", "")]
    [InlineData("/Parent 7 0 R", "/DA (/A 12 Tf 0 g)", "")]
    [InlineData("/Parent 7 0 R", "/Parent 7 0 R", "/DA (/A 12 Tf 0 g)")]
    public void An_appearance_keeps_the_font_its_field_is_filled_with(string widget, string field, string form)
    {
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] {form} >> >>",
            Tree,
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Annots [4 0 R] >>",
            $"<< /Type /Annot /Subtype /Widget /FT /Tx /T (f) /Rect [0 0 1 1] /AP << /N 6 0 R >> {widget} >>",
            Font,
            Form("/Tx BMC EMC", "/Font << /A 5 0 R /B 5 0 R >>"),
            $"<< /T (p) {field} >>");

        using var extracted = Extract(document);

        var annotation = (PdfDictionary)extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
        var appearance = (PdfStream)annotation.GetDictionary(PdfName.Get("AP"))!.Get(PdfName.Get("N"))!;
        Names(appearance.Dictionary.GetDictionary(PdfName.Resources)!).Should().Be("Font/A");
    }

    [Fact]
    public void A_form_not_known_whole_and_without_resources_ends_the_pruning_from_its_page_on()
    {
        const string resources = "/Resources << /Font << /A 6 0 R /B 6 0 R >> /XObject << /F 7 0 R >> >>";
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 9 9] >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 8 0 R {resources} >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 9 0 R {resources} >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 8 0 R {resources} >>",
            Font,
            Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Filter /NoSuchFilter", "?"),
            Stream("", "/A 1 Tf"),
            Stream("", "/F Do"));

        using var extracted = Extract(document, out var report);

        Names(Resources(extracted, 0)).Should().Be("Font/A");
        Names(Resources(extracted, 1)).Should().Be("Font/A Font/B XObject/F");
        Names(Resources(extracted, 2)).Should().Be("Font/A Font/B XObject/F");
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which.PageIndex.Should().Be((PdfPageIndex)1);
    }

    [Fact]
    public void Content_that_uses_thousands_of_names_its_resources_do_not_hold_is_pruned()
    {
        // The tags of marked content, as a tagged form of many kinds writes them (#1213).
        var names = string.Concat(Enumerable.Range(0, 4_000).Select(i => $"/n{i:d5} "));
        using var document = Page("/F Do", "/Font << /A 5 0 R >> /XObject << /F 6 0 R >>", Font, Form(names, resources: null));

        using var extracted = Extract(document, out var report);

        Names(Resources(extracted)).Should().Be("XObject/F");
        report.Entries.Should().BeEmpty();
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_memory_of_the_search_spent_keeps_the_resources_of_the_pages_left_and_is_a_guard_that_can_be_lifted()
    {
        // Each page leads to forms of its own: the second to more than fit.
        var bodies = Forms(10, 100, 10);
        using var limited = Open(bodies, new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = 100_000 } });
        using var lifted = Open(bodies, new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = int.MaxValue } });

        using var cut = Extract(limited, out var report);
        using var whole = Extract(lifted, out var clean);

        Enumerable.Range(0, 3).Select(page => Resources(cut, page).ContainsKey(PdfName.Font)).Should().Equal(false, true, true);
        var said = report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which;
        said.PageIndex.Should().Be((PdfPageIndex)1);
        said.Message.Should().Contain("PdfReaderLimits.MaxResourceSearchMemory");
        var reached = limited.Diagnostics.Should().ContainSingle().Which;
        reached.Code.Should().Be(PdfDiagnosticCode.LimitResourceSearch);
        reached.Message.Should().EndWith("Raise PdfReaderLimits.MaxResourceSearchMemory to read past it.");
        reached.Position.Should().BePositive();

        Enumerable.Range(0, 3).Select(page => Resources(whole, page).ContainsKey(PdfName.Font)).Should().Equal(false, false, false);
        clean.Entries.Should().BeEmpty();
        lifted.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_memory_of_the_search_spent_throws_where_the_document_asks_for_it()
    {
        using var document = Open(Forms(100), new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxResourceSearchMemory = 100_000 } });

        var extracting = () => Extract(document);

        var thrown = extracting.Should().Throw<PdfLimitExceededException>().Which;
        thrown.Code.Should().Be(PdfDiagnosticCode.LimitResourceSearch);
        thrown.LimitName.Should().Be(nameof(PdfReaderLimits.MaxResourceSearchMemory));
    }

    [Fact]
    public void The_memory_of_the_search_starts_again_with_each_part_of_a_split_and_is_reported_once_for_them_all()
    {
        using var document = Open(Forms(100, 10, 100), new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = 100_000 } });
        var splitter = new PdfSplitter(options => options.SplitByPageCount(1));

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream()));

        result.Parts.Select(part => part.Report.Count(PdfOperationCode.ResourcesKept)).Should().Equal(1, 0, 1);
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitResourceSearch);
    }

    [Fact]
    public void The_bound_spent_keeps_the_resources_of_the_pages_left_and_is_reported_as_a_guard()
    {
        using var document = Three(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 8000 } });

        using var extracted = Extract(document, out var report);

        Names(Resources(extracted, 0)).Should().Be("Font/A");
        Names(Resources(extracted, 2)).Should().Be("Font/A Font/B");
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which.Message.Should().Contain(nameof(PdfReaderLimits.MaxContentCheckLength));
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void The_bound_spent_throws_where_the_caller_asked_for_it()
    {
        using var document = Three(new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxContentCheckLength = 8000 } });

        var extract = () => document.Pages.Extract(new MemoryStream(), All(document));

        extract.Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_form_two_pages_share_is_written_once_and_pruned()
    {
        const string resources = "/Resources << /Font << /B 6 0 R >> /XObject << /F 5 0 R >> >>";
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 9 9] >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 7 0 R {resources} >>",
            $"<< /Type /Page /Parent 2 0 R /Contents 7 0 R {resources} >>",
            Form("/A 1 Tf", "/Font << /A 6 0 R /C 6 0 R >>"),
            Font,
            Stream("", "/F Do"));

        using var extracted = Extract(document);

        var forms = Enumerable.Range(0, 2).Select(i => (PdfReference)Resources(extracted, i).GetDictionary(PdfName.XObject)!.GetRaw(PdfName.Get("F"))!).ToArray();
        forms[0].Id.Should().Be(forms[1].Id);
        Names((PdfDictionary)((PdfStream)forms[0].Resolve()!).Dictionary.Get(PdfName.Resources)!).Should().Be("Font/A");
    }

    [Fact]
    public void Nothing_only_a_resource_left_out_leads_to_is_written()
    {
        using var document = Page("/A 1 Tf", "/Font << /A 5 0 R >> /XObject << /Big 6 0 R >>", Font, Form(new string('z', 10_000)));
        var output = new MemoryStream();

        _ = document.Pages.Extract(output, All(document));

        output.Length.Should().BeLessThan(2_000);
    }

    [Fact]
    public void An_extraction_keeps_every_resource_where_the_option_is_off()
    {
        using var document = Page("/A 1 Tf", "/Font << /A 5 0 R /B 5 0 R >>", Font);
        var output = new MemoryStream();

        _ = document.Pages.Extract(output, All(document), new PdfSaveOptions { PruneResources = false });

        using var extracted = new PdfReader().Open(output.ToArray());
        Names(Resources(extracted)).Should().Be("Font/A Font/B");
    }

    [Theory]
    [InlineData(true, false, "Font/A")]
    [InlineData(true, true, "Font/A Font/B")]
    [InlineData(false, false, "Font/A Font/B")]
    public void A_part_is_pruned_where_it_takes_some_of_its_documents_pages(bool prune, bool all, string kept)
    {
        using var document = Three(new PdfReaderOptions());
        var output = new MemoryStream();
        var assembler = new PdfAssembler(new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { PruneResources = prune } });
        var plan = assembler.Analyze([PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)(all ? 2 : 1))] })]);

        _ = assembler.Write(plan, output);

        using var assembled = new PdfReader().Open(output.ToArray());
        Names(Resources(assembled)).Should().Be(kept);
    }

    [Theory]
    [InlineData(true, false, "Font/A")]
    [InlineData(true, true, "Font/A Font/B")]
    [InlineData(false, false, "Font/A Font/B")]
    public void An_insertion_is_pruned_where_it_takes_some_of_its_documents_pages(bool prune, bool all, string kept)
    {
        using var document = Page("/B 1 Tf", "/Font << /A 5 0 R /B 5 0 R >>", Font);
        using var inserted = Three(new PdfReaderOptions());
        var output = new MemoryStream();

        document.Pages.Insert(
            (PdfPageIndex)0,
            inserted,
            new PdfAssemblyPartOptions { Pages = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)(all ? 2 : 1))] },
            new PdfPageInsertOptions { PruneResources = prune });
        var report = document.Save(output).Report;

        using var written = new PdfReader().Open(output.ToArray());
        Names(Resources(written)).Should().Be(kept);
        Names(Resources(written, all ? 3 : 2)).Should().Be("Font/A Font/B", "the document's own page keeps what it was given");
        report.Count(PdfOperationCode.ResourcesKept).Should().Be(0, "what is left behind is not reported");
    }

    [Fact]
    public void An_insertion_whose_pages_cannot_be_read_within_the_bound_keeps_their_resources_and_says_so()
    {
        using var document = Page("/B 1 Tf", "/Font << /A 5 0 R /B 5 0 R >>", Font);
        using var inserted = Three(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 1 } });
        var output = new MemoryStream();

        document.Pages.Insert((PdfPageIndex)1, inserted, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] });
        var report = document.Save(output).Report;

        using var written = new PdfReader().Open(output.ToArray());
        Names(Resources(written, 1)).Should().Be("Font/A Font/B");
        var said = report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which;
        said.PageIndex.Should().Be((PdfPageIndex)1);
        said.Part.Should().Be(1, "the pages inserted are the second part");
        inserted.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public async Task An_asynchronous_assembly_writes_the_same_bytes()
    {
        using var document = Three(new PdfReaderOptions());
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] })]);
        var (first, second) = (new MemoryStream(), new MemoryStream());

        _ = assembler.Write(plan, first);
        _ = await assembler.WriteAsync(plan, second, cancellationToken: TestContext.Current.CancellationToken);

        second.ToArray().Should().Equal(first.ToArray());
    }

    /// <summary>Pages that each give a dictionary of their own over one huge category: the bound stops what they would cost.</summary>
    [Fact]
    public void Pages_that_share_a_huge_category_cost_no_more_than_the_bound()
    {
        const int pages = 2_000;
        var builder = new TestPdfBuilder().WithObject(1, Catalog);
        builder.WithObject(2, $"<< /Type /Pages /Count {pages} /MediaBox [0 0 9 9] /Kids [{string.Join(' ', Enumerable.Range(10, pages).Select(i => $"{i} 0 R"))}] >>");
        builder.WithObject(3, $"<< {string.Concat(Enumerable.Range(0, 20_000).Select(i => $"/N{i} 4 0 R "))} >>").WithObject(4, Font);
        builder.WithObject(5, Stream("", "/N1 1 Tf"));

        for (var i = 0; i < pages; i++)
        {
            builder.WithObject(10 + i, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R /Resources << /Font 3 0 R >> >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 10_000_000 } }).Open(builder.BuildClassic(rootNumber: 1));
        var output = new MemoryStream();

        var report = document.Pages.Extract(output, All(document)).Report;

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept);
        output.Length.Should().BeLessThan(5_000_000, "the pages left keep the category by its reference");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Looking_for_the_line_ending_that_makes_a_checksum_agree_is_weighed(bool damaged)
    {
        // Eighty stored line feeds, each a candidate that decodes the megabyte after it again: some 64 decodings for one.
        byte[] plain = [.. Enumerable.Repeat((byte)'\n', 80), .. Enumerable.Repeat((byte)' ', 1 << 20), .. "/F1 1 Tf"u8];
        using var encoded = new MemoryStream();

        using (var zlib = new ZLibStream(encoded, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.Write(plain);
        }

        var data = encoded.ToArray();
        data[^1] ^= (byte)(damaged ? 1 : 0);
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(5, Font)
            .WithObject(2, "<< /Type /Pages /Count 2 /MediaBox [0 0 9 9] /Kids [3 0 R 4 0 R] >>")
            .Stream(6, "/Filter /FlateDecode", data);

        for (var page = 3; page < 5; page++)
        {
            builder.WithObject(page, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Resources << /Font << /F1 5 0 R /F2 5 0 R >> >> >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 20_000_000 } }).Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, out var report);

        report.Entries.Count(entry => entry.Code == PdfOperationCode.ResourcesKept).Should().Be(damaged ? 1 : 0);
        Names(Resources(extracted, page: 1)).Should().Be(damaged ? "Font/F1 Font/F2" : "Font/F1");
    }

    [Theory]
    [InlineData("entries listed", 300, 1)]
    [InlineData("values direct in an entry", 300, 1)]
    [InlineData("values of no category", 300, 1)]
    [InlineData("entries listed on the second page too", 300, 2)]
    [InlineData("entries listed", 3, 0)]
    [InlineData("values direct in an entry", 3, 0)]
    [InlineData("values of no category", 3, 0)]
    public void A_page_whose_fonts_give_more_than_is_held_at_once_ends_the_pruning(string shape, int fonts, int reports)
    {
        // Fonts that each give resources of their own: together some 70 MB as held, or a hundredth of it.
        var given = shape switch
        {
            "values direct in an entry" => $"/ExtGState << /a [{string.Concat(Enumerable.Repeat("1 ", 8_000))}] >>",
            "values of no category" => $"/ExtGState << /a 1 >> /Vendor [{string.Concat(Enumerable.Repeat("1 ", 8_000))}]",
            _ => $"/ExtGState << {string.Concat(Enumerable.Range(0, 2_000).Select(i => $"/{i:x} 1 "))}>>",
        };
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(5, Font);
        var pages = shape.EndsWith("second page too", StringComparison.Ordinal) ? 2 : 1;
        builder.WithObject(2, $"<< /Type /Pages /Count {pages} /MediaBox [0 0 9 9] /Kids [{string.Concat(Enumerable.Range(0, pages).Select(i => $"{10 + i} 0 R "))}] >>");

        for (var page = 0; page < pages; page++)
        {
            // Over two pages: what the first held, under the bound, is let go, and what the second shares with it is held again.
            var own = Enumerable.Range(0, fonts).Where(i => pages == 1 || page == 1 || i < fonts / 3).Select(i => 100 + (page * 1_000) + i).ToList();
            builder.WithObject(10 + page, $"<< /Type /Page /Parent 2 0 R /Contents {20 + page} 0 R /Resources << /ExtGState << /unused 5 0 R >> /Font << {string.Concat(own.Select(i => $"/F{i} {i} 0 R "))}>> >> >>")
                .WithObject(20 + page, Stream("", string.Concat(own.Select(i => $"/F{i} "))));

            foreach (var font in own)
            {
                builder.WithObject(font, $"<< /Subtype /Type3 /CharProcs << >> /Resources {(pages == 1 ? $"<< {given} >>" : $"<< /ExtGState {5_000 + (font % 1_000)} 0 R >>")} >>");
            }
        }

        for (var i = 0; pages == 2 && i < fonts; i++)
        {
            builder.WithObject(5_100 + i, given["/ExtGState ".Length..]);
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, out var report);

        report.Entries.Count(entry => entry.Code == PdfOperationCode.ResourcesKept).Should().Be(Math.Min(reports, 1));
        report.Entries.Where(entry => entry.Code == PdfOperationCode.ResourcesKept).Select(entry => entry.PageIndex).Should().AllBeEquivalentTo((PdfPageIndex)(pages - 1));
        Resources(extracted, page: pages - 1).ContainsKey(PdfName.Get("ExtGState")).Should().Be(reports > 0);
    }

    /// <summary>Values written direct that wait to be followed, or objects numbered far apart: kept, and so counted.</summary>
    [Theory]
    [InlineData("soft masks", 200, true)]
    [InlineData("soft masks", 2, false)]
    [InlineData("appearances", 200, true)]
    [InlineData("appearances", 2, false)]
    [InlineData("far numbers", 900, true)]
    [InlineData("far numbers", 9, false)]
    public void What_waits_to_be_followed_and_what_was_met_is_held_to_the_bounds(string shape, int many, bool stopped)
    {
        var values = string.Concat(Enumerable.Repeat("[] ", 6_000));
        var numbers = Enumerable.Range(10, many).ToList();
        var references = string.Concat(numbers.Select(number => $"{number} 0 R "));
        var (page, given) = shape == "soft masks"
            ? ($"/ExtGState << {string.Concat(numbers.Select(number => $"/G{number} {number} 0 R "))}>>", "")
            : ("", $"/Annots [{references}]");
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(5, Font)
            .WithObject(2, "<< /Type /Pages /Count 1 /MediaBox [0 0 9 9] /Kids [3 0 R] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /Font << /unused 5 0 R >> {page} >> {given} >>")
            .WithObject(4, Stream("", string.Concat(numbers.Select(number => $"/G{number} gs "))));

        foreach (var number in numbers)
        {
            builder.WithObject(number, shape switch
            {
                "soft masks" => $"<< /SMask << /G [{values}] >> >>",
                "appearances" => $"<< /Subtype /Stamp /Rect [0 0 1 1] /AP << /N << /a [{values}] >> >> >>",
                _ => $"<< /Subtype /Stamp /Rect [0 0 1 1] /AP << /N << {string.Concat(Enumerable.Range(0, 1_000).Select(i => $"/{i:x} {1_000_000 + (64 * ((number * 1_000) + i))} 0 R "))}>> >> >>",
            });
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = 64 * 1024 * 1024 } }).Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, out var report);

        report.Entries.Count(entry => entry.Code == PdfOperationCode.ResourcesKept).Should().Be(stopped ? 1 : 0);
        Resources(extracted).ContainsKey(PdfName.Font).Should().Be(stopped);
    }

    [Fact]
    public void A_form_an_annotation_left_out_gives_is_pruned_for_the_later_page_that_draws_it()
    {
        // The first page's link goes to the third, not extracted, so that the link and its appearance are not written.
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(5, Font)
            .WithObject(2, "<< /Type /Pages /Count 3 /MediaBox [0 0 9 9] /Kids [10 0 R 11 0 R 12 0 R] >>")
            .WithObject(6, Form("/A 1 Tf", "/Font << /A 5 0 R /B 5 0 R >>"))
            .WithObject(7, "<< /Subtype /Link /Rect [0 0 1 1] /Dest [12 0 R /Fit] /AP << /N 6 0 R >> >>")
            .WithObject(8, Stream("", "/F Do"))
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] /Resources << /Font << /A 5 0 R >> >> >>")
            .WithObject(11, "<< /Type /Page /Parent 2 0 R /Contents 8 0 R /Resources << /XObject << /F 6 0 R >> /Font << /A 5 0 R >> >> >>")
            .WithObject(12, "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)0, (PdfPageIndex)1]);

        using var extracted = new PdfReader().Open(output.ToArray());
        Names(Resources(extracted, 1)).Should().Be("XObject/F");
        var form = (PdfStream)((PdfDictionary)Resources(extracted, 1).Get(PdfName.XObject)!).Get(PdfName.Get("F"))!;
        Names((PdfDictionary)form.Dictionary.Get(PdfName.Resources)!).Should().Be("Font/A");
    }

    /// <summary>A link that goes to a page not copied is left out: its appearance, which the reader's cache would hold, is not read.</summary>
    [Theory]
    [InlineData("[7 0 R]", true, 0)]
    [InlineData("8 0 R", true, 0)]
    [InlineData("[7 0 R 9 0 R]", true, 0)]
    [InlineData("8 0 R", false, 1)]
    public void The_appearance_of_a_link_left_out_is_not_read(string annotations, bool leavesOut, int read)
    {
        // The appearance is damaged, so that reading it says so.
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(5, Font)
            .WithObject(2, "<< /Type /Pages /Count 3 /MediaBox [0 0 9 9] /Kids [10 0 R 11 0 R 12 0 R] >>")
            .WithObject(6, "<< /N (unread) ] >>")
            .WithObject(7, $"<< /Subtype /Link /Rect [0 0 1 1] /Dest [{(leavesOut ? 12 : 11)} 0 R /Fit] /AP 6 0 R >>")
            .WithObject(8, "[7 0 R]")
            .WithObject(9, "<< /Subtype /Stamp /Rect [0 0 1 1] /AP << /N 13 0 R >> >>")
            .WithObject(10, $"<< /Type /Page /Parent 2 0 R /Annots {annotations} /Resources << /Font << /A 5 0 R >> >> >>")
            .WithObject(11, $"<< /Type /Page /Parent 2 0 R /Annots {annotations} /Resources << /Font << /A 5 0 R >> >> >>")
            .WithObject(12, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(13, Form("/A 1 Tf", "/Font << /A 5 0 R /B 5 0 R >>"));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)0, (PdfPageIndex)1]);

        document.Diagnostics.Should().HaveCount(read, "only what is written is read");
        using var extracted = new PdfReader().Open(output.ToArray());
        Resources(extracted).ContainsKey(PdfName.Font).Should().BeFalse();

        if (annotations.Contains('9', StringComparison.Ordinal))
        {
            // The annotation that stays is followed.
            var stamp = (PdfDictionary)((PdfArray)extracted.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!)[0].Resolve();
            var form = (PdfStream)((PdfDictionary)stamp.Get(PdfName.Get("AP"))!).Get(PdfName.Get("N"))!;
            Names((PdfDictionary)form.Dictionary.Get(PdfName.Resources)!).Should().Be("Font/A");
        }
    }

    /// <summary>
    /// Work many holders, annotations or pages repeat over one shared object: weighed as it is done, so that the bound ends it, or
    /// done once. Each shape would otherwise list, queue, decode or write some hundred million things from a small file.
    /// </summary>
    [Theory]
    [InlineData("glyphs that are no stream", true)]
    [InlineData("glyphs that are null", true)]
    [InlineData("content streams of no data", true)]
    [InlineData("states shared by annotations", false)]
    [InlineData("appearances shared by annotations", false)]
    [InlineData("a category shared by fonts", false)]
    [InlineData("an entry of no category shared by pages", true)]
    [InlineData("long numbers shared by pages", true)]
    [InlineData("chains of references", true)]
    [InlineData("content cut within a name, again and again", false)]
    [InlineData("a group parsed again for each page", true)]
    [InlineData("a group that is a stream parsed again for each page", true)]
    [InlineData("filter parameters parsed again for each page", true)]
    [InlineData("a form's subtype parsed again for each page", true)]
    [InlineData("a rotation parsed again for each page", true)]
    [InlineData("fonts of no content met one by one", true)]
    [InlineData("fonts that each keep one entry", true)]
    public void Work_repeated_over_a_shared_object_is_bounded(string shape, bool stopped)
    {
        const int many = 2_000;
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(4, Font).WithObject(6, Stream("", ""));
        var (pages, page) = (1, "");
        string Repeated(int count, Func<int, string> value) => string.Concat(Enumerable.Range(0, count).Select(value));

        switch (shape)
        {
            case "glyphs that are no stream" or "glyphs that are null":
                builder.WithObject(3, $"<< {Repeated(10 * many, i => $"/g{i} {(shape.EndsWith("null", StringComparison.Ordinal) ? "5 0 R" : "0")} ")}>>").WithObject(5, "[null]");
                page = $"/Contents 9 0 R /Resources << /Font << {Repeated(many, i => $"/F{i} {10 + i} 0 R ")}>> >>";
                builder.WithObject(9, Stream("", Repeated(many, i => $"/F{i} ")));
                Fonts("/CharProcs 3 0 R");
                break;
            case "content streams of no data":
                builder.WithObject(3, $"[{Repeated(10 * many, _ => "6 0 R ")}]");
                (pages, page) = (200, "/Contents 3 0 R /Resources << /Font << /A 4 0 R >> >>");
                break;
            case "states shared by annotations":
                builder.WithObject(3, $"<< {Repeated(10 * many, i => $"/s{i} 5 0 R ")}>>").WithObject(5, Form("q Q"));
                page = $"/Annots [{Repeated(many, _ => "<< /Subtype /Stamp /Rect [0 0 1 1] /AP << /N 3 0 R >> >> ")}]";
                break;
            case "appearances shared by annotations":
                builder.WithObject(3, $"<< {Repeated(10 * many, i => $"/s{i} 5 0 R ")}>>").WithObject(5, Form("q Q"));
                page = $"/Annots [{Repeated(many, _ => "<< /Subtype /Stamp /Rect [0 0 1 1] /AP 3 0 R >> ")}]";
                break;
            case "a category shared by fonts":
                builder.WithObject(3, $"<< /Font << {Repeated(10 * many, i => $"/N{i} 4 0 R ")}>> >>").WithObject(5, "<< /a 6 0 R >>");
                page = $"/Contents 9 0 R /Resources << /Font << {Repeated(many, i => $"/F{i} {10 + i} 0 R ")}>> >>";
                builder.WithObject(9, Stream("", Repeated(many, i => $"/F{i} ")));
                Fonts("/Resources 3 0 R /CharProcs 5 0 R");
                break;
            case "chains of references":
                builder.WithObject(3, $"[{Repeated(10 * many, _ => "20 0 R ")}]");
                for (var i = 20; i < 50; i++)
                {
                    builder.WithObject(i, i == 49 ? "null" : $"{i + 1} 0 R");
                }

                (pages, page) = (200, "/Contents 3 0 R /Resources << /Font << /A 4 0 R >> >>");
                break;
            case "content cut within a name, again and again":
                builder.WithObject(3, $"[{Repeated(10 * many, _ => "9 0 R ")}]").WithObject(9, Stream("", "a/a"));
                page = $"/Contents 3 0 R /Resources << /ExtGState << {Repeated(10 * many, i => $"/N{i} 5 0 R ")}>> >>";
                builder.WithObject(5, "<< >>");
                break;
            case var again when again.EndsWith("parsed again for each page", StringComparison.Ordinal):
                // Between two pages, their hundred empty pieces put it out of a cache of sixty-four.
                var large = $"/X [{Repeated(100_000, _ => "0 ")}]";
                builder.WithObject(3, again.Contains("stream", StringComparison.Ordinal) ? Stream(large, new string(' ', 300_000)) : $"<< {large} >>")
                    .WithObject(9, Stream(again.StartsWith("filter", StringComparison.Ordinal) ? "/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null 3 0 R]" : "", again.StartsWith("filter", StringComparison.Ordinal) ? "789C030000000001>" : "/A"));
                pages = 200;
                page = $"/Contents [{Repeated(100, i => $"{200 + i} 0 R ")} 9 0 R] {(again.StartsWith("a group", StringComparison.Ordinal) ? "/Group 3 0 R" : "")} {(again.StartsWith("a rotation", StringComparison.Ordinal) ? "/Rotate 3 0 R" : "")}";

                for (var i = 0; i < 100; i++)
                {
                    builder.WithObject(200 + i, "null");
                }

                break;
            case "fonts of no content met one by one":
                builder.WithObject(9, Stream("", Repeated(many, i => $"/F{i} ")));
                page = $"/Contents 9 0 R /Resources << /Font << /DefaultGray 5000 0 R {Repeated(many, i => $"/F{i} {10 + i} 0 R ")}>> >>";
                Fonts("/CharProcs << >>");
                for (var i = 0; i < many; i++)
                {
                    builder.WithObject(5000 + i, $"<< /Subtype /Type3 /CharProcs << >> /Resources << /Font << /DefaultGray {5001 + i} 0 R >> >> >>");
                }

                break;
            case "fonts that each keep one entry":
                builder.WithObject(3, $"<< {string.Concat("/ExtGState /ColorSpace /Pattern /Shading /XObject /Font /Properties".Split(' ').Select(name => $"{name} << /a 5 0 R /b 5 0 R >> "))} >>")
                    .WithObject(5, "null").WithObject(6, Stream("", "/a"));
                builder.WithObject(9, Stream("", Repeated(8 * many, i => $"/F{i} ")));
                page = $"/Contents 9 0 R /Resources << /Font << {Repeated(8 * many, i => $"/F{i} {10_010 + i} 0 R ")}>> >>";
                for (var i = 0; i < 8 * many; i++)
                {
                    builder.WithObject(10_010 + i, "<< /Subtype /Type3 /Resources 3 0 R /CharProcs << /g 6 0 R >> >>");
                }

                break;
            default:
                var direct = shape.StartsWith("long", StringComparison.Ordinal)
                    ? $"/ExtGState << /A << /D [{Repeated(many, _ => $"1{new string('0', 300)}. ")}] >> /B << >> >>"
                    : $"/ExtGState << /A << >> /B << >> >> /Vendor [{Repeated(10 * many, _ => "0 ")}]";
                builder.WithObject(3, $"<< {direct} >>").WithObject(9, Stream("", "/A gs"));
                (pages, page) = (3_000, "/Contents 9 0 R /Resources 3 0 R");
                break;
        }

        builder.WithObject(2, $"<< /Type /Pages /Count {pages} /MediaBox [0 0 9 9] /Kids [{Repeated(pages, i => $"{10_000 + i} 0 R ")}] >>");

        for (var i = 0; i < pages; i++)
        {
            // Its own form, where each page's is followed.
            var own = shape.StartsWith("a form", StringComparison.Ordinal) ? "/Resources << /XObject << /A << /Subtype 3 0 R >> >> >>" : "";
            builder.WithObject(10_000 + i, $"<< /Type /Page /Parent 2 0 R {page} {own} >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = shape.Contains("parsed again", StringComparison.Ordinal) ? 64 : 8192, Limits = new PdfReaderLimits { MaxContentCheckLength = 60_000_000 } }).Open(builder.BuildClassic(rootNumber: 1));
        var output = new MemoryStream();
        var before = GC.GetAllocatedBytesForCurrentThread();

        var report = document.Pages.Extract(output, All(document)).Report;

        report.Entries.Count(entry => entry.Code == PdfOperationCode.ResourcesKept).Should().Be(stopped ? 1 : 0);
        document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck).Should().Be(stopped && shape != "glyphs that are no stream" ? 1 : 0);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(400_000_000);
        output.Length.Should().BeLessThan(80_000_000);

        void Fonts(string entries)
        {
            for (var i = 0; i < many; i++)
            {
                builder.WithObject(10 + i, $"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] {entries} >>");
            }
        }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void A_page_that_leads_to_more_holders_than_are_held_at_once_ends_the_pruning(int pages, bool stopped)
    {
        // As many as the bound holds and some more, on one page or over two.
        const int fonts = (1024 * 1024 / 1024) + 100;
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(5, Font)
            .WithObject(2, $"<< /Type /Pages /Count {pages} /MediaBox [0 0 9 9] /Kids [{string.Concat(Enumerable.Range(0, pages).Select(i => $"{10 + i} 0 R "))}] >>");

        for (var page = 0; page < pages; page++)
        {
            var own = Enumerable.Range(0, fonts).Where(i => i % pages == page).ToList();
            builder.WithObject(10 + page, $"<< /Type /Page /Parent 2 0 R /Contents {20 + page} 0 R /Resources << /ExtGState << /unused 5 0 R >> /Font << {string.Concat(own.Select(i => $"/F{i} {100 + i} 0 R "))}>> >> >>")
                .WithObject(20 + page, Stream("", string.Concat(own.Select(i => $"/F{i} "))));
        }

        for (var i = 0; i < fonts; i++)
        {
            builder.WithObject(100 + i, "<< /Subtype /Type3 /CharProcs << >> >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = 1024 * 1024 } }).Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, out var report);

        report.Entries.Count(entry => entry.Code == PdfOperationCode.ResourcesKept).Should().Be(stopped ? 1 : 0);
        Resources(extracted).ContainsKey(PdfName.Get("ExtGState")).Should().Be(stopped);
        document.Diagnostics.Count.Should().Be(stopped ? 1 : 0);
    }

    [Fact]
    public void What_each_object_takes_the_first_time_is_not_weighed()
    {
        const int pages = 100;
        var large = $"/X [{string.Concat(Enumerable.Repeat("0 ", 5_000))}]";
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(3, Stream("", "/A 1 Tf"))
            .WithObject(2, $"<< /Type /Pages /Count {pages} /MediaBox [0 0 9 9] /Kids [{string.Concat(Enumerable.Range(0, pages).Select(i => $"{100 + i} 0 R "))}] >>");

        for (var i = 0; i < pages; i++)
        {
            builder.WithObject(100 + i, $"<< /Type /Page /Parent 2 0 R /Contents 3 0 R /Resources << /Font << /A {1000 + i} 0 R /B {1000 + i} 0 R >> >> >>")
                .WithObject(1000 + i, $"<< /Type /Font {large} >>");
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 1_000_000 } }).Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, out var report);

        report.Entries.Should().BeEmpty();
        Names(Resources(extracted, pages - 1)).Should().Be("Font/A");
    }

    [Fact]
    public void One_dictionary_given_as_two_categories_is_followed_as_each()
    {
        using var document = Page(
            "/R gs /R Do",
            "/ExtGState 6 0 R /XObject 6 0 R /Font << /A 5 0 R /B 5 0 R >>",
            Font,
            "<< /R 7 0 R /S 7 0 R >>",
            Form("/A 1 Tf", resources: null));

        Kept(document).Should().Be("ExtGState/R Font/A XObject/R");
    }

    /// <summary>A content array names, beside a stream, an object that is none: read where the copy writes it, and nothing where the copy writes nothing.</summary>
    [Theory]
    [InlineData("the catalog", 1, 0)]
    [InlineData("a page not copied", 4, 0)]
    [InlineData("the page itself", 3, 1)]
    [InlineData("a signature left out", 7, 0)]
    [InlineData("a string", 8, 1)]
    public void What_the_copy_writes_as_nothing_is_not_read_for_the_resources_it_names(string what, int number, int reports)
    {
        using var document = Two($"/Contents [6 0 R {number} 0 R]");
        var output = new MemoryStream();

        var report = document.Pages.Extract(output, [(PdfPageIndex)0]).Report;

        report.Count(PdfOperationCode.ResourcesKept).Should().Be(reports, what);
    }

    [Fact]
    public void A_reference_of_the_callers_that_reads_no_document_names_nothing()
    {
        using var document = Two("");
        var page = document.Pages[(PdfPageIndex)0].Dictionary.Clone();
        page.Set(PdfName.Contents, new PdfReference(new PdfObjectId(8)));
        document.SetObject(new PdfObjectId(3), page);

        var report = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report;

        report.Count(PdfOperationCode.ResourcesKept).Should().Be(0, "object 8 of the document, a string, is not what it names");
    }

    [Fact]
    public void Content_whose_filters_a_limit_ends_keeps_every_resource_and_is_reported()
    {
        var encoded = Convert.ToHexString(Encoding.ASCII.GetBytes(Convert.ToHexString("/A 1 Tf"u8) + ">")) + ">";
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxFilterChainLength = 1 } }).Open(Builder(
            Catalog,
            Tree,
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents 4 0 R /Resources << /Font << /A 5 0 R /B 5 0 R >> >> >>",
            Stream("/Filter [/ASCIIHexDecode /ASCIIHexDecode]", encoded),
            Font).BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, out var report);

        report.Count(PdfOperationCode.ResourcesKept).Should().Be(1);
        Names(Resources(extracted)).Should().Be("Font/A Font/B");
    }

    [Fact]
    public void Forms_equal_once_pruned_are_written_once_though_one_was_written_before()
    {
        // Forms 12 and 13 draw the equal forms 10 and 11; the page names 10 itself, which is then written before 12 is compared.
        const string Entries = "/Type /XObject /Subtype /Form /BBox [0 0 1 1]";
        const string Stamp = "<< /Type /Annot /Subtype /Stamp /Rect [0 0 1 1] /AP << /N {0} 0 R >> >>";
        const string Page = "/Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents 5 0 R /Resources << >>";
        var builder = new TestPdfBuilder().WithObject(1, Catalog)
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>")
            .WithObject(3, $"<< {Page} /X 10 0 R /Annots [14 0 R] >>")
            .WithObject(4, $"<< {Page} /Annots [15 0 R] >>")
            .WithObject(5, Stream("", "q Q"))
            .WithObject(6, Font)
            .WithObject(10, Form("/A 1 Tf", "/Font << /A 6 0 R /B 6 0 R >>"))
            .WithObject(11, Form("/A 1 Tf", "/Font << /A 6 0 R /B 6 0 R >>"))
            .WithObject(12, Stream(Entries + " /Resources << /XObject << /F 10 0 R >> >>", "/F Do"))
            .WithObject(13, Stream(Entries + " /Resources << /XObject << /F 11 0 R >> >>", "/F Do"))
            .WithObject(14, Stamp.Replace("{0}", "12", StringComparison.Ordinal))
            .WithObject(15, Stamp.Replace("{0}", "13", StringComparison.Ordinal));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document);

        Drawn(0).Should().Be(Drawn(1));

        PdfObjectId Drawn(int page) => ((PdfReference)((PdfDictionary)extracted.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots)!.Resolved(0))
            .GetDictionary(PdfName.Get("AP"))!.GetRaw(PdfName.Get("N"))!).Id;
    }

    [Fact]
    public void An_object_its_stream_lacks_costs_nothing_each_time_it_is_loaded()
    {
        // Eight pages each name object 20, which the object stream's header does not, after 21, a hundred kilobytes long, and
        // enough objects of their own for the cache to let both go.
        const int Pages = 8;
        var builder = new TestPdfBuilder().WithObject(1, Catalog)
            .WithObject(2, $"<< /Type /Pages /Count {Pages} /Kids [{string.Join(' ', Enumerable.Range(1_000, Pages).Select(i => $"{i} 0 R"))}] >>")
            .WithObject(5, Stream("", "/A 1 Tf")).WithObject(6, Font)
            .WithObject(20, "<< /S /Transparency >>").WithObject(21, $"({new string('x', 100_000)})");

        for (var page = 0; page < Pages; page++)
        {
            var own = Enumerable.Range(100 + (page * 80), 80).ToArray();
            builder.WithObject(1_000 + page, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents 5 0 R /Group 20 0 R /Big 21 0 R /V [{string.Join(' ', own.Select(i => $"{i} 0 R"))}] /Resources << /Font << /A 6 0 R /B 6 0 R >> >> >>");

            foreach (var number in own)
            {
                builder.WithObject(number, $"({number})");
            }
        }

        var file = builder.BuildWithXRefStream(1, [20, 21], header => header.Replace("20 0", "99 0", StringComparison.Ordinal));
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = new PdfReaderLimits { MaxContentCheckLength = 2_000_000 } }).Open(file);

        using var extracted = Extract(document, out var report);

        report.Count(PdfOperationCode.ResourcesKept).Should().Be(0);
    }

    [Fact]
    public void A_page_another_part_copies_is_read_as_one_the_copy_writes()
    {
        using var document = Two("/Contents [6 0 R 4 0 R]");
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([Part(0), Part(1)]);

        var report = assembler.Write(plan, new MemoryStream());

        report.Count(PdfOperationCode.ResourcesKept).Should().Be(1);

        PdfAssemblyPart Part(int page) => PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)page)] });
    }

    [Fact]
    public void A_default_appearance_above_a_widget_is_read_though_the_copy_does_not_write_its_holder()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /DA (/A 1 Tf) >>",
            Tree,
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Annots [<< /Subtype /Widget /FT /Tx /Rect [0 0 1 1] /Parent 1 0 R /AP << /N 5 0 R >> >>] /Resources << /Font << /A 4 0 R /B 4 0 R >> >> >>",
            Font,
            Form("q Q"));

        Kept(document).Should().Be("Font/A");
    }

    /// <summary>Two pages, 3 and 4, the first with a signature of a widget, 5, whose value is 7.</summary>
    private static PdfDocument Two(string entries) => Open(
        Catalog,
        "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 9 9] >>",
        $"<< /Type /Page /Parent 2 0 R {entries} /Annots [5 0 R] /Resources << /Font << /A 9 0 R /B 9 0 R >> >> >>",
        "<< /Type /Page /Parent 2 0 R >>",
        "<< /Subtype /Widget /FT /Sig /T (S) /Rect [0 0 1 1] /V 7 0 R >>",
        Stream("", "/A 1 Tf"),
        "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <00> >>",
        "(text)",
        Font);

    private const string Tree = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
    private const string Font = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>";

    private static string Stream(string entries, string data) => $"<< {entries} /Length {data.Length} >>\nstream\n{data}\nendstream";

    private static string Form(string data, string? resources = "") =>
        Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1]" + (resources is null ? null : $" /Resources << {resources} >>"), data);

    /// <summary>A one-page document: its content is object 4, and <paramref name="objects"/> follow from 5.</summary>
    private static PdfDocument Page(string content, string resources, params string[] objects)
    {
        // Entries of the page itself come first, told apart by the space they start with.
        var entries = objects is [[' ', ..], ..] ? objects[0] : null;
        return Open([
            Catalog,
            Tree,
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 9] /Contents 4 0 R /Resources << {resources} >>{entries} >>",
            Stream("", content),
            .. entries is null ? objects : objects[1..],
        ]);
    }

    /// <summary>Three pages that name A of the A and B they inherit.</summary>
    private static PdfDocument Three(PdfReaderOptions options) =>
        new PdfReader(options).Open(Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 9 9] /Resources << /Font << /A 6 0 R /B 6 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Contents 7 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Contents 7 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Contents 7 0 R >>",
            Font,
            Stream("", "/A 1 Tf" + new string(' ', 500))).BuildClassic(rootNumber: 1));

    private static TestPdfBuilder Builder(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return builder;
    }

    [Theory]
    [InlineData(100_000, false, true)]
    [InlineData(100_000, true, false)]
    [InlineData(40_000, true, true)]
    public void A_part_measured_is_written_within_twice_the_memory_of_the_search(int limit, bool measured, bool kept)
    {
        // The search holds more than 100,000 bytes for the page, and less than twice that.
        using var document = Open(Forms(100), new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = limit } });
        var options = new PdfSaveOptions();

        var report = PageAssemblyWriter.Write(
            [new(document, [0])],
            new MemoryStream(),
            options,
            new OperationMonitor(null, TestContext.Current.CancellationToken),
            AssemblySettings.For(options) with { Reads = new DocumentReads { PruneUntil = measured ? PruneExtent.Whole : null } }).Report;

        report.Contains(PdfOperationCode.ResourcesKept).Should().Be(kept);
    }

    [Fact]
    public void A_split_by_size_reports_the_memory_of_the_search_once_as_it_is_analyzed_however_often_it_measures()
    {
        using var document = Open(Forms(100, 100, 100), new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = 40_000 } });
        var splitter = new PdfSplitter(options => options.SplitBySize(1));

        var plan = splitter.Analyze(document);

        plan.Parts.Should().HaveCount(3);
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitResourceSearch);
    }

    [Fact]
    public void Whichever_bound_ends_the_search_first_ends_it_once()
    {
        var file = Forms(3);

        for (var length = 1; length < 12_000; length += 61)
        {
            foreach (var memory in (ReadOnlySpan<int>)[1, 2_000, 4_000, 8_000])
            {
                using var document = Open(file, new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = length, MaxResourceSearchMemory = memory } });

                using var extracted = Extract(document, out var report);

                report.Entries.Count(entry => entry.Code == PdfOperationCode.ResourcesKept).Should().BeLessThanOrEqualTo(1);
                document.Diagnostics.Count(diagnostic => diagnostic.Code.Value.StartsWith("limit.", StringComparison.Ordinal))
                    .Should().Be(report.Contains(PdfOperationCode.ResourcesKept) ? 1 : 0, "{0} bytes read and {1} held are allowed", length, memory);
            }
        }
    }

    [Theory]
    [InlineData(int.MaxValue - 1, true)]
    [InlineData(int.MaxValue, false)]
    public void Without_a_bound_the_search_goes_past_the_most_a_bound_can_be(int limit, bool stopped)
    {
        // Twenty names of 60,000 characters that the last form's resources do not hold, looked up in those of 1,900 forms.
        const int forms = 1_900;
        var names = string.Concat(Enumerable.Range(0, 20).Select(name => $"/{(char)('a' + name)}{new string('n', 60_000)} "));
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(5, Font)
            .WithObject(2, "<< /Type /Pages /Count 1 /MediaBox [0 0 9 9] /Kids [3 0 R] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << /XObject << {string.Concat(Enumerable.Range(0, forms).Select(form => $"/F{form} {10 + form} 0 R "))}>> >> >>")
            .WithObject(4, Stream("", string.Concat(Enumerable.Range(0, forms).Select(form => $"/F{form} Do "))))
            .WithObject(6, $"<< {string.Concat(Enumerable.Range(0, 40).Select(font => $"/B{font} 5 0 R "))}>>");

        for (var form = 0; form < forms; form++)
        {
            builder.WithObject(10 + form, Form(form == forms - 1 ? names : "n", "/Font 6 0 R"));
        }

        using var document = Open(builder.BuildClassic(rootNumber: 1), new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = limit } });

        var report = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report;

        report.Contains(PdfOperationCode.ResourcesKept).Should().Be(stopped);
    }

    [Fact]
    public void Pages_inserted_past_the_memory_of_the_search_keep_their_resources_and_the_guard_is_reported_on_their_document()
    {
        using var document = Page("/B 1 Tf", "/Font << /A 5 0 R /B 5 0 R >>", Font);
        using var inserted = Open(Forms(10, 100, 1), new PdfReaderOptions { Limits = new PdfReaderLimits { MaxResourceSearchMemory = 100_000 } });
        var output = new MemoryStream();

        document.Pages.Insert((PdfPageIndex)0, inserted, new PdfAssemblyPartOptions { Pages = [new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)1)] });
        var report = document.Save(output).Report;

        using var written = new PdfReader().Open(output.ToArray());
        Enumerable.Range(0, 2).Select(page => Resources(written, page).ContainsKey(PdfName.Font)).Should().Equal(false, true);
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ResourcesKept).Which.PageIndex.Should().Be((PdfPageIndex)1);
        inserted.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitResourceSearch);
        document.Diagnostics.Should().BeEmpty();
    }

    /// <summary>A page for each of <paramref name="forms"/>, which draws as many forms of its own and gives a font it does not use.</summary>
    private static byte[] Forms(params int[] forms)
    {
        var builder = new TestPdfBuilder().WithObject(1, Catalog).WithObject(3, Font)
            .WithObject(2, $"<< /Type /Pages /Count {forms.Length} /MediaBox [0 0 9 9] /Kids [{string.Concat(Enumerable.Range(0, forms.Length).Select(page => $"{10 + page} 0 R "))}] >>");
        var next = 100;

        for (var page = 0; page < forms.Length; page++)
        {
            var own = Enumerable.Range(next, forms[page]).ToList();
            next += forms[page];
            builder.WithObject(10 + page, $"<< /Type /Page /Parent 2 0 R /Contents {50 + page} 0 R /Resources << /Font << /A 3 0 R >> /XObject << {string.Concat(own.Select(number => $"/F{number} {number} 0 R "))}>> >> >>")
                .WithObject(50 + page, Stream("", string.Concat(own.Select(number => $"/F{number} Do "))));
            own.ForEach(number => builder.WithObject(number, Form("n")));
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    private static PdfDocument Open(byte[] file, PdfReaderOptions options) => new PdfReader(options).Open(file);

    private static PdfDocument Open(params string[] bodies) => new PdfReader().Open(Builder(bodies).BuildClassic(rootNumber: 1));

    private static PdfPageIndex[] All(PdfDocument document) => [.. Enumerable.Range(0, document.Pages.Count).Select(index => (PdfPageIndex)index)];

    private static PdfDocument Extract(PdfDocument document) => Extract(document, out _);

    private static PdfDocument Extract(PdfDocument document, out PdfOperationReport report)
    {
        var output = new MemoryStream();
        report = document.Pages.Extract(output, All(document)).Report;
        return new PdfReader().Open(output.ToArray());
    }

    private static string Kept(PdfDocument document)
    {
        using var extracted = Extract(document, out var report);
        report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ResourcesKept);
        return Names(Resources(extracted));
    }

    private static PdfDictionary Resources(PdfDocument document, int page = 0) => document.Pages[(PdfPageIndex)page].Resources!;

    private static string Names(PdfDictionary resources) => string.Join(' ', resources
        .Where(entry => entry.Value.Resolve() is PdfDictionary)
        .SelectMany(entry => ((PdfDictionary)entry.Value.Resolve()!).Select(resource => $"{entry.Key.Value}/{resource.Key.Value}"))
        .Order(StringComparer.Ordinal));

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }
}
