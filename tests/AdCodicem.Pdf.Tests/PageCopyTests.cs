using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's third slice: pages copied into a new document — extracted from one, or merged from several — keep what they
/// inherited, lead to a copy of every object they reach, never to another page or the catalog, and share a resource equal to
/// one written already.
/// </summary>
public class PageCopyTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";

    [Fact]
    public void Extracted_pages_come_in_the_order_named_with_what_they_inherited_made_their_own()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 600 800] /Rotate 90 /Resources << /Font << /F1 6 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Contents 7 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Rotate 0 /MediaBox [0 0 100 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Length 3 >>\nstream\nabc\nendstream");

        using var extracted = Extract(document, 1, 0);

        extracted.Pages.Count.Should().Be(2);
        extracted.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 100, 200));
        extracted.Pages[(PdfPageIndex)0].Rotate.Should().Be(PdfPageRotation.None);
        extracted.Pages[(PdfPageIndex)1].MediaBox.Should().Be(new PdfRectangle(0, 0, 600, 800));
        extracted.Pages[(PdfPageIndex)1].Rotate.Should().Be(PdfPageRotation.Clockwise90);
        extracted.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Rotate).Should().NotBeNull("an inherited value is made the page's own");
        extracted.Pages[(PdfPageIndex)1].Resources!.GetDictionary(PdfName.Font)!.GetDictionary(PdfName.Get("F1"))!.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Helvetica");
        ((PdfStream)extracted.Pages[(PdfPageIndex)1].Dictionary.Get(PdfName.Contents)!).GetRawBytes().ToArray().Should().Equal("abc"u8.ToArray());
        document.Pages.Count.Should().Be(3, "the source does not change");
    }

    [Fact]
    public void A_document_merged_from_parts_lists_their_pages_under_a_balanced_tree()
    {
        using var first = Pages(40);
        using var second = Pages(70, 'b');

        using var merged = Merge(new(first, Range(40)), new(second, Range(70)));

        merged.Pages.Count.Should().Be(110);
        var root = (PdfDictionary)merged.Catalog!.Get(PdfName.Pages)!;
        root.GetInteger(PdfName.Count).Should().Be(110);
        var kids = root.GetArray(PdfName.Kids)!;
        kids.Count.Should().Be(4, "110 pages fill three nodes of 32 and one of 14");

        for (var i = 0; i < kids.Count; i++)
        {
            var node = (PdfDictionary)kids.Resolved(i);
            node.GetArray(PdfName.Kids)!.Count.Should().BeLessThanOrEqualTo(BalancedPageTree.FanOut);
            node.GetInteger(PdfName.Count).Should().Be(i < 3 ? 32 : 14);
        }

        Marks(merged).Should().Equal([.. Enumerable.Range(0, 40).Select(i => $"a{i}"), .. Enumerable.Range(0, 70).Select(i => $"b{i}")]);
    }

    [Fact]
    public void A_tree_deeper_than_one_level_counts_every_page_under_each_node()
    {
        using var document = Pages(1100);

        using var extracted = Extract(document, [.. Range(1100)]);

        var root = (PdfDictionary)extracted.Catalog!.Get(PdfName.Pages)!;
        root.GetInteger(PdfName.Count).Should().Be(1100);
        root.GetArray(PdfName.Kids)!.Count.Should().Be(2, "1100 pages need 35 leaves, under two nodes");
        ((PdfDictionary)root.GetArray(PdfName.Kids)!.Resolved(0)).GetInteger(PdfName.Count).Should().Be(1024);
        Marks(extracted)[1099].Should().Be("a1099");
    }

    [Fact]
    public void The_same_font_program_reached_through_two_numbers_is_written_once()
    {
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 6 0 R >> >> >>",
            "<< /Type /Font /Subtype /TrueType /BaseFont /Same /FontDescriptor 7 0 R >>",
            "<< /Type /Font /Subtype /TrueType /BaseFont /Same /FontDescriptor 8 0 R >>",
            "<< /Type /FontDescriptor /FontName /Same /FontFile2 9 0 R >>",
            "<< /Type /FontDescriptor /FontName /Same /FontFile2 10 0 R >>");
        builder.Stream(9, "/Length1 4", "font");
        builder.Stream(10, "/Length1 4", "font");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        FontId(extracted, 0).Should().Be(FontId(extracted, 1));
        extracted.ObjectCount.Should().BeLessThan(document.ObjectCount, "the second font, its descriptor and its program are not written");
    }

    [Fact]
    public void Two_fonts_that_differ_by_one_byte_are_both_written()
    {
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 6 0 R >> >> >>",
            "<< /Type /Font /Subtype /TrueType /BaseFont /Same /FontFile2 7 0 R >>",
            "<< /Type /Font /Subtype /TrueType /BaseFont /Same /FontFile2 8 0 R >>");
        builder.Stream(7, string.Empty, "font");
        builder.Stream(8, string.Empty, "fonu");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        FontId(extracted, 0).Should().NotBe(FontId(extracted, 1));
    }

    [Fact]
    public void Resources_equal_across_parts_are_written_once()
    {
        using var first = Pages(3);
        using var second = Pages(3);

        using var once = Extract(first, 0);
        using var merged = Merge(new(first, [0]), new(second, [0]));

        FontId(merged, 0).Should().Be(FontId(merged, 1));
        merged.ObjectCount.Should().Be(once.ObjectCount + 2, "the second part adds its page and its content stream, and shares the font");
    }

    [Fact]
    public void An_object_carrying_StructParents_is_never_shared()
    {
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /X 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /X 6 0 R >> >> >>");
        builder.Stream(5, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /StructParents 0", "q Q");
        builder.Stream(6, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /StructParents 0", "q Q");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        XObjectId(extracted, 0).Should().NotBe(XObjectId(extracted, 1));
    }

    [Theory]
    [InlineData("/StructParent 0", false)]
    [InlineData("/StructParents 0", false)]
    [InlineData("/Other 0", true)]
    public void An_object_holding_a_dictionary_written_direct_with_a_key_into_the_parent_tree_is_never_shared(string entry, bool shared)
    {
        // Each copy gives the key anew, into its own part's tree: an object shared would hold the first copy's.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /MC0 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /MC0 6 0 R >> >> >>",
            $"<< /Held [<< /Type /Annot {entry} >>] >>",
            $"<< /Held [<< /Type /Annot {entry} >>] >>");

        using var extracted = Extract(document, 0, 1);

        (Resource(extracted, 0, PdfName.Get("Properties"), "MC0") == Resource(extracted, 1, PdfName.Get("Properties"), "MC0")).Should().Be(shared);
    }

    [Fact]
    public void Equal_content_streams_of_two_pages_are_never_shared()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>",
            "<< /Length 3 >>\nstream\nq Q\nendstream",
            "<< /Length 3 >>\nstream\nq Q\nendstream");

        using var extracted = Extract(document, 0, 1);

        ((PdfReference)extracted.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents)!).Id
            .Should().NotBe(((PdfReference)extracted.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Contents)!).Id);
    }

    [Fact]
    public void A_color_profile_is_shared_whatever_its_encoding()
    {
        var profile = Encoding.ASCII.GetBytes(new string('p', 200));
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 5 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 6 0 R] >> >> >>");
        builder.Stream(5, "/N 3", profile);
        builder.Stream(6, "/N 3 /Filter /FlateDecode", Deflate(profile));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        ProfileId(extracted, 0).Should().Be(ProfileId(extracted, 1));
        ((PdfStream)extracted.GetObject(ProfileId(extracted, 1))).Dictionary.ContainsKey(PdfName.Filter).Should().BeFalse("the first occurrence is written");
    }

    [Fact]
    public void A_cycle_and_a_self_reference_are_copied_once_each()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> /Properties << /P 7 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 6 0 R >> /Properties << /P 7 0 R >> >> >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /A /Next 6 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /A /Next 5 0 R >>",
            "<< /Self 7 0 R >>");

        using var extracted = Extract(document, 0, 1);

        FontId(extracted, 0).Should().NotBe(FontId(extracted, 1), "a cycle falls back to identity");
        var font = (PdfDictionary)extracted.GetObject(FontId(extracted, 0));
        ((PdfReference)font.GetRaw(PdfName.Get("Next"))!).Id.Should().Be(FontId(extracted, 1));
        var self = (PdfReference)Properties(extracted, 0).GetRaw(PdfName.Get("P"))!;
        ((PdfReference)((PdfDictionary)extracted.GetObject(self.Id)).GetRaw(PdfName.Get("Self"))!).Id.Should().Be(self.Id);
        ((PdfReference)Properties(extracted, 1).GetRaw(PdfName.Get("P"))!).Id.Should().Be(self.Id);
    }

    [Fact]
    public void A_reference_to_a_missing_object_is_written_as_nothing()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 40 0 R >> /XObject << /X [40 0 R] >> >> >>");

        using var extracted = Extract(document, 0);

        extracted.Pages[(PdfPageIndex)0].Resources!.GetDictionary(PdfName.Font)!.ContainsKey(PdfName.Get("F1")).Should().BeFalse();
        extracted.Pages[(PdfPageIndex)0].Resources!.GetDictionary(PdfName.XObject)!.GetArray(PdfName.Get("X"))!.Resolved(0).Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void Ten_thousand_nested_arrays_neither_crash_nor_overflow_the_copy()
    {
        var nested = new StringBuilder();
        nested.Append('[', 10_000).Append(']', 10_000);
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /P 4 0 R >> >> >>",
            $"<< /Deep {nested} >>");

        using var extracted = Extract(document, 0);

        extracted.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_stream_whose_indirect_length_lies_is_copied_with_its_true_length()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>",
            "<< /Length 5 0 R >>\nstream\nBT ET q Q\nendstream",
            "3");

        using var extracted = Extract(document, 0);

        ((PdfStream)extracted.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents)!).GetRawBytes().ToArray().Should().Equal("BT ET q Q"u8.ToArray());
    }

    [Fact]
    public void A_reference_to_a_page_not_copied_is_written_as_nothing_and_reported()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R 6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /P 3 0 R /A << /S /GoTo /D [4 0 R /Fit] >> >>",
            "<< /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /P 3 0 R /Parent 7 0 R >>",
            "<< /FT /Tx /T (field) /Kids [6 0 R] >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, Indexes(0));
        using var extracted = new PdfReader().Open(output.ToArray());

        var annotations = extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!;
        var note = (PdfDictionary)annotations.Resolved(0);
        ((PdfReference)note.GetRaw(PdfName.Get("P"))!).Id.Should().Be(extracted.Pages[(PdfPageIndex)0].Id!.Value, "/P names the page copied");
        note.GetDictionary(PdfName.Get("A"))!.GetArray(PdfName.Get("D"))!.Resolved(0).Should().BeOfType<PdfNull>();
        ((PdfDictionary)annotations.Resolved(1)).ContainsKey(PdfName.Parent).Should().BeFalse("a copy never follows /Parent");
        result.Report.Count(PdfOperationCode.PageReferenceDropped).Should().Be(1);
    }

    [Fact]
    public void Every_key_of_the_catalog_no_merge_carries_is_reported_dropped()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R /AcroForm 5 0 R /Lang (fr) /PageMode /UseOutlines >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /Count 0 >>",
            "[]");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, Indexes(0));
        using var extracted = new PdfReader().Open(output.ToArray());

        result.Report.Count(PdfOperationCode.CatalogEntryDropped).Should().Be(1, "a form that is no dictionary is left out; an outline is carried, an empty one written as none");
        result.Report.Entries.Should().OnlyContain(entry => entry.Part == null);
        extracted.Catalog!.Count.Should().Be(4, "the catalog names its type, its pages, the base's page mode and its language");
    }

    [Fact]
    public void The_parts_of_a_merge_are_named_in_its_report()
    {
        using var first = Open(
            "<< /Type /Catalog /Pages 2 0 R /PieceInfo << >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var second = Pages(1);

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(second, [0]), new(first, [0])], output, null, default);

        result.Report.Entries.Should().ContainSingle().Which.Part.Should().Be(1);
    }

    [Fact]
    public void A_kid_the_file_lacks_is_extracted_as_a_blank_page_reported()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 9 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, Indexes(1, 0));
        using var extracted = new PdfReader().Open(output.ToArray());

        extracted.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 612, 792));
        extracted.Pages[(PdfPageIndex)1].MediaBox.Should().Be(new PdfRectangle(0, 0, 10, 10));
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.BlankPageWritten).Which.PageIndex.Should().Be((PdfPageIndex)0);
    }

    [Fact]
    public void A_pending_edit_is_what_is_copied()
    {
        using var document = Pages(2);
        document.Pages.Rotate((PdfPageIndex)1, PdfPageRotation.Clockwise90);

        using var extracted = Extract(document, 1);

        extracted.Pages[(PdfPageIndex)0].Rotate.Should().Be(PdfPageRotation.Clockwise90);
    }

    [Fact]
    public void The_information_dictionary_is_carried()
    {
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Title (Report) >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1, trailerEntries: "/Info 4 0 R"));

        using var extracted = Extract(document, 0);

        ((PdfString)extracted.Info!.Get(PdfName.Get("Title"))!).ToText().Should().Be("Report");
    }

    [Fact]
    public void Extracting_twice_writes_the_same_bytes()
    {
        using var document = Pages(5);

        var once = new MemoryStream();
        var twice = new MemoryStream();
        _ = document.Pages.Extract(once, Indexes(4, 2, 0));
        _ = document.Pages.Extract(twice, Indexes(4, 2, 0));

        twice.ToArray().Should().Equal(once.ToArray());
    }

    [Fact]
    public void An_extraction_that_names_no_page_a_page_twice_or_one_outside_is_refused()
    {
        using var document = Pages(2);
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Pages.Extract(output, [])).Should().Throw<ArgumentException>().WithParameterName("indexes");
        FluentActions.Invoking(() => document.Pages.Extract(output, Indexes(0, 0))).Should().Throw<ArgumentException>().WithMessage("Page 0 is named twice*").WithParameterName("indexes");
        FluentActions.Invoking(() => document.Pages.Extract(output, Indexes(2))).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("indexes");
        FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [-1])], output, null, default)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("indexes");
        FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [])], output, null, default)).Should().Throw<ArgumentException>().WithParameterName("parts");
        FluentActions.Invoking(() => document.Pages.Extract(output, Indexes(0), new PdfSaveOptions { Mode = PdfSaveMode.Incremental })).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream([], writable: false), Indexes(0))).Should().Throw<ArgumentException>();
        output.Length.Should().Be(0);

        // The document is free again after each refusal.
        using var extracted = Extract(document, 1);
        extracted.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_canceled_extraction_ends_its_operation()
    {
        using var document = Pages(3);
        using var source = new CancellationTokenSource();
        source.Cancel();

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), Indexes(0), cancellationToken: source.Token)).Should().Throw<OperationCanceledException>();

        document.Reader.WalkDepth.Should().Be(0, "a walk the cancellation came before was never begun, and is not ended");

        using var extracted = Extract(document, 0);
        extracted.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void An_extraction_reports_its_progress_in_pages()
    {
        using var document = Pages(3);
        var reports = new List<PdfProgress>();

        _ = document.Pages.Extract(new MemoryStream(), Indexes(0, 1, 2), progress: new SynchronousProgress(reports.Add));

        reports.Should().Contain(report => report.Stage == PdfProgressStage.Writing && report.Total == 3);
    }

    [Fact]
    public void An_object_stream_output_is_read_back()
    {
        using var document = Pages(3);

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, Indexes(2, 1), new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate });
        using var extracted = new PdfReader().Open(output.ToArray());

        result.Version.Should().Be(PdfVersion.Create("1.7"));
        Marks(extracted).Should().Equal("a2", "a1");
    }

    [Fact]
    public void A_version_lower_than_the_parts_need_is_raised()
    {
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1, version: "2.0"));

        var result = document.Pages.Extract(new MemoryStream(), Indexes(0), new PdfSaveOptions { Version = PdfOutputVersion.Pdf17 });

        result.Version.Should().Be(PdfVersion.Create("2.0"));
        result.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised);
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), Indexes(0))).Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void A_value_the_caller_set_is_copied_its_direct_stream_an_object_and_its_reference_to_nothing_left_out()
    {
        using var document = Pages(1);
        var page = document.Pages[(PdfPageIndex)0].Dictionary.Clone();
        var resources = new PdfDictionary();
        var xobjects = new PdfDictionary();
        xobjects.Set(PdfName.Get("X"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("q Q"u8.ToArray())));
        var fonts = new PdfDictionary();
        fonts.Set(PdfName.Get("F1"), new PdfReference(new PdfObjectId(3)));
        resources.Set(PdfName.XObject, xobjects);
        resources.Set(PdfName.Font, fonts);
        page.Set(PdfName.Resources, resources);
        document.SetObject(document.Pages[(PdfPageIndex)0].Id!.Value, page);

        using var extracted = Extract(document, 0);

        var copied = extracted.Pages[(PdfPageIndex)0].Resources!;
        ((PdfStream)copied.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("X"))!).GetRawBytes().ToArray().Should().Equal("q Q"u8.ToArray());
        copied.GetDictionary(PdfName.Font)!.ContainsKey(PdfName.Get("F1")).Should().BeFalse("a reference with no source names nothing");
    }

    [Fact]
    public void A_reference_into_another_document_is_refused()
    {
        using var document = Pages(1);
        using var other = Pages(1);
        var page = document.Pages[(PdfPageIndex)0].Dictionary.Clone();
        page.Set(PdfName.Contents, other.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents)!);
        document.SetObject(document.Pages[(PdfPageIndex)0].Id!.Value, page);

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), Indexes(0))).Should().Throw<PdfWriteException>();

        // The refusal ends the operation.
        _ = document.Pages.Count;
    }

    [Fact]
    public void Values_of_every_type_are_keyed_exactly()
    {
        const string Same = "<< /B true /F false /R 1.5 /I 1 /S (x) /H <78> /Z null /A [1 /n] /D << /K 2 >> >>";
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ExtGState << /G 6 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ExtGState << /G 7 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ExtGState << /G 8 0 R >> >> >>",
            Same,
            Same,
            "<< /B true /F false /R 1.5 /I 1.0 /S (x) /H <78> /Z null /A [1 /n] /D << /K 2 >> >>");

        using var extracted = Extract(document, 0, 1, 2);

        Resource(extracted, 0, PdfName.Get("ExtGState"), "G").Should().Be(Resource(extracted, 1, PdfName.Get("ExtGState"), "G"), "a hexadecimal string spells the same bytes");
        Resource(extracted, 2, PdfName.Get("ExtGState"), "G").Should().NotBe(Resource(extracted, 0, PdfName.Get("ExtGState"), "G"), "a real is not an integer");
    }

    [Fact]
    public void A_profile_that_does_not_decode_is_keyed_as_encoded()
    {
        var broken = "not flate"u8.ToArray();
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 6 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 7 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 8 0 R] >> >> >>");
        builder.Stream(6, "/N 3 /Filter /FlateDecode", broken);
        builder.Stream(7, "/N 3 /Filter /FlateDecode", broken);
        builder.Stream(8, "/N 3", broken);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1, 2);

        ProfileId(extracted, 0).Should().Be(ProfileId(extracted, 1));
        ProfileId(extracted, 2).Should().NotBe(ProfileId(extracted, 0), "data that does not decode is not a profile's bytes");
    }

    [Fact]
    public void Direct_streams_of_equal_length_and_other_data_are_not_merged()
    {
        using var document = Pages(2);

        for (var i = 0; i < 2; i++)
        {
            var font = new PdfDictionary();
            font.Set(PdfName.Type, PdfName.Font);
            font.Set(PdfName.Get("FontFile2"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(i == 0 ? "abcd"u8.ToArray() : "wxyz"u8.ToArray())));
            var resources = new PdfDictionary();
            var fonts = new PdfDictionary();
            fonts.Set(PdfName.Get("F1"), document.AddObject(font));
            resources.Set(PdfName.Font, fonts);
            var page = document.Pages[(PdfPageIndex)i].Dictionary.Clone();
            page.Set(PdfName.Resources, resources);
            document.SetObject(document.Pages[(PdfPageIndex)i].Id!.Value, page);
        }

        using var extracted = Extract(document, 0, 1);

        FontId(extracted, 0).Should().NotBe(FontId(extracted, 1));
        var second = (PdfDictionary)extracted.GetObject(FontId(extracted, 1));
        ((PdfStream)second.Get(PdfName.Get("FontFile2"))!).GetRawBytes().ToArray().Should().Equal("wxyz"u8.ToArray());
    }

    [Fact]
    public void A_reference_with_no_source_is_not_merged_with_one_that_reads_an_object()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ExtGState << /G 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ExtGState << /G 6 0 R >> >> >>",
            "<< /F 7 0 R >>",
            "<< /F 7 0 R >>",
            "<< /K 1 >>");
        var caller = new PdfDictionary();
        caller.Set(PdfName.Get("F"), new PdfReference(new PdfObjectId(7)));
        document.SetObject(new PdfObjectId(6), caller);

        using var extracted = Extract(document, 0, 1);

        var first = (PdfDictionary)extracted.GetObject(Resource(extracted, 0, PdfName.Get("ExtGState"), "G"));
        var second = (PdfDictionary)extracted.GetObject(Resource(extracted, 1, PdfName.Get("ExtGState"), "G"));
        first.ContainsKey(PdfName.Get("F")).Should().BeTrue("the file's reference reads object 7");
        second.ContainsKey(PdfName.Get("F")).Should().BeFalse("the caller's names nothing");
    }

    [Fact]
    public void A_page_object_the_tree_lists_twice_is_copied_once_from_a_part()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), Indexes(0, 1))).Should().Throw<ArgumentException>().WithParameterName("indexes");

        using var extracted = Extract(document, 1);
        extracted.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_page_not_copied_is_counted_once_however_often_it_is_named()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /P 4 0 R /Q 4 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var result = document.Pages.Extract(new MemoryStream(), Indexes(0));

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PageReferenceDropped)
            .Which.Message.Should().StartWith("1 page ");
    }

    [Fact]
    public void A_kid_that_is_no_page_is_still_an_object_a_resource_can_name()
    {
        // Object 4, an array a damaged tree names as a kid, stands for a blank page; a resource names it all the same.
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C 4 0 R >> >> >>",
            "[/Pattern /DeviceRGB]");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, Indexes(0));
        using var extracted = new PdfReader().Open(output.ToArray());

        extracted.Pages[(PdfPageIndex)0].Resources!.GetDictionary(PdfName.Get("ColorSpace"))!.ContainsKey(PdfName.Get("C")).Should().BeTrue();
        result.Report.Count(PdfOperationCode.PageReferenceDropped).Should().Be(0);
    }

    [Fact]
    public void Layers_named_alike_stay_two_layers()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /P 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /P 6 0 R >> >> >>",
            "<< /Type /OCG /Name (Layer 1) >>",
            "<< /Type /OCG /Name (Layer 1) >>");

        using var extracted = Extract(document, 0, 1);

        Resource(extracted, 0, PdfName.Get("Properties"), "P").Should().NotBe(Resource(extracted, 1, PdfName.Get("Properties"), "P"));
    }

    [Fact]
    public void A_profile_past_the_bound_is_keyed_as_encoded()
    {
        var profile = new byte[StructuralKeys.MaxProfileLength + 1];
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 5 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 6 0 R] >> >> >>");
        builder.Stream(5, "/N 3", profile);
        builder.Stream(6, "/N 3 /Filter /FlateDecode", Deflate(profile));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        ProfileId(extracted, 0).Should().NotBe(ProfileId(extracted, 1), "the first is not decoded to be keyed");
    }

    [Fact]
    public void A_profile_at_the_bound_is_decoded_to_be_keyed()
    {
        var profile = new byte[StructuralKeys.MaxProfileLength];
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 5 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 6 0 R] >> >> >>");
        builder.Stream(5, "/N 3", profile);
        builder.Stream(6, "/N 3 /Filter /FlateDecode", Deflate(profile));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        ProfileId(extracted, 0).Should().Be(ProfileId(extracted, 1), "a profile of the bound's length is decoded");
    }

    [Fact]
    public void A_profile_whose_decoding_a_guard_stops_is_keyed_as_encoded()
    {
        var profile = Encoding.ASCII.GetBytes(new string('p', 200));
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 5 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 6 0 R] >> >> >>");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Deflate(profile));
        builder.Stream(6, "/N 3 /Filter [/FlateDecode]", Deflate(profile));
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = new PdfReaderLimits { MaxDecodedStreamLength = 100 } };
        using var document = new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        ProfileId(extracted, 0).Should().NotBe(ProfileId(extracted, 1), "neither is decoded whole, and they are written apart");
    }

    [Fact]
    public void A_profile_a_bound_cuts_short_is_keyed_as_encoded()
    {
        var profile = Encoding.ASCII.GetBytes(new string('p', 200));
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 5 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 6 0 R] >> >> >>");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Deflate(profile));
        builder.Stream(6, "/N 3 /Filter [/FlateDecode]", Deflate(profile));
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxDecodedStreamLength = 100 } };
        using var document = new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        ProfileId(extracted, 0).Should().NotBe(ProfileId(extracted, 1), "what a bound cut short is not a profile's bytes");
    }

    [Fact]
    public void A_profile_whose_filters_a_bound_stops_is_keyed_as_encoded()
    {
        // Two Flate filters and a bound of one: the first decodes, the second is left, and what comes back is the data
        // the second filter would decode — which the second page's profile holds as its own, unfiltered.
        var once = Deflate(Encoding.ASCII.GetBytes(new string('p', 200)));
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 5 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 6 0 R] >> >> >>");
        builder.Stream(5, "/N 3 /Filter [/FlateDecode /FlateDecode]", Deflate(once));
        builder.Stream(6, "/N 3", once);
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxFilterChainLength = 1 } };
        using var document = new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        ProfileId(extracted, 0).Should().NotBe(ProfileId(extracted, 1), "data a filter was left to decode is not a profile's bytes");
    }

    [Fact]
    public void A_profile_under_a_filter_the_reader_does_not_decode_is_keyed_as_encoded()
    {
        var profile = Encoding.ASCII.GetBytes(new string('p', 200));
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 5 0 R] >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /C [/ICCBased 6 0 R] >> >> >>");
        builder.Stream(5, "/N 3 /Filter /Unknown", profile);
        builder.Stream(6, "/N 3", profile);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        ProfileId(extracted, 0).Should().NotBe(ProfileId(extracted, 1), "data left encoded is not a profile's bytes");
    }

    [Fact]
    public void A_kid_the_reader_takes_for_a_page_is_written_as_one()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Font /Parent 2 0 R >>");

        using var extracted = Extract(document, 0);

        extracted.Pages[(PdfPageIndex)0].Dictionary.GetName(PdfName.Type).Should().Be(PdfName.Page);
    }

    [Fact]
    public void A_reference_to_a_node_of_the_tree_or_to_the_catalog_is_written_as_nothing()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /P << /Tree 2 0 R /Root 1 0 R >> >> >> >>");

        using var extracted = Extract(document, 0);

        var properties = Properties(extracted, 0).GetDictionary(PdfName.Get("P"))!;
        properties.Get(PdfName.Get("Tree")).Should().BeNull();
        properties.Get(PdfName.Get("Root")).Should().BeNull();
    }

    [Fact]
    public void The_beads_of_a_page_are_left_out_of_its_copy()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /B [4 0 R] >>",
            "<< /T 5 0 R /N 4 0 R /V 4 0 R /P 3 0 R /R [0 0 1 1] >>",
            "<< /F 4 0 R >>");

        using var extracted = Extract(document, 0);

        extracted.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Get("B")).Should().BeFalse();
    }

    [Fact]
    public void Forms_alike_that_name_two_layers_alike_stay_two_forms()
    {
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /X 5 0 R >> >> >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /X 6 0 R >> >> >>");
        builder.WithObject(7, "<< /Type /OCG /Name (Layer) >>");
        builder.WithObject(8, "<< /Type /OCG /Name (Layer) >>");
        builder.Stream(5, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /OC 7 0 R", "0 0 m");
        builder.Stream(6, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /OC 8 0 R", "0 0 m");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        XObjectId(extracted, 0).Should().NotBe(XObjectId(extracted, 1), "each form shows its own layer");
    }

    [Fact]
    public void Forms_alike_that_name_two_pages_alike_stay_two_forms()
    {
        // The pages carry no /Parent, so nothing but their being pages keeps them, and what names them, from a key.
        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] /Resources << /XObject << /X 5 0 R /Y 6 0 R >> >> >>",
            "<< /Type /Page >>",
            "<< /Type /Page >>");
        builder.Stream(5, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Ref 3 0 R", "0 0 m");
        builder.Stream(6, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Ref 4 0 R", "0 0 m");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0, 1);

        Resource(extracted, 0, PdfName.XObject, "X").Should().NotBe(Resource(extracted, 0, PdfName.XObject, "Y"));
    }

    [Fact]
    public void A_reference_to_a_kid_the_file_lacks_is_not_a_page_dropped()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 9 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /P << /Missing 9 0 R >> >> >> >>");

        var result = document.Pages.Extract(new MemoryStream(), Indexes(0));

        result.Report.Count(PdfOperationCode.PageReferenceDropped).Should().Be(0);
    }

    [Fact]
    public void An_object_named_many_times_in_one_value_is_keyed_once()
    {
        // A thousand references to one profile of 256 KB: keyed again at each, it would be decoded a thousand times.
        var profile = new byte[256 * 1024];
        var references = new StringBuilder();

        for (var i = 0; i < 1000; i++)
        {
            references.Append("5 0 R ");
        }

        var builder = Builder(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /P 4 0 R >> >> >>",
            $"[{references}]");
        builder.Stream(5, "/N 3 /Filter /FlateDecode", Deflate(profile));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = document.Pages.Extract(new MemoryStream(), Indexes(0));

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(50L * profile.Length);
    }

    [Fact]
    public void Values_alike_that_name_two_missing_objects_stay_two_values()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ColorSpace << /A 4 0 R /B 5 0 R >> >> >>",
            "[/Indexed /DeviceRGB 1 8 0 R]",
            "[/Indexed /DeviceRGB 1 9 0 R]");

        using var extracted = Extract(document, 0);

        Resource(extracted, 0, PdfName.Get("ColorSpace"), "A").Should().NotBe(Resource(extracted, 0, PdfName.Get("ColorSpace"), "B"));
    }

    [Fact]
    public void Values_alike_that_name_a_node_with_no_page_stay_two_values()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ExtGState << /A 5 0 R /B 6 0 R >> >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            "<< /Type /ExtGState /X 4 0 R >>",
            "<< /Type /ExtGState /X 4 0 R >>");

        using var extracted = Extract(document, 0);

        Resource(extracted, 0, PdfName.Get("ExtGState"), "A").Should().NotBe(Resource(extracted, 0, PdfName.Get("ExtGState"), "B"));
    }

    private static PdfPageIndex[] Indexes(params int[] values)
    {
        var indexes = new PdfPageIndex[values.Length];

        for (var i = 0; i < values.Length; i++)
        {
            indexes[i] = (PdfPageIndex)values[i];
        }

        return indexes;
    }

    private static int[] Range(int count) => [.. Enumerable.Range(0, count)];

    /// <summary>A document of <paramref name="count"/> pages, each with a content stream naming it and one font, under one node.</summary>
    private static PdfDocument Pages(int count, char mark = 'a')
    {
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder();

        for (var i = 0; i < count; i++)
        {
            kids.Append(4 + (2 * i)).Append(" 0 R ");
        }

        builder.WithObject(1, Catalog);
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {count} /MediaBox [0 0 10 10] /Resources << /Font << /F1 3 0 R >> >> >>");
        builder.WithObject(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        for (var i = 0; i < count; i++)
        {
            builder.WithObject(4 + (2 * i), $"<< /Type /Page /Parent 2 0 R /Contents {5 + (2 * i)} 0 R >>");
            builder.Stream(5 + (2 * i), string.Empty, $"{mark}{i}");
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>The content of each page, the mark <see cref="Pages"/> gave it.</summary>
    private static List<string> Marks(PdfDocument document)
    {
        var marks = new List<string>();

        foreach (var page in document.Pages)
        {
            marks.Add(Encoding.ASCII.GetString(((PdfStream)page.Dictionary.Get(PdfName.Contents)!).GetRawBytes().Span));
        }

        return marks;
    }

    private static PdfObjectId FontId(PdfDocument document, int page) => Resource(document, page, PdfName.Font, "F1");

    private static PdfObjectId XObjectId(PdfDocument document, int page) => Resource(document, page, PdfName.XObject, "X");

    private static PdfObjectId ProfileId(PdfDocument document, int page) =>
        ((PdfReference)document.Pages[(PdfPageIndex)page].Resources!.GetDictionary(PdfName.Get("ColorSpace"))!.GetArray(PdfName.Get("C"))![1]).Id;

    private static PdfDictionary Properties(PdfDocument document, int page) =>
        document.Pages[(PdfPageIndex)page].Resources!.GetDictionary(PdfName.Get("Properties"))!;

    private static PdfObjectId Resource(PdfDocument document, int page, PdfName kind, string name) =>
        ((PdfReference)document.Pages[(PdfPageIndex)page].Resources!.GetDictionary(kind)!.GetRaw(PdfName.Get(name))!).Id;

    private static PdfDocument Extract(PdfDocument document, params int[] indexes)
    {
        var output = new MemoryStream();
        _ = document.Pages.Extract(output, Indexes(indexes));
        return new PdfReader().Open(output.ToArray());
    }

    private static PdfDocument Merge(params PageAssemblyWriter.Part[] parts)
    {
        var output = new MemoryStream();
        _ = PageAssemblyWriter.Write(parts, output, null, default);
        return new PdfReader().Open(output.ToArray());
    }

    private static TestPdfBuilder Builder(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return builder;
    }

    private static PdfDocument Open(params string[] bodies) => new PdfReader().Open(Builder(bodies).BuildClassic(rootNumber: 1));

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Reports on the calling thread, so that every report is in the list when the call returns.</summary>
    private sealed class SynchronousProgress(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }
}
