using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>The layers of the pages stamps draw, once the stamps are replaced, removed or taken back: which leave the document's, and which stay.</summary>
public sealed class LayerRemovalTests
{
    private const string Layer = "<< /Type /OCG /Name (Own) >>";
    private const string Own = "/OCProperties << /OCGs [60 0 R] /D << /Name (Own) /OFF [60 0 R] /Order [60 0 R] >> >>";

    /// <summary>Two layers, one that its document hides, in every entry that names layers.</summary>
    private const string Letterhead =
        "/OCProperties << /OCGs [60 0 R 61 0 R] /D << /ON [60 0 R] /OFF [61 0 R] /Locked [61 0 R] /Order [60 0 R [(Drafts) 61 0 R]] /RBGroups [[60 0 R 61 0 R]] "
        + "/AS [<< /Event /Print /Category [/Print] /OCGs [60 0 R 61 0 R] >>] >> /Configs [<< /Name (Print) /ON [60 0 R] >>] >>";

    private static readonly PdfName Properties = PdfName.Get("OCProperties");
    private static readonly PdfMarkId First = (PdfMarkId)"first";
    private static readonly PdfMarkId Second = (PdfMarkId)"second";
    private static readonly PdfStamper Stamper = new();

    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_letterhead_replaced_leaves_no_layer_of_the_one_before(PdfSaveMode mode)
    {
        var document = Open(ImposedDocument.Of(2));

        for (var year = 0; year < 4; year++)
        {
            using var letterhead = Open(Layered(Letterhead));
            Stamper.Stamp(document, Drawing(letterhead, First));
            var saved = Reopened(document, mode);
            document.Dispose();
            document = saved;
        }

        using (document)
        {
            Named(document).Should().Be("Shown, Hidden");
            var listed = document.Catalog.GetDictionary(Properties)!;
            listed.GetArray(PdfName.Get("Configs"))!.Should().ContainSingle();
            listed.GetDictionary(PdfName.Get("D")).GetArray(PdfName.Get("Order"))!.Should().HaveCount(2);

            Stamper.Remove(document, First).Should().Be(2);
            using var plain = Reopened(document, mode);
            plain.Catalog!.ContainsKey(Properties).Should().BeFalse("the document had no layer");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_documents_own_layers_stay_as_they_were(PdfSaveMode mode)
    {
        using var document = Open(Layered(Own));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        using var stamped = Reopened(document, mode);
        Named(stamped).Should().Be("Shown, Shown, Hidden");

        Stamper.Remove(stamped, First);

        using var saved = Reopened(stamped, mode);
        Named(saved).Should().Be("Shown");
        var configuration = saved.Catalog.GetDictionary(Properties).GetDictionary(PdfName.Get("D"))!;
        configuration.Select(entry => entry.Key.Value).Should().BeEquivalentTo("Name", "OFF", "Order");
        configuration.GetArray(PdfName.Get("Order"))!.Should().ContainSingle();
        saved.Catalog.GetDictionary(Properties)!.ContainsKey(PdfName.Get("Configs")).Should().BeFalse();
    }

    [Fact]
    public void A_stamp_taken_back_leaves_the_document_as_it_was()
    {
        foreach (var file in new[] { ImposedDocument.Of(1), Layered(Own) })
        {
            using var document = Open(file);
            using var letterhead = Open(Layered(Letterhead));
            using var other = Open(Layered(Letterhead));
            Stamper.Stamp(document, Drawing(letterhead, First));
            Stamper.Stamp(document, Drawing(other, Second));
            Stamper.Remove(document, First);
            Stamper.Remove(document, Second);

            Bytes(document, PdfSaveMode.Incremental).Should().Equal(file);
        }
    }

    /// <summary>Lists that are objects of their own in the letterhead's file, as InDesign writes them, are read, and leave nothing behind.</summary>
    [Fact]
    public void A_letterhead_whose_lists_are_objects_leaves_the_document_as_it_was()
    {
        const string Listed = "/OCProperties << /OCGs 65 0 R /D 67 0 R /Configs [66 0 R] >>";
        var file = ImposedDocument.Of(
            ["/Resources << /Properties << /P1 60 0 R >> >>"],
            Listed,
            more => more.WithObject(60, "<< /Type /OCG /Name (Shown) >>").WithObject(61, "<< /Type /OCG /Name (Hidden) >>").WithObject(65, "[60 0 R 61 0 R]")
                .WithObject(66, "<< /Name (Print) /ON 65 0 R >>").WithObject(67, "<< /OFF 68 0 R /Order 65 0 R >>").WithObject(68, "[61 0 R]"));
        var plain = ImposedDocument.Of(1);
        using var document = Open(plain);
        using var letterhead = Open(file);
        Stamper.Stamp(document, Drawing(letterhead, First));
        Named(document).Should().Be("Shown, Hidden");
        document.Catalog.GetDictionary(Properties).GetDictionary(PdfName.Get("D")).GetArray(PdfName.Get("OFF"))!.Should().ContainSingle();

        Stamper.Remove(document, First);
        Bytes(document, PdfSaveMode.Incremental).Should().Equal(plain);

        // The document's own keep what they hide.
        using var own = Open(file);
        using var other = Open(Layered(Letterhead));
        Stamper.Stamp(own, Drawing(other, First));
        Named(own).Should().Be("Shown, Hidden, Shown, Hidden");
        own.Catalog.GetDictionary(Properties).GetDictionary(PdfName.Get("D")).GetArray(PdfName.Get("OFF"))!.Should().HaveCount(2);
    }

    /// <summary>An invoice PDFMaker wrote keeps its layer out of a viewer's list with an empty order: a letterhead's layers, ordered or not, come and leave without a change to that.</summary>
    [Theory]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 0)]
    [InlineData("vendor/pdf-association/handwritten-utf16le-strings.pdf", 2)]
    public void The_empty_order_of_an_invoice_stays(string letterhead, int ordered)
    {
        using var document = Open(File.ReadAllBytes(Corpus.PathOf("vendor/uk-ogl/pdfmaker21-ozev-sample-invoice.pdf")));
        using var source = Open(File.ReadAllBytes(Corpus.PathOf(letterhead)));
        Stamper.Stamp(document, Drawing(source, First));
        using var stamped = Reopened(document, PdfSaveMode.Incremental);
        Orders(stamped).Should().Be(ordered);

        Stamper.Remove(stamped, First);

        using var plain = Reopened(stamped, PdfSaveMode.Incremental);
        plain.Catalog.GetDictionary(Properties).GetArray(PdfName.Get("OCGs"))!.Should().ContainSingle();
        Orders(plain).Should().Be(0);

        static int? Orders(PdfDocument read) => read.Catalog.GetDictionary(Properties).GetDictionary(PdfName.Get("D")).GetArray(PdfName.Get("Order"))?.Count;
    }

