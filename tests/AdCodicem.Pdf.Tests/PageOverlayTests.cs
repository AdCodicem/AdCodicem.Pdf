using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>M09's sixth slice: a page of another document brought into a document as a form its pages draw, whichever way it is saved.</summary>
public class PageOverlayTests
{
    private static readonly PdfName OCProperties = PdfName.Get("OCProperties");
    private static readonly PdfName OCGs = PdfName.Get("OCGs");

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void The_form_draws_what_the_page_drew_with_its_resources(PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(2));
        using var source = Open(ImposedDocument.Of(
            ["", "/Rotate 90 /Contents 51 0 R /Resources << /ExtGState << /G 50 0 R >> >>"], more: file => file.WithObject(50, "<< /ca 0.5 >>").Stream(51, "", "/G gs 1 w")));

        var form = PageOverlay.Bring(document, source, 1);
        OverlaidDocument.Draw(document, 0, form);
        using var written = OverlaidDocument.Save(document, mode).Written;

        (form.Width, form.Height).Should().Be((300d, 200d));
        var drawn = OverlaidDocument.Form(written);
        Text(drawn).Should().StartWith("/G gs 1 w");
        drawn.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Get("ExtGState"))!.GetDictionary(PdfName.Get("G"))!.GetNumber(PdfName.Get("ca")).Should().Be(0.5);
        written.Diagnostics.Should().BeEmpty();
        ImposedDocument.PageContent(written.Pages[(PdfPageIndex)1]).Should().StartWith("% page 1", "the page nothing is drawn on is as it was");
    }

    [Fact]
    public void An_edit_of_the_documents_own_objects_leaves_what_pages_share_shared()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(Sharing());
        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
        var first = State(document, PageOverlay.Bring(document, source, 0));

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);

        State(document, PageOverlay.Bring(document, source, 1)).Should().Be(first);
    }

    [Fact]
    public void A_page_refused_once_copied_gives_the_next_nothing_of_what_it_had_copied()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(
            ["", "/MediaBox [0 0 10000000000000 9] /Contents 51 0 R /Resources << /ExtGState << /G 50 0 R >> >>", "/Contents 51 0 R /Resources << /ExtGState << /G 50 0 R >> >>"],
            more: file => file.WithObject(50, "<< /ca 0.5 >>").Stream(51, "", "/G gs 1 w")));
        _ = PageOverlay.Bring(document, source, 0);

        FluentActions.Invoking(() => PageOverlay.Bring(document, source, 1)).Should().Throw<InvalidOperationException>();

        document.GetObject(State(document, PageOverlay.Bring(document, source, 2))).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void A_page_that_nests_deeper_than_the_document_is_read_is_refused()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestingDepth = 2000 } }).Open(ImposedDocument.Of(
            ["/Contents 51 0 R /Resources << /ExtGState << /G 50 0 R >> >>"],
            more: file => file.WithObject(50, $"<< /X {new string('[', 1000)}{new string(']', 1000)} >>").Stream(51, "", "/G gs")));

        FluentActions.Invoking(() => PageOverlay.Bring(document, source, 0)).Should().Throw<PdfWriteException>().WithMessage("*MaxNestingDepth*");
    }

    [Fact]
    public void A_source_whose_pages_the_walks_guard_cuts_is_refused_and_every_walk_ends()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } }).Open(
            HostileInputTests.AlternatingPages(8, 17 * 1024 * 1024, "<< /Type /Page /Parent 2 0 R >>"));

        FluentActions.Invoking(() => PageOverlay.Bring(document, source, 0)).Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);

        (document.Reader.WalkDepth, source.Reader.WalkDepth).Should().Be((0, 0));
    }

    [Theory]
    [InlineData("0.000001", "0.000001", true)]
    [InlineData("1000000000000", "1000000000000", true)]
    [InlineData("0.0000001", "9", false)]
    [InlineData("9", "0.0000001", false)]
    public void A_page_is_brought_up_to_the_least_and_the_most_a_side_may_be(string width, string height, bool taken)
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of([$"/MediaBox [0 0 {width} {height}]"]));
        var bring = () => PageOverlay.Bring(document, source, 0);

        if (taken)
        {
            bring().Target.Should().NotBeNull();
        }
        else
        {
            bring.Should().Throw<InvalidOperationException>().WithMessage("*no page has such a size*");
        }
    }

    [Fact]
    public void The_pages_of_a_long_document_are_listed_once_however_many_are_brought()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(5000));
        _ = PageOverlay.Bring(document, source, 0);
        _ = PageOverlay.Bring(document, source, 1);
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var page = 2; page < 12; page++)
        {
            _ = PageOverlay.Bring(document, source, page);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(1024 * 1024, "listing 5,000 pages ten times takes several");
    }

    [Fact]
    public void Layers_of_the_document_are_not_looked_at_for_a_page_that_has_none()
    {
        // The document names its layers by a generation the file does not have, which reading them would report.
        using var document = Open(ImposedDocument.Of([""], "/OCProperties 60 3 R", file => file.WithObject(60, "<< /OCGs [] >>")));
        using var source = Open(ImposedDocument.Of(1));
        _ = PageOverlay.Bring(document, source, 0);

        _ = PageOverlay.Bring(document, source, 0);

        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_page_brought_again_is_the_same_form()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(1));
        var first = PageOverlay.Bring(document, source, 0);
        var count = document.Changes!.Count;

        PageOverlay.Bring(document, source, 0).Should().Be(first);

        document.Changes.Count.Should().Be(count);
    }

    [Fact]
    public void Pages_of_one_document_share_what_they_draw_with()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(Sharing());

        var states = Enumerable.Range(0, 2).Select(page => State(document, PageOverlay.Bring(document, source, page))).ToArray();

        states[0].Should().Be(states[1]);
    }

    [Fact]
    public void What_an_edit_changed_since_is_brought_anew()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(Sharing());
        var first = State(document, PageOverlay.Bring(document, source, 0));

        document.SetObject(first, new PdfDictionary(0));
        var second = State(document, PageOverlay.Bring(document, source, 1));

        second.Should().NotBe(first);
        ((PdfDictionary)document.GetObject(second)).GetNumber(PdfName.Get("ca")).Should().Be(0.5);
    }

    [Fact]
    public void A_page_edited_since_is_brought_as_it_is_now()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(2));
        var first = PageOverlay.Bring(document, source, 0);

        source.Pages.RemoveAt(PdfPageIndex.Create(0));
        var second = PageOverlay.Bring(document, source, 0);

        second.Should().NotBe(first);
        Text((PdfStream)document.GetObject(second.Target!.Reference.Id)).Should().StartWith("% page 1");
    }

    [Fact]
    public void Resources_the_page_does_not_use_stay_behind()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 2 /MediaBox [0 0 9 9] /Kids [3 0 R 4 0 R] /Resources << /ExtGState << /G 7 0 R /H 8 0 R >> >> >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>").WithObject(4, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>")
            .Stream(5, "", "/G gs").Stream(6, "", "/H gs").WithObject(7, "<< /ca 0.5 >>").WithObject(8, "<< /ca 0.25 >>").BuildClassic(1));

        var form = (PdfStream)document.GetObject(PageOverlay.Bring(document, source, 0).Target!.Reference.Id);

        form.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Get("ExtGState"))!.Select(entry => entry.Key.Value).Should().Equal("G");
    }

    [Fact]
    public void Annotations_stay_behind_and_are_reported_against_the_source()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(["", "/Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] >> 60 0 R]"], more: file => file.WithObject(60, "<< /Type /Annot /Subtype /Text /Rect [0 0 9 9] >>")));

        OverlaidDocument.Draw(document, 0, PageOverlay.Bring(document, source, 1));
        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            written.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
        }

        var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ImposedAnnotationsDropped).Subject;
        (entry.PageIndex, entry.Part).Should().Be(((PdfPageIndex?)PdfPageIndex.Create(1), (int?)1));
        entry.Message.Should().Contain("2 annotations");
    }

    [Fact]
    public void Keys_into_the_sources_structure_are_left_out()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(
            ["/StructParents 3 /Resources << /XObject << /X 50 0 R >> >>"], more: file => file.Stream(50, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /StructParent 7", "")));

        var form = (PdfStream)document.GetObject(PageOverlay.Bring(document, source, 0).Target!.Reference.Id);

        form.Dictionary.ContainsKey(PdfName.Get("StructParents")).Should().BeFalse();
        var drawn = (PdfStream)form.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("X"))!;
        drawn.Dictionary.ContainsKey(PdfName.Get("StructParent")).Should().BeFalse();
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Layers_the_source_hides_stay_hidden_beside_the_documents_own(PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of([""], "/OCProperties << /OCGs [50 0 R] /D << /Name (Own) /ON [50 0 R] >> >>", file => file.WithObject(50, "<< /Type /OCG /Name (Own) >>")));
        using var source = Open(Layered());

        // Two pages that name the same layers, listed once.
        OverlaidDocument.Draw(document, 0, PageOverlay.Bring(document, source, 0));
        _ = PageOverlay.Bring(document, source, 1);
        using var written = OverlaidDocument.Save(document, mode).Written;

        var properties = written.Catalog!.GetDictionary(OCProperties)!;
        Names(properties.GetArray(OCGs)!).Should().Equal("Own", "Shown", "Hidden");
        Names(properties.GetDictionary(PdfName.Get("D"))!.GetArray(PdfName.Get("OFF"))!).Should().Equal("Hidden");
        properties.GetDictionary(PdfName.Get("D"))!.GetText(PdfName.Get("Name")).Should().Be("Own");
        var hidden = (PdfReference)OverlaidDocument.Form(written).Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Get("Properties"))!.GetRaw(PdfName.Get("H"))!;
        properties.GetArray(OCGs)!.OfType<PdfReference>().Select(group => group.Id).Should().Contain(hidden.Id, "the layer listed is the one the form names");
    }

    [Fact]
    public void A_document_without_layers_is_given_the_sources()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(Layered());

        OverlaidDocument.Draw(document, 0, PageOverlay.Bring(document, source, 0));
        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        Names(written.Catalog!.GetDictionary(OCProperties)!.GetArray(OCGs)!).Should().Equal("Shown", "Hidden");
    }

    [Fact]
    public void A_page_refused_leaves_the_document_as_it_was_and_the_next_one_is_brought_whole()
    {
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 40 };
        using var document = Open(ImposedDocument.Of(1));
        using var source = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = limits }).Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 3 /MediaBox [0 0 9 9] /Kids [3 0 R 4 0 R 5 0 R] /Resources << /ExtGState << /G 8 0 R >> >> >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>").WithObject(4, "<< /Type /Page /Parent 2 0 R /Contents [6 0 R 7 0 R] >>").WithObject(5, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>")
            .Stream(6, "", "/G gs").Stream(7, "", new string(' ', 50)).WithObject(8, "<< /ca 0.5 >>").BuildClassic(1));
        _ = PageOverlay.Bring(document, source, 0);
        var (count, reported) = (document.Changes!.Count, document.PendingReport.Entries.Count);

        FluentActions.Invoking(() => PageOverlay.Bring(document, source, 1)).Should().Throw<PdfLimitExceededException>();

        (document.Changes.Count, document.PendingReport.Entries.Count).Should().Be((count, reported));
        document.GetObject(State(document, PageOverlay.Bring(document, source, 2))).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void A_form_no_page_names_yet_outlives_the_insertions_made_since()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(Sharing());
        var form = PageOverlay.Bring(document, source, 0);

        document.Pages.Insert(PdfPageIndex.Create(0), source);
        document.Pages.Insert(PdfPageIndex.Create(0), source);

        Text((PdfStream)document.GetObject(form.Target!.Reference.Id)).Should().StartWith("/G gs");
        document.GetObject(State(document, form)).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void Edits_put_back_keep_the_forms_brought_before()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(Sharing());
        var form = PageOverlay.Bring(document, source, 0);
        var mark = document.MarkChanges();
        document.SetObject(form.Target!.Reference.Id, new PdfDictionary(0));

        document.RestoreChanges(mark);
        document.Pages.Insert(PdfPageIndex.Create(0), source);

        Text((PdfStream)document.GetObject(form.Target.Reference.Id)).Should().StartWith("/G gs");
    }

    [Fact]
    public void A_page_without_content_draws_nothing()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 7] >>").BuildClassic(1));

        var form = PageOverlay.Bring(document, source, 0);

        (form.Target, form.Width, form.Height).Should().Be((null, 9d, 7d));
    }

    [Fact]
    public void A_page_without_content_is_of_any_size()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10000000000000 7] >>").BuildClassic(1));

        PageOverlay.Bring(document, source, 0).Target.Should().BeNull();
    }

    [Fact]
    public void The_version_the_page_needs_is_the_documents()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 9 7] /Contents 4 0 R >>").Stream(4, "", "q Q").BuildClassic(1, version: "2.0"));

        OverlaidDocument.Draw(document, 0, PageOverlay.Bring(document, source, 0));
        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);
        written.Dispose();

        result.Version.ToString().Should().Be("2.0");
    }

    [Fact]
    public void The_source_stays_open_until_the_save()
    {
        using var document = Open(ImposedDocument.Of(1));

        using (var source = Open(ImposedDocument.Of(1)))
        {
            _ = PageOverlay.Bring(document, source, 0);
        }

        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void An_image_is_drawn_at_its_own_size_with_the_files_own_bytes()
    {
        var file = ImageFiles.Jpeg(600, 300, 3, ImageFiles.Jfif(1, 100, 100));
        using var document = Open(ImposedDocument.Of(1));

        var form = PageOverlay.BringImage(document, PdfImageSource.FromStream(() => new MemoryStream(file)), sized: false, [], ClaimJudge.None);
        OverlaidDocument.Draw(document, 0, form);
        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.Incremental);

        using (written)
        {
            var image = (PdfStream)OverlaidDocument.Form(written).Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("Im0"))!;
            image.GetRawBytes().ToArray().Should().Equal(file);
        }

        (form.Width, form.Height).Should().Be((432d, 216d));
        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_source_that_names_no_image_is_none_brought()
    {
        // What a stamp refuses, which no call brings here.
        using var document = Open(ImposedDocument.Of(1));
        _ = PageOverlay.BringImage(document, PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(10, 10, 1))), sized: true, [], ClaimJudge.None);
        var brought = document.Changes!.Overlays!;

        brought.Add(default, null!);

        brought.ImageOf(default).Should().BeNull();
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void An_image_without_a_resolution_is_reported_where_its_size_is_its_own(bool sized, int entries)
    {
        using var document = Open(ImposedDocument.Of(1));

        _ = PageOverlay.BringImage(document, PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(10, 10, 1))), sized, [], ClaimJudge.None);

        document.PendingReport.Count(PdfOperationCode.ImageResolutionAssumed).Should().Be(entries);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Layers_a_caller_took_out_of_the_catalog_are_listed_again(int second)
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(["", ""], "/OCProperties << /OCGs [60 0 R] /D << /OFF [60 0 R] >> >>", more: file => file.WithObject(60, "<< /Type /OCG /Name (Hidden) >>")));
        var catalog = document.Catalog!.Clone();
        _ = PageOverlay.Bring(document, source, 0);
        document.SetObject(new PdfObjectId(1), catalog);

        _ = PageOverlay.Bring(document, source, second);
        _ = PageOverlay.Bring(document, source, 1 - second);

        document.Catalog!.GetDictionary(OCProperties)!.GetArray(OCGs)!.Count.Should().Be(1);
    }

    [Theory]
    [InlineData("<< >>")]
    [InlineData("<< /OCGs [99 0 R] /D << >> >>")]
    public void A_document_that_lists_no_layer_gives_none(string properties)
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of([""], $"/OCProperties {properties}"));

        _ = PageOverlay.Bring(document, source, 0);

        document.Catalog!.GetRaw(OCProperties).Should().BeNull();
    }

    [Fact]
    public void A_page_is_scaled_to_the_size_asked_with_its_proportions()
    {
        var form = new PageForm(200, 100, default);

        form.ScaleAt(PdfStampSize.TrueSize, 50, 50).Should().Be(1);
        form.ScaleAt(PdfStampSize.Wide(50), 1, 1).Should().Be(0.25);
        form.ScaleAt(PdfStampSize.High(50), 1, 1).Should().Be(0.5);
        form.ScaleAt(PdfStampSize.FitPage, 100, 400).Should().Be(0.5);
        form.ScaleAt(PdfStampSize.FitPage, 1000, 200).Should().Be(2);
        form.ScaleAt(PdfStampSize.Wide(1e-12), 1, 1).Should().Be(0);
        form.ScaleAt(PdfStampSize.FitPage, 1e30, 1e30).Should().Be(0);
        (form with { Width = 1, Height = 1 }).ScaleAt(PdfStampSize.Wide(1e-9), 1, 1).Should().Be(1e-9, "the least a file is given");
        form.ScaleAt(PdfStampSize.High(1e12), 1, 1).Should().Be(0, "it would be twice as wide as what may be drawn");
        (form with { Width = 100, Height = 200 }).ScaleAt(PdfStampSize.Wide(1e12), 1, 1).Should().Be(0, "or as high");
        (form with { Width = 1e-6, Height = 1e-6 }).ScaleAt(PdfStampSize.Wide(1e12), 1, 1).Should().Be(1e18, "the most");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(1.1e12)]
    [InlineData(double.PositiveInfinity)]
    public void A_size_is_a_number_of_points_above_zero_that_a_page_may_have(double points)
    {
        FluentActions.Invoking(() => PdfStampSize.Wide(points)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(points));
        FluentActions.Invoking(() => PdfStampSize.High(points)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(points));
        PdfStampSize.Wide(0.5).Should().Be(PdfStampSize.Wide(0.5)).And.NotBe(PdfStampSize.High(0.5));
    }

    private static PdfDocument Open(byte[] file) => (PdfDocument)new PdfReader().Open(file);

    private static string Text(PdfStream stream) => Encoding.Latin1.GetString(stream.Decode().Span);

    private static IEnumerable<string?> Names(PdfArray groups) => groups.Select(group => ((PdfDictionary)group.Resolve()).GetText(PdfName.Get("Name")));

    /// <summary>Gives the object of the state <c>/G</c> a form names.</summary>
    private static PdfObjectId State(PdfDocument document, PageForm form) =>
        ((PdfReference)((PdfStream)document.GetObject(form.Target!.Reference.Id)).Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Get("ExtGState"))!.GetRaw(PdfName.Get("G"))!).Id;

    /// <summary>Gives a document of two pages that draw with one graphics state.</summary>
    private static byte[] Sharing() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Count 2 /MediaBox [0 0 9 9] /Kids [3 0 R 4 0 R] /Resources << /ExtGState << /G 7 0 R >> >> >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>").WithObject(4, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>")
        .Stream(5, "", "/G gs 1 w").Stream(6, "", "/G gs 2 w").WithObject(7, "<< /ca 0.5 >>").BuildClassic(1);

    /// <summary>Gives a document of two pages that draw on two layers, the second hidden.</summary>
    private static byte[] Layered() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [7 0 R 8 0 R] /D << /OFF [8 0 R] /ON [7 0 R] >> >> >>")
        .WithObject(2, "<< /Type /Pages /Count 2 /MediaBox [0 0 9 9] /Kids [3 0 R 4 0 R] /Resources << /Properties << /S 7 0 R /H 8 0 R >> >> >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>").WithObject(4, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>")
        .Stream(5, "", "/OC /S BDC EMC /OC /H BDC EMC").WithObject(7, "<< /Type /OCG /Name (Shown) >>").WithObject(8, "<< /Type /OCG /Name (Hidden) >>").BuildClassic(1);
}
