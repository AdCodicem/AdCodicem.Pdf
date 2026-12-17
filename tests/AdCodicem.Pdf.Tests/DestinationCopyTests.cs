using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fourth slice: in pages copied — extracted from one document, or merged from several — every link, named destination,
/// outline item and the open action lands on the page its source named, renamed where names collide, and what goes nowhere is
/// left out and reported.
/// </summary>
public class DestinationCopyTests
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Dest = PdfName.Get("Dest");
    private static readonly PdfName Next = PdfName.Get("Next");
    private static readonly PdfName Sd = PdfName.Get("SD");
    private static readonly PdfName Se = PdfName.Get("SE");
    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");

    // ---- Explicit destinations and links ----

    [Fact]
    public void A_link_to_a_page_copied_lands_on_its_copy_and_one_to_a_page_left_out_is_removed()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R 7 0 R 8 0 R 9 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [5 0 R /Fit] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [4 0 R /Fit] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A 10 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /URI /URI (https://example.org) >> >>",
            "<< /S /GoTo /D [4 0 R /XYZ 0 0 null] >>");

        var (extracted, report) = Extract(document, 2, 0);

        using (extracted)
        {
            var links = Links(extracted, 1);
            links.Should().HaveCount(2, "the links to page 1, not copied, mean nothing");
            PageOf(extracted, links[0].GetRaw(Dest)!).Should().Be(0);
            links[1].GetDictionary(A)!.GetName(PdfName.Get("S"))!.Value.Should().Be("URI", "a link that is no go-to stays");
            report.Count(PdfOperationCode.LinkRemoved).Should().Be(2);
            report.Entries.Where(entry => entry.Code == PdfOperationCode.LinkRemoved).Should().OnlyContain(entry => entry.PageIndex == (PdfPageIndex)1);
            report.Entries.First(entry => entry.Code == PdfOperationCode.LinkRemoved).Message.Should().Contain("page 1 of its document, which was not copied");
            report.Count(PdfOperationCode.PageReferenceDropped).Should().Be(0, "nothing copied names the page left out");
        }
    }

    [Fact]
    public void A_link_whose_every_annotation_goes_leaves_its_page_without_annotations()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [4 0 R /Fit] >>] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            extracted.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
            report.Count(PdfOperationCode.LinkRemoved).Should().Be(1);
            report.Entries.Single(entry => entry.Code == PdfOperationCode.LinkRemoved).ObjectId.Should().BeNull("the link was written in its page");
        }
    }

    [Fact]
    public void A_destination_that_names_its_page_by_index_is_written_as_the_page_copied()
    {
        var bytes = Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [1 /Fit] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [7 /Fit] >>");
        using var first = new PdfReader().Open(bytes);
        using var second = new PdfReader().Open(bytes);

        var (merged, report) = Merge(new(first, [0, 1]), new(second, [0, 1]));

        using (merged)
        {
            // Read as an index in the volume, [1 /Fit] of the second part would land on the first part's page.
            PageOf(merged, Links(merged, 2)[0].GetRaw(Dest)!).Should().Be(3);
            Links(merged, 2).Should().HaveCount(1, "an index past the last page goes nowhere");
            report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.LinkRemoved && entry.Message.Contains("a page its document does not have"));
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void An_index_before_the_first_page_or_past_the_last_goes_nowhere(int index)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [{index} /Fit] >>");

        var (extracted, report) = Extract(document, 0, 1);

        using (extracted)
        {
            Links(extracted, 0).Should().BeEmpty("the index names no page of the document");
            report.Count(PdfOperationCode.LinkRemoved).Should().Be(1);
        }
    }

    [Fact]
    public void An_index_to_a_page_left_out_goes_and_what_is_no_destination_stays_as_it_is()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R 7 0 R 8 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots 9 >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [2 /Fit] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest 42 >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [/Somewhere /Fit] >>");

        var (extracted, report) = Extract(document, 0, 1);

        using (extracted)
        {
            var links = Links(extracted, 0);
            links.Should().HaveCount(2, "the index names page 2, not copied");
            links[0].GetRaw(Dest).Should().BeOfType<PdfInteger>("what is no destination is not judged");
            links[1].GetArray(Dest)![0].Should().Be(PdfName.Get("Somewhere"));
            extracted.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Annots).Should().BeOfType<PdfInteger>("an /Annots that is no array lists no link");
            report.Entries.Single(entry => entry.Code == PdfOperationCode.LinkRemoved).Message.Should().Contain("page 2 of its document, which was not copied");
        }
    }

    [Fact]
    public void A_bookmark_or_a_link_to_a_page_the_tree_does_not_list_goes_rather_than_land_on_the_first_page()
    {
        using var first = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        const string File = "vendor/pikepdf/handwritten-cyclic-toc.pdf";
        using var orphaned = new PdfReader().Open(Corpus.PathOf(File));

        var (merged, report) = Merge(new(first, [0]), new(orphaned, [0]));

        using (merged)
        {
            Outline(merged).Should().Equal("R count=-1 page=-", "  S count=- page=1");
            Links(merged, 1).Should().BeEmpty("the link went to page 9 0, which the tree does not list");
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(1);
            report.Entries.Single(entry => entry.Code == PdfOperationCode.LinkRemoved).Message.Should().Contain("a page its document does not have");
        }
    }

    [Fact]
    public void A_name_its_kind_lacks_is_found_among_the_other_kind_s_keys_as_viewers_find_it()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /byname [4 0 R /Fit] >> /Names << /Dests << /Names [(bystring) [4 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (byname) >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest /bystring >>");

        var (extracted, report) = Extract(document, 0, 1);

        using (extracted)
        {
            var links = Links(extracted, 0);
            links.Should().HaveCount(2);
            links.Select(link => PageOf(extracted, link.GetRaw(Dest)!)).Should().Equal(1, 1);
            links[1].GetRaw(Dest).Should().BeOfType<PdfString>("a name is written as the name tree's string");
            report.Count(PdfOperationCode.LinkRemoved).Should().Be(0);
        }
    }

    [Theory]
    [InlineData("6 0 R", true)]
    [InlineData("7 0 R", false)]
    public void Structure_destinations_and_an_item_s_element_land_on_the_element_written_or_are_left_out(string element, bool written)
    {
        using var document = Structured($"[{element} /Fit]", element);

        var (extracted, _) = Extract(document, 0);

        using (extracted)
        {
            var action = Links(extracted, 0).Single().GetDictionary(A)!;
            var named = (PdfDictionary)Names(extracted)["n"].Resolve();
            var item = extracted.Catalog!.GetDictionary(PdfName.Outlines)!.GetDictionary(PdfName.First)!;
            PageOf(extracted, action.GetRaw(D)!).Should().Be(0, "the explicit destination stays whatever becomes of the structure");
            PageOf(extracted, named.GetRaw(D)!).Should().Be(0);

            if (written)
            {
                var landed = Element(extracted);
                ((PdfReference)action.GetArray(Sd)![0]).Id.Should().Be(landed, "a go-to's /SD opens the element the structure merge wrote");
                ((PdfReference)named.GetArray(Sd)![0]).Id.Should().Be(landed);
                ((PdfReference)item.GetRaw(Se)!).Id.Should().Be(landed);
            }
            else
            {
                action.ContainsKey(Sd).Should().BeFalse("an element whose content lies on pages left out is pruned, and nothing names it");
                named.ContainsKey(Sd).Should().BeFalse();
                item.ContainsKey(Se).Should().BeFalse();
            }
        }
    }

    [Theory]
    [InlineData("[]", "<< /Type /StructElem /S /P >>")]
    [InlineData("[6 /Fit]", "/P")]
    [InlineData("/P", "6")]
    public void A_structure_destination_or_an_element_that_names_no_element_by_reference_is_left_out(string structure, string element)
    {
        using var document = Structured(structure, element);

        var (extracted, _) = Extract(document, 0);

        using (extracted)
        {
            Links(extracted, 0).Single().GetDictionary(A)!.ContainsKey(Sd).Should().BeFalse();
            ((PdfDictionary)Names(extracted)["n"].Resolve()).ContainsKey(Sd).Should().BeFalse();
            extracted.Catalog!.GetDictionary(PdfName.Outlines)!.GetDictionary(PdfName.First)!.ContainsKey(Se).Should().BeFalse();
        }
    }

    [Fact]
    public void Structure_destinations_and_an_item_s_element_are_left_out_with_the_structure()
    {
        using var document = Structured("[6 0 R /Fit]", "6 0 R");
        var output = new MemoryStream();

        _ = PageAssemblyWriter.Write([new(document, [0])], output, null, default, new AssemblySettings { Structure = PdfStructurePolicy.Drop });
        using var merged = new PdfReader().Open(output.ToArray());

        Links(merged, 0).Single().GetDictionary(A)!.ContainsKey(Sd).Should().BeFalse("carried, the element would draw its tree in through /P");
        ((PdfDictionary)Names(merged)["n"].Resolve()).ContainsKey(Sd).Should().BeFalse();
        merged.Catalog!.GetDictionary(PdfName.Outlines)!.GetDictionary(PdfName.First)!.ContainsKey(Se).Should().BeFalse();
        merged.Catalog!.ContainsKey(PdfName.StructTreeRoot).Should().BeFalse();
    }

    [Fact]
    public void A_catalog_s_destinations_from_pdf_1_1_raise_the_version_to_the_name_tree_s()
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Dests << /here [3 0 R /Fit] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1, version: "1.1"));

        var (extracted, _) = Extract(document, 0);

        using (extracted)
        {
            extracted.Version.Should().Be(PdfVersion.Pdf12, "PDF 1.2 brought the name tree its destinations are written in");
            Names(extracted).Keys.Should().Equal("here");
        }
    }

    // ---- Named destinations ----

    [Fact]
    public void Colliding_named_destinations_are_renamed_and_each_part_s_links_follow_its_own()
    {
        // The Chromium report's case: one /Dests in each part, the same names.
        var bytes = Build(
            "<< /Type /Catalog /Pages 2 0 R /Dests 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest /second >>",
            "<< /second [4 0 R /Fit] >>");
        using var first = new PdfReader().Open(bytes);
        using var second = new PdfReader().Open(bytes);
        using var third = new PdfReader().Open(bytes);

        var (merged, report) = Merge(new(first, [0, 1]), new(second, [0, 1]), new(third, [0, 1]));

        using (merged)
        {
            merged.Catalog!.ContainsKey(PdfName.Dests).Should().BeFalse("every name lands in the name tree");
            var names = Names(merged);
            names.Keys.Should().Equal("second", "second~2", "second~3");

            for (var part = 0; part < 3; part++)
            {
                var link = Links(merged, 2 * part)[0];
                var key = link.GetRaw(Dest).Should().BeOfType<PdfString>("a name object becomes the tree's string").Subject.ToText();
                PageOf(merged, names[key]).Should().Be((2 * part) + 1, "each copy's link lands in its own copy");
            }

            report.Count(PdfOperationCode.DestinationRenamed).Should().Be(2);
            report.Entries.Where(entry => entry.Code == PdfOperationCode.DestinationRenamed).Select(entry => entry.Part).Should().Equal(1, 2);
            report.Entries.First(entry => entry.Code == PdfOperationCode.DestinationRenamed).Message.Should()
                .Contain("named destination /second collides").And.Contain("renamed (second~2)", "a name is quoted as a name, a string between parentheses");
        }
    }

    [Fact]
    public void A_collision_chain_passes_over_a_suffix_a_part_holds_as_its_own_key()
    {
        using var first = Named("a", "b");
        using var second = Named("a", "a~2");

        var (merged, report) = Merge(new(first, [0, 1]), new(second, [0, 1]));

        using (merged)
        {
            var names = Names(merged);
            names.Keys.Should().Equal("a", "a~2", "a~3", "b");
            PageOf(merged, names["a"]).Should().Be(0);
            PageOf(merged, names["b"]).Should().Be(1);
            PageOf(merged, names["a~3"]).Should().Be(2, "the second part's a, renamed past its own a~2");
            PageOf(merged, names["a~2"]).Should().Be(3);
            report.Count(PdfOperationCode.DestinationRenamed).Should().Be(1);
        }
    }

    [Fact]
    public void Colliding_strings_of_two_parts_name_trees_are_renamed_and_the_later_part_s_go_to_follows()
    {
        var bytes = Build(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [(x) [3 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /GoTo /D (x) >> >>");
        using var first = new PdfReader().Open(bytes);
        using var second = new PdfReader().Open(bytes);

        var (merged, report) = Merge(new(first, [0]), new(second, [0]));

        using (merged)
        {
            var names = Names(merged);
            names.Keys.Should().Equal("x", "x~2");
            var key = ((PdfString)Links(merged, 1)[0].GetDictionary(A)!.GetRaw(D)!).ToText();
            key.Should().Be("x~2");
            PageOf(merged, names[key]).Should().Be(1);
            report.Entries.Single(entry => entry.Code == PdfOperationCode.DestinationRenamed).Message.Should().Contain("(x) collides");
        }
    }

    [Fact]
    public void Named_destinations_that_read_alike_in_two_encodings_are_one_key_and_each_part_s_links_follow_its_own()
    {
        // One producer writes the tree's keys in UTF-16BE, another in PDFDocEncoding: viewers read both as "chapter" (#933).
        using var first = Chapter("<FEFF0063006800610070007400650072>");
        using var second = Chapter("(chapter)");

        var (merged, report) = Merge(new(first, [0, 1]), new(second, [0, 1]));

        using (merged)
        {
            var keys = NameTreeReader.Read(merged, merged.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(PdfName.Dests), out _).Select(pair => pair.Key).ToList();
            keys.Select(key => key.ToText()).Should().Equal("chapter", "chapter~2");
            keys[0].Bytes.ToArray().Should().Equal(Utf16("chapter"), "the base keeps its key as it wrote it");
            keys[1].Bytes.ToArray().Should().Equal("chapter~2"u8.ToArray(), "the later key is renamed in its own encoding");

            ((PdfString)Links(merged, 0)[0].GetRaw(Dest)!).Bytes.ToArray().Should().Equal(Utf16("chapter"));
            ((PdfString)Links(merged, 2)[0].GetRaw(Dest)!).Bytes.ToArray().Should().Equal("chapter~2"u8.ToArray());
            PageOf(merged, Links(merged, 0)[0].GetRaw(Dest)!).Should().Be(1);
            PageOf(merged, Links(merged, 2)[0].GetRaw(Dest)!).Should().Be(3, "the second part's link opens its own chapter");
        }

        report.Entries.Single(entry => entry.Code == PdfOperationCode.DestinationRenamed).Part.Should().Be(1);
    }

    [Theory]
    [InlineData("/Dest (chapter)")]
    [InlineData("/Dest /chapter")]
    [InlineData("/A << /S /GoTo /D <FFFE6300680061007000740065007200> >>")]
    public void A_link_naming_a_destination_in_another_encoding_finds_it_by_its_text_and_names_it_as_the_tree_does(string target)
    {
        // The tree holds the key in UTF-16BE; the link names it in PDFDocEncoding, as a name, or in UTF-16LE.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [<FEFF0063006800610070007400650072> [4 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] {target} >>");

        var (extracted, report) = Extract(document, 0, 1);

        using (extracted)
        {
            var link = Links(extracted, 0).Should().ContainSingle().Subject;
            var named = link.GetRaw(Dest) ?? link.GetDictionary(A)!.GetRaw(D)!;
            named.Should().BeOfType<PdfString>().Which.Bytes.ToArray().Should().Equal(Utf16("chapter"), "the link names the key the tree holds");
            PageOf(extracted, named).Should().Be(1);
        }

        report.Count(PdfOperationCode.LinkRemoved).Should().Be(0);
        report.Count(PdfOperationCode.ActionDestinationRemoved).Should().Be(0);
    }

    [Theory]
    [InlineData("/Names << /Dests << /Names [(chapter) [4 0 R /Fit]] >> >>", "<FEFF0063006800610070007400650072>", true)]
    [InlineData("/Dests << /chapter [4 0 R /Fit] >>", "<FEFF0063006800610070007400650072>", true)]
    [InlineData("/Names << /Dests << /Names [(chapter) [4 0 R /Fit]] >> >>", "<FEFF006300680061007000740065>", false)]
    [InlineData("/Names << /Dests << /Names [(chapter) [4 0 R /Fit]] >> >>", "(chapters)", false)]
    public void A_link_in_another_encoding_finds_a_key_that_reads_as_its_bytes_by_its_text(string dests, string target, bool lands)
    {
        // Every key reads as its bytes: the link's text is looked up as a key, a string's or a name's.
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R {dests} >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest {target} >>");

        var (extracted, report) = Extract(document, 0, 1);

        using (extracted)
        {
            if (lands)
            {
                PageOf(extracted, Links(extracted, 0).Should().ContainSingle().Subject.GetRaw(Dest)!).Should().Be(1);
            }
            else
            {
                Links(extracted, 0).Should().BeEmpty("a name no key reads as goes nowhere");
            }
        }

        report.Count(PdfOperationCode.LinkRemoved).Should().Be(lands ? 0 : 1);
    }

    [Fact]
    public void A_link_naming_a_text_no_key_reads_as_goes()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [<FEFF0063006800610070007400650072> [4 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (chapitre) >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (chapter) >>");

        var (extracted, report) = Extract(document, 0, 1);

        using (extracted)
        {
            Links(extracted, 0).Should().ContainSingle().Which.GetRaw(Dest).Should().BeOfType<PdfString>().Which.ToText().Should().Be("chapter");
        }

        report.Entries.Single(entry => entry.Code == PdfOperationCode.LinkRemoved).Message.Should().Contain("(chapitre), which its document does not hold");
    }

    [Fact]
    public void Keys_of_one_part_that_read_alike_are_two_destinations_and_a_link_in_a_third_encoding_lands_on_the_first()
    {
        // (a) and <FEFF0061> are one key to a viewer: the second is renamed; a link in UTF-16LE finds the one its bytes order first.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [(a) [3 0 R /Fit] <FEFF0061> [4 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 6 0 R 7 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (a) >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest <FEFF0061> >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest <FFFE6100> >>");

        var (extracted, report) = Extract(document, 0, 1);

        using (extracted)
        {
            Names(extracted).Keys.Should().Equal("a", "a~2");
            Links(extracted, 0).Select(link => PageOf(extracted, link.GetRaw(Dest)!)).Should().Equal(0, 1, 0);
            ((PdfString)Links(extracted, 0)[1].GetRaw(Dest)!).Bytes.ToArray().Should().Equal(Utf16("a~2"), "renamed in UTF-16BE, its encoding");
        }

        report.Count(PdfOperationCode.DestinationRenamed).Should().Be(1);
    }

    [Fact]
    public void A_name_and_a_string_alike_in_one_part_are_two_destinations()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /a [4 0 R /Fit] >> /Names << /Dests << /Names [(a) [3 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest /a >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /GoTo /D (a) >> >>");

        var (extracted, report) = Extract(document, 0, 1);

        using (extracted)
        {
            var names = Names(extracted);
            names.Keys.Should().Equal("a", "a~2");
            var links = Links(extracted, 0);
            PageOf(extracted, names[((PdfString)links[0].GetRaw(Dest)!).ToText()]).Should().Be(1, "/a was the name's");
            PageOf(extracted, names[((PdfString)links[1].GetDictionary(A)!.GetRaw(D)!).ToText()]).Should().Be(0, "(a) was the string's");
            report.Count(PdfOperationCode.DestinationRenamed).Should().Be(1);
        }
    }

    [Fact]
    public void A_named_destination_whose_page_is_left_out_goes_and_so_do_the_links_naming_it()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 7 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (gone) >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (stays) >>",
            "<< /Kids [8 0 R] >>",
            "<< /Limits [(gone) (stays)] /Names [(gone) << /D [4 0 R /Fit] >> (stays) 9 0 R] >>",
            "<< /D [3 0 R /XYZ 0 10 null] >>");

        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            Names(extracted).Keys.Should().Equal("stays");
            var value = Names(extracted)["stays"];
            value.Should().BeOfType<PdfDictionary>("a value written as a dictionary keeps its form");
            PageOf(extracted, value).Should().Be(0);
            Links(extracted, 0).Should().ContainSingle().Which.GetRaw(Dest).Should().BeOfType<PdfString>();
            report.Count(PdfOperationCode.NamedDestinationRemoved).Should().Be(1);
            report.Entries.Single(entry => entry.Code == PdfOperationCode.LinkRemoved).Message.Should().Contain("(gone), whose page 1 was not copied");
        }
    }

    [Fact]
    public void A_link_to_a_name_its_part_lacks_goes_rather_than_land_on_another_part_s()
    {
        using var first = Named("x");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] /AA << /O << /S /GoTo /D (x) >> >> >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (x) >>");

        var (merged, report) = Merge(new(first, [0]), new(second, [0]));

        using (merged)
        {
            merged.Pages[(PdfPageIndex)1].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
            report.Entries.Single(entry => entry.Code == PdfOperationCode.LinkRemoved).Message.Should().Contain("(x), which its document does not hold");
            var open = merged.Pages[(PdfPageIndex)1].Dictionary.GetDictionary(PdfName.Get("AA"))!.GetDictionary(PdfName.Get("O"))!;
            (open.GetRaw(D) is null or PdfNull).Should().BeTrue("a go-to naming nowhere is written with a null /D");
            report.Count(PdfOperationCode.ActionDestinationRemoved).Should().Be(1);
            report.Entries.Single(entry => entry.Code == PdfOperationCode.ActionDestinationRemoved).Part.Should().Be(1);
        }
    }

    [Fact]
    public void A_go_to_action_anywhere_names_the_renamed_destination()
    {
        using var first = Named("x");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /x [3 0 R /Fit] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /A << /S /URI /URI (u) /Next [<< /S /GoTo /D /x >>] >> >>");

        var (merged, _) = Merge(new(first, [0]), new(second, [0]));

        using (merged)
        {
            var widget = (PdfDictionary)merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
            var goTo = (PdfDictionary)widget.GetDictionary(A)!.GetArray(Next)!.Resolved(0);
            goTo.GetRaw(D).Should().BeOfType<PdfString>().Which.ToText().Should().Be("x~2");
            PageOf(merged, Names(merged)["x~2"]).Should().Be(1);
        }
    }

    [Fact]
    public void A_named_destination_that_is_no_destination_is_left_out_and_reported()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /odd 42 /empty [] /text << /D 4 0 R >> /none << /D 5 0 R >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "(text)",
            "[]");

        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            extracted.Catalog!.ContainsKey(PdfName.Names).Should().BeFalse();
            report.Count(PdfOperationCode.NamedDestinationRemoved).Should().Be(4);
            report.Entries.First(entry => entry.Code == PdfOperationCode.NamedDestinationRemoved).Message.Should().Contain("is no destination");
        }
    }

    [Fact]
    public void A_named_destination_written_in_the_tree_holds_its_page_its_type_and_four_numbers_at_most()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /full [3 0 R /FitR 1 2 3 4] /long [3 0 R /FitR 1 2 3 4 5] /nested [3 0 R /FitR [1] 2 3 4] /keyed [3 0 R /FitR << /a 1 >> 2 3 4] /streamed [3 0 R /FitH << /Length 3 >>\nstream\nabc\nendstream] /held << /D [3 0 R /FitR 1 2 3 4 5] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            var names = Names(extracted);
            report.Entries.Should().BeEmpty();
            Written(names["full"]).Should().Be("page /FitR 1 2 3 4");
            Written(names["long"]).Should().Be("page /FitR 1 2 3 4", "what follows a destination's four numbers is cut");
            Written(names["nested"]).Should().Be("page /FitR null 2 3 4", "a container nests the destination deeper than its source held it");
            Written(names["keyed"]).Should().Be("page /FitR null 2 3 4");
            Written(names["streamed"]).Should().Be("page /FitH null");
            Written(((PdfDictionary)names["held"]).GetRaw(D)!.Resolve()).Should().Be("page /FitR 1 2 3 4");
        }
    }

    [Fact]
    public void Many_named_destinations_are_written_as_a_tree_every_key_found()
    {
        var keys = new List<string>();

        for (var i = 0; i < 1500; i++)
        {
            keys.Add($"k{i:D4}");
        }

        using var document = Named([.. keys]);

        var (extracted, _) = Extract(document, [.. Enumerable.Range(0, 1500)]);

        using (extracted)
        {
            var root = extracted.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests)!;
            root.ContainsKey(PdfName.Get("Limits")).Should().BeFalse("the root of a name tree has no limits");
            var names = Names(extracted);
            names.Keys.Should().Equal(keys);
            PageOf(extracted, names["k1499"]).Should().Be(1499);
        }
    }

    // ---- Outlines ----

    [Fact]
    public void An_outline_keeps_what_lands_and_counts_again_what_stays()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 7 0 R /Last 10 0 R /Count 5 >>",
            "<< /Title (A) /Parent 6 0 R /Next 10 0 R /First 8 0 R /Last 9 0 R /Count 2 /Dest [3 0 R /Fit] /C [1 0 0] /F 2 >>",
            "<< /Title (A1) /Parent 7 0 R /Next 9 0 R /Dest [3 0 R /XYZ 0 5 null] >>",
            "<< /Title (A2) /Parent 7 0 R /Prev 8 0 R /Dest [4 0 R /Fit] >>",
            "<< /Title (B) /Parent 6 0 R /Prev 7 0 R /First 11 0 R /Last 11 0 R /Count -1 /A << /S /GoTo /D [4 0 R /Fit] >> >>",
            "<< /Title (B1) /Parent 10 0 R /Dest [5 0 R /Fit] >>");

        var (extracted, report) = Extract(document, 0, 2);

        using (extracted)
        {
            Outline(extracted).Should().Equal(
                "A count=1 page=0",
                "  A1 count=- page=0",
                "B count=-1 page=-",
                "  B1 count=- page=1");
            var root = extracted.Catalog!.GetDictionary(PdfName.Outlines)!;
            root.GetInteger(PdfName.Count).Should().Be(3, "A, A1 and B are visible");
            var a = (PdfDictionary)root.Get(PdfName.First)!;
            a.GetArray(PdfName.Get("C"))!.Count.Should().Be(3, "an item keeps its color");
            a.GetInteger(PdfName.Get("F")).Should().Be(2, "and its style");
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(1, "A2 went to page 1, and nothing below it stays");
            report.Count(PdfOperationCode.OutlineDestinationRemoved).Should().Be(1, "B went to page 1, and B1 stays");
            report.Entries.Single(entry => entry.Code == PdfOperationCode.OutlineItemDropped).ObjectId.Should().Be(new PdfObjectId(9, 0));
        }
    }

    [Fact]
    public void A_cyclic_outline_ends_each_item_written_once()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 5 0 R /Count 2 >>",
            "<< /Title (One) /Next 6 0 R /First 6 0 R /Count 1 /Dest [3 0 R /Fit] >>",
            "<< /Title (Two) /Next 5 0 R /First 5 0 R /Dest [3 0 R /Fit] >>");

        var (extracted, _) = Extract(document, 0);

        using (extracted)
        {
            Outline(extracted).Should().Equal("One count=1 page=0", "  Two count=- page=0");
        }
    }

    [Fact]
    public void An_item_whose_named_destination_does_not_exist_goes_unless_an_item_below_it_stays()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 5 0 R /Count 3 >>",
            "<< /Title (Lost) /Next 6 0 R /Dest (nowhere) >>",
            "<< /Title (Kept) /First 7 0 R /Count 1 /Dest /nowhere >>",
            "<< /Title (Child) /Dest [3 0 R /Fit] >>");

        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            Outline(extracted).Should().Equal("Kept count=1 page=-", "  Child count=- page=0");
            report.Entries.Single(entry => entry.Code == PdfOperationCode.OutlineItemDropped).Message.Should().Contain("(nowhere), which its document does not hold");
            report.Count(PdfOperationCode.OutlineDestinationRemoved).Should().Be(1);
        }
    }

    [Fact]
    public void A_grouping_item_whose_every_item_is_left_out_goes_and_a_lone_label_stays()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 6 0 R >>",
            "<< /Title (Group) /First 7 0 R /Next 8 0 R >>",
            "<< /Title (Gone) /Dest [4 0 R /Fit] >>",
            "<< /Title (Label) /A << /S /URI /URI (u) >> /Next 9 0 R >>",
            "<< /Title (Plain) >>");

        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            Outline(extracted).Should().Equal("Label count=- page=-", "Plain count=- page=-");
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(2);
            report.Entries.Should().Contain(entry => entry.Message.Contains("led to no page of its own"));
        }
    }

    [Fact]
    public void Parts_nest_their_outlines_under_their_titles_keep_them_at_the_top_or_drop_them()
    {
        using var first = Outlined("First");
        using var second = Outlined("Second");
        using var third = Outlined("Third");

        var (merged, report) = Merge(
            new(first, [0, 1], "Contrat", PdfOutlinePlacement.Nest),
            new(second, [0, 1], null, PdfOutlinePlacement.Keep),
            new(third, [0, 1], "Annexe", PdfOutlinePlacement.Drop));

        using (merged)
        {
            Outline(merged).Should().Equal(
                "Contrat count=-1 page=0",
                "  First count=- page=1",
                "Second count=- page=3");
            merged.Catalog!.GetDictionary(PdfName.Outlines)!.GetInteger(PdfName.Count).Should().Be(2);
            report.Count(PdfOperationCode.CatalogEntryDropped).Should().Be(0, "an outline left out as the caller asked is no loss to report");
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(0);
        }
    }

    [Fact]
    public void A_part_of_no_page_nested_under_its_title_leaves_nothing_and_an_item_with_no_title_gets_an_empty_one()
    {
        using var empty = Outlined("Nothing");
        using var untitled = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 5 0 R /Last 5 0 R >>",
            "<< /Parent 4 0 R /Dest [3 0 R /Fit] >>");

        var (merged, report) = Merge(new(empty, [], "Empty", PdfOutlinePlacement.Nest), new(untitled, [0]));

        using (merged)
        {
            Outline(merged).Should().Equal(" count=- page=0");
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(1, "the part's own item went to a page not copied");
        }
    }

    [Fact]
    public void A_part_nested_with_no_title_is_nested_under_an_empty_one()
    {
        using var first = Outlined("x");

        var (merged, _) = Merge(new PageAssemblyWriter.Part(first, [0, 1], null, PdfOutlinePlacement.Nest));

        using (merged)
        {
            Outline(merged).Should().Equal(" count=-1 page=0", "  x count=- page=1");
        }
    }

    [Fact]
    public void A_part_whose_document_has_no_catalog_adds_nothing_to_what_leads_to_the_pages()
    {
        using var first = Outlined("x");
        using var none = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>")
            .BuildClassic(rootNumber: 1, version: "1.1"));
        none.Catalog.Should().BeNull();

        var (merged, _) = Merge(new(first, [0, 1]), new(none, []));

        using (merged)
        {
            Outline(merged).Should().Equal("x count=- page=1");
        }
    }

    [Fact]
    public void A_title_in_any_text_is_written_as_text()
    {
        using var first = Outlined("x");

        var (merged, _) = Merge(new PageAssemblyWriter.Part(first, [0, 1], "Pièce n°1 — Contrat", PdfOutlinePlacement.Nest));

        using (merged)
        {
            ((PdfDictionary)merged.Catalog!.GetDictionary(PdfName.Outlines)!.Get(PdfName.First)!).GetText(Title).Should().Be("Pièce n°1 — Contrat");
        }
    }

    [Fact]
    public void An_item_naming_a_renamed_destination_follows_it()
    {
        using var first = Named("x");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /x [3 0 R /Fit] >> /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 5 0 R /Last 6 0 R >>",
            "<< /Title (ByName) /Next 6 0 R /Dest /x >>",
            "<< /Title (ByAction) /A << /S /GoTo /D /x >> >>");

        var (merged, _) = Merge(new(first, [0]), new(second, [0]));

        using (merged)
        {
            var byName = (PdfDictionary)merged.Catalog!.GetDictionary(PdfName.Outlines)!.Get(PdfName.First)!;
            byName.GetText(Dest).Should().Be("x~2");
            ((PdfDictionary)byName.Get(Next)!).GetDictionary(A)!.GetText(D).Should().Be("x~2");
            Outline(merged).Should().Equal("ByName count=- page=1", "ByAction count=- page=1");
        }
    }

    [Fact]
    public void What_names_a_renamed_destination_through_an_object_of_its_own_follows_it_and_shares_it()
    {
        using var first = Named("x");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /x << /D [3 0 R /Fit] >> >> /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>",
            "<< /Type /Outlines /First 5 0 R /Last 5 0 R >>",
            "<< /Title (Item) /Parent 4 0 R /Dest 7 0 R >>",
            "[<< /Subtype /Link /Rect [0 0 1 1] /Dest 7 0 R >> << /Subtype /Link /Rect [0 0 1 1] /Dest /x >>]",
            "/x");

        var (merged, _) = Merge(new(first, [0]), new(second, [0]));

        using (merged)
        {
            Names(merged).Keys.Should().Equal("x", "x~2");
            PageOf(merged, Names(merged)["x~2"]).Should().Be(1);
            var item = merged.Catalog!.GetDictionary(PdfName.Outlines)!.GetDictionary(PdfName.First)!;
            var named = item.GetRaw(Dest).Should().BeOfType<PdfReference>("the name was held as an object of its own").Subject;
            named.Resolve().Should().BeOfType<PdfString>().Which.ToText().Should().Be("x~2", "it was looked up again once keys were given");
            var links = Links(merged, 1);
            links[0].GetRaw(Dest).Should().BeOfType<PdfReference>().Which.Id.Should().Be(named.Id, "what it is written as is written once");
            links[1].GetText(Dest).Should().Be("x~2");
        }
    }

    [Fact]
    public void Go_to_actions_that_go_nowhere_are_counted_and_one_naming_no_destination_stays_as_it_is()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /bare << /S /GoTo >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 5 0 R] /AA << /O << /S /GoTo /D /gone >> /C << /S /GoTo /D (gone) >> >> >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /GoTo >> >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest /bare >>");

        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            Links(extracted, 0).Should().ContainSingle("a go-to naming nothing goes nowhere it was not going");
            report.Entries.Single(entry => entry.Code == PdfOperationCode.LinkRemoved).Message.Should().Contain("/bare, which was left out");
            report.Entries.Single(entry => entry.Code == PdfOperationCode.ActionDestinationRemoved).Message.Should().StartWith("2 go-to actions or links");
            report.Entries.Single(entry => entry.Code == PdfOperationCode.NamedDestinationRemoved).Message.Should().Contain("/bare is no destination");
        }
    }

    // ---- Open action ----

    [Fact]
    public void The_base_s_open_action_lands_on_its_page_and_another_part_s_is_reported_dropped()
    {
        using var first = Open(
            "<< /Type /Catalog /Pages 2 0 R /OpenAction [4 0 R /Fit] >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R /OpenAction << /S /JavaScript /JS (app.alert(1)) >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var (merged, report) = Merge(new(first, [1, 0]), new(second, [0]));

        using (merged)
        {
            PageOf(merged, merged.Catalog!.GetRaw(OpenAction)!).Should().Be(0, "page 1 of the base is written first");
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.CatalogEntryDropped && entry.Message.Contains("/OpenAction"))
                .Which.Part.Should().Be(1);
        }
    }

    [Fact]
    public void An_open_action_to_a_page_left_out_is_removed_and_reported()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /OpenAction 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /S /GoTo /D [4 0 R /Fit] >>");

        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            extracted.Catalog!.ContainsKey(OpenAction).Should().BeFalse();
            report.Count(PdfOperationCode.OpenActionRemoved).Should().Be(1);
        }
    }

    [Fact]
    public void An_open_action_that_is_an_action_is_carried_its_go_to_renamed()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /OpenAction << /S /GoTo /D /start >> /Dests << /start [3 0 R /Fit] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var (extracted, _) = Extract(document, 0);

        using (extracted)
        {
            var action = extracted.Catalog!.GetDictionary(OpenAction)!;
            action.GetRaw(D).Should().BeOfType<PdfString>().Which.ToText().Should().Be("start");
        }
    }

    // ---- Determinism ----

    [Fact]
    public void A_merge_with_destinations_and_outlines_written_twice_gives_the_same_bytes()
    {
        using var first = Outlined("One");
        using var second = Named("x", "y");
        using var third = Named("x");

        static byte[] Write(PdfDocument first, PdfDocument second, PdfDocument third)
        {
            var output = new MemoryStream();
            _ = PageAssemblyWriter.Write(
                [new(first, [0, 1], "First", PdfOutlinePlacement.Nest), new(second, [1, 0]), new(third, [0])],
                output,
                null,
                default);
            return output.ToArray();
        }

        Write(first, second, third).Should().Equal(Write(first, second, third));
    }

    // ---- Helpers ----

    /// <summary>A document of one page for each key, each key a name of its <c>/Dests</c> to its page.</summary>
    private static PdfDocument Named(params string[] keys)
    {
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder();
        var dests = new StringBuilder();

        for (var i = 0; i < keys.Length; i++)
        {
            kids.Append(4 + i).Append(" 0 R ");
            dests.Append('/').Append(keys[i]).Append(" [").Append(4 + i).Append(" 0 R /Fit] ");
        }

        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Dests 3 0 R >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {keys.Length} /MediaBox [0 0 10 10] >>");
        builder.WithObject(3, $"<< {dests}>>");

        for (var i = 0; i < keys.Length; i++)
        {
            builder.WithObject(4 + i, "<< /Type /Page /Parent 2 0 R >>");
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>
    /// A document of two pages whose name tree holds the key <paramref name="key"/>, written as given, to its second page, and
    /// whose first page links to it under that key.
    /// </summary>
    private static PdfDocument Chapter(string key) => Open(
        $"<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [{key} [4 0 R /Fit]] >> >> >>",
        "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
        "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
        "<< /Type /Page /Parent 2 0 R >>",
        $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest {key} >>");

    /// <summary>The bytes of <paramref name="text"/> in UTF-16BE, behind its byte order mark.</summary>
    private static byte[] Utf16(string text) => [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)];

    /// <summary>A document of two pages whose outline has one item, titled <paramref name="title"/>, leading to its second page.</summary>
    private static PdfDocument Outlined(string title) => Open(
        "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>",
        "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
        "<< /Type /Page /Parent 2 0 R >>",
        "<< /Type /Page /Parent 2 0 R >>",
        "<< /Type /Outlines /First 6 0 R /Last 6 0 R /Count 1 >>",
        $"<< /Title ({title}) /Parent 5 0 R /Dest [4 0 R /Fit] >>");

    /// <summary>The outline, an item a line: its title, its count, and the page its destination lands on, indented by depth.</summary>
    private static List<string> Outline(PdfDocument document)
    {
        Linked(document);
        var lines = new List<string>();
        var pending = new Stack<(PdfObject? Item, int Depth)>();
        pending.Push((document.Catalog!.GetDictionary(PdfName.Outlines)?.GetRaw(PdfName.First), 0));

        while (pending.TryPop(out var next))
        {
            if (next.Item?.Resolve() is not PdfDictionary item)
            {
                continue;
            }

            var destination = item.GetRaw(Dest) ?? item.GetDictionary(A)?.GetRaw(D);
            var page = destination is null ? "-" : PageOf(document, destination).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var count = item.GetInteger(PdfName.Count)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-";
            lines.Add($"{new string(' ', 2 * next.Depth)}{item.GetText(Title)} count={count} page={page}");
            pending.Push((item.GetRaw(Next), next.Depth));
            pending.Push((item.GetRaw(PdfName.First), next.Depth + 1));
        }

        return lines;
    }

    /// <summary>
    /// Holds the outline written to ISO 32000-1, 12.3.3: under each node, the items <c>/First</c> and <c>/Next</c> list name it
    /// as their <c>/Parent</c>, each names the one before it as its <c>/Prev</c>, and the node's <c>/Last</c> is the last.
    /// </summary>
    private static void Linked(PdfDocument document)
    {
        if (document.Catalog!.GetRaw(PdfName.Outlines) is not PdfReference root)
        {
            return;
        }

        var nodes = new Stack<PdfReference>();
        nodes.Push(root);

        while (nodes.TryPop(out var node))
        {
            var dictionary = (PdfDictionary)node.Resolve();
            PdfReference? previous = null;

            for (var child = dictionary.GetRaw(PdfName.First) as PdfReference; child is not null; child = ((PdfDictionary)child.Resolve()).GetRaw(Next) as PdfReference)
            {
                var item = (PdfDictionary)child.Resolve();
                ((PdfReference)item.GetRaw(PdfName.Parent)!).Id.Should().Be(node.Id, "an item names its node as its parent");
                item.ContainsKey(PdfName.Get("Prev")).Should().Be(previous is not null, "an item but the first has one before it");
                (item.GetRaw(PdfName.Get("Prev")) as PdfReference)?.Id.Should().Be(previous?.Id, "and names it as its /Prev");

                previous = child;
                nodes.Push(child);
            }

            (dictionary.GetRaw(PdfName.Get("Last")) as PdfReference)?.Id.Should().Be(previous?.Id, "a node's /Last is its last item");
            dictionary.ContainsKey(PdfName.Get("Last")).Should().Be(previous is not null);
        }
    }

    /// <summary>The page, counted from 0, a destination lands on: an explicit one, or a key of the name tree.</summary>
    private static int PageOf(PdfDocument document, PdfObject destination)
    {
        var resolved = destination.Resolve();

        if (resolved is PdfString key)
        {
            resolved = Names(document)[key.ToText()].Resolve();
        }

        if (resolved is PdfDictionary dictionary)
        {
            resolved = dictionary.Get(D);
        }

        var page = ((PdfReference)((PdfArray)resolved!)[0]).Id;

        for (var i = 0; i < document.Pages.Count; i++)
        {
            if (document.Pages[(PdfPageIndex)i].Id == page)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Gives a destination's elements as text, its page reference as <c>page</c>.</summary>
    private static string Written(PdfObject destination)
    {
        var elements = new List<string>();

        foreach (var element in (PdfArray)destination)
        {
            elements.Add(element switch
            {
                PdfReference => "page",
                PdfName name => "/" + name.Value,
                PdfInteger number => number.Value.ToString(CultureInfo.InvariantCulture),
                PdfNull => "null",
                _ => element.GetType().Name,
            });
        }

        return string.Join(' ', elements);
    }

    [Fact]
    public void Names_a_caller_gave_past_latin1_are_written_as_their_bytes_and_renamed_apart()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /a [3 0 R /Fit] >>");
        var read = (PdfDictionary)document.GetObject(4);
        var dests = new PdfDictionary();
        dests.Set(PdfName.Get("\u03A9"), read.GetRaw(PdfName.Get("a"))!);
        dests.Set(PdfName.Get("\u0416"), read.GetRaw(PdfName.Get("a"))!);
        document.SetObject(new PdfObjectId(4), dests);

        // A name is written as Latin-1 writes its characters, both as ?: one key's text, so the second is renamed.
        var (extracted, report) = Extract(document, 0);

        using (extracted)
        {
            Names(extracted).Keys.Should().Equal("?", "?~2");
            report.Count(PdfOperationCode.DestinationRenamed).Should().Be(1);
        }
    }

    /// <summary>The named destinations of the document's name tree, by key as text, in the tree's order.</summary>
    private static Dictionary<string, PdfObject> Names(PdfDocument document)
    {
        var names = new Dictionary<string, PdfObject>(StringComparer.Ordinal);

        foreach (var (key, value) in NameTreeReader.Read(document, document.Catalog!.GetDictionary(PdfName.Names)?.GetRaw(PdfName.Dests), out _))
        {
            names.Add(key.ToText(), value.Resolve());
        }

        return names;
    }

    private static List<PdfDictionary> Links(PdfDocument document, int page)
    {
        var links = new List<PdfDictionary>();

        foreach (var annotation in document.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots) ?? new PdfArray())
        {
            links.Add((PdfDictionary)annotation.Resolve());
        }

        return links;
    }

    private static (PdfDocument Document, PdfOperationReport Report) Extract(PdfDocument document, params int[] indexes)
    {
        var pages = new PdfPageIndex[indexes.Length];

        for (var i = 0; i < indexes.Length; i++)
        {
            pages[i] = (PdfPageIndex)indexes[i];
        }

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, pages);
        return (new PdfReader().Open(output.ToArray()), result.Report);
    }

    [Fact]
    public void A_document_given_as_several_parts_keeps_what_any_of_them_copies()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Dests 6 0 R /Outlines 7 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest /a >>] >>",
            "<< /a [3 0 R /Fit] /b [4 0 R /Fit] /c [5 0 R /Fit] >>",
            "<< /Type /Outlines /First 8 0 R /Last 10 0 R /Count 3 >>",
            "<< /Title (a) /Parent 7 0 R /Next 9 0 R /Dest [3 0 R /Fit] >>",
            "<< /Title (b) /Parent 7 0 R /Prev 8 0 R /Next 10 0 R /Dest [4 0 R /Fit] >>",
            "<< /Title (c) /Parent 7 0 R /Prev 9 0 R /Dest [5 0 R /Fit] >>");

        // The second part names the first's page, and holds the page a named destination of the document goes to: each
        // lands on the page the other part copied, not left out because the part that met it lacks it.
        var (merged, report) = Merge(new PageAssemblyWriter.Part(document, [0]), new PageAssemblyWriter.Part(document, [2]));

        using (merged)
        {
            report.Count(PdfOperationCode.NamedDestinationRemoved).Should().Be(1, "only b's page is copied by no part");
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(1);
            report.Count(PdfOperationCode.LinkRemoved).Should().Be(0);
            var names = merged.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests)!.GetArray(PdfName.Get("Names"))!;
            names.Should().HaveCount(4, "a and c, each written once");
            PageOf(merged, names[1]).Should().Be(0);
            PageOf(merged, names[3]).Should().Be(1);
            var first = merged.Catalog.GetDictionary(PdfName.Outlines)!.GetDictionary(PdfName.First)!;
            PageOf(merged, first.GetRaw(Dest)!).Should().Be(0);
            PageOf(merged, first.GetDictionary(Next)!.GetRaw(Dest)!).Should().Be(1);
            ((PdfString)Links(merged, 1).Single().GetRaw(Dest)!).Bytes.ToArray().Should().Equal("a"u8.ToArray(), "the link names a destination the document written holds");
        }
    }

    [Theory]
    [InlineData(PdfOutlinePlacement.Drop, PdfOutlinePlacement.Keep, "x>y")]
    [InlineData(PdfOutlinePlacement.Nest, PdfOutlinePlacement.Nest, "A>w|B>x>y")]
    [InlineData(PdfOutlinePlacement.Keep, PdfOutlinePlacement.Drop, "w")]
    [InlineData(PdfOutlinePlacement.Keep, PdfOutlinePlacement.Nest, "w|B>x>y")]
    public void The_outline_of_a_document_given_as_several_parts_goes_with_the_part_that_holds_each_item_s_page(
        PdfOutlinePlacement first,
        PdfOutlinePlacement second,
        string expected)
    {
        // Item w lands on page 0, item x on page 1 with y below it, landing on page 0: an item goes, with the items below
        // it, where its own page is copied, placed as that part's options say.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 6 0 R /Last 7 0 R /Count 3 >>",
            "<< /Title (w) /Parent 5 0 R /Next 7 0 R /Dest [3 0 R /Fit] >>",
            "<< /Title (x) /Parent 5 0 R /Prev 6 0 R /First 8 0 R /Last 8 0 R /Count 1 /Dest [4 0 R /Fit] >>",
            "<< /Title (y) /Parent 7 0 R /Dest [3 0 R /Fit] >>");

        var (merged, report) = Merge(
            new PageAssemblyWriter.Part(document, [0], "A", first),
            new PageAssemblyWriter.Part(document, [1], "B", second));

        using (merged)
        {
            Outline(merged).Should().Be(expected);
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(0, "an item a part's options leave out is not reported");
        }

        static string Outline(PdfDocument merged)
        {
            var items = new List<string>();

            for (var item = merged.Catalog!.GetDictionary(PdfName.Outlines)?.GetDictionary(PdfName.First); item is not null; item = item.GetDictionary(Next))
            {
                var path = item.GetText(Title)!;

                for (var below = item.GetDictionary(PdfName.First); below is not null; below = below.GetDictionary(PdfName.First))
                {
                    path += ">" + below.GetText(Title);
                }

                items.Add(path);
            }

            return string.Join('|', items);
        }
    }

    [Fact]
    public void The_inline_outline_of_a_document_given_as_several_parts_is_reported_once()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines << /First << /Title (inside) /Dest [3 0 R /Fit] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var (merged, report) = Merge(new PageAssemblyWriter.Part(document, [0]), new PageAssemblyWriter.Part(document, [1]));

        using (merged)
        {
            merged.Catalog!.GetDictionary(PdfName.Outlines).Should().BeNull();
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(1, "the document's outline is read once, at its first part");
        }
    }

    [Fact]
    public void A_part_naming_a_page_its_document_s_first_part_lacks_is_refused_as_changed()
    {
        using var shorter = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var longer = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        // The file one part opened grew before the next opened it: both are the same document, which the first counted.
        var act = () => Merge(new PageAssemblyWriter.Part(shorter, [0]), new PageAssemblyWriter.Part(longer, [1], Origin: 0));

        act.Should().Throw<ArgumentException>().WithMessage("A part changed since it was analyzed: a part of its document names a page*");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_document_given_as_a_part_a_page_is_read_once(bool tree)
    {
        // Three hundred single-page parts of one document of three thousand named destinations: its /Dests or its name tree's
        // leaf, a 100 KB object the reader's small cache lets go of, is read once, and nothing is reported, as every page is
        // copied.
        const int Pages = 300;
        const int Keys = 3_000;
        var first = 4;
        var bodies = new List<string>
        {
            tree ? "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 3 0 R >> >>" : "<< /Type /Catalog /Pages 2 0 R /Dests 3 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(first, Pages).Select(static n => $"{n} 0 R"))}] /Count {Pages} /MediaBox [0 0 10 10] >>",
            tree
                ? $"<< /Names [{string.Join(' ', Enumerable.Range(0, Keys).Select(static k => $"(d{k:D5}) [{4 + (k % Pages)} 0 R /XYZ 0 0 null]"))}] >>"
                : $"<< {string.Join(' ', Enumerable.Range(0, Keys).Select(static k => $"/d{k:D5} [{4 + (k % Pages)} 0 R /XYZ 0 0 null]"))} >>",
        };

        for (var i = 0; i < Pages; i++)
        {
            bodies.Add("<< /Type /Page /Parent 2 0 R >>");
        }

        var bytes = Build([.. bodies]);
        var source = new CountingSource(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        source.Watched = bytes.AsSpan().IndexOf("\n3 0 obj"u8) + 50_000;
        var parts = new PageAssemblyWriter.Part[Pages];

        for (var i = 0; i < Pages; i++)
        {
            parts[i] = new PageAssemblyWriter.Part(document, [i]);
        }

        var (merged, report) = Merge(parts);

        using (merged)
        {
            report.Entries.Should().BeEmpty("every page a destination goes to is copied, by one part or another");
            merged.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests).Should().NotBeNull();
            source.WatchedReads.Should().BeLessThan(4, "the document's destinations are read once, not once a part");
        }
    }

    private static (PdfDocument Document, PdfOperationReport Report) Merge(params PageAssemblyWriter.Part[] parts)
    {
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default);
        return (new PdfReader().Open(output.ToArray()), result.Report);
    }

    private static byte[] Build(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>
    /// A tagged document of two pages whose link and named destination <c>n</c> name, beside page 0, the structure destination
    /// <paramref name="structure"/>, and whose outline item names the element <paramref name="element"/>: object 6, an element
    /// of page 0, or object 7, whose content lies on page 1 alone.
    /// </summary>
    private static PdfDocument Structured(string structure, string element) => Open(
        "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /Outlines 9 0 R /Names << /Dests << /Names [(n) 11 0 R] >> >> >>",
        "<< /Type /Pages /Kids [3 0 R 8 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
        "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
        $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /GoTo /D [3 0 R /Fit] /SD {structure} >> >>",
        "<< /Type /StructTreeRoot /K [6 0 R 7 0 R] >>",
        "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R >>",
        "<< /Type /StructElem /S /P /P 5 0 R /Pg 8 0 R /K 0 >>",
        "<< /Type /Page /Parent 2 0 R >>",
        "<< /Type /Outlines /First 10 0 R /Last 10 0 R /Count 1 >>",
        $"<< /Title (a) /Parent 9 0 R /Dest [3 0 R /Fit] /SE {element} >>",
        $"<< /D [3 0 R /Fit] /SD {structure} >>");

    /// <summary>The one element the structure tree of <paramref name="document"/> holds.</summary>
    private static PdfObjectId Element(PdfDocument document)
    {
        var kids = document.Catalog!.GetDictionary(PdfName.StructTreeRoot)!.GetRaw(PdfName.Get("K"))!;
        var element = kids is PdfArray array ? array.Single() : kids;
        ((PdfDictionary)element.Resolve()).GetName(PdfName.Get("S"))!.Value.Should().Be("P");
        return ((PdfReference)element).Id;
    }

    private static PdfDocument Open(params string[] bodies) => new PdfReader().Open(Build(bodies));
}
