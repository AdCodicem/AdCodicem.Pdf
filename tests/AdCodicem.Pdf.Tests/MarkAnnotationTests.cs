using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>Marks seen on paper or on the screen alone (<see cref="PdfMark.Visibility"/>) where they are annotations: what is written, where, and that a stamper finds, replaces and removes them as any mark.</summary>
public sealed class MarkAnnotationTests
{
    /// <summary>A structure of one paragraph, on the first page.</summary>
    private const string Structured = "/Lang (en) /MarkInfo << /Marked true >> /StructTreeRoot 50 0 R";

    private const PdfAnnotationFlags Kept = PdfAnnotationFlags.ReadOnly | PdfAnnotationFlags.Locked;

    private static readonly PdfFontRegistry Fonts = new(fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)));
    private static readonly PdfStamper Stamper = new(Fonts);
    private static readonly PdfStamper Keeping = new(Fonts, options => options.RefuseReplacement());
    private static readonly PdfTextStyle Embedded = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Noto Sans").Build();

    public static TheoryData<string, PdfVisibility, PdfSaveMode> Marks => new MatrixTheoryData<string, PdfVisibility, PdfSaveMode>(
        ["stamp", "lines", "exhibit", "bates"], [PdfVisibility.OnlyWhenPrinted, PdfVisibility.OnlyOnScreen], [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental]);

    [Theory]
    [MemberData(nameof(Marks))]
    public void A_mark_is_an_annotation_that_leaves_the_pages_content_as_it_is(string kind, PdfVisibility visibility, PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(2));
        var content = document.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Contents);
        Put(Stamper, document, kind, visibility);
        Stamper.Find(document).Should().ContainSingle().Which.Pages.Should().HaveCount(2);

        using var saved = Reopened(document, mode);

        saved.Diagnostics.Should().BeEmpty();
        saved.Catalog!.ContainsKey(LayerKeys.OCProperties).Should().BeFalse();
        var page = saved.Pages[(PdfPageIndex)1];
        page.Dictionary.GetRaw(PdfName.Contents).Should().BeOfType(content!.GetType());
        var annotation = saved.Annotations.OnPage((PdfPageIndex)1).Should().ContainSingle().Subject;
        annotation.Subtype.Should().Be(PdfAnnotationSubtype.Watermark);
        annotation.Area.Should().Be(page.CropBox);
        annotation.Flags.Should().Be(Kept | (visibility == PdfVisibility.OnlyWhenPrinted ? PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView : PdfAnnotationFlags.None));
        annotation.Contents.Should().BeNull("nothing reads a page without a structure aloud from it");
        AppearanceOf(saved, 1).Should().Contain("ET").And.NotContain("BDC", "an annotation says itself what it is");

        var mark = Stamper.Find(saved).Should().ContainSingle().Subject;
        mark.Pages.Should().HaveCount(2);
        Stamper.Remove(saved, mark.Id).Should().Be(2);
        Stamper.Find(saved).Should().BeEmpty();
        using var plain = Reopened(saved, mode);
        plain.Pages.Should().OnlyContain(left => !left.Dictionary.ContainsKey(AnnotationKeys.Annots) && !left.Dictionary.ContainsKey(PageMarks.Key));
    }

    [Fact]
    public void A_page_keeps_the_marks_of_other_names()
    {
        using var document = Open(ImposedDocument.Of(1));
        Put(Stamper, document, "stamp", PdfVisibility.OnlyWhenPrinted);
        Put(Stamper, document, "bates", PdfVisibility.OnlyOnScreen);
        using var saved = Reopened(document);

        Stamper.Remove(saved, PdfMarkId.Stamp).Should().Be(1);

        Stamper.Find(saved).Should().ContainSingle().Which.Id.Should().Be(PdfMarkId.Bates);
        using var again = Reopened(saved);
        Stamper.Find(again).Should().ContainSingle();
        Stamper.Remove(again, PdfMarkId.Bates).Should().Be(1);
    }

    [Fact]
    public void A_mark_goes_with_its_page_into_another_document()
    {
        using var document = Open(ImposedDocument.Of(2));
        Put(Stamper, document, "stamp", PdfVisibility.OnlyWhenPrinted);
        using var stamped = Reopened(document);
        using var output = new MemoryStream();
        var assembler = new PdfAssembler();
        _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromDocument(stamped), PdfAssemblyPart.FromDocument(stamped)]), output);

        using var assembled = Open(output.ToArray());

        Stamper.Find(assembled).Should().ContainSingle().Which.Pages.Should().HaveCount(4);
        Stamper.Remove(assembled, PdfMarkId.Stamp).Should().Be(4);
        assembled.Annotations.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mark_in_a_layer_taken_out_goes_with_it_or_stays_a_mark(bool isFlattened)
    {
        using var document = Open(ImposedDocument.Of(2));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("Copy").OnlyWhenPrinted().InLayer("Office").Build());
        using var saved = Reopened(document);

        if (isFlattened)
        {
            saved.Layers.Flatten(PdfLayerEvent.Print);
        }
        else
        {
            saved.Layers.Remove(saved.Layers.Single());
        }

        using var taken = Reopened(saved);
        taken.Layers.Should().BeEmpty();
        Stamper.Find(taken).Should().HaveCount(isFlattened ? 1 : 0);
        Stamper.Remove(taken, PdfMarkId.Stamp).Should().Be(isFlattened ? 2 : 0);
        taken.Annotations.Should().BeEmpty();
    }

    [Fact]
    public void A_file_older_than_the_annotation_is_written_as_its_version()
    {
        var file = ImposedDocument.Of(1);
        "4"u8.CopyTo(file.AsSpan("%PDF-1.".Length));
        using var document = Open(file);
        Put(Stamper, document, "stamp", PdfVisibility.OnlyWhenPrinted);
        using var output = new MemoryStream();

        document.Save(output).Version.ToString().Should().Be("1.6");
    }

    [Theory]
    [InlineData("stamp")]
    [InlineData("lines")]
    [InlineData("exhibit")]
    [InlineData("bates")]
    public void A_mark_taken_back_before_a_save_leaves_the_document_as_it_was(string kind)
    {
        using var document = Open(ImposedDocument.Of(2));
        var plain = Bytes(document);
        Put(Stamper, document, kind, PdfVisibility.OnlyWhenPrinted);

        Stamper.Remove(document, Stamper.Find(document)[0].Id).Should().Be(2);

        Stamper.Find(document).Should().BeEmpty();
        document.PendingReport.Entries.Should().BeEmpty();
        Bytes(document).Should().Equal(plain);
    }

    [Theory]
    [InlineData(PdfVisibility.OnlyWhenPrinted, PdfVisibility.OnlyOnScreen)]
    [InlineData(PdfVisibility.OnlyWhenPrinted, PdfVisibility.EverywhereAlike)]
    [InlineData(PdfVisibility.EverywhereAlike, PdfVisibility.OnlyWhenPrinted)]
    public void A_mark_takes_the_place_of_the_one_of_its_name_whatever_the_form_of_either(PdfVisibility first, PdfVisibility second)
    {
        using var document = Open(ImposedDocument.Of(3));
        Put(Stamper, document, "stamp", first);
        using var saved = Reopened(document);

        FluentActions.Invoking(() => Put(Keeping, saved, "stamp", second)).Should().Throw<InvalidOperationException>().WithMessage("*index 0*");
        (saved.Changes?.IsEmpty ?? true).Should().BeTrue();

        // Page by page, as a caller that says something else on each does.
        foreach (var page in (ReadOnlySpan<int>)[0, 1, 2])
        {
            Stamper.Stamp(saved, PdfStamp.CreateBuilder().Line("SECOND").OnPages(page).Build() with { Visibility = second });
        }

        using var again = Reopened(saved);
        Stamper.Find(again).Should().ContainSingle().Which.Pages.Should().HaveCount(3);
        again.Annotations.Should().HaveCount(second == PdfVisibility.EverywhereAlike ? 0 : 3);
        (again.Pages[(PdfPageIndex)2].Dictionary.GetRaw(PdfName.Contents) is PdfArray).Should().Be(second == PdfVisibility.EverywhereAlike);
        Stamper.Remove(again, PdfMarkId.Stamp).Should().Be(3);
        Stamper.Find(again).Should().BeEmpty();
    }

    [Fact]
    public void A_page_number_printed_only_is_that_of_the_page_where_it_ends_up()
    {
        using var document = Open(ImposedDocument.Of(3, "/PageLabels << /Nums [0 << /S /D >>] >>"));
        var numbers = PdfHeaderFooter.CreateBuilder().Footer(line => line.Center("{page}/{pages}")).OnlyWhenPrinted().Build();
        Stamper.Stamp(document, numbers);

        document.Pages.Move((PdfPageIndex)2, (PdfPageIndex)0);
        document.Pages.RemoveAt((PdfPageIndex)1);

        using var saved = Reopened(document);
        using var expected = Open(ImposedDocument.Of(2, "/PageLabels << /Nums [0 << /S /D >>] >>"));
        Stamper.Stamp(expected, numbers);
        using var same = Reopened(expected);
        AppearanceOf(same, 0).Should().NotBe(AppearanceOf(same, 1));
        AppearanceOf(saved, 0).Should().Be(AppearanceOf(same, 0));
        AppearanceOf(saved, 1).Should().Be(AppearanceOf(same, 1));
        saved.Annotations.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_mark_covers_the_page_as_it_is_saved(PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(1));
        Put(Stamper, document, "lines", PdfVisibility.OnlyWhenPrinted);
        document.Pages.Rotate(default, PdfPageRotation.Clockwise90);
        document.Pages.FlattenRotation();
        document.Pages.Crop(PdfCropArea.Rectangle(new PdfRectangle(10, 20, 150, 120)));

        using var expected = Open(ImposedDocument.Of(1));
        expected.Pages.Rotate(default, PdfPageRotation.Clockwise90);
        expected.Pages.FlattenRotation();
        expected.Pages.Crop(PdfCropArea.Rectangle(new PdfRectangle(10, 20, 150, 120)));
        Put(Stamper, expected, "lines", PdfVisibility.OnlyWhenPrinted);

        using var saved = Reopened(document, mode);
        using var same = Reopened(expected, mode);
        saved.Annotations.Single().Area.Should().Be(saved.Pages[default].CropBox);
        AppearanceOf(saved, 0).Should().Be(AppearanceOf(same, 0));
        FormOf(saved, 0).Dictionary.ContainsKey(PdfName.Get("Matrix")).Should().BeFalse();
    }

    [Theory]
    [InlineData("stamp", "COPY")]
    [InlineData("lines", "Header\rPage 1")]
    [InlineData("exhibit", "Exhibit 1\r1/2")]
    [InlineData("bates", "000001")]
    public void A_mark_of_a_tagged_document_has_its_place_there_and_is_read_aloud(string kind, string said)
    {
        using var document = Open(StampConformanceTests.Claiming(StampConformanceTests.UA1, 3, Structured, pages: 2));
        AddStructure(document);
        Put(Stamper, document, kind, PdfVisibility.OnlyWhenPrinted, Embedded);

        using var saved = Reopened(document);
        saved.Claims.Read().Claims.PdfUAPart.Should().Be(1);
        saved.Annotations.OnPage(default).Should().ContainSingle().Which.Contents.Should().Be(said);
        saved.Pages[default].Dictionary.GetName(PdfName.Get("Tabs"))!.Value.Should().Be("S");
        ElementsOf(saved).Should().Equal("P", "Annot", "Annot");

        Stamper.Remove(saved, Stamper.Find(saved)[0].Id).Should().Be(2);
        ElementsOf(saved).Should().Equal("P");
        Stamper.Remove(document, Stamper.Find(document)[0].Id).Should().Be(2);
        ElementsOf(document).Should().Equal("P");
    }

    /// <summary>The library gives a mark that is an annotation its text: no one wrote it, and nothing is lost with it (#1496).</summary>
    [Fact]
    public void The_text_a_mark_is_read_aloud_by_is_not_reported_lost_where_it_is_flattened()
    {
        using var document = Open(StampConformanceTests.Claiming(StampConformanceTests.UA1, 3, Structured));
        AddStructure(document);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(20, 20, canvas => canvas.Content.Rectangle(0, 0, 20, 20).Fill()).KnownAs("seal").OnlyWhenPrinted().Build());
        using var saved = Reopened(document);

        new PdfAnnotator(Fonts).Flatten(saved).Should().Be(1);

        saved.PendingReport.Entries.Should().NotContain(static entry => entry.Code == PdfOperationCode.FlattenContentsLost);
    }

    [Fact]
    public void A_mark_without_a_text_is_read_aloud_by_its_name()
    {
        using var document = Open(StampConformanceTests.Claiming(StampConformanceTests.UA1, 3, Structured));
        AddStructure(document);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(20, 20, canvas => canvas.Content.Rectangle(0, 0, 20, 20).Fill()).KnownAs("seal").OnlyWhenPrinted().Build());

        using var saved = Reopened(document);

        saved.Annotations.Single().Contents.Should().Be("seal");
        saved.Claims.Read().Any.Should().BeTrue();
    }

    [Fact]
    public void A_mark_in_a_layer_is_an_annotation_in_that_layer()
    {
        using var document = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").InLayer("Mentions").OnlyWhenPrinted().Build());

        using var saved = Reopened(document);
        saved.Annotations.Single().Layer.Should().Be("Mentions");
        saved.Layers.Should().ContainSingle();
        Stamper.Remove(saved, PdfMarkId.Stamp);
        saved.Layers.Should().BeEmpty("the layer came with the mark");
    }

    [Fact]
    public void A_mark_asked_under_the_page_is_in_a_layer_which_an_annotation_never_is()
    {
        using var document = Open(ImposedDocument.Of(1));

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Under().OnlyWhenPrinted().Build());

        document.Layers.Should().ContainSingle().Which.Name.Should().Be("Printed only");
        document.Annotations.Should().BeEmpty();
    }

    [Theory]
    [InlineData(StampConformanceTests.A1, "*PDF/A-1b*ISO 19005-1, 6.5.2 and 6.5.3*EverywhereAlike*", false)]
    [InlineData(StampConformanceTests.A2, "*PDF/A-2b*ISO 19005-2, 6.3.2*EverywhereAlike*", false)]
    [InlineData(StampConformanceTests.UA1, "*PDF/UA-1*ISO 14289-1, 7.18.1*", false)]
    [InlineData(StampConformanceTests.A4, "", true)]
    public void A_claim_is_kept_by_a_refusal_or_by_a_layer_or_taken_out(string claim, string refusal, bool isLayer)
    {
        using var document = Open(StampConformanceTests.Claiming(claim, 3));

        if (isLayer)
        {
            Put(Stamper, document, "stamp", PdfVisibility.OnlyWhenPrinted, Embedded);
            document.Layers.Should().ContainSingle();
            document.PendingReport.Entries.Should().BeEmpty();
            using var kept = Reopened(document);
            kept.Claims.Read().Any.Should().BeTrue();
            return;
        }

        foreach (var kind in (ReadOnlySpan<string>)["stamp", "lines", "exhibit", "bates"])
        {
            FluentActions.Invoking(() => Put(Stamper, document, kind, PdfVisibility.OnlyWhenPrinted, Embedded)).Should().Throw<PdfConformanceException>().WithMessage(refusal);
            (document.Changes?.IsEmpty ?? true).Should().BeTrue();
        }

        Put(new PdfStamper(Fonts, options => options.RemoveBrokenClaims()), document, "stamp", PdfVisibility.OnlyWhenPrinted, Embedded);
        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StampConformanceClaimRemoved);
        using var saved = Reopened(document);
        saved.Claims.Read().Any.Should().BeFalse();
        saved.Annotations.Should().ContainSingle();
    }

    /// <summary>PDF/A-1a has no <c>Annot</c>, which PDF/UA asks for: with the first claim gone, the element is what the second asks.</summary>
    [Theory]
    [InlineData("stamp")]
    [InlineData("lines")]
    [InlineData("exhibit")]
    [InlineData("bates")]
    public void The_element_is_what_the_claims_left_ask_for(string kind)
    {
        using var document = Open(StampConformanceTests.Claiming(
            "pdfaid:part=\"1\" pdfaid:conformance=\"A\" " + StampConformanceTests.UA1, 3, "/Lang (en) /MarkInfo << /Marked true >> /StructTreeRoot << /Type /StructTreeRoot >>"));

        Put(new PdfStamper(Fonts, options => options.RemoveBrokenClaims()), document, kind, PdfVisibility.OnlyWhenPrinted, Embedded);

        document.PendingReport.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StampConformanceClaimRemoved);
        using var saved = Reopened(document);
        saved.Claims.Read().Claims.Should().Match<ConformanceClaims>(static claims => claims.PdfAPart == 0 && claims.PdfUAPart == 1);
        var root = saved.Catalog.GetDictionary(PdfName.StructTreeRoot);
        var first = root.GetRaw(PdfName.Get("K")).Resolved();

        while (first is PdfArray list)
        {
            first = list[0].Resolve();
        }

        first.AsDictionary().GetName(PdfName.Get("S")).Should().Be(PdfName.Get("Annot"));
    }

    [Theory]
    [InlineData(StampConformanceTests.UA1, PdfMarkDepth.Over, true)]
    [InlineData(StampConformanceTests.UA2, PdfMarkDepth.Over, true)]
    [InlineData(StampConformanceTests.UA1, PdfMarkDepth.Under, false)]
    [InlineData(StampConformanceTests.UA2, PdfMarkDepth.Under, false)]
    [InlineData(StampConformanceTests.A4 + " " + StampConformanceTests.UA2, PdfMarkDepth.Over, false)]
    public void PdfUA_takes_a_mark_over_the_page_alone(string claim, PdfMarkDepth depth, bool isTaken)
    {
        using var document = Open(StampConformanceTests.Claiming(claim, 3, "/Lang (en) /MarkInfo << /Marked true >> /StructTreeRoot << /Type /StructTreeRoot >>"));
        var stamp = PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).OnlyOnScreen().Build() with { Depth = depth };

        var put = () => Stamper.Stamp(document, stamp);

        if (isTaken)
        {
            put.Should().NotThrow();
            document.Annotations.Should().ContainSingle();
        }
        else
        {
            put.Should().Throw<PdfConformanceException>();
            (document.Changes?.IsEmpty ?? true).Should().BeTrue();
        }
    }

    [Fact]
    public void A_mark_the_structure_takes_no_place_for_changes_nothing()
    {
        // The structure is the page.
        using var document = Open(ImposedDocument.Of([""], "/StructTreeRoot 10 0 R"));
        using var claiming = Open(StampConformanceTests.Claiming(StampConformanceTests.UA1, 3, "/Lang (en) /StructTreeRoot 10 0 R"));

        FluentActions.Invoking(() => Stamper.Stamp(claiming, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).InLayer("Mentions").OnlyWhenPrinted().Build()))
            .Should().Throw<InvalidOperationException>();

        claiming.Layers.Should().BeEmpty();
        Stamper.Find(claiming).Should().BeEmpty();
        (claiming.Changes?.IsEmpty ?? true).Should().BeTrue();
    }

    [Fact]
    public void A_page_removed_takes_its_mark_with_it()
    {
        using var document = Open(ImposedDocument.Of(2));
        Put(Stamper, document, "stamp", PdfVisibility.OnlyWhenPrinted);

        document.Pages.RemoveAt(default(PdfPageIndex));

        Stamper.Find(document).Should().ContainSingle().Which.Pages.Should().ContainSingle();
        using var saved = Reopened(document, PdfSaveMode.Incremental);
        Enumerable.Range(1, 200).Count(number => saved.GetObject(new PdfObjectId(number)).AsDictionary().GetName(PdfName.Subtype)?.Value == "Watermark").Should().Be(1);
    }

    [Fact]
    public void An_exhibit_stamp_printed_only_is_put_again_with_its_separators()
    {
        using var document = Open(ImposedDocument.Of(2));
        var exhibit = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").InsertSeparators("Exhibit {piece}").OnlyWhenPrinted().Build();
        PdfPiece[] pieces = [new PdfPiece(PdfExhibitNumber.Create("7")) { Title = "The deed" }];
        _ = Stamper.Stamp(document, exhibit, pieces);
        using var saved = Reopened(document);
        saved.Pages.Should().HaveCount(3);
        AppearanceOf(saved, 0).Split("TJ").Should().HaveCount(3, "a separator has the piece and its title");

        var placed = Stamper.Stamp(saved, exhibit, [pieces[0] with { Pages = PdfPageSelection.Create(1) }]);

        placed.Should().ContainSingle().Which.Separator.Should().Be(default(PdfPageIndex));
        using var again = Reopened(saved);
        again.Pages.Should().HaveCount(3);
        again.Annotations.Should().HaveCount(2);
    }

    [Fact]
    public void A_mark_scaled_down_to_its_page_is_reported()
    {
        using var document = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(400, 400, canvas => canvas.Content.Rectangle(0, 0, 400, 400).Fill()).OnlyWhenPrinted().Build());
        using var output = new MemoryStream();

        var result = document.Save(output);

        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.MarkScaledDown);
    }

    [Theory]
    [InlineData("<< /Part /Suffix /Version 1 /Id (a) >>")]
    [InlineData("<< /Part /Annotation /Version 2 /Id (a) >>")]
    [InlineData("<< /Part /Annotation /Version 1 >>")]
    [InlineData("<< /Part /Annotation /Version 1 /Id () >>")]
    [InlineData("<< /Part /Annotation /Version 1 /Id (a) /Layers [1] >>")]
    [InlineData("<< /Part /Annotation /Version 1 /Id (a) /Layers true >>")]
    [InlineData("<< /Part /Annotation /Version 1 /Id 31 0 R >>")]
    [InlineData("32 0 R")]
    [InlineData("(a)")]
    public void An_annotation_that_says_otherwise_is_no_mark(string record)
    {
        using var document = Open(ImposedDocument.Of(["/ADCP_Marks true /Annots [30 0 R 1 << >>]"], more: file => file
            .WithObject(30, $"<< /Subtype /Watermark /ADCP_Marks {record} >>").WithObject(31, "(a)").WithObject(32, "<< /Part /Annotation /Version 1 /Id (a) >>")));
        using var known = Open(ImposedDocument.Of(["/ADCP_Marks true /Annots [30 0 R]"], more: file => file.WithObject(30, "<< /Subtype /Watermark /ADCP_Marks << /Part /Annotation /Version 1 /Id (a) >> >>")));

        Stamper.Find(document).Should().BeEmpty();
        Stamper.Remove(document, (PdfMarkId)"a").Should().Be(0);
        Stamper.Find(known).Should().ContainSingle();
    }

    /// <summary>One list of annotations all the pages name: looked for once, and held by the document once for each page only where a limit lets it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_list_of_annotations_the_pages_share_is_not_copied_past_a_limit(bool isMarked)
    {
        const int Pages = 200;
        const int Annotations = 1_000;
        var record = isMarked ? "/ADCP_Marks << /Part /Annotation /Version 1 /Id (stamp) >>" : "";
        var file = ImposedDocument.Of([.. Enumerable.Repeat("/ADCP_Marks true /Annots 5 0 R", Pages)], more: file => file
            .WithObject(5, $"[{string.Concat(Enumerable.Repeat("6 0 R ", Annotations))} 7 0 R]").WithObject(6, "<< /Subtype /Text >>").WithObject(7, $"<< /Subtype /Watermark {record} >>"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } }).Open(file);

        FluentActions.Invoking(() => Put(Stamper, document, "stamp", PdfVisibility.OnlyWhenPrinted)).Should().Throw<PdfLimitExceededException>();
        (document.Changes?.IsEmpty ?? true).Should().BeTrue();

        var remove = () => Stamper.Remove(document, PdfMarkId.Stamp);

        if (isMarked)
        {
            remove.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            remove().Should().Be(0);
            Stamper.Find(document).Should().BeEmpty();
        }

        using var lifted = Open(file);
        Put(Stamper, lifted, "stamp", PdfVisibility.OnlyWhenPrinted);
        lifted.Annotations.Should().HaveCount(Pages * (isMarked ? 2 : 3), "one listed again on its page is one");
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_mark_of_one_page_stays_out_of_the_list_another_shares(PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(["/Annots 5 0 R", "/Annots 5 0 R"], more: file => file.WithObject(5, "[6 0 R]").WithObject(6, "<< /Subtype /Text /Rect [0 0 9 9] >>")));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(1).OnlyWhenPrinted().Build());

        using var saved = Reopened(document, mode);
        saved.Annotations.OnPage(default).Should().ContainSingle();
        saved.Annotations.OnPage((PdfPageIndex)1).Should().HaveCount(2);
        Stamper.Remove(saved, PdfMarkId.Stamp).Should().Be(1);
        saved.Annotations.Should().HaveCount(2);
    }

    /// <summary>A certified document that lets its reader annotate takes such a mark, and no other: what was signed stays as it is, the page's content included.</summary>
    [Theory]
    [InlineData(3, PdfVisibility.OnlyWhenPrinted, "", true)]
    [InlineData(3, PdfVisibility.OnlyWhenPrinted, "/MarkInfo << /Marked true >> /StructTreeRoot << /Type /StructTreeRoot >>", true)]
    [InlineData(3, PdfVisibility.EverywhereAlike, "", false)]
    [InlineData(2, PdfVisibility.OnlyWhenPrinted, "", false)]
    public void A_mark_is_an_annotation_to_a_certified_document(int permission, PdfVisibility visibility, string structure, bool isAllowed)
    {
        var unsigned = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] /SigFlags 3 >> /Perms << /DocMDP 5 0 R >> " + structure)
            .WithObject(5, SignedFiles.Dictionary(entries: $"/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P {permission} /V /1.2 >> >>]"))
            .BuildClassic(1);
        var file = SignedFiles.Cover(unsigned, unsigned.Length);
        using var document = Open(file);
        Put(Stamper, document, "stamp", visibility);

        var save = () => Bytes(document, PdfSaveMode.Incremental);

        if (isAllowed)
        {
            var saved = save();
            saved.AsSpan(0, file.Length).SequenceEqual(file).Should().BeTrue();
            using var stamped = Open(saved);
            Stamper.Find(stamped).Should().ContainSingle();
            Stamper.Remove(stamped, PdfMarkId.Stamp).Should().Be(1);
            Stamper.Find(stamped).Should().BeEmpty();
        }
        else
        {
            save.Should().Throw<PdfSignatureInvalidationException>();
        }
    }

    /// <summary>A document tagged with a mark of the library's, then certified to take annotations: its structure is as signed once the mark is taken out, and the certification holds.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_mark_leaves_a_certified_document_with_its_structure(bool isReplaced)
    {
        var file = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] /SigFlags 3 >> /Perms << /DocMDP 5 0 R >> /StructTreeRoot 50 0 R /MarkInfo << /Marked true >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Annots [4 0 R 9 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P 3 /V /1.2 >> >>]"))
            .WithObject(9, "<< /Type /Annot /Subtype /Watermark /Rect [0 0 10 10] /F 100 /P 3 0 R /StructParent 0 /ADCP_Marks << /Version 1 /Part /Annotation /Id (a) /Layers [] >> >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 51 0 R] >> >>")
            .WithObject(51, "<< /Type /StructElem /S /Annot /P 50 0 R /K << /Type /OBJR /Obj 9 0 R /Pg 3 0 R >> >>")
            .BuildClassic(1);
        using var document = (PdfDocument)new PdfReader().Open(SignedFiles.Cover(file, file.Length));
        var stamper = new PdfStamper();

        if (isReplaced)
        {
            stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(5, 5, static canvas => canvas.Content.Rectangle(0, 0, 5, 5).Fill()).KnownAs("a").OnlyWhenPrinted().Build());
        }
        else
        {
            stamper.Remove(document, (PdfMarkId)"a").Should().Be(1);
        }

        foreach (var number in (int[])[1, 50, 51])
        {
            document.Changes!.TryGet(number, out _).Should().BeFalse();
        }

        var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.Incremental);

        using (saved)
        {
            result.Report.Entries.Select(static entry => entry.Code).Should().Equal(isReplaced
                ? [PdfOperationCode.AnnotateTagKept, PdfOperationCode.AnnotateTagOmitted, PdfOperationCode.ChangedAfterSignature]
                : [PdfOperationCode.AnnotateTagKept, PdfOperationCode.ChangedAfterSignature]);
            stamper.Find(saved).Should().HaveCount(isReplaced ? 1 : 0);
        }
    }

    private static void Put(PdfStamper stamper, PdfDocument document, string kind, PdfVisibility visibility, PdfTextStyle? style = null)
    {
        style ??= PdfTextStyle.Default;

        switch (kind)
        {
            case "stamp":
                stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(style).Build() with { Visibility = visibility });
                break;
            case "lines":
                stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Header(line => line.Center("Header")).Footer(line => line.Right("Page {page}")).StyledAs(style).Build() with { Visibility = visibility });
                break;
            case "exhibit":
                var exhibit = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").OnEveryPage().NumberPages("{piece-page}/{piece-pages}").StyledAs(style).Build() with { Visibility = visibility };
                _ = stamper.Stamp(document, exhibit, [new PdfPiece(PdfExhibitNumber.Create("1"))]);
                break;
            default:
                _ = stamper.Number(document, PdfBatesNumbering.CreateBuilder().StyledAs(style).Build() with { Visibility = visibility }, (PdfBatesNumber)1);
                break;
        }
    }

    private static void AddStructure(PdfDocument document)
    {
        var element = new PdfDictionary();
        element.Set(PdfName.Type, PdfName.Get("StructElem"));
        element.Set(PdfName.Get("S"), PdfName.Get("P"));
        var added = document.AddObject(element);
        var root = new PdfDictionary();
        root.Set(PdfName.Type, PdfName.StructTreeRoot);
        root.Set(PdfName.Get("K"), new PdfArray([added]));
        document.SetObject(new PdfObjectId(50), root);
        element = element.Clone();
        element.Set(PdfName.Get("P"), document.ReferenceTo(new PdfObjectId(50)));
        document.SetObject(added.Id, element);
    }

    private static List<string> ElementsOf(PdfDocument document) =>
        [.. document.Catalog.GetDictionary(PdfName.StructTreeRoot).GetArray(PdfName.Get("K"))!.Select(static kid => kid.AsDictionary().GetName(PdfName.Get("S"))!.Value)];

    private static PdfStream FormOf(PdfDocument document, int page) =>
        (PdfStream)document.Pages[(PdfPageIndex)page].Dictionary.GetArray(AnnotationKeys.Annots)![^1].AsDictionary().GetDictionary(AnnotationKeys.AP)!.Get(AnnotationKeys.N)!;

    /// <summary>Gives what the mark of a page draws: its form's content, and that of the forms it names.</summary>
    private static string AppearanceOf(PdfDocument document, int page)
    {
        var form = FormOf(document, page);
        var drawn = new StringBuilder(Encoding.Latin1.GetString(form.Decode().Span));

        foreach (var (_, inner) in form.Dictionary.GetDictionary(PdfName.Resources).GetDictionary(PdfName.Get("XObject")) ?? new PdfDictionary())
        {
            _ = drawn.Append(Encoding.Latin1.GetString(((PdfStream)inner.Resolve()).Decode().Span));
        }

        return drawn.ToString();
    }

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static byte[] Bytes(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return output.ToArray();
    }

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite) => Open(Bytes(document, mode));
}
