using System.Text.RegularExpressions;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Marks put in a layer (<see cref="PdfMark.Layer"/>), or seen on the screen or on paper alone (<see cref="PdfMark.Visibility"/>), in a layer: what is written, what it shows, and what is left once they are gone.</summary>
public sealed class MarkLayerTests
{
    private const string Existing = "/OCProperties << /OCGs [60 0 R 61 0 R 62 0 R] /D << /Name (Main) /OFF [61 0 R] /Order [60 0 R 61 0 R 62 0 R] >> >>";

    /// <summary>What has a mark seen on paper or on the screen alone written in a layer.</summary>
    private const string Tagged = "/MarkInfo << /Marked true >>";

    private static readonly PdfFontRegistry Fonts = new(fonts => fonts.AddFont(TestFonts.PathOf(TestFonts.NotoSansLatin)));
    private static readonly PdfStamper Stamper = new(Fonts);
    private static readonly PdfStamper Replacing = new(Fonts, options => options.ReplaceMarks());

    public static TheoryData<string, PdfSaveMode> Marks =>
        new MatrixTheoryData<string, PdfSaveMode>(["stamp", "lines", "exhibit", "bates"], [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental]);

    [Theory]
    [MemberData(nameof(Marks))]
    public void Every_mark_is_written_in_the_layer_it_names_which_leaves_with_it(string kind, PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(2));
        Put(Stamper, document, kind, "Mentions", PdfVisibility.EverywhereAlike);

        using var saved = Reopened(document, mode);
        Named(saved).Should().Be("Mentions");
        LayersOf(saved, 0).Should().Equal("Mentions");
        LayersOf(saved, 1).Should().Equal("Mentions");
        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().StartWith("Q BDC BDC q").And.EndWith("Q EMC EMC");
        saved.Diagnostics.Should().BeEmpty();

        var mark = Stamper.Find(saved).Should().ContainSingle().Subject;
        Stamper.Remove(saved, mark.Id).Should().Be(2);
        using var plain = Reopened(saved, mode);
        plain.Catalog!.ContainsKey(LayerKeys.OCProperties).Should().BeFalse("the document had no layer");

        // Taken back before it is saved.
        Stamper.Remove(document, mark.Id).Should().Be(2);
        document.Catalog!.ContainsKey(LayerKeys.OCProperties).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void Every_mark_is_seen_on_paper_alone_or_on_the_screen_alone(string kind, PdfSaveMode mode)
    {
        foreach (var isPrinted in (ReadOnlySpan<bool>)[true, false])
        {
            using var document = Open(ImposedDocument.Of(2, Tagged));
            Put(Stamper, document, kind, null, isPrinted ? PdfVisibility.OnlyWhenPrinted : PdfVisibility.OnlyOnScreen);

            using var saved = Reopened(document, mode);
            var layer = saved.Layers.Should().ContainSingle().Subject;
            layer.Name.Should().Be(isPrinted ? "Printed only" : "On screen only");
            LayersOf(saved, 1).Should().Equal(layer.Name);
            saved.Layers.VisibilityFor(PdfLayerEvent.Print).Shows(layer).Should().Be(isPrinted);
            saved.Layers.VisibilityFor(PdfLayerEvent.View).Shows(layer).Should().Be(!isPrinted);

            Stamper.Remove(saved, Stamper.Find(saved)[0].Id);
            saved.Catalog!.ContainsKey(LayerKeys.OCProperties).Should().BeFalse();
        }
    }

    [Fact]
    public void A_mark_in_a_layer_and_printed_only_waits_on_both()
    {
        using var document = Open(ImposedDocument.Of(1, Tagged));
        Put(Stamper, document, "stamp", "Mentions", PdfVisibility.OnlyWhenPrinted);

        using var saved = Reopened(document);
        LayersOf(saved, 0).Should().Equal("Mentions", "Printed only");
        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().StartWith("Q BDC BDC BDC q").And.EndWith("Q EMC EMC EMC");

        Stamper.Remove(saved, PdfMarkId.Stamp);
        saved.Layers.Should().BeEmpty();
    }

    [Fact]
    public void A_layer_the_document_has_is_the_marks_and_stays_once_it_is_gone()
    {
        using var document = Open(Layered());
        Put(Stamper, document, "stamp", "Hidden", PdfVisibility.EverywhereAlike);

        using var saved = Reopened(document);
        Named(saved).Should().Be("Shown, Hidden, Shown");
        LayersOf(saved, 0).Should().Equal("Hidden");
        saved.Layers.Default.Shown.Should().HaveCount(2, "the layer stays hidden");
        Stamper.Remove(saved, PdfMarkId.Stamp);
        Named(saved).Should().Be("Shown, Hidden, Shown");
    }