    /// <summary>Radio button groups and usage applications that are objects come with a letterhead, and leave with it; the document's own stay the objects they are.</summary>
    [Fact]
    public void Radio_button_groups_and_usage_that_are_objects_come_and_leave_with_a_letterhead()
    {
        var file = ImposedDocument.Of(
            ["/Resources << /Properties << /P1 60 0 R >> >>"],
            "/OCProperties << /OCGs [60 0 R 61 0 R] /D << /RBGroups [65 0 R] /AS [66 0 R << /Event /Print /OCGs 65 0 R >>] >> >>",
            more => more.WithObject(60, "<< /Type /OCG /Name (Shown) >>").WithObject(61, "<< /Type /OCG /Name (Hidden) >>").WithObject(65, "[60 0 R 61 0 R]")
                .WithObject(66, "<< /Event /View /Category [/Zoom] /OCGs 65 0 R >>"));
        using var document = Open(file);
        using var letterhead = Open(file);
        Stamper.Stamp(document, Drawing(letterhead, First));
        using var stamped = Reopened(document, PdfSaveMode.Incremental);
        Counts(stamped).Should().Be((2, 4));

        Stamper.Remove(stamped, First);

        using var plain = Reopened(stamped, PdfSaveMode.Incremental);
        Named(plain).Should().Be("Shown, Hidden");
        Counts(plain).Should().Be((1, 2));
        var configuration = plain.Catalog.GetDictionary(Properties).GetDictionary(PdfName.Get("D"));
        ((PdfReference)configuration.GetArray(PdfName.Get("RBGroups"))![0]).Id.Number.Should().Be(65);
        ((PdfReference)configuration.GetArray(PdfName.Get("AS"))![0]).Id.Number.Should().Be(66);

        static (int Groups, int Usage) Counts(PdfDocument read)
        {
            var configuration = read.Catalog.GetDictionary(Properties).GetDictionary(PdfName.Get("D"));
            return (configuration.GetArray(PdfName.Get("RBGroups"))!.Count, configuration.GetArray(PdfName.Get("AS"))!.Count);
        }
    }

    /// <summary>One used since the stamp was put stays listed, though the document had no layer before.</summary>
    [Fact]
    public void A_layer_used_since_a_stamp_stays_when_the_stamp_is_taken_back()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        var hidden = document.Catalog.GetDictionary(Properties).GetArray(PdfName.Get("OCGs"))![1];
        var page = document.Pages[(PdfPageIndex)0];
        var edited = page.Dictionary.Clone();
        edited.Set(PdfName.Annots, new PdfArray([Holding("OC", hidden)]));
        document.SetObject(page.Id!.Value, edited);

        Stamper.Remove(document, First);

