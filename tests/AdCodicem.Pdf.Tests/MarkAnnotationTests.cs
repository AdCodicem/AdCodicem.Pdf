using System.Text;
using System.Text.RegularExpressions;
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

    /// <summary>What tagged documents write of their structure, and what a page of theirs says of its order.</summary>
    public static TheoryData<string, string, string> Structures
    {
        get
        {
            const string Element = "<< /Type /StructElem /S /P /P 50 0 R /K 0 /Pg 10 0 R >>";
            var many = string.Concat(Enumerable.Range(0, 200).Select(static key => $"{key} 51 0 R "));
            return new()
            {
                { "a kid alone", "<< /Type /StructTreeRoot /K 51 0 R /ParentTree 52 0 R /ParentTreeNextKey 1 >>|" + Element + "|<< /Nums [0 [51 0 R]] >>", "" },
                { "no next key", "<< /Type /StructTreeRoot /K [51 0 R] /ParentTree 52 0 R >>|" + Element + "|<< /Nums [0 [51 0 R]] >>", "" },
                { "a next key behind", "<< /Type /StructTreeRoot /K [51 0 R] /ParentTree << /Nums [7 [51 0 R]] >> /ParentTreeNextKey 1 >>|" + Element + "|null", "" },
                { "a list that is an object", "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [0 [51 0 R]] >> >>|" + Element + "|[51 0 R]", "" },
                { "a document", "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Kids [52 0 R] >> >>|<< /Type /StructElem /S /Document /P 50 0 R >>|<< /Limits [0 0] /Nums [0 [51 0 R]] >>", "" },
                { "a leaf that is full", "<< /Type /StructTreeRoot /K 51 0 R /ParentTree 52 0 R >>|" + Element + "|<< /Nums [" + many + "] >>", "" },
                { "a full leaf below", "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Kids [52 0 R] >> >>|" + Element + "|<< /Limits [0 199] /Nums [" + many + "] >>", "" },
                { "nothing", "<< /Type /StructTreeRoot >>|null|null", "" },
                { "an order", "<< /Type /StructTreeRoot >>|null|null", "/Tabs /R" },
                { "annotations", "<< /Type /StructTreeRoot >>|null|null", "/Annots 53 0 R" },
            };
        }
    }

    /// <summary>A mark taken back before a save leaves nothing in the structure, however its file writes it, nor in the page, the report or the version.</summary>
    [Theory]
    [MemberData(nameof(Structures))]
    public void Marks_of_a_tagged_document_taken_back_before_a_save_leave_nothing(string shape, string objects, string page)
    {
        _ = shape;
        var parts = objects.Split('|');
        var file = Tagged(parts, page);

        foreach (var order in (string[][])[["a"], ["a", "b"], ["b", "a"]])
        {
            using var document = Open(file);

            foreach (var id in order.Order(StringComparer.Ordinal))
            {
                Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs(id).OnlyWhenPrinted().Build());
            }

            document.Changes!.Recorded.Should().Contain(static change => change.Id.Number == 50 || change.Id.Number == 51, "the structure has them");
            document.PendingReport.Entries.Should().NotBeEmpty();

            foreach (var id in order)
            {
                Stamper.Remove(document, (PdfMarkId)id).Should().Be(2);
            }

            document.Changes!.Recorded.Should().BeEmpty();
            document.Changes.IsEmpty.Should().BeTrue();
            document.Changes.Required().Should().BeNull();
            document.Changes.PageChanges.Should().Be(PageChanges.None);
            document.PendingReport.Entries.Should().BeEmpty();
        }
    }

    /// <summary>What another edit built on the place of a mark stays when the mark goes, in the structure and on the page.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_annotation_put_beside_a_mark_keeps_its_place_once_the_mark_is_taken_back(bool isLast)
    {
        using var document = Open(Tagged(["<< /Type /StructTreeRoot /K [51 0 R] /ParentTree 52 0 R /ParentTreeNextKey 1 >>", "<< /Type /StructElem /S /P /P 50 0 R /K 0 /Pg 10 0 R >>", "<< /Nums [0 [51 0 R]] >>"], ""));

        if (!isLast)
        {
            Highlight();
        }

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs("a").OnlyWhenPrinted().Build());

        if (isLast)
        {
            Highlight();
        }

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs("b").OnlyWhenPrinted().Build());
        Stamper.Remove(document, (PdfMarkId)"b").Should().Be(2);
        Stamper.Remove(document, (PdfMarkId)"a").Should().Be(2);

        using var saved = Reopened(document, PdfSaveMode.Incremental);
        ElementsOf(saved).Should().Equal("P", "Annot");
        var annotation = saved.Annotations.Should().ContainSingle().Subject;
        var key = ((PdfDictionary)saved.GetObject(annotation.Id!.Value)).GetInteger(PdfName.Get("StructParent"))!.Value;
        var root = saved.Catalog.GetDictionary(PdfName.StructTreeRoot)!;
        new ParentTree(saved, root.GetRaw(PdfName.Get("ParentTree"))).Find(key).AsDictionary().GetName(PdfName.Get("S"))!.Value.Should().Be("Annot");
        root.GetInteger(PdfName.Get("ParentTreeNextKey")).Should().BeGreaterThan((int)key);
        saved.Pages[default].Dictionary.GetName(PdfName.Get("Tabs"))!.Value.Should().Be("S");
        saved.Pages[(PdfPageIndex)1].Dictionary.ContainsKey(PdfName.Get("Tabs")).Should().BeFalse("the page has no annotation left");
        saved.Version!.Value.CompareTo(PdfVersion.Pdf14).Should().BePositive("an order of the annotations of a page is of PDF 1.5");
        document.PendingReport.Entries.Should().ContainSingle(static entry => entry.Code == PdfOperationCode.AnnotateTagAppended);

        void Highlight() => new PdfAnnotator().Add(document, default, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5)));
    }

    /// <summary>An order the caller gives a page, before a mark or after it, stays when the mark goes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_order_given_by_the_caller_stays_once_the_mark_is_taken_back(bool isBefore)
    {
        using var document = Open(Tagged(["<< /Type /StructTreeRoot >>", "null", "null"], ""));

        if (isBefore)
        {
            Order();
        }

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs("a").OnlyWhenPrinted().Build());

        if (!isBefore)
        {
            Order();
        }

        Stamper.Remove(document, (PdfMarkId)"a").Should().Be(2);

        using var saved = Reopened(document, PdfSaveMode.Incremental);
        saved.Pages[default].Dictionary.GetName(PdfName.Get("Tabs"))!.Value.Should().Be("W");
        saved.Pages[(PdfPageIndex)1].Dictionary.ContainsKey(PdfName.Get("Tabs")).Should().BeFalse();

        void Order()
        {
            var page = document.Pages[default];
            var changed = page.Dictionary.Clone();
            changed.Set(PdfName.Get("Tabs"), PdfName.Get("W"));
            document.SetObject(page.Id!.Value, changed);
        }
    }

    /// <summary>The order the page had comes back with the last mark, whatever became of its other annotations; one the caller replaced does not.</summary>
    [Theory]
    [InlineData(false, "W")]
    [InlineData(true, "S")]
    public void The_order_a_page_had_comes_back_though_its_annotations_changed(bool isReplaced, string expected)
    {
        using var document = Open(Tagged(["<< /Type /StructTreeRoot >>", "<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] >>", "null"], "/Annots [51 0 R] /Tabs /W"));
        var tabs = PdfName.Get("Tabs");
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs("a").OnlyWhenPrinted().Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs("b").OnlyWhenPrinted().Build());

        if (isReplaced)
        {
            Change(page => page.Set(tabs, PdfName.Get("R")));
            new PdfAnnotator().Add(document, default, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5)));
        }
        else
        {
            Change(page => page.Set(PdfName.Get("Annots"), new PdfArray(page.GetArray(PdfName.Get("Annots"))!.Skip(1))));
        }

        Stamper.Remove(document, (PdfMarkId)"a");
        document.Pages[default].Dictionary.GetName(tabs)!.Value.Should().Be("S", "a mark is left");
        Stamper.Remove(document, (PdfMarkId)"b");

        document.Pages[default].Dictionary.GetName(tabs)!.Value.Should().Be(expected);

        void Change(Action<PdfDictionary> change)
        {
            var page = document.Pages[default];
            var changed = page.Dictionary.Clone();
            change(changed);
            document.SetObject(page.Id!.Value, changed);
        }
    }

    /// <summary>Of several marks, the one removed leaves the structure, and those put before it, by the file or since, or after it, keep their places.</summary>
    [Fact]
    public void A_mark_taken_back_leaves_the_places_of_the_others()
    {
        using var first = Open(Tagged(["<< /Type /StructTreeRoot >>", "null", "null"], ""));
        Put(first, "file");
        using var document = Reopened(first, PdfSaveMode.FullRewrite);
        var before = Places(document);
        before.Should().HaveCount(2);

        Put(document, "a");
        Put(document, "b");
        Stamper.Remove(document, (PdfMarkId)"b");
        Places(document).Should().HaveCount(4, "two marks are left on each of the two pages");
        Stamper.Remove(document, (PdfMarkId)"file");
        Places(document).Should().HaveCount(2).And.NotIntersectWith(before);
        Stamper.Remove(document, (PdfMarkId)"a");

        Places(document).Should().BeEmpty();

        static void Put(PdfDocument document, string id) =>
            Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs(id).OnlyWhenPrinted().Build());

        // The annotations the structure leads to that are still there.
        static int[] Places(PdfDocument document) =>
        [
            .. document.Catalog.GetDictionary(PdfName.StructTreeRoot).GetArray(PdfName.Get("K"))!.Select(static kid => kid.AsDictionary().Get(PdfName.Get("K")))
                .SelectMany(static held => held is PdfArray list ? [.. list] : new[] { held }).Select(static held => (held.AsDictionary().GetRaw(PdfName.Get("Obj")) as PdfReference)?.Id.Number)
                .OfType<int>(),
        ];
    }

    /// <summary>A mark put again once all were taken back leaves as little when it goes in its turn.</summary>
    [Fact]
    public void A_mark_put_again_and_taken_back_again_leaves_nothing()
    {
        using var document = Open(Tagged(["<< /Type /StructTreeRoot >>", "null", "null"], ""));

        for (var times = 0; times < 2; times++)
        {
            Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs("a").OnlyWhenPrinted().Build());
            Stamper.Remove(document, (PdfMarkId)"a");
            document.Changes!.Recorded.Should().BeEmpty();
        }
    }

    /// <summary>A page inserted while a mark is there has the structure written anew, its root with it: what the mark did is then taken out, not put back.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("/ParentTreeNextKey 1")]
    public void A_mark_taken_back_after_a_page_came_leaves_no_place_in_the_structure(string next)
    {
        var parts = Apart(next);
        using var document = Open(Tagged(parts, "/StructParents 0"));
        using var other = Open(Tagged(parts, "/StructParents 0"));
        Stamper.Stamp(document, Mark("a"));

        document.Pages.Insert((PdfPageIndex)1, other);
        Stamper.Remove(document, (PdfMarkId)"a");

        using var saved = Reopened(document, PdfSaveMode.FullRewrite);
        Places(saved).Should().NotBeEmpty().And.NotContain(static place => place is PdfNull);
    }

    /// <summary>The root of a structure is not written by a mark where it gives no next key and its tree is an object of its own: it stays as it was.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("/ParentTreeNextKey 1")]
    public void A_mark_taken_back_leaves_the_root_of_the_structure_as_it_was(string next)
    {
        using var document = Open(Tagged(Apart(next), "/StructParents 0"));

        for (var i = 0; i < 2; i++)
        {
            Stamper.Stamp(document, Mark("a"));
            Stamper.Remove(document, (PdfMarkId)"a");

            document.Changes!.Recorded.Should().BeEmpty();
            document.Catalog.GetDictionary(PdfName.StructTreeRoot).GetRaw(PdfName.Get("K")).Should().BeOfType<PdfReference>();
        }

        foreach (var mode in (ReadOnlySpan<PdfSaveMode>)[PdfSaveMode.FullRewrite, PdfSaveMode.Incremental])
        {
            using var saved = Reopened(document, mode);
            Places(saved).Should().ContainSingle().Which.Should().BeOfType<PdfArray>();
        }
    }

    /// <summary>A caller who gives the document another root builds on what the marks made: those before it, and after it, are taken out of it, not put back.</summary>
    [Theory]
    [InlineData(new[] { "a" }, new string[0], new[] { "a" })]
    [InlineData(new[] { "a" }, new[] { "b" }, new[] { "a", "b" })]
    [InlineData(new[] { "a" }, new[] { "b" }, new[] { "b", "a" })]
    [InlineData(new[] { "a", "b" }, new[] { "c" }, new[] { "c", "b", "a" })]
    public void Marks_are_taken_out_of_the_root_a_caller_gave(string[] before, string[] after, string[] removed)
    {
        foreach (var next in (ReadOnlySpan<string>)["", "/ParentTreeNextKey 1"])
        {
            foreach (var tree in (ReadOnlySpan<string>)["52 0 R", "<< /Nums [0 [60 0 R]] >>"])
            {
                foreach (var isTakenFirst in (ReadOnlySpan<bool>)[false, true])
                {
                    var parts = Apart(next);
                    parts[0] = parts[0].Replace("52 0 R", tree, StringComparison.Ordinal);
                    using var document = Open(Tagged(parts, "/StructParents 0"));

                    foreach (var mark in before)
                    {
                        Stamper.Stamp(document, Mark(mark));
                    }

                    var catalog = document.Catalog!.Clone();
                    catalog.Set(PdfName.StructTreeRoot, document.AddObject(catalog.GetDictionary(PdfName.StructTreeRoot)!.Clone()));
                    document.SetObject(new PdfObjectId(1), catalog);

                    if (isTakenFirst)
                    {
                        Stamper.Remove(document, (PdfMarkId)before[0]);
                    }

                    foreach (var mark in after)
                    {
                        Stamper.Stamp(document, Mark(mark));
                    }

                    foreach (var mark in removed.Where(mark => !isTakenFirst || mark != before[0]))
                    {
                        Stamper.Remove(document, (PdfMarkId)mark);
                    }

                    using var saved = Reopened(document, PdfSaveMode.FullRewrite);
                    Places(saved).Should().NotBeEmpty().And.NotContain(static place => place is PdfNull);
                    saved.Catalog.GetDictionary(PdfName.StructTreeRoot).GetDictionary(PdfName.Get("K")).GetArray(PdfName.Get("K")).Should().ContainSingle().Which.Resolve().Should().BeOfType<PdfDictionary>();
                }
            }
        }
    }

    /// <summary>A root an insertion made an object of, and that the document let go of, is not brought back by a mark taken out, though a caller names it again.</summary>
    [Fact]
    public void A_root_let_go_of_is_not_brought_back()
    {
        var file = Tagged(Apart(""), "/StructParents 0", Structured.Replace("50 0 R", "<< /Type /StructTreeRoot /K 51 0 R /ParentTree 52 0 R >>", StringComparison.Ordinal));
        using var document = Open(file);
        using var tagged = Open(file);
        using var plain = Open(ImposedDocument.Of(1));
        document.Pages.Insert((PdfPageIndex)1, tagged);
        Stamper.Stamp(document, Mark("a"));
        var root = document.Catalog!.GetRaw(PdfName.StructTreeRoot)!;
        root.Should().BeOfType<PdfReference>();

        Name(PdfNull.Instance);
        document.Pages.Insert((PdfPageIndex)document.Pages.Count, plain);
        Name(root);
        document.Catalog.GetDictionary(PdfName.StructTreeRoot).Should().BeNull("nothing named it any longer");
        Stamper.Remove(document, (PdfMarkId)"a");

        document.Catalog.GetDictionary(PdfName.StructTreeRoot).Should().BeNull();

        void Name(PdfObject named)
        {
            var catalog = document.Catalog!.Clone();
            catalog.Set(PdfName.StructTreeRoot, named);
            document.SetObject(new PdfObjectId(1), catalog);
        }
    }

    public static TheoryData<int, int, string, PdfSaveMode> PagesMarked =>
        new MatrixTheoryData<int, int, string, PdfSaveMode>([0, 1], [1, 2], ["", "/ParentTreeNextKey 1"], [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental]);

    /// <summary>A page removed takes the marks put on it out of the structure first: what is left is what removing the page alone leaves.</summary>
    [Theory]
    [MemberData(nameof(PagesMarked))]
    public void A_page_removed_leaves_nothing_of_its_marks_in_the_structure(int page, int marks, string next, PdfSaveMode mode)
    {
        using var document = Open(Tagged(Apart(next), "/StructParents 0"));
        using var plain = Open(Tagged(Apart(next), "/StructParents 0"));

        for (var i = 0; i < marks; i++)
        {
            Stamper.Stamp(document, Mark($"m{i}").ToBuilder().OnPages(page).Build());
        }

        document.Pages.RemoveAt((PdfPageIndex)page);
        plain.Pages.RemoveAt((PdfPageIndex)page);

        document.PendingReport.Entries.Should().BeEquivalentTo(plain.PendingReport.Entries);
        Written(document).Should().Be(Written(plain));

        // But for the numbers that were given to what is gone, which an update counts.
        string Written(PdfDocument saved) => Regex.Replace(Encoding.Latin1.GetString(Bytes(saved, mode)), "/Size [0-9]+", "/Size", RegexOptions.None, TimeSpan.FromSeconds(10));
    }

    /// <summary>The marks of the pages that stay keep their places, whatever pages move or come after, and leave none when they go.</summary>
    [Theory]
    [InlineData("", 1)]
    [InlineData("", 2)]
    [InlineData("/ParentTreeNextKey 1", 1)]
    [InlineData("/ParentTreeNextKey 1", 2)]
    public void A_page_removed_leaves_the_places_of_the_marks_of_others(string next, int marks)
    {
        using var document = Open(Tagged(Apart(next), "/StructParents 0"));
        using var tagged = Open(Tagged(Apart(next), "/StructParents 0"));
        PdfMarkId[] ids = [.. Enumerable.Range(0, marks).Select(static i => (PdfMarkId)$"m{i}")];

        foreach (var id in ids)
        {
            Stamper.Stamp(document, Mark(id.Value).ToBuilder().OnPages(0, 1).Build());
        }

        document.Pages.RemoveAt(default(PdfPageIndex));
        MarksIn(document).Should().Be(marks);

        document.Pages.Insert(default, tagged);
        document.Pages.Move((PdfPageIndex)2, default);
        Stamper.Stamp(document, Mark("after").ToBuilder().OnPages(1).Build());
        MarksIn(document).Should().Be(marks + 1);
        document.Pages.RemoveAt((PdfPageIndex)1);

        using (var saved = Reopened(document, PdfSaveMode.FullRewrite))
        {
            MarksIn(saved).Should().Be(marks);
            Places(saved).Should().NotContain(static place => place is PdfNull);
        }

        foreach (var id in ids)
        {
            Stamper.Remove(document, id);
        }

        using var left = Reopened(document, PdfSaveMode.FullRewrite);
        MarksIn(left).Should().Be(0);
        Places(left).Should().NotContain(static place => place is PdfNull);
    }

    /// <summary>A structure too long to be gone through again and again keeps the elements of the marks, empty, and the page goes all the same.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_is_removed_though_its_marks_are_not_looked_for(bool isThrowing)
    {
        var parts = Apart("");
        parts[1] = $"<< /Type /StructElem /S /Document /P 50 0 R /K [60 0 R {string.Concat(Enumerable.Repeat("<< /Type /StructElem /S /Sect /K 61 0 R >> ", 300))}] >>";
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = isThrowing, Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 100_000 } })
            .Open(Tagged([.. parts, $"[{string.Concat(Enumerable.Repeat("0 ", 100))}]"], "/StructParents 0"));
        Stamper.Stamp(document, Mark("a").ToBuilder().OnPages(0, 1).Build());
        Stamper.Stamp(document, Mark("b"));

        var removing = () => document.Pages.RemoveAt(default(PdfPageIndex));

        if (isThrowing)
        {
            removing.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            removing.Should().NotThrow();
            document.Diagnostics.Should().ContainSingle(static said => said.Code == PdfDiagnosticCode.LimitContentCheck).Which.Message.Should().Contain("structure");
        }

        document.Pages.Count.Should().Be(1);
        ((PdfDictionary)document.GetObject(new PdfObjectId(60))).ContainsKey(PdfName.Get("Pg")).Should().BeFalse("what named the page lets go of it all the same");
        using var saved = Reopened(document, PdfSaveMode.FullRewrite);
        Stamper.Find(saved).Should().ContainSingle();
    }

    private static PdfStamp Mark(string id) => PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs(id).OnPages(0).OnlyWhenPrinted().Build();

    /// <summary>A structure whose root, what it holds and its tree are objects apart: a mark changes those alone it has to.</summary>
    private static string[] Apart(string next) =>
    [
        $"<< /Type /StructTreeRoot /K 51 0 R /ParentTree 52 0 R {next} >>", "<< /Type /StructElem /S /Document /P 50 0 R /K [60 0 R] >>", "<< /Nums [0 [60 0 R]] >>",
        "<< /Type /StructElem /S /P /P 51 0 R /K 0 /Pg 10 0 R >>",
    ];

    /// <summary>Counts the elements of marks in the structure, each of which has its annotation.</summary>
    private static int MarksIn(PdfDocument document)
    {
        var pending = new Stack<PdfDictionary>([document.Catalog.GetDictionary(PdfName.StructTreeRoot)!]);
        var marks = 0;

        while (pending.TryPop(out var element))
        {
            var kids = element.Get(PdfName.Get("K")) switch { PdfArray list => list, PdfDictionary kid => new PdfArray([kid]), _ => [] };
            kids.Should().NotContain(static kid => kid.Resolve() is PdfNull);

            if (element.GetName(PdfName.Get("S"))?.Value == "Annot")
            {
                kids.Should().ContainSingle().Which.AsDictionary().GetDictionary(PdfName.Get("Obj")).Should().NotBeNull();
                marks++;
                continue;
            }

            foreach (var kid in kids)
            {
                if (kid.AsDictionary() is { } below)
                {
                    pending.Push(below);
                }
            }
        }

        return marks;
    }

    /// <summary>What each place of the parent tree holds.</summary>
    private static List<PdfObject> Places(PdfDocument document)
    {
        var pending = new Stack<PdfDictionary>([document.Catalog.GetDictionary(PdfName.StructTreeRoot).GetDictionary(PdfName.Get("ParentTree"))!]);
        var places = new List<PdfObject>();

        while (pending.TryPop(out var node))
        {
            places.AddRange((node.GetArray(PdfName.Get("Nums")) ?? []).Where(static (_, at) => at % 2 == 1).Select(static place => place.Resolve()));

            foreach (var kid in node.GetArray(PdfName.Kids) ?? [])
            {
                pending.Push(kid.AsDictionary()!);
            }
        }

        return places;
    }

    /// <summary>The order a mark gave its page is asked for by the annotation put beside it, whose own version it raises.</summary>
    [Fact]
    public void An_order_an_annotation_needs_is_of_its_version()
    {
        using var document = Open(Tagged(["<< /Type /StructTreeRoot >>", "null", "null"], ""));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(Embedded).KnownAs("a").OnlyWhenPrinted().Build());
        new PdfAnnotator().Add(document, default, PdfLink.In(new PdfRectangle(1, 1, 5, 5), PdfLinkTarget.ToUri("https://example.com/")));
        Stamper.Remove(document, (PdfMarkId)"a");

        document.Changes!.Required()!.Value.Version.Should().Be(15);
    }

    private static byte[] Tagged(string[] objects, string page, string structured = Structured) => ImposedDocument.Of(
        [page, page],
        structured + " /Metadata 4 0 R",
        file => objects.Skip(3).Index().Aggregate(file, static (file, more) => file.WithObject(60 + more.Index, more.Item)).WithObject(50, objects[0]).WithObject(51, objects[1]).WithObject(52, objects[2]).WithObject(53, "[54 0 R]").WithObject(54, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] >>")
            .Stream(4, "/Type /Metadata /Subtype /XML", """<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" pdfuaid:part="1"/></rdf:RDF></x:xmpmeta>"""));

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
