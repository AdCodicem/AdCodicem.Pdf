using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AwesomeAssertions;
using Xunit;

namespace AdCodicem.Pdf.Tests;

/// <summary>The layers of marks no save drew yet, taken out before one does.</summary>
public sealed class PendingMarkLayerTests
{
    private const string Tagged = "/MarkInfo << /Marked true >>";
    private static readonly PdfStamper Stamper = new();

    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike)]
    [InlineData(PdfVisibility.OnlyWhenPrinted)]
    public void A_layer_a_mark_is_in_is_used(PdfVisibility visibility)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        _ = document.Layers.Add("Draft", static layer => layer.Hidden());
        _ = document.Layers.Add("Unused");
        Stamp(document, visibility, "Draft");

        document.Layers.RemoveUnused();

        document.Layers.Should().ContainSingle().Which.Name.Should().Be("Draft");
        using var saved = Reopened(document);
        saved.Layers.Should().ContainSingle();
    }

    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike, "", true)]
    [InlineData(PdfVisibility.EverywhereAlike, "", false)]
    [InlineData(PdfVisibility.OnlyWhenPrinted, "", true)]
    [InlineData(PdfVisibility.OnlyWhenPrinted, "", false)]
    [InlineData(PdfVisibility.OnlyWhenPrinted, Tagged, true)]
    [InlineData(PdfVisibility.OnlyWhenPrinted, Tagged, false)]
    public void A_mark_in_a_layer_removed_goes_with_it(PdfVisibility visibility, string catalog, bool isAdded)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(["", ""], catalog));

        if (isAdded)
        {
            _ = document.Layers.Add("Office");
        }

        Stamp(document, visibility, "Office");
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Build(), PdfBatesNumber.Create(1));

        document.Layers.Remove(document.Layers.Single(static layer => layer.Name == "Office"));

        Stamper.Find(document).Should().ContainSingle().Which.Id.Should().Be(PdfMarkId.Bates);
        document.Layers.Should().BeEmpty("the one that said where the mark was seen goes with it");
        document.Annotations.Should().BeEmpty();
        using var saved = Reopened(document);
        saved.Layers.Should().BeEmpty();
        Stamper.Find(saved).Should().ContainSingle();
        saved.Pages[default(PdfPageIndex)].Dictionary.ContainsKey(PageMarks.Key).Should().BeFalse();

        // And another may be put.
        Stamp(document, visibility, "Office");
        Stamper.Find(document).Should().HaveCount(2);
    }

    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike, "")]
    [InlineData(PdfVisibility.OnlyWhenPrinted, "")]
    [InlineData(PdfVisibility.OnlyWhenPrinted, Tagged)]
    public void A_mark_in_a_layer_shown_for_good_is_a_mark_still(PdfVisibility visibility, string catalog)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(["", ""], catalog));
        Stamp(document, visibility, "Office");

        document.Layers.Flatten(PdfLayerEvent.Print);

        document.Layers.Should().BeEmpty();
        using var saved = Reopened(document);
        saved.Layers.Should().BeEmpty();
        saved.Catalog!.ContainsKey(LayerKeys.OCProperties).Should().BeFalse();
        saved.Annotations.Should().OnlyContain(static annotation => annotation.Layer == null);
        PageText(saved).Should().NotContain("/OC ");
        Stamper.Find(saved).Should().ContainSingle().Which.Pages.Should().HaveCount(2);
        Stamper.Remove(saved, PdfMarkId.Stamp).Should().Be(2);
    }

    [Fact]
    public void A_mark_the_screen_does_not_show_is_gone_once_the_layers_are_flattened_as_on_screen()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of([""], Tagged));
        Stamp(document, PdfVisibility.OnlyWhenPrinted, layer: null);

        document.Layers.Flatten(PdfLayerEvent.View);

        Stamper.Find(document).Should().BeEmpty();
        using var saved = Reopened(document);
        PageText(saved).Should().NotContain(" Do").And.NotContain("BDC");
    }

    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike)]
    [InlineData(PdfVisibility.OnlyWhenPrinted)]
    public void A_mark_of_the_file_that_one_taken_out_replaced_does_not_come_back(PdfVisibility visibility)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        Stamp(document, PdfVisibility.EverywhereAlike, layer: null);
        using var stamped = Reopened(document);
        Stamp(stamped, visibility, "Office");

        stamped.Layers.Remove(stamped.Layers.Single());

        Stamper.Find(stamped).Should().BeEmpty();
        using var saved = Reopened(stamped);
        Stamper.Find(saved).Should().BeEmpty();
        PageText(saved).Should().NotContain(" Do").And.NotContain("BDC");
    }

    /// <summary>A signed document's pages do not say that some annotations are marks: a page copied out of one says so.</summary>
    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike)]
    [InlineData(PdfVisibility.OnlyWhenPrinted)]
    public void A_page_split_from_a_signed_document_keeps_its_mark(PdfVisibility visibility)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(["", ""], "/AcroForm << /Fields [] /SigFlags 1 >>"));
        Stamp(document, visibility, layer: null);
        using var stamped = Reopened(document, PdfSaveMode.Incremental);
        stamped.Pages[default(PdfPageIndex)].Dictionary.ContainsKey(PageMarks.Key).Should().BeFalse();
        var parts = new List<MemoryStream>();

        var splitter = new PdfSplitter(static split => split.SplitByPageCount(1));
        _ = splitter.Write(splitter.Analyze(stamped), PdfSplitOutput.To(_ =>
        {
            parts.Add(new MemoryStream());
            return parts[^1];
        }));

        parts.Should().HaveCount(2);
        foreach (var part in parts)
        {
            using var split = new PdfReader().Open(part.ToArray());
            Stamper.Find(split).Should().ContainSingle();
            Stamper.Remove(split, PdfMarkId.Stamp).Should().Be(1);
            split.Annotations.Should().BeEmpty();
        }
    }

    /// <summary>What a signature covers stays the whole file where nothing is left of what was done.</summary>
    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike, "Office", "")]
    [InlineData(PdfVisibility.OnlyWhenPrinted, null, "")]
    [InlineData(PdfVisibility.OnlyWhenPrinted, "Office", "")]
    [InlineData(PdfVisibility.OnlyWhenPrinted, null, Tagged)]
    public void A_mark_taken_back_before_a_save_leaves_nothing_to_write(PdfVisibility visibility, string? layer, string catalog)
    {
        var file = ImposedDocument.Of(["", ""], catalog);
        using var document = new PdfReader().Open(file);
        Stamp(document, visibility, layer);

        Stamper.Remove(document, PdfMarkId.Stamp).Should().Be(2);

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        output.ToArray().Should().Equal(file);
        document.Changes!.PageChanges.Should().Be(PageChanges.None);
    }

    [Fact]
    public void A_mark_of_the_file_removed_or_replaced_changes_annotations()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        Stamp(document, PdfVisibility.OnlyWhenPrinted, layer: null);
        using var stamped = Reopened(document);
        _ = Stamper.Remove(stamped, PdfMarkId.Stamp);
        stamped.Changes!.PageChanges.Should().Be(PageChanges.Annotations);

        using var again = Reopened(document);
        Stamp(again, PdfVisibility.EverywhereAlike, layer: null);
        again.Changes!.PageChanges.Should().Be(PageChanges.Annotations | PageChanges.Marks);
    }

    [Fact]
    public void A_mark_put_on_a_page_fitted_to_a_size_is_not_one_its_crop_box_left_out()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /CropBox [100 100 400 500] >>")
            .BuildClassic(1));
        document.Pages.FitTo(PdfPageSize.A4);
        Stamp(document, PdfVisibility.OnlyWhenPrinted, layer: null);

        using var output = new MemoryStream();
        document.Save(output).Report.Entries.Should().NotContain(static entry => entry.Code == PdfOperationCode.AnnotationRevealed);
    }

    [Fact]
    public void A_separator_put_in_a_document_read_aloud_says_its_piece_and_its_title()
    {
        using var document = new PdfReader().Open(StampConformanceTests.Claiming(
            StampConformanceTests.UA1, 3, "/Lang (en) /MarkInfo << /Marked true >> /StructTreeRoot << /Type /StructTreeRoot >>"));
        var fonts = new PdfFontRegistry(static fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)));
        var exhibit = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").InsertSeparators("Annex {piece}").OnlyWhenPrinted()
            .StyledAs(PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Noto Sans").Build()).Build();

        _ = new PdfStamper(fonts).Stamp(document, exhibit, [new PdfPiece(PdfExhibitNumber.Create("7")) { Title = "The deed" }]);

        using var saved = Reopened(document);
        saved.Annotations.Select(static annotation => annotation.Contents).Should().StartWith(["Annex 7\rThe deed", "Exhibit 7"]);
    }

    [Fact]
    public void What_a_caller_wrote_in_the_place_of_a_mark_is_kept()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        Stamp(document, PdfVisibility.OnlyWhenPrinted, layer: null);
        var annotation = ((PdfReference)document.Pages[default(PdfPageIndex)].Dictionary.GetArray(PdfName.Annots)![0]).Id;

        document.SetObject(annotation, PdfNull.Instance);

        using var saved = Reopened(document, PdfSaveMode.Incremental);
        saved.GetObject(annotation).Resolved().Should().Match(static value => value == null || value is PdfNull);
    }

    /// <summary>What a layer taken out held a part of becomes the page's content: a mark removed or replaced before is not part of it.</summary>
    [Theory]
    [InlineData(false, false, new[] { 12, 14 })]
    [InlineData(true, false, new[] { 12, 15, 14 })]
    [InlineData(false, true, new[] { 14 })]
    [InlineData(true, true, new[] { 15, 14 })]
    public void A_mark_removed_or_replaced_does_not_come_back_with_the_layers_taken_out(bool isReplaced, bool isLayerHidden, int[] shown)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        Put("under", 11, static stamp => stamp.Under());
        Put("n", 12, static stamp => stamp.InLayer("N"));
        Put("b", 13, static stamp => stamp);
        Put("a", 14, static stamp => stamp);
        using var file = Reopened(document);

        _ = Stamper.Remove(file, (PdfMarkId)"under");

        if (isReplaced)
        {
            Stamper.Stamp(file, Line("b", 15).Build());
        }
        else
        {
            _ = Stamper.Remove(file, (PdfMarkId)"b");
        }

        if (isLayerHidden)
        {
            file.Layers.Remove(file.Layers.Single());
        }
        else
        {
            file.Layers.Flatten(PdfLayerEvent.View);
        }

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var saved = Reopened(file, mode);
            var drawn = Drawn(PageText(saved), saved.Pages[(PdfPageIndex)0].Values.Resources.AsDictionary());
            Enumerable.Range(11, 5).Where(width => drawn.Contains($"0 0 {width} 1 re", StringComparison.Ordinal)).Should().BeEquivalentTo(shown, drawn);
            saved.Layers.Should().BeEmpty();
        }

        void Put(string id, int width, Func<PdfStampBuilder, PdfStampBuilder> how) => Stamper.Stamp(document, how(Line(id, width)).Build());

        static PdfStampBuilder Line(string id, int width) => PdfStamp.CreateBuilder().Drawing(20, 20, canvas => canvas.Content.Rectangle(0, 0, width, 1).Fill()).KnownAs(id);
    }

    /// <summary>
    /// A layer in the page's own content, the library's marks around it: they stay marks, in their order, what is removed leaves nothing, and what is replaced keeps its place.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_layer_of_the_page_itself_leaves_the_marks_around_it_as_they_are(bool isMarkInLayer)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(
            ["/Resources << /Properties << /L 20 0 R >> >> /Contents [40 0 R]"], "/OCProperties << /OCGs [20 0 R] /D << /Order [20 0 R] >> >>",
            more: static file => file.WithObject(20, "<< /Type /OCG /Name (L) >>").Stream(40, "", "/OC /L BDC 0 0 5 5 re f EMC")));
        Put(document, "a", 11, isMarkInLayer ? "L" : null);
        Put(document, "b", 12, null);
        Put(document, "c", 13, null);
        using var file = Reopened(document);

        _ = Stamper.Remove(file, (PdfMarkId)"b");
        Put(file, "a", 14, null);
        file.Layers.Flatten(PdfLayerEvent.View);

        using var saved = Reopened(file);
        Stamper.Find(saved).Select(static found => found.Id.Value).Should().Equal("a", "c");
        saved.Pages[(PdfPageIndex)0].Values.Resources.AsDictionary().GetDictionary(PdfName.Get("XObject")).Should().HaveCount(2);
        saved.PendingReport.Entries.Should().BeEmpty();
        file.PendingReport.Entries.Should().NotContain(static entry => entry.Code == PdfOperationCode.LayerMarksJoined);
        PageText(saved).Should().NotContain("BDC 0 0").And.Contain("0 0 5 5 re");
        _ = Stamper.Remove(saved, (PdfMarkId)"a");
        _ = Stamper.Remove(saved, (PdfMarkId)"c");
        using var bare = Reopened(saved);
        bare.Pages[(PdfPageIndex)0].Values.Resources.AsDictionary().GetDictionary(PdfName.Get("XObject")).Should().BeNullOrEmpty();
        PageText(bare).Should().Be("0 0 5 5 re f");

        static void Put(PdfDocument to, string id, int width, string? layer) =>
            Stamper.Stamp(to, PdfStamp.CreateBuilder().Drawing(20, 20, canvas => canvas.Content.Rectangle(0, 0, width, 1).Fill()).KnownAs(id).Build() with { Layer = layer is null ? null : (PdfLayerName)layer });
    }

    /// <summary>A record may list marks in any order, one that draws nothing where another starts.</summary>
    [Fact]
    public void Marks_are_cut_out_of_a_stream_whatever_order_the_record_lists_them_in()
    {
        PageMarks.Mark[] marks = [Mark("c", 6, 2), Mark("a", 0, 4), Mark("b", 4, 2), Mark("z", 0, 0), Mark("y", 4, 0)];
        var ours = new PageMarkReader.Ours(new PageMarks(null, null, false, PageTransform.None, marks), default, "aaaabbcc"u8.ToArray());
        var pieces = new PdfArray([new PdfStream(new PdfDictionary(0), PdfStreamData.FromMemory(default))]);

        var (left, contents) = ours.Without(pieces, [(PdfMarkId)"a", (PdfMarkId)"z", (PdfMarkId)"b"])!.Value;

        Encoding.Latin1.GetString(left.Suffix.Span).Should().Be("cc");
        left.Marks.Marks.Select(static mark => (mark.Id!.Value.Value, mark.Place.Start, mark.Place.Length)).Should().Equal(("c", 0, 2), ("y", 0, 0));
        contents.Should().ContainSingle().Which.Should().BeOfType<PdfStream>().Which.Decode().Length.Should().Be(2);
        ours.Without(pieces, [(PdfMarkId)"other"]).Should().BeNull();

        static PageMarks.Mark Mark(string id, int start, int length) =>
            new((PdfMarkId)id, PdfMarkDepth.Over, new PageMarks.Section(IsInPrefix: false, start, length), new PdfDictionary(0), IsSeparator: false, new PdfArray(0));
    }

    /// <summary>What was asked of a page since the document was opened stays asked, but for the layers of its marks.</summary>
    [Fact]
    public void What_waits_for_a_save_still_does_once_the_layers_are_flattened()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(2));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("KEPT").KnownAs("kept").Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("GONE").KnownAs("gone").Build());
        using var file = Reopened(document);
        _ = Stamper.Remove(file, (PdfMarkId)"gone");
        Stamper.Draw(file, (PdfPageIndex)0, static canvas => canvas.Content.Rectangle(0, 0, 17, 1).Fill());
        Stamper.Stamp(file, PdfStamp.CreateBuilder().Line("NOTE").KnownAs("note").InLayer("N").OnPages(0).Build());
        Stamper.Stamp(file, PdfStamp.CreateBuilder().Line("PLAIN").KnownAs("plain").OnPages(0).Build());

        file.Layers.Flatten(PdfLayerEvent.View);

        using var saved = Reopened(file);
        Stamper.Find(saved).Select(static found => (found.Id.Value, found.Pages.Count)).Should().BeEquivalentTo([("kept", 2), ("note", 1), ("plain", 1)]);
        PageText(saved).Should().Contain("0 0 17 1 re");
        saved.Layers.Should().BeEmpty();
    }

    /// <summary>Two pages of one content, and what waits for a save on the first alone: each is given its own.</summary>
    [Fact]
    public void Pages_that_share_a_content_are_joined_to_their_own_marks()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(2));
        Stamper.Stamp(document, Line("note", 11).InLayer("N").Build());
        Stamper.Stamp(document, Line("other", 12).Build());
        using var file = Reopened(document);
        var (first, second) = (file.Pages[(PdfPageIndex)0], file.Pages[(PdfPageIndex)1]);
        var shared = second.Dictionary.Clone();
        shared.Set(PdfName.Contents, first.Dictionary.GetRaw(PdfName.Contents)!);
        var resources = file.AddObject(first.Dictionary.Get(PdfName.Resources)!);
        shared.Set(PdfName.Resources, resources);
        file.SetObject(second.Id!.Value, shared);
        var same = first.Dictionary.Clone();
        same.Set(PdfName.Resources, resources);
        file.SetObject(first.Id!.Value, same);
        Stamper.Stamp(file, Line("other", 13).OnPages(0).Build());

        file.Layers.Flatten(PdfLayerEvent.View);

        using var saved = Reopened(file);
        DrawnOn(0).Should().Equal(11, 13);
        DrawnOn(1).Should().Equal(11, 12);

        static PdfStampBuilder Line(string id, int width) => PdfStamp.CreateBuilder().Drawing(20, 20, canvas => canvas.Content.Rectangle(0, 0, width, 1).Fill()).KnownAs(id);

        IEnumerable<int> DrawnOn(int index)
        {
            var page = saved.Pages[(PdfPageIndex)index];
            var drawn = Drawn(ContentOf(page), page.Values.Resources.AsDictionary());
            return Enumerable.Range(11, 3).Where(width => drawn.Contains($"0 0 {width} 1 re", StringComparison.Ordinal));
        }
    }

    /// <summary>What the library drew, where it becomes content without a mark removed, is held until the save: past what may be read, it is refused.</summary>
    [Theory]
    [InlineData(1_000_000, false)]
    [InlineData(500_000, true)]
    public void What_becomes_content_without_a_mark_removed_weighs(int limit, bool isRefused)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        Stamper.Draw(document, (PdfPageIndex)0, static canvas =>
        {
            for (var at = 0; at < 20_000; at++)
            {
                canvas.Content.Rectangle(0, 0, 111, 1);
            }

            canvas.Content.Fill();
        });
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("NOTE").KnownAs("note").InLayer("N").Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("GONE").KnownAs("gone").Build());
        using var output = new MemoryStream();
        _ = document.Save(output);
        using var file = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(output.ToArray());
        _ = Stamper.Remove(file, (PdfMarkId)"gone");

        var flatten = FluentActions.Invoking(() => file.Layers.Flatten(PdfLayerEvent.View));

        if (isRefused)
        {
            flatten.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            flatten.Should().NotThrow();
        }

        file.Layers.Should().HaveCount(isRefused ? 1 : 0);
    }

    /// <summary>A page whose marks the file has all stay, with one waiting: what a layer taken out held a part of becomes its content.</summary>
    [Fact]
    public void Marks_none_of_which_is_removed_become_content_with_one_waiting()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("NOTE").KnownAs("note").InLayer("N").Build());
        using var file = Reopened(document);
        Stamper.Stamp(file, PdfStamp.CreateBuilder().Line("PLAIN").KnownAs("plain").Build());

        file.Layers.Flatten(PdfLayerEvent.View);

        using var saved = Reopened(file);
        Stamper.Find(saved).Should().ContainSingle().Which.Id.Should().Be((PdfMarkId)"plain");
        file.PendingReport.Entries.Should().Contain(static entry => entry.Code == PdfOperationCode.LayerMarksJoined);
    }

    private static void Stamp(PdfDocument document, PdfVisibility visibility, string? layer) =>
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("DRAFT").Build() with { Visibility = visibility, Layer = layer is null ? null : (PdfLayerName)layer });

    private static string PageText(PdfDocument document) => string.Concat(document.Pages.Select(ContentOf));

    private static string ContentOf(PdfPage page) => page.Dictionary.GetRaw(PdfName.Contents).Resolved() switch
    {
        PdfArray pieces => string.Concat(pieces.Select(static piece => Text((PdfStream)piece.Resolve()!))),
        PdfStream stream => Text(stream),
        _ => "",
    };

    /// <summary>Gives a content with those of the forms it draws, and of the forms these draw.</summary>
    private static string Drawn(string content, PdfDictionary? resources) => content + string.Concat((resources.GetDictionary(PdfName.Get("XObject")) ?? [])
        .Where(form => content.Contains($"/{form.Key.Value} Do", StringComparison.Ordinal)).Select(static form => (PdfStream)form.Value.Resolve()!)
        .Select(static form => Drawn(Text(form), form.Dictionary.GetDictionary(PdfName.Resources))));

    private static string Text(PdfStream stream) => Encoding.Latin1.GetString(stream.Decode().Span).Trim();

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return new PdfReader().Open(output.ToArray());
    }
}