        Named(document).Should().Be("Hidden");
    }

    [Fact]
    public void A_layer_that_another_mark_brought_stays()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        Stamper.Stamp(document, Drawing(letterhead, Second));
        using var stamped = Reopened(document);

        Stamper.Remove(document, First);
        Named(document).Should().Be("Shown, Hidden");

        Stamper.Remove(stamped, First);
        Named(stamped).Should().Be("Shown, Hidden");
        using var one = Reopened(stamped);
        Stamper.Remove(one, Second);
        one.Catalog!.ContainsKey(Properties).Should().BeFalse();
    }

    /// <summary>An exhibit stamp put in the place of a letterhead takes its layers away, on the pages it says nothing on too; where they cannot be looked for, no separator is left either.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_exhibit_stamp_that_replaces_a_letterhead_takes_its_layers_away(bool isLimited)
    {
        var file = ImposedDocument.Of([$"/Annots [{string.Concat(Enumerable.Repeat("<<>> ", isLimited ? 1000 : 1))}]", ""]);
        using var document = Open(file);
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        var saved = Bytes(document, PdfSaveMode.Incremental);
        using var stamped = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = isLimited ? 10_000 : 1_000_000 } }).Open(saved);
        var exhibit = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").LeavePagesUnnumbered().OnFirstPage().InsertSeparators().KnownAs(First.Value).Build();
        var put = () => Stamper.Stamp(stamped, exhibit, [new PdfPiece(PdfExhibitNumber.Create("1"))]);

        if (isLimited)
        {
            put.Should().Throw<PdfLimitExceededException>();
            stamped.Pages.Count.Should().Be(2);
            Bytes(stamped, PdfSaveMode.Incremental).Should().Equal(saved);
            return;
        }

        put.Should().NotThrow();
        stamped.Pages.Count.Should().Be(3);
        stamped.Catalog!.ContainsKey(Properties).Should().BeFalse();
    }

    [Theory]
    [InlineData("resources")]
    [InlineData("appearance")]
    [InlineData("annotation")]
    public void A_layer_a_page_uses_stays_and_the_others_go(string kind)
    {
        using var document = Open(ImposedDocument.Of(["", ""]));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));
        using var stamped = Reopened(document);
        var hidden = (PdfReference)stamped.Catalog.GetDictionary(Properties).GetArray(PdfName.Get("OCGs"))![1];
        var page = stamped.Pages[(PdfPageIndex)1];
        var edited = page.Dictionary.Clone();
        var used = new PdfDictionary();
        used.Set(PdfName.Get("OC"), hidden);

        if (kind == "resources")
        {
            var form = stamped.AddObject(new PdfStream(used, PdfStreamData.FromMemory(Array.Empty<byte>())));
            edited.Set(PdfName.Resources, Holding("XObject", Holding("Fm0", form)));
        }
        else
        {
            var annotation = kind == "annotation" ? used : Holding("AP", Holding("N", stamped.AddObject(new PdfStream(used, PdfStreamData.FromMemory(Array.Empty<byte>())))));
            annotation.Set(PdfName.Get("P"), stamped.ReferenceTo(stamped.Pages[(PdfPageIndex)0].Id!.Value));
            edited.Set(PdfName.Annots, new PdfArray([annotation, PdfNull.Instance]));
        }

        stamped.SetObject(page.Id!.Value, edited);
        Stamper.Remove(stamped, First).Should().Be(1);

        Named(stamped).Should().Be("Hidden");
    }

    [Fact]
    public void What_is_no_list_of_layers_stays_as_it_is()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        using var stamped = Reopened(document);
        var catalog = stamped.Catalog!.Clone();
        var root = ((PdfReference)stamped.Trailer.GetRaw(PdfName.Root)!).Id;
        var odd = Holding("OCGs", PdfInteger.Create(1));
        catalog.Set(Properties, odd);
        stamped.SetObject(root, catalog);

        Stamper.Remove(stamped, First).Should().Be(1);

        stamped.Catalog.GetDictionary(Properties)!.Get(PdfName.Get("OCGs")).Should().Be(PdfInteger.Create(1));
    }

    /// <summary>What other entries of a list are, and arrays nested in arrays, stay in their order.</summary>
    [Fact]
    public void Only_what_names_the_layers_leaves_the_lists()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        using var stamped = Reopened(document);
        var kept = stamped.AddObject(Holding("Type", PdfName.Get("OCG")));
        var catalog = stamped.Catalog!.Clone();
        var listed = catalog.GetDictionary(Properties)!.Clone();
        var groups = listed.GetArray(PdfName.Get("OCGs"))!;
        var (shown, hidden) = (groups[0], groups[1]);
        listed.Set(PdfName.Get("OCGs"), new PdfArray([shown, kept, hidden]));
        var configuration = new PdfDictionary();
        configuration.Set(PdfName.Get("Order"), new PdfArray([new PdfArray([PdfString.FromText("Gone"), shown, new PdfArray([hidden])]), new PdfArray([PdfString.FromText("Empty")]), new PdfArray([hidden, new PdfArray([kept])])]));
        configuration.Set(PdfName.Get("AS"), new PdfArray([PdfNull.Instance, Holding("OCGs", new PdfArray([shown, kept])), Holding("OCGs", new PdfArray([kept])), Holding("OCGs", new PdfArray([shown]))]));
        listed.Set(PdfName.Get("D"), configuration);
        listed.Set(PdfName.Get("Configs"), new PdfArray([PdfNull.Instance, Holding("Name", PdfString.FromText("Plain")), Holding("ON", new PdfArray([shown])), Holding("OFF", new PdfArray([shown, kept]))]));
        catalog.Set(Properties, listed);
        stamped.SetObject(((PdfReference)stamped.Trailer.GetRaw(PdfName.Root)!).Id, catalog);

        Stamper.Remove(stamped, First);

        var left = stamped.Catalog.GetDictionary(Properties)!;
        var name = kept.ToString();
        Written(left.GetArray(PdfName.Get("OCGs"))!).Should().Be($"[{name}]");
        Written(left.GetDictionary(PdfName.Get("D"))!.GetArray(PdfName.Get("Order"))!).Should().Be($"[[Empty] [[{name}]]]");
        left.GetDictionary(PdfName.Get("D"))!.GetArray(PdfName.Get("AS"))!.Should().HaveCount(3);
        left.GetArray(PdfName.Get("Configs"))!.Should().HaveCount(3);
    }

    /// <summary>A guard that stops the look for what uses a layer leaves every one, or, where the caller asked for it, throws with nothing removed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_document_not_read_whole_keeps_its_layers(bool throws)
    {
        // Appearances of 50 KB in turn in two object streams, which looking at them decodes again and again.
        var junk = new string('x', 50_000);
        (int, string)[] members =
        [
            (14, "<< /Type /Pages /Kids [16 0 R] /Count 1 /MediaBox [0 0 200 300] >>"),
            (16, $"<< /Type /Page /Parent 14 0 R /Annots [{string.Concat(Enumerable.Range(20, 8).Select(number => $"<< /AP {number} 0 R >> "))}] >>"),
            .. Enumerable.Range(20, 8).Select(number => (number, $"<< /N << /Junk ({junk}) >> >>")),
        ];
        using var document = Open(SaveTests.Alternating(members, "<< /Type /Catalog /Pages 14 0 R >>", "/Root 1 0 R"));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        var file = Bytes(document, PdfSaveMode.Incremental);
        using var stamped = new PdfReader(new PdfReaderOptions { ThrowOnLimit = throws, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } }).Open(file);
        var listed = Named(stamped);

        var remove = () => Stamper.Remove(stamped, First);

        if (throws)
        {
            remove.Should().Throw<PdfLimitExceededException>();
            Stamper.Find(stamped).Should().ContainSingle();
        }
        else
        {
            remove().Should().Be(1);
            Stamper.Find(stamped).Should().BeEmpty();
        }

        stamped.Reader.WalkDepth.Should().Be(0);
        Named(stamped).Should().Be(listed);
    }

    [Fact]
    public void A_record_that_lists_as_layers_what_are_none_is_not_ours()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        using var stamped = Reopened(document);
        Stamper.Find(stamped).Should().ContainSingle();
        var contents = (PdfArray)stamped.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents)!;
        var suffix = (PdfReference)contents[^1];
        var stream = (PdfStream)suffix.Resolve();

        foreach (var layers in new PdfObject[] { PdfInteger.Create(1), new PdfArray([PdfInteger.Create(1)]) })
        {
            var record = stream.Dictionary.GetDictionary(PageMarks.Key)!.Clone();
            var mark = ((PdfDictionary)record.GetArray(PdfName.Get("Marks"))![0]).Clone();
            mark.Set(PdfName.Get("Layers"), layers);
            record.Set(PdfName.Get("Marks"), new PdfArray([mark]));
            var dictionary = stream.Dictionary.Clone();
            dictionary.Set(PageMarks.Key, record);
            stamped.SetObject(suffix.Id, new PdfStream(dictionary, stream.Data));

            Stamper.Find(stamped).Should().BeEmpty();
        }
    }

    /// <summary>Lists and configurations that are objects are changed once, where they are, however many name them.</summary>
    [Fact]
    public void A_configuration_named_again_and_again_is_changed_once()
    {
        const int Times = 3_000;
        var own = string.Concat(Enumerable.Repeat("60 0 R ", Times));
        var file = ImposedDocument.Of(
            [""],
            $"/OCProperties << /OCGs [60 0 R] /D << /Order [60 0 R 72 0 R 72 0 R] >> /Configs [{string.Concat(Enumerable.Repeat("70 0 R ", Times))}] >>",
            more => more.WithObject(60, Layer).WithObject(70, $"<< /ON [{own}] >>").WithObject(71, $"<< /Event /Print /OCGs [{own}] >>").WithObject(72, "[(Own) 60 0 R]"));
        using var document = Open(file);
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        using var stamped = Reopened(document, PdfSaveMode.Incremental);
        var groups = stamped.Catalog.GetDictionary(Properties)!.GetArray(PdfName.Get("OCGs"))!;
        var (ours, shown) = (groups[0], groups[1]);

        // The brought layer is named by the shared objects too; a stamping merges the usage applications it reads.
        var catalog = stamped.Catalog!.Clone();
        var edited = catalog.GetDictionary(Properties)!.Clone();
        var configuration = edited.GetDictionary(PdfName.Get("D"))!.Clone();
        configuration.Set(PdfName.Get("AS"), new PdfArray(Enumerable.Repeat<PdfObject>(stamped.ReferenceTo(new PdfObjectId(71, 0)), Times)));
        edited.Set(PdfName.Get("D"), configuration);
        catalog.Set(Properties, edited);
        stamped.SetObject(((PdfReference)stamped.Trailer.GetRaw(PdfName.Root)!).Id, catalog);
        stamped.SetObject(new PdfObjectId(70, 0), Holding("ON", new PdfArray([.. Enumerable.Repeat(ours, Times), shown])));
        stamped.SetObject(new PdfObjectId(71, 0), Holding("OCGs", new PdfArray([.. Enumerable.Repeat(ours, Times), shown])));
        stamped.SetObject(new PdfObjectId(72, 0), new PdfArray([PdfString.FromText("Both"), shown, ours]));

        Stamper.Remove(stamped, First);

        var saved = Bytes(stamped, PdfSaveMode.FullRewrite);
        saved.Length.Should().BeLessThan(400_000);
        using var read = Open(saved);
        var listed = read.Catalog.GetDictionary(Properties)!;
        listed.GetArray(PdfName.Get("Configs"))!.Should().HaveCount(Times);
        ((PdfDictionary)listed.GetArray(PdfName.Get("Configs"))![0].Resolve()).GetArray(PdfName.Get("ON"))!.Should().HaveCount(Times);
        listed.GetDictionary(PdfName.Get("D")).GetArray(PdfName.Get("AS"))!.Should().HaveCount(Times);
        ((PdfArray)listed.GetDictionary(PdfName.Get("D")).GetArray(PdfName.Get("Order"))![1].Resolve()).Should().HaveCount(2);
    }

    /// <summary>A list, a configuration or an application that is an object goes with the last layer it named, from every list that names it.</summary>
    [Fact]
    public void An_object_that_named_the_layers_alone_leaves_the_lists_that_name_it()
    {
        using var document = Open(Layered(Own));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        using var stamped = Reopened(document);
        var catalog = stamped.Catalog!.Clone();
        var listed = catalog.GetDictionary(Properties)!.Clone();
        var groups = listed.GetArray(PdfName.Get("OCGs"))!;
        var (kept, shown) = (groups[0], groups[1]);
        PdfReference Added(PdfObject value) => stamped.AddObject(value);
        var gone = Added(new PdfArray([PdfString.FromText("Gone"), shown]));
        var looped = Added(PdfNull.Instance);
        stamped.SetObject(looped.Id, new PdfArray([shown, kept, looped]));
        var configuration = Holding("Order", Added(new PdfArray([kept, gone, gone, looped])));
        configuration.Set(PdfName.Get("ON"), Added(new PdfArray([shown])));
        var application = Added(Holding("OCGs", new PdfArray([shown])));
        configuration.Set(PdfName.Get("AS"), Added(new PdfArray([application, application])));
        listed.Set(PdfName.Get("D"), Added(configuration));
        var print = Added(Holding("ON", new PdfArray([shown])));
        listed.Set(PdfName.Get("Configs"), Added(new PdfArray([print, print])));
        catalog.Set(Properties, listed);
        stamped.SetObject(((PdfReference)stamped.Trailer.GetRaw(PdfName.Root)!).Id, catalog);

        Stamper.Remove(stamped, First);

        var left = stamped.Catalog.GetDictionary(Properties)!;
        left.ContainsKey(PdfName.Get("Configs")).Should().BeFalse();
        var own = left.GetDictionary(PdfName.Get("D"))!;
        own.Select(entry => entry.Key.Value).Should().Equal("Order");
        Written(own.GetArray(PdfName.Get("Order"))!).Should().Be($"[{kept} {looped}]");
        Written((PdfArray)looped.Resolve()).Should().Be($"[{kept} {looped}]");
    }

    /// <summary>Annotations and resources all the pages share are gone through once, or weigh each time.</summary>
    [Theory]
    [InlineData("/Annots 70 0 R", "", false)]
    [InlineData("", "/Resources << /Properties << {0} >> >>", false)]
    [InlineData("/Annots [71 0 R 71 0 R 71 0 R]", "", false)]
    [InlineData("/Annots [{1}]", "", true)]
    public void What_the_pages_share_is_gone_through_once(string page, string tree, bool refused)
    {
        const int Pages = 200;
        const int Entries = 1_000;
        var names = string.Concat(Enumerable.Range(0, Entries).Select(name => $"/N{name} 80 0 R "));
        var direct = string.Concat(Enumerable.Repeat("<<>> ", Entries));
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Count {Pages} /MediaBox [0 0 200 300] /Kids [{string.Concat(Enumerable.Range(1000, Pages).Select(number => $"{number} 0 R "))}] {tree.Replace("{0}", names)} >>")
            .WithObject(70, $"[{direct}]").WithObject(71, "<< /Type /Annot >>").WithObject(80, "<< /Type /Other >>");

        for (var number = 1000; number < 1000 + Pages; number++)
        {
            _ = file.WithObject(number, $"<< /Type /Page /Parent 2 0 R {page.Replace("{1}", direct)} >>");
        }

        using var document = Open(file.BuildClassic(1));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));
        using var stamped = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 2_000_000 } }).Open(Bytes(document, PdfSaveMode.Incremental));

        var remove = () => Stamper.Remove(stamped, First);

        if (refused)
        {
            remove.Should().Throw<PdfLimitExceededException>();
            Named(stamped).Should().Be("Shown, Hidden");
        }
        else
        {
            remove().Should().Be(1);
            stamped.Catalog!.ContainsKey(Properties).Should().BeFalse();
        }
    }

    /// <summary>The layers of a stamping are written once, and not in each page's record, where they are many.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void Many_layers_are_listed_once_for_all_the_pages(PdfSaveMode mode)
    {
        const int Layers = 500;
        const int Pages = 200;
        var numbers = Enumerable.Range(100, Layers).ToArray();
        var file = ImposedDocument.Of(
            [""],
            $"/OCProperties << /OCGs [{string.Concat(numbers.Select(number => $"{number} 0 R "))}] /D << >> >>",
            more => Array.ForEach(numbers, number => more.WithObject(number, "<< /Type /OCG /Name (L) >>")));
        using var document = Open(ImposedDocument.Of(Pages));
        using var letterhead = Open(file);
        Stamper.Stamp(document, Drawing(letterhead, First));

        var saved = Bytes(document, mode);

        saved.Length.Should().BeLessThan(300_000, "each page's record would hold 4 KB of them");
        using var stamped = Open(saved);
        Stamper.Stamp(stamped, PdfStamp.CreateBuilder().Line("COPY").Build());
        using var again = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 } }).Open(Bytes(stamped, mode));
        Stamper.Remove(again, First).Should().Be(Pages, "the list is read once, and not for each page");
        again.Catalog!.ContainsKey(Properties).Should().BeFalse();
    }

    /// <summary>What a page shows may lead to the page after it, which is looked at all the same.</summary>
    [Fact]
    public void A_layer_stays_that_a_page_uses_which_another_leads_to()
    {
        using var document = Open(ImposedDocument.Of(["", ""]));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));
        using var stamped = Reopened(document);
        var hidden = stamped.Catalog.GetDictionary(Properties).GetArray(PdfName.Get("OCGs"))![1];
        var (first, second) = (stamped.Pages[(PdfPageIndex)0], stamped.Pages[(PdfPageIndex)1]);
        var leading = first.Dictionary.Clone();
        leading.Set(PdfName.Annots, new PdfArray([Holding("AP", Holding("N", stamped.ReferenceTo(second.Id!.Value)))]));
        stamped.SetObject(first.Id!.Value, leading);
        var layered = second.Dictionary.Clone();
        layered.Set(PdfName.Resources, Holding("Properties", Holding("P1", hidden)));
        stamped.SetObject(second.Id!.Value, layered);

        Stamper.Remove(stamped, First);

        Named(stamped).Should().Be("Hidden");
    }

    /// <summary>A name a page gives a layer is any, that of an entry of the page tree included.</summary>
    [Fact]
    public void A_layer_a_page_names_as_its_parent_stays()
    {
        using var document = Open(ImposedDocument.Of(["", ""]));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));
        using var stamped = Reopened(document);
        var hidden = stamped.Catalog.GetDictionary(Properties).GetArray(PdfName.Get("OCGs"))![1];
        var page = stamped.Pages[(PdfPageIndex)1];
        var edited = page.Dictionary.Clone();
        edited.Set(PdfName.Resources, Holding("Properties", Holding("Parent", hidden)));
        stamped.SetObject(page.Id!.Value, edited);

        Stamper.Remove(stamped, First);

        Named(stamped).Should().Be("Hidden");
    }

    /// <summary>What each entry gone through weighs, by the least limit under which the layers are taken out.</summary>
    [Theory]
    [InlineData("own", 100, 32)]
    [InlineData("list", 100, 16)]
    [InlineData("applications", 100, 16)]
    [InlineData("configuration", 100, 16)]
    [InlineData("names", 100, 16)]
    [InlineData("array", 100, 16)]
    [InlineData("chain", 100, 16)]
    [InlineData("used", 100, 0)]
    [InlineData("recorded", 100, 16)]
    [InlineData("again", 100, 0)]
    public void What_is_gone_through_weighs_by_its_entries(string shape, int more, int each)
    {
        var (few, many) = (Least(1), Least(1 + more));

        ((many - few) / (double)more).Should().BeApproximately(each, 1);

        int Least(int count)
        {
            using var document = Open(Shaped(shape, count));
            Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(0).KnownAs(First.Value).Build());
            using var edited = Reopened(document, PdfSaveMode.Incremental);
            var layer = edited.ReferenceTo(new PdfObjectId(61, 0));
            var layers = new PdfArray(Enumerable.Repeat<PdfObject>(layer, shape == "recorded" ? count : 1));
            Recorded(edited, shape == "recorded" ? edited.AddObject(layers) : layers);
            var stamped = Bytes(edited, PdfSaveMode.Incremental);

            var (low, high) = (0, 1_000_000);

            while (high - low > 1)
            {
                var limit = (low + high) / 2;
                using var read = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(stamped);

                try
                {
                    _ = Stamper.Remove(read, First);
                    high = limit;
                }
                catch (PdfLimitExceededException)
                {
                    low = limit;
                }
            }

            return high;
        }
    }

    /// <summary>A layer named through an object that is only a reference is the one it leads to, and one so listed is itself.</summary>
    [Theory]
    [InlineData(90, 61)]
    [InlineData(61, 90)]
    [InlineData(90, 90)]
    public void A_layer_used_through_a_reference_to_it_stays(int used, int recorded)
    {
        using var document = Open(ImposedDocument.Of(
            ["", $"/Resources << /Properties << /P1 {used} 0 R >> >>"],
            $"/OCProperties << /OCGs [60 0 R {recorded} 0 R] /D << >> >>",
            more => more.WithObject(60, Layer).WithObject(61, "<< /Type /OCG /Name (Hidden) >>").WithObject(90, "61 0 R")));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(0).KnownAs(First.Value).Build());
        using var stamped = Reopened(document, PdfSaveMode.Incremental);
        Recorded(stamped, new PdfArray([stamped.ReferenceTo(new PdfObjectId(60, 0)), stamped.ReferenceTo(new PdfObjectId(recorded, 0))]));

        Stamper.Remove(stamped, First).Should().Be(1);

        // Where the record names what leads to the layer a page uses by itself, nothing tells they are one.
        var left = stamped.Catalog.GetDictionary(Properties)?.GetArray(PdfName.Get("OCGs"))?.Count;
        left.Should().Be(used == 61 ? null : 1);
    }

    /// <summary>A chain of references gives what resolving it does, up to the longest that is followed.</summary>
    [Theory]
    [InlineData(PdfReference.MaxChainLength)]
    [InlineData(PdfReference.MaxChainLength + 1)]
    public void A_chain_of_references_is_followed_as_far_as_resolving_it(int links)
    {
        using var document = Open(ImposedDocument.Of([""], "", more =>
        {
            for (var link = 0; link < links; link++)
            {
                _ = more.WithObject(100 + link, link == links - 1 ? "(end)" : $"{101 + link} 0 R");
            }
        }));
        var first = document.ReferenceTo(new PdfObjectId(100, 0));

        LayerRemoval.Follow(first).Value.Should().Be(first.Resolve());
        (LayerRemoval.Follow(first).Value is PdfString).Should().Be(links == PdfReference.MaxChainLength);
    }

    /// <summary>What another mark of the library draws with keeps its layers, whatever its record says it brought.</summary>
    [Fact]
    public void A_layer_that_the_resources_of_another_mark_name_stays()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        Stamper.Stamp(document, Drawing(letterhead, Second));
        using var stamped = Reopened(document);
        Recorded(stamped, new PdfArray(0), Second);

        Stamper.Remove(stamped, First).Should().Be(1);

        Named(stamped).Should().Be("Shown");
    }

    /// <summary>What a page shows may lead to a page, to the tree or to a record of marks: what is written there is no use of a layer.</summary>
    [Theory]
    [InlineData("/Page")]
    [InlineData("/Pages")]
    [InlineData("record")]
    public void What_is_not_shown_does_not_keep_a_layer(string kind)
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First));
        using var stamped = Reopened(document);
        var hidden = stamped.Catalog.GetDictionary(Properties).GetArray(PdfName.Get("OCGs"))![1];
        var led = kind == "record" ? Holding(PageMarks.Key.Value, Holding("X", hidden)) : Holding("X", hidden);

        if (kind != "record")
        {
            led.Set(PdfName.Type, PdfName.Get(kind[1..]));
        }

        var page = stamped.Pages[(PdfPageIndex)0];
        var edited = page.Dictionary.Clone();
        edited.Set(PdfName.Annots, new PdfArray([Holding("AP", Holding("N", stamped.AddObject(led)))]));
        stamped.SetObject(page.Id!.Value, edited);

        Stamper.Remove(stamped, First);

        stamped.Catalog!.ContainsKey(Properties).Should().BeFalse();
    }

    /// <summary>What names none of the layers taken out is not written anew.</summary>
    [Fact]
    public void Lists_that_name_none_of_the_layers_are_left_as_they_are()
    {
        // Layer 73 is no dictionary, but a list that would name another.
        using var document = Open(ImposedDocument.Of(
            [""],
            "/OCProperties << /OCGs [60 0 R 73 0 R] /D 71 0 R /Configs [] >>",
            more => more.WithObject(60, Layer).WithObject(71, "<< /ON 72 0 R >>").WithObject(72, "[60 0 R 73 0 R]").WithObject(73, "[60 0 R]").WithObject(61, Layer)));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").KnownAs(First.Value).Build());
        var file = Bytes(document, PdfSaveMode.Incremental);

        // Of a layer the document does not list, then of one it does.
        foreach (var (layer, isListed) in new[] { (61, false), (60, true) })
        {
            using var stamped = Open(file);
            Recorded(stamped, new PdfArray([stamped.ReferenceTo(new PdfObjectId(layer, 0))]));
            Stamper.Remove(stamped, First);
            using var saved = Reopened(stamped, PdfSaveMode.Incremental);
            var listed = saved.Catalog.GetDictionary(Properties)!;
            (listed.GetRaw(PdfName.Get("D")) is PdfReference).Should().Be(!isListed);
            listed.GetArray(PdfName.Get("Configs"))!.Should().BeEmpty();
            ((PdfArray)saved.GetObject(new PdfObjectId(73, 0))).Should().ContainSingle();
            ((PdfArray)saved.GetObject(new PdfObjectId(72, 0))).Should().HaveCount(isListed ? 1 : 2);
            stamped.Changes!.TryGet(71, out _).Should().BeFalse();
            stamped.Changes.TryGet(73, out _).Should().BeFalse();
        }
    }

    /// <summary>An object that named the layers alone leaves each list, one that names nothing else of them included.</summary>
    [Fact]
    public void An_object_gone_leaves_the_lists_met_after_it()
    {
        using var document = Open(ImposedDocument.Of(
            [""],
            "/OCProperties << /OCGs [60 0 R 61 0 R] /D << /Order [60 0 R 72 0 R] >> /Configs [<< /Order [60 0 R 72 0 R] >> 74 0 R] >>",
            more => more.WithObject(60, Layer).WithObject(61, Layer).WithObject(72, "[61 0 R]").WithObject(74, "<< /ON [60 0 R] >>")));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").KnownAs(First.Value).Build());
        using var stamped = Reopened(document, PdfSaveMode.Incremental);
        Recorded(stamped, new PdfArray([stamped.ReferenceTo(new PdfObjectId(61, 0))]));

        Stamper.Remove(stamped, First);

        var listed = stamped.Catalog.GetDictionary(Properties)!;
        listed.GetDictionary(PdfName.Get("D"))!.GetArray(PdfName.Get("Order"))!.Should().ContainSingle();
        ((PdfDictionary)listed.GetArray(PdfName.Get("Configs"))![0]).GetArray(PdfName.Get("Order"))!.Should().ContainSingle();
        stamped.Changes!.TryGet(74, out _).Should().BeFalse("it names none of them");
    }

    /// <summary>Where the layers cannot be looked for within the limit, the stamp stays as it was, removed or replaced, in the file or not.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_stamp_whose_layers_cannot_be_looked_for_stays(bool isSaved, bool replaces)
    {
        var limits = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 } });
        var file = ImposedDocument.Of([$"/Annots [{string.Concat(Enumerable.Repeat("<<>> ", 1000))}]"]);
        using var letterhead = Open(Layered(Letterhead));
        var document = limits.Open(file);
        var saved = file;

        if (isSaved)
        {
            using var stamping = Open(file);
            Stamper.Stamp(stamping, Drawing(letterhead, First));
            document.Dispose();
            saved = Bytes(stamping, PdfSaveMode.Incremental);
            document = limits.Open(saved);
        }
        else
        {
            Stamper.Stamp(document, Drawing(letterhead, First));
        }

        using (document)
        {
            var edit = () =>
            {
                if (replaces)
                {
                    Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").KnownAs(First.Value).Build());
                }
                else
                {
                    _ = Stamper.Remove(document, First);
                }
            };

            edit.Should().Throw<PdfLimitExceededException>();
            Stamper.Find(document).Should().ContainSingle();
            Named(document).Should().Be("Shown, Hidden");

            if (isSaved)
            {
                Bytes(document, PdfSaveMode.Incremental).Should().Equal(saved);
            }
        }
    }

    /// <summary>A stamp of two letterheads, or of a page that draws nothing, taken back leaves the file as it was.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stamp_of_several_layered_pages_taken_back_leaves_the_file_as_it_was(bool isBlank)
    {
        var file = Layered(Own.Replace("/Name (Own)", "/BaseState /OFF /ON [60 0 R]", StringComparison.Ordinal));
        using var document = Open(file);
        using var one = Open(isBlank ? Blank() : Layered(Letterhead));
        using var other = Open(isBlank ? Blank() : Layered(Letterhead));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(one).Page(other).KnownAs(First.Value).Build());

        Stamper.Remove(document, First);

        Bytes(document, PdfSaveMode.Incremental).Should().Equal(file);

        static byte[] Blank() => ImposedDocument.Of([""], "/OCProperties << /OCGs [60 0 R] /D << >> >>", more => more.WithObject(60, Layer).WithObject(ImposedDocument.PageNumber(0), "<< /Type /Page /Parent 2 0 R >>"));
    }

    /// <summary>Two pages of one letterhead bring its layers once: they stay until neither is drawn.</summary>
    [Fact]
    public void Layers_that_two_pages_of_a_letterhead_brought_stay_with_the_other()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var letterhead = Open(ImposedDocument.Of(
            ["", ""], "/OCProperties << /OCGs [60 0 R 61 0 R] /D << >> >>", more => more.WithObject(60, "<< /Type /OCG /Name (Shown) >>").WithObject(61, "<< /Type /OCG /Name (Hidden) >>")));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead, (PdfPageIndex)0).KnownAs(First.Value).Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead, (PdfPageIndex)1).KnownAs(Second.Value).Build());

        Stamper.Remove(document, First);
        Named(document).Should().Be("Shown, Hidden");

        Stamper.Remove(document, Second);
        document.Catalog!.ContainsKey(Properties).Should().BeFalse();
    }

    /// <summary>A page removed takes with it all that only the marks put on it brought, as a removal of the marks does: layers, entries of the report, version and source.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_removed_takes_away_what_only_its_marks_brought(PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(4));
        var letterhead = Open(Reported());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Faded(0.5).OnPages(0, 2).KnownAs(First.Value).Build());
        Said(document, mode).Should().Be(("geometry.contents-joined geometry.annotations-dropped", "2.0"));

        document.Pages.RemoveAt((PdfPageIndex)0);
        Named(document).Should().Be("Shown, Hidden", "the other page draws them");
        Said(document, mode).Should().Be(("geometry.contents-joined geometry.annotations-dropped", "2.0"));

        document.Pages.RemoveAt((PdfPageIndex)0, (PdfPageIndex)1);
        letterhead.Dispose();
        document.Catalog!.ContainsKey(Properties).Should().BeFalse();
        Said(document, mode).Should().Be((string.Empty, "1.7"));
        using var saved = Reopened(document, mode);
        saved.Pages.Count.Should().Be(1);
        saved.Diagnostics.Should().BeEmpty();
        Encoding.Latin1.GetString(Bytes(document, mode)).Should().NotContain("% letterhead").And.NotContain("(Hidden)");

        static (string Said, string Version) Said(PdfDocument document, PdfSaveMode mode)
        {
            var result = document.Save(new MemoryStream(), new PdfSaveOptions { Mode = mode });
            return (string.Join(' ', result.Report.Entries.Select(entry => entry.Code.Value)), result.Version.ToString());
        }

        static byte[] Reported()
        {
            var file = ImposedDocument.Of(
                ["/Contents [90 0 R 91 0 R] /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] >>]"],
                Letterhead,
                more => more.WithObject(60, "<< /Type /OCG /Name (Shown) >>").WithObject(61, "<< /Type /OCG /Name (Hidden) >>").Stream(90, "", "% letterhead").Stream(91, "", "q Q")
                    .WithObject(ImposedDocument.PageNumber(0), "<< /Type /Page /Parent 2 0 R /Contents [90 0 R 91 0 R] /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] >>] >>"));
            "%PDF-2.0"u8.CopyTo(file);
            return file;
        }
    }

    /// <summary>The transparency of a mark needs a version, for as long as a page has the mark.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_removed_takes_away_the_version_its_mark_needs(PdfSaveMode mode)
    {
        var file = ImposedDocument.Of(2);
        "%PDF-1.3"u8.CopyTo(file);
        using var document = Open(file);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Faded(0.5).OnPages(0).Build());
        Version().Should().Be("1.4");

        document.Pages.RemoveAt((PdfPageIndex)0);

        Version().Should().Be("1.3");

        string Version() => document.Save(new MemoryStream(), new PdfSaveOptions { Mode = mode }).Version.ToString();
    }

    /// <summary>Once no page of it has a mark, a document is copied from again.</summary>
    [Fact]
    public void A_document_whose_marked_pages_are_removed_is_copied_from()
    {
        using var document = Open(ImposedDocument.Of(2));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(0).Build());
        document.Pages.RemoveAt((PdfPageIndex)0);

        document.Pages.Invoking(pages => pages.Extract(new MemoryStream(), [(PdfPageIndex)0])).Should().NotThrow();
        document.Changes!.PageChanges.Should().Be(PageChanges.Pages);
    }

    /// <summary>A page with no content, of which nothing is drawn, says so each time it is stamped, whatever was let go of before.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_without_content_stamped_again_is_reported_again(bool isRemovedMark)
    {
        var file = ImposedDocument.Of(
            [""], more: more => more.WithObject(ImposedDocument.PageNumber(0), "<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] >>] >>"));
        "%PDF-2.0"u8.CopyTo(file);
        using var document = Open(ImposedDocument.Of(2));
        using var letterhead = Open(file);
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));

        if (isRemovedMark)
        {
            Stamper.Remove(document, First).Should().Be(1);
        }
        else
        {
            document.Pages.RemoveAt((PdfPageIndex)0);
        }

        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));

        var result = document.Save(new MemoryStream());
        result.Version.ToString().Should().Be("2.0");
        result.Report.Entries.Should().ContainSingle().Which.Code.Value.Should().Be("geometry.annotations-dropped");
    }

    /// <summary>What the callback of an image removes is let go of: the stamp under way is refused only where that may be what it draws.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_removed_from_the_callback_of_an_image_refuses_the_stamp_where_its_mark_brought_something(bool hasBrought)
    {
        using var document = Open(ImposedDocument.Of(4));
        using var letterhead = Open(Layered(Letterhead));
        using var other = Open(Layered(Letterhead));
        var before = hasBrought ? PdfStamp.CreateBuilder().Page(other) : PdfStamp.CreateBuilder().Line("COPY");
        Stamper.Stamp(document, before.OnPages(3).Build());
        var image = PdfImageSource.FromStream(() =>
        {
            document.Pages.RemoveAt((PdfPageIndex)3);
            return new MemoryStream(ImageFiles.Jpeg(4, 4, 3));
        });
        var stamp = () => Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Image(image).OnPages(0).KnownAs(First.Value).Build());

        if (hasBrought)
        {
            stamp.Should().Throw<InvalidOperationException>().WithMessage("*a page that has one*Nothing was stamped.");
            document.Pages.Count.Should().Be(4);
        }
        else
        {
            stamp.Should().NotThrow();
            document.Pages.Count.Should().Be(3);
        }

        Named(document).Should().Be("Shown, Hidden");
        using var saved = Reopened(document);
        saved.Diagnostics.Should().BeEmpty();
    }

    /// <summary>The layers still used are looked for on the pages left, where the callback of an image removed some since the mark was asked for.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void Layers_are_looked_for_on_the_pages_a_callback_left(int removed)
    {
        using var plain = Open(ImposedDocument.Of(4));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(plain, PdfStamp.CreateBuilder().Page(letterhead).OnPages(3).KnownAs(First.Value).Build());
        using var document = Reopened(plain);
        var image = PdfImageSource.FromStream(() =>
        {
            document.Pages.RemoveAt([.. Enumerable.Range(0, removed).Select(static page => (PdfPageIndex)page)]);
            return new MemoryStream(ImageFiles.Jpeg(4, 4, 3));
        });

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(image).OnPages(3).KnownAs(First.Value).Build());

        document.Pages.Count.Should().Be(4 - removed);
        document.Catalog!.ContainsKey(Properties).Should().BeFalse();
    }

    /// <summary>The pages before the one marked are looked through as those after it, the first included.</summary>
    [Fact]
    public void A_layer_the_first_page_alone_still_uses_stays()
    {
        using var plain = Open(ImposedDocument.Of(3));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(plain, PdfStamp.CreateBuilder().Page(letterhead).OnPages(0, 2).KnownAs(First.Value).Build());
        using var document = Reopened(plain);

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(2).KnownAs(First.Value).Build());

        Named(document).Should().Be("Shown, Hidden");
    }

    /// <summary>The page before the one marked is looked through before the second after it: the look ends there, and what the others hold is not gone through.</summary>
    [Fact]
    public void The_look_for_layers_ends_at_the_nearest_page_that_uses_them()
    {
        using var plain = Open(ImposedDocument.Of(["", "", $"/Annots [{string.Concat(Enumerable.Repeat("<<>> ", 1000))}]"]));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(plain, PdfStamp.CreateBuilder().Page(letterhead).OnPages(0, 1).KnownAs(First.Value).Build());
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 } }).Open(Bytes(plain, PdfSaveMode.FullRewrite));

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(1).KnownAs(First.Value).Build());

        Named(document).Should().Be("Shown, Hidden");
    }

    /// <summary>The page tree is not walked again for the layers taken out of the catalog.</summary>
    [Fact]
    public void The_pages_are_not_listed_again_once_layers_are_taken_out()
    {
        using var plain = Open(ImposedDocument.Of(200));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(plain, Drawing(letterhead, First, onFirst: true));
        var source = new CountingSource(Bytes(plain, PdfSaveMode.FullRewrite));
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 0 }).Open(source, ownsSource: true);

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(0).KnownAs(First.Value).Build());
        document.Catalog!.ContainsKey(Properties).Should().BeFalse();
        CountIsKnown(200);

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).OnPages(1).KnownAs(Second.Value).Build());
        document.Pages.RemoveAt((PdfPageIndex)1);
        document.Catalog!.ContainsKey(Properties).Should().BeFalse();
        CountIsKnown(199);

        void CountIsKnown(int pages)
        {
            var read = source.BytesRead;
            document.Pages.Count.Should().Be(pages);
            source.BytesRead.Should().Be(read);
        }
    }

    /// <summary>What a mark of any of the pages removed at once brought goes, whatever the marks of the others.</summary>
    [Fact]
    public void Pages_removed_at_once_take_away_what_the_marks_of_one_brought()
    {
        using var document = Open(ImposedDocument.Of(3));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(1).Build());

        document.Pages.RemoveAt((PdfPageIndex)0, (PdfPageIndex)1);

        document.Catalog!.ContainsKey(Properties).Should().BeFalse();
    }

    /// <summary>A page brought is copied once, though a mark that brings no page is taken back between two stamps that draw it.</summary>
    [Fact]
    public void A_mark_that_brings_no_page_taken_back_has_none_brought_again()
    {
        using var document = Open(ImposedDocument.Of(3));
        using var letterhead = Open(ImposedDocument.Of(["/Contents 90 0 R"], more: more => more.Stream(90, "", "% letterhead").WithObject(10, "<< /Type /Page /Parent 2 0 R /Contents 90 0 R >>")));
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));
        var numbering = PdfBatesNumbering.CreateBuilder().PaddedTo(3).WidenOnOverflow().OnPages(1).Build();
        _ = Stamper.Number(document, numbering, PdfBatesNumber.Create(1000));
        Stamper.Remove(document, numbering.Id).Should().Be(1);

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).OnPages(2).KnownAs(First.Value).Build());

        Encoding.Latin1.GetString(Bytes(document, PdfSaveMode.Incremental)).Split("% letterhead").Should().HaveCount(2);
    }

    /// <summary>The resources pages inherit are gone through once for the pages under a node, on each side of the page the look starts from.</summary>
    [Fact]
    public void The_resources_of_a_node_are_looked_through_once()
    {
        var resources = $"/Resources << /ExtGState << {string.Concat(Enumerable.Range(0, 200).Select(static i => $"/G{i} << >> "))}>> >>";
        var file = ImposedDocument.Of([.. Enumerable.Repeat("", 60)], more: more =>
        {
            _ = more.WithObject(2, "<< /Type /Pages /Count 60 /MediaBox [0 0 200 300] /Kids [5 0 R 6 0 R] >>");

            foreach (var node in (int[])[0, 1])
            {
                var kids = Enumerable.Range(30 * node, 30).Select(ImposedDocument.PageNumber).ToArray();
                _ = more.WithObject(5 + node, $"<< /Type /Pages /Parent 2 0 R /Count 30 /Kids [{string.Join(' ', kids.Select(static kid => $"{kid} 0 R"))}] {resources} >>");

                foreach (var kid in kids)
                {
                    _ = more.WithObject(kid, $"<< /Type /Page /Parent {5 + node} 0 R /Contents {kid + 1} 0 R >>");
                }
            }
        });
        using var plain = Open(file);
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(plain, PdfStamp.CreateBuilder().Page(letterhead).OnPages(30).KnownAs(First.Value).Build());

        // The entries of the two nodes weigh some 12,000, and 200,000 if gone through for every page.
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 60_000 } }).Open(Bytes(plain, PdfSaveMode.Incremental));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(30).KnownAs(First.Value).Build());

        document.Catalog!.ContainsKey(Properties).Should().BeFalse();
    }

    /// <summary>Once saved, the layers are the file's: its pages leave without them, as any page does.</summary>
    [Fact]
    public void A_page_removed_from_the_file_saved_leaves_the_layers_listed()
    {
        using var document = Open(ImposedDocument.Of(2));
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));
        using var stamped = Reopened(document);

        stamped.Pages.RemoveAt((PdfPageIndex)0);

        using var saved = Reopened(stamped);
        Named(saved).Should().Be("Shown, Hidden");
    }

    /// <summary>Where the pages that stay hold more than may be read, the page is removed all the same, and the layers stay whole.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Layers_that_cannot_be_looked_for_stay_listed_once_the_page_is_removed(bool isThrowing)
    {
        var file = ImposedDocument.Of(["", $"/Annots [{string.Concat(Enumerable.Repeat("<<>> ", 1000))}]"]);
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = isThrowing, Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10_000 } }).Open(file);
        using var letterhead = Open(Layered(Letterhead));
        Stamper.Stamp(document, Drawing(letterhead, First, onFirst: true));
        var remove = () => document.Pages.RemoveAt((PdfPageIndex)0);

        if (isThrowing)
        {
            remove.Should().Throw<PdfLimitExceededException>().WithMessage("What the document's pages name*", "the limit reached is thrown as it was").Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
        }
        else
        {
            remove.Should().NotThrow();
            document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitContentCheck);
        }

        document.Pages.Count.Should().Be(1);
        using var saved = Reopened(document, PdfSaveMode.Incremental);
        saved.Pages.Count.Should().Be(1);
        Named(saved).Should().Be("Shown, Hidden");
    }

    private static byte[] Shaped(string shape, int count)
    {
        string Times(string text) => string.Concat(Enumerable.Repeat(text, count));
        var (page, own, configuration, others) = shape switch
        {
            "own" => ("", string.Concat(Enumerable.Range(200, count).Select(number => $"{number} 0 R ")), "", ""),
            "list" => ("", "", $"/ON [{Times("null ")}]", ""),
            "applications" => ("", "", $"/AS [{Times("null ")}]", ""),
            "configuration" => ("", "", "", $"<< {string.Concat(Enumerable.Range(0, count).Select(name => $"/N{name} 1 "))} >>"),
            "names" => ($"/Annots [<< /AP << {string.Concat(Enumerable.Range(0, count).Select(name => $"/N{name} 1 "))} >> >>]", "", "", ""),
            "array" => ($"/Annots [<< /AP [{Times("1 ")}] >>]", "", "", ""),
            "chain" => ($"/Annots [<< /AP [{string.Concat(Enumerable.Range(200, count).Select(number => $"{number} 0 R "))}] >>]", "", "", ""),
            _ => ("", "", "", ""),
        };
        return ImposedDocument.Of(
            [page, shape == "used" ? "/Annots [<< /OC 61 0 R >>]" : "", shape == "used" ? $"/Annots [{Times("<<>> ")}]" : ""],
            $"/OCProperties << /OCGs [60 0 R 61 0 R {own}] /D << {configuration} >> /Configs [{others}] >>",
            more =>
            {
                _ = more.WithObject(60, Layer).WithObject(61, Layer).WithObject(90, $"[{string.Concat(Enumerable.Repeat("1 ", 50))}]");

                for (var number = 200; number < 200 + count; number++)
                {
                    _ = more.WithObject(number, shape == "own" ? Layer : "90 0 R");
                }

                if (shape == "again")
                {
                    // The last page, listed again and again: its annotations are gone through once.
                    _ = more.WithObject(2, $"<< /Type /Pages /Count {count + 1} /MediaBox [0 0 200 300] /Kids [{ImposedDocument.PageNumber(0)} 0 R {Times("300 0 R ")}] >>")
                        .WithObject(300, "<< /Type /Page /Parent 2 0 R /Annots [<<>> <<>> <<>>] >>");
                }
            });
    }

    /// <summary>Makes the record of the marks of the first page say that the mark known as <paramref name="id"/> brought <paramref name="layers"/>.</summary>
    private static void Recorded(PdfDocument stamped, PdfObject layers, PdfMarkId? id = null)
    {
        var suffix = (PdfReference)((PdfArray)stamped.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Contents)!)[^1];
        var stream = (PdfStream)suffix.Resolve();
        var record = stream.Dictionary.GetDictionary(PageMarks.Key)!.Clone();
        var marks = record.GetArray(PdfName.Get("Marks"))!.Select(mark =>
        {
            var written = ((PdfDictionary)mark).Clone();

            if (written.GetText(PdfName.Get("Id")) == (id ?? First).Value)
            {
                written.Set(PdfName.Get("Layers"), layers);
            }

            return (PdfObject)written;
        });
        record.Set(PdfName.Get("Marks"), new PdfArray(marks));
        var dictionary = stream.Dictionary.Clone();
        dictionary.Set(PageMarks.Key, record);
        stamped.SetObject(suffix.Id, new PdfStream(dictionary, stream.Data));
    }

    private static string Written(PdfObject value) => value switch
    {
        PdfArray array => $"[{string.Join(' ', array.Select(Written))}]",
        PdfString text => text.ToText(),
        _ => value.ToString()!,
    };

    private static PdfDictionary Holding(string key, PdfObject value)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Get(key), value);
        return dictionary;
    }

    private static byte[] Layered(string catalog) => ImposedDocument.Of(
        ["/Resources << /Properties << /P1 60 0 R >> >>"],
        catalog,
        file => file.WithObject(60, "<< /Type /OCG /Name (Shown) >>").WithObject(61, "<< /Type /OCG /Name (Hidden) >>"));

    private static PdfStamp Drawing(PdfDocument letterhead, PdfMarkId id, bool onFirst = false)
    {
        var builder = PdfStamp.CreateBuilder().Page(letterhead).Under().KnownAs(id.Value);
        return (onFirst ? builder.OnPages(0) : builder).Build();
    }

    /// <summary>The names of the layers the document lists.</summary>
    private static string Named(PdfDocument document) =>
        string.Join(", ", document.Catalog.GetDictionary(Properties).GetArray(PdfName.Get("OCGs"))!.Select(group => ((PdfDictionary)group.Resolve()).GetText(PdfName.Get("Name"))));

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static byte[] Bytes(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return output.ToArray();
    }

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite) => Open(Bytes(document, mode));
}