    [Fact]
    public void Of_several_layers_of_a_name_the_first_is_taken_which_is_said_once()
    {
        using var document = Open(Layered());
        Put(Stamper, document, "stamp", "Shown", PdfVisibility.EverywhereAlike);
        Put(Stamper, document, "bates", "Shown", PdfVisibility.EverywhereAlike);
        using var output = new MemoryStream();

        var result = document.Save(output);

        result.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.LayerNameAmbiguous && entry.Message.Contains("\"Shown\"") && entry.Message.Contains("object 60"));
        using var saved = Open(output.ToArray());
        LayersOf(saved, 0).Should().Equal("Shown", "Shown");
        saved.Layers.Should().HaveCount(3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_layer_created_for_marks_leaves_with_the_last_of_them(bool isSaved)
    {
        var document = Open(ImposedDocument.Of(1));
        Put(Stamper, document, "stamp", "Mentions", PdfVisibility.EverywhereAlike);
        document = isSaved ? Reopened(document) : document;
        Put(Stamper, document, "bates", "Mentions", PdfVisibility.EverywhereAlike);
        document.Layers.Should().ContainSingle("the second mark goes in the layer of the first");

        Stamper.Remove(document, PdfMarkId.Stamp);
        document.Layers.Should().ContainSingle("a mark is still in it");
        document = isSaved ? Reopened(document) : document;
        document.Layers.Should().ContainSingle();
        Stamper.Remove(document, PdfMarkId.Bates);

        document.Layers.Should().BeEmpty();
        document.Dispose();
    }

    [Fact]
    public void A_layer_another_documents_page_brought_stays_while_a_mark_is_in_it()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).KnownAs("letterhead").Build());
        using var stamped = Reopened(document);
        Named(stamped).Should().Be("Shown, Hidden, Shown");
        Put(Stamper, stamped, "stamp", "Hidden", PdfVisibility.EverywhereAlike);

        Stamper.Remove(stamped, (PdfMarkId)"letterhead");

        Named(stamped).Should().Be("Hidden");
    }

    [Theory]
    [InlineData("Mentions", PdfVisibility.EverywhereAlike)]
    [InlineData(null, PdfVisibility.OnlyOnScreen)]
    [InlineData("Mentions", PdfVisibility.OnlyWhenPrinted)]
    public void A_mark_replaced_keeps_its_layer(string? layer, PdfVisibility visibility)
    {
        var document = Open(ImposedDocument.Of(3, Tagged));

        for (var save = 0; save < 3; save++)
        {
            // Page by page, as a caller that says something else on each does.
            foreach (var page in (ReadOnlySpan<int>)[0, 1, 2])
            {
                Replacing.Stamp(document, Stamp(layer, visibility).ToBuilder().OnPages(page).Build());
            }

            var saved = Reopened(document);
            document.Dispose();
            document = saved;
            document.Layers.Should().HaveCount((layer is null ? 0 : 1) + (visibility == PdfVisibility.EverywhereAlike ? 0 : 1));
            LayersOf(document, 2).Should().HaveCount(document.Layers.Count);
        }

        // Seen everywhere now, and in no layer.
        Replacing.Stamp(document, Stamp(null, PdfVisibility.EverywhereAlike));
        document.Layers.Should().BeEmpty();
        document.Dispose();
    }

    /// <summary>A page that needs a limit of its own to be gone through is not, where a page marked before has the layer.</summary>
    [Theory]
    [InlineData(2, 0, 1, 2)]
    [InlineData(1, 1, 0, 2)]
    public void A_page_is_not_gone_through_for_a_layer_a_mark_was_put_in(int heavy, params int[] order)
    {
        var entries = Enumerable.Repeat("", 3).ToArray();
        entries[heavy] = $"/Resources << /Pattern << /Z << /Q [{string.Concat(Enumerable.Repeat("0 ", 5000))}] >> >> >>";
        using var stamped = Open(ImposedDocument.Of(entries));
        Replacing.Stamp(stamped, Stamp("Old", PdfVisibility.EverywhereAlike));
        using var output = new MemoryStream();
        _ = stamped.Save(output);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 150_000 } }).Open(output.ToArray());

        foreach (var page in order)
        {
            Replacing.Stamp(document, Stamp("Old", PdfVisibility.EverywhereAlike).ToBuilder().OnPages(page).Build());
        }

        document.Layers.Should().ContainSingle();
    }

    /// <summary>A layer goes with the last mark in it, however the pages are gone through, at a cost that follows the pages.</summary>
    [Theory]
    [InlineData("in its layer", false)]
    [InlineData("in its layer", true)]
    [InlineData("in another layer", false)]
    [InlineData("in another layer", true)]
    [InlineData("printed only", false)]
    [InlineData("printed only", true)]
    [InlineData("printed only, in a layer", false)]
    [InlineData("in no layer", true)]
    public void Marks_in_a_layer_are_replaced_page_by_page_at_the_cost_of_each(string kind, bool isLastFirst)
    {
        const int Pages = 2000;
        var (had, becomes) = kind switch
        {
            "in its layer" => (Stamp("Old", PdfVisibility.EverywhereAlike), Stamp("Old", PdfVisibility.EverywhereAlike)),
            "in another layer" => (Stamp("Old", PdfVisibility.EverywhereAlike), Stamp("New", PdfVisibility.EverywhereAlike)),
            "printed only" => (Stamp("Old", PdfVisibility.OnlyWhenPrinted), Stamp("Old", PdfVisibility.OnlyWhenPrinted)),
            "printed only, in a layer" => (Stamp("Old", PdfVisibility.EverywhereAlike), Stamp("Old", PdfVisibility.OnlyWhenPrinted)),
            _ => (Stamp("Old", PdfVisibility.EverywhereAlike), Stamp(null, PdfVisibility.EverywhereAlike)),
        };
        using var stamped = Open(ImposedDocument.Of(Pages));
        Replacing.Stamp(stamped, had);
        using var document = Reopened(stamped);
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var page = 0; page < Pages; page++)
        {
            Replacing.Stamp(document, becomes.ToBuilder().OnPages(isLastFirst ? Pages - 1 - page : page).Build());

            if (page == Pages - 2)
            {
                document.Layers.Should().ContainSingle(static layer => layer.Name == "Old", "a page has a mark in it still");
            }
        }

        // The edits made were copied at each call: 400 MB at least, and four times that for twice the pages.
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(200_000_000);
        Named(document).Should().Be(becomes.Layer?.Value ?? "");
        using var saved = Reopened(document);
        saved.Layers.Select(static layer => layer.Name).Should().Equal(document.Layers.Select(static layer => layer.Name));
        Stamper.Find(saved).Should().ContainSingle().Which.Pages.Should().HaveCount(Pages);
    }

    /// <summary>A document that considers no layer considers the one its marks seen on paper alone go in, which they all share.</summary>
    [Fact]
    public void Marks_seen_on_paper_alone_share_a_layer_where_the_document_considers_none()
    {
        using var document = Open(ImposedDocument.Of(1, $"{Tagged} /OCProperties << /OCGs [] /D << /Intent [] >> >>"));

        for (var mark = 0; mark < 3; mark++)
        {
            Stamper.Stamp(document, PdfStamp.CreateBuilder().KnownAs($"mark{mark}").Line("COPY").Build() with { Visibility = PdfVisibility.OnlyWhenPrinted });
        }

        using var saved = Reopened(document);
        var layer = saved.Layers.Should().ContainSingle().Subject;
        saved.Layers.VisibilityFor(PdfLayerEvent.View).Shows(layer).Should().BeFalse();
        saved.Layers.VisibilityFor(PdfLayerEvent.Print).Shows(layer).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_layer_that_no_longer_shows_marks_where_they_are_to_be_seen_is_not_taken(bool isHidden)
    {
        using var document = Open(ImposedDocument.Of(1, Tagged));
        Put(Stamper, document, "stamp", null, PdfVisibility.OnlyWhenPrinted);
        using var saved = Reopened(document);
        var catalog = saved.Catalog!.Clone();
        var properties = catalog.GetDictionary(LayerKeys.OCProperties)!.Clone();
        var configuration = properties.GetDictionary(LayerKeys.D)!.Clone();
        configuration.Remove(LayerKeys.AS);

        if (isHidden)
        {
            configuration.Set(PdfName.Get("OFF"), new PdfArray([properties.GetArray(PdfName.Get("OCGs"))![0]]));
        }

        properties.Set(LayerKeys.D, configuration);
        catalog.Set(LayerKeys.OCProperties, properties);
        saved.SetObject(((PdfReference)saved.Trailer.GetRaw(PdfName.Root)!).Id, catalog);

        Put(Stamper, saved, "bates", null, PdfVisibility.OnlyWhenPrinted);
        Put(Stamper, saved, "lines", null, PdfVisibility.OnlyWhenPrinted);

        using var again = Reopened(saved);
        again.Layers.Should().HaveCount(2, "the one made in its place is taken by the next");
        again.Layers.VisibilityFor(PdfLayerEvent.View).Shows(again.Layers.Last()).Should().BeFalse();
    }

    [Theory]
    [InlineData(StampConformanceTests.A1, "Mentions", PdfVisibility.EverywhereAlike, "*PDF/A-1b*ISO 19005-1, 6.1.13*put the mark in no layer*")]
    [InlineData(StampConformanceTests.A2, null, PdfVisibility.OnlyWhenPrinted, "*PDF/A-2b*/AS*ISO 19005-2, 6.9*EverywhereAlike*")]
    public void A_mark_whose_layer_breaks_a_claim_is_refused_or_has_the_claim_taken_out(string claim, string? layer, PdfVisibility visibility, string message)
    {
        using var document = Open(StampConformanceTests.Claiming(claim, 3, language: "/Lang (en) " + Tagged));

        foreach (var kind in (ReadOnlySpan<string>)["stamp", "lines", "exhibit", "bates"])
        {
            FluentActions.Invoking(() => Put(Stamper, document, kind, layer, visibility, embedded: true)).Should().Throw<PdfConformanceException>().WithMessage(message);
            (document.Changes?.IsEmpty ?? true).Should().BeTrue();
        }

        Put(new PdfStamper(Fonts, options => options.RemoveBrokenClaims()), document, "stamp", layer, visibility, embedded: true);
        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StampConformanceClaimRemoved);
        using var saved = Reopened(document);
        saved.Claims.Read().Claims.PdfAPart.Should().Be(0);
        LayersOf(saved, 0).Should().ContainSingle();
    }

    [Theory]
    [InlineData(StampConformanceTests.A2, "Mentions", PdfVisibility.EverywhereAlike)]
    [InlineData(StampConformanceTests.A4, "Mentions", PdfVisibility.OnlyOnScreen)]
    [InlineData(StampConformanceTests.UA1, "Mentions", PdfVisibility.EverywhereAlike)]
    public void A_mark_whose_layer_a_claim_allows_leaves_it(string claim, string layer, PdfVisibility visibility)
    {
        using var document = Open(StampConformanceTests.Claiming(claim, 3));

        Put(Stamper, document, "stamp", layer, visibility, embedded: true);

        document.PendingReport.Entries.Should().BeEmpty();
        document.Claims.Read().Any.Should().BeTrue();
    }

    [Fact]
    public void A_mark_refused_says_nothing_of_the_layer_it_names()
    {
        using var document = Open(StampConformanceTests.Claiming(
            StampConformanceTests.A2, 3, language: "/Lang (en) /OCProperties << /OCGs [60 0 R 61 0 R] /D << /Name (A) >> >>"));
        var group = new PdfDictionary();
        group.Set(PdfName.Type, LayerKeys.OCG);
        group.Set(LayerKeys.Name, PdfString.FromText("Twice"));
        document.SetObject(new PdfObjectId(60, 0), group);
        document.SetObject(new PdfObjectId(61, 0), group.Clone());

        FluentActions.Invoking(() => Put(Stamper, document, "bates", "Twice", PdfVisibility.OnlyWhenPrinted, embedded: true)).Should().Throw<PdfConformanceException>();
        document.PendingReport.Entries.Should().BeEmpty();

        Put(Stamper, document, "bates", "Twice", PdfVisibility.EverywhereAlike, embedded: true);
        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.LayerNameAmbiguous);
    }

    [Fact]
    public void A_mark_in_a_layer_the_document_has_needs_the_version_that_has_them()
    {
        var file = ImposedDocument.Of([""], "/OCProperties << /OCGs [30 0 R] /D << /Name (A) >> >>", more: static more => more.WithObject(30, "<< /Type /OCG /Name (Old) >>"));
        "4"u8.CopyTo(file.AsSpan("%PDF-1.".Length));
        using var document = Open(file);
        Put(Stamper, document, "stamp", "Old", PdfVisibility.EverywhereAlike);

        using var saved = Reopened(document);
        saved.Version.Should().Be(PdfVersion.Pdf15);
    }

    [Fact]
    public void A_layer_the_document_has_asks_nothing_of_its_claim()
    {
        using var document = Open(StampConformanceTests.Claiming(
            StampConformanceTests.A1, 3, language: "/Lang (en) /OCProperties << /OCGs [60 0 R] /D << /Name (A) >> >>"));
        var group = new PdfDictionary();
        group.Set(PdfName.Type, LayerKeys.OCG);
        group.Set(LayerKeys.Name, PdfString.FromText("Mentions"));
        document.SetObject(new PdfObjectId(60, 0), group);

        FluentActions.Invoking(() => Put(Stamper, document, "stamp", "Mentions", PdfVisibility.EverywhereAlike, embedded: true)).Should().NotThrow();
        FluentActions.Invoking(() => Put(Stamper, document, "bates", "Other", PdfVisibility.EverywhereAlike, embedded: true)).Should().Throw<PdfConformanceException>();
    }

    [Fact]
    public void A_mark_that_draws_a_page_brings_its_layers_and_its_own()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).InLayer("Mentions").Build());

        using var saved = Reopened(document);
        Named(saved).Should().Be("Shown, Hidden, Shown, Mentions");
        LayersOf(saved, 0).Should().Equal("Mentions");
        Stamper.Remove(saved, PdfMarkId.Stamp);
        saved.Layers.Should().BeEmpty();
    }

    [Fact]
    public void A_mark_names_a_layer_by_a_text_a_file_writes_and_is_seen_in_one_of_three_ways()
    {
        FluentActions.Invoking(() => new PdfBatesNumbering { Visibility = (PdfVisibility)(-1) }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Visibility");
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().InLayer("")).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().InLayer("\uDC00")).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().InLayer(null!)).Should().Throw<ArgumentNullException>().WithParameterName("name");
        new PdfBatesNumbering { Layer = null }.Layer.Should().BeNull();
    }

    private static PdfStamp Stamp(string? layer, PdfVisibility visibility) => PdfStamp.CreateBuilder().Line("COPY").Build() with { Layer = layer is null ? null : (PdfLayerName)layer, Visibility = visibility };

    private static void Put(PdfStamper stamper, PdfDocument document, string kind, string? layer, PdfVisibility visibility, bool embedded = false)
    {
        var style = embedded ? PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Noto Sans").Build() : PdfTextStyle.Default;

        switch (kind)
        {
            case "stamp":
                stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").StyledAs(style).Build() with { Layer = layer is null ? null : (PdfLayerName)layer, Visibility = visibility });
                break;
            case "lines":
                stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Header(line => line.Center("Header")).StyledAs(style).Build() with { Layer = layer is null ? null : (PdfLayerName)layer, Visibility = visibility });
                break;
            case "exhibit":
                var exhibit = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").OnEveryPage().StyledAs(style).Build() with { Layer = layer is null ? null : (PdfLayerName)layer, Visibility = visibility };
                _ = stamper.Stamp(document, exhibit, [new PdfPiece(PdfExhibitNumber.Create("1"))]);
                break;
            default:
                _ = stamper.Number(document, PdfBatesNumbering.CreateBuilder().StyledAs(style).Build() with { Layer = layer is null ? null : (PdfLayerName)layer, Visibility = visibility }, (PdfBatesNumber)1);
                break;
        }
    }

    /// <summary>Gives the names of the layers the content of page <paramref name="index"/> is marked with, the outermost first.</summary>
    private static List<string> LayersOf(PdfDocument document, int index)
    {
        var page = StampedPage.Of(document, index);
        var properties = page.Resources.GetDictionary(LayerKeys.Properties);
        return
        [
            .. Regex.Matches(page.Suffix, "/OC /(\\S+) BDC")
                .Select(match => ((PdfDictionary)properties!.Get(PdfName.Get(match.Groups[1].Value))!).GetText(LayerKeys.Name)!),
        ];
    }

    private static string Named(PdfDocument document) => string.Join(", ", document.Layers.Select(static layer => layer.Name));

    private static byte[] Layered() => ImposedDocument.Of(
        ["/Resources << /Properties << /P1 60 0 R /P2 61 0 R >> >>"],
        Existing,
        file => file.WithObject(60, "<< /Type /OCG /Name (Shown) >>").WithObject(61, "<< /Type /OCG /Name (Hidden) >>").WithObject(62, "<< /Type /OCG /Name (Shown) >>"));

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return Open(output.ToArray());
    }
}
