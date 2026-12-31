using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AwesomeAssertions;
using Xunit;

namespace AdCodicem.Pdf.Tests;

/// <summary>Marks that are annotations, in small files that would have them read, or copied, for much more than they hold; and what each costs a caller who marks a page a call.</summary>
public sealed class MarkAnnotationHostileTests
{
    private const string Record = "/Part /Annotation /Version 1";
    private static readonly PdfStamper Stamper = new();

    /// <summary>One annotation listed thousands of times, whose record is long: read again for each, it would take gigabytes.</summary>
    [Theory]
    [InlineData(100_000, 0)]
    [InlineData(1, 100_000)]
    public void An_annotation_listed_again_and_again_is_read_once(int name, int layers)
    {
        const int Listed = 20_000;
        var file = ImposedDocument.Of(["/ADCP_Marks true /Annots 5 0 R"], more: file => file
            .WithObject(5, $"[{string.Concat(Enumerable.Repeat("6 0 R ", Listed))}]")
            .WithObject(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id ({new string('a', name)}) /Layers [{string.Concat(Enumerable.Repeat("9 0 R ", layers))}] >> >>"));
        using var document = Open(file);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var found = Stamper.Find(document);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        found.Should().ContainSingle().Which.Pages.Should().ContainSingle();
        allocated.Should().BeLessThan(50_000_000);
    }

    /// <summary>Each page leads to the one list by an object of its own.</summary>
    [Fact]
    public void A_list_pages_share_by_another_name_each_is_one_list()
    {
        const int Pages = 200;
        var file = ImposedDocument.Of([.. Enumerable.Range(0, Pages).Select(static page => $"/ADCP_Marks true /Annots {5003 + (10 * page)} 0 R")], more: file =>
        {
            _ = file.WithObject(5, $"[{string.Concat(Enumerable.Repeat("6 0 R ", 1_000))}]").WithObject(6, "<< /Subtype /Text >>");

            for (var page = 0; page < Pages; page++)
            {
                _ = file.WithObject(5003 + (10 * page), "5 0 R");
            }
        });
        using var document = Limited(file, 1_000_000);

        FluentActions.Invoking(() => Stamp(document)).Should().Throw<PdfLimitExceededException>().WithMessage("*MaxContentCheckLength*");

        (document.Changes?.IsEmpty ?? true).Should().BeTrue();
        Stamper.Find(document).Should().BeEmpty();
    }

    /// <summary>What the marks of one list are known by is compared for each page, whatever leads to the list.</summary>
    [Fact]
    public void A_list_of_marks_pages_share_by_another_name_each_is_weighed()
    {
        const int Pages = 100;
        var file = ImposedDocument.Of([.. Enumerable.Range(0, Pages).Select(static page => $"/ADCP_Marks true /Annots {5003 + (10 * page)} 0 R")], more: file =>
        {
            _ = file.WithObject(5, $"[{string.Concat(Enumerable.Repeat("6 0 R ", 1_000))}]").WithObject(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id (a) >> >>");

            for (var page = 0; page < Pages; page++)
            {
                _ = file.WithObject(5003 + (10 * page), "5 0 R");
            }
        });
        using var document = Limited(file, 1_000_000);

        FluentActions.Invoking(() => Stamper.Find(document)).Should().Throw<PdfLimitExceededException>();
    }

    /// <summary>One page says nothing of the marks in the list it shares with the next, which says it has some.</summary>
    [Fact]
    public void A_list_first_met_on_a_page_that_says_nothing_is_read_for_one_that_does()
    {
        using var document = Open(ImposedDocument.Of(["/Annots 5 0 R", "/ADCP_Marks true /Annots 5 0 R"], more: static file => file
            .WithObject(5, "[6 0 R 7 0 R]").WithObject(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id (stamp) >> >>").WithObject(7, "<< /Subtype /Text >>")));

        Stamp(document);

        document.Pages.Select(static page => page.Dictionary.GetArray(PdfName.Annots)!.Count).Should().Equal(3, 2);
    }

    /// <summary>A list names a mark by an object that is but a reference to it.</summary>
    [Fact]
    public void A_mark_listed_by_another_name_is_removed()
    {
        using var document = Open(ImposedDocument.Of(["/ADCP_Marks true /Annots [8 0 R 7 0 R]"], more: static file => file
            .WithObject(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id (stamp) >> >>").WithObject(7, "<< /Subtype /Text >>").WithObject(8, "6 0 R")));

        Stamper.Remove(document, PdfMarkId.Stamp).Should().Be(1);

        document.Annotations.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_list_the_pages_share_is_not_copied_past_a_limit_by_a_call_a_page_either(bool isAnnotator)
    {
        const int Pages = 100;
        var file = ImposedDocument.Of([.. Enumerable.Repeat("/Annots 5 0 R", Pages)], more: file => file
            .WithObject(5, $"[{string.Concat(Enumerable.Repeat("6 0 R ", 1_000))}]").WithObject(6, "<< /Subtype /Text >>"));
        using var document = Limited(file, 1_008_000);
        var annotator = new PdfAnnotator();
        var put = 0;

        var stamping = () =>
        {
            for (; put < Pages; put++)
            {
                if (isAnnotator)
                {
                    _ = annotator.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnPages(put).Build());
                }
                else
                {
                    Stamp(document, put);
                }
            }
        };

        stamping.Should().Throw<PdfLimitExceededException>().WithMessage("*MaxContentCheckLength*");
        put.Should().Be(63, "each copy weighs sixteen an entry");
    }

    /// <summary>Pages that share a list whose marks have a long name, compared for each page.</summary>
    [Fact]
    public void Names_compared_again_for_each_page_are_weighed()
    {
        const int Pages = 100;
        var file = ImposedDocument.Of([.. Enumerable.Repeat("/ADCP_Marks true /Annots 5 0 R", Pages)], more: file => file
            .WithObject(5, "[6 0 R]").WithObject(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id ({new string('a', 20_000)}) >> >>"));
        using var document = Limited(file, 1_000_000);
        using var lifted = Open(file);

        FluentActions.Invoking(() => Stamper.Find(document)).Should().Throw<PdfLimitExceededException>();
        Stamper.Find(lifted).Should().ContainSingle().Which.Pages.Should().HaveCount(Pages);
    }

    /// <summary>The edits made before are not copied at each call, nor the structure gone through: twice the pages take twice as much, not four times.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("/Lang (en) /MarkInfo << /Marked true >> /StructTreeRoot << /Type /StructTreeRoot >>")]
    public void The_marks_of_pages_are_replaced_one_by_one_at_a_cost_each(string catalog)
    {
        var (few, many) = (Replacing(150), Replacing(600));

        (many / (double)few).Should().BeLessThan(10, "four times the pages: sixteen would be each call going through them all");

        long Replacing(int pages)
        {
            using var document = Open(catalog.Length == 0 ? ImposedDocument.Of(pages) : Claiming(pages, catalog));
            Stamp(document);
            using var stamped = Reopened(document);
            Stamper.Find(stamped).Should().ContainSingle();
            var before = GC.GetAllocatedBytesForCurrentThread();

            for (var page = 0; page < pages; page++)
            {
                Stamp(stamped, page);
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Stamper.Remove(stamped, PdfMarkId.Stamp).Should().Be(pages);
            return allocated;
        }
    }

    [Fact]
    public void A_mark_replaced_by_one_refused_stays()
    {
        using var document = Open(Claiming(1, "/Lang (en) /MarkInfo << /Marked true >> /StructTreeRoot << /Type /StructTreeRoot >>"));
        Stamp(document);
        using var stamped = Reopened(document);

        FluentActions.Invoking(() => Stamper.Stamp(stamped, PdfStamp.CreateBuilder().Line("COPY").Under().OnlyWhenPrinted().Build())).Should().Throw<PdfConformanceException>();

        (stamped.Changes?.IsEmpty ?? true).Should().BeTrue();
        Stamper.Find(stamped).Should().ContainSingle();
    }

    [Fact]
    public void A_mark_replaced_by_one_whose_file_fails_stays()
    {
        using var document = Open(ImposedDocument.Of(1));
        Stamp(document);
        using var stamped = Reopened(document);
        var stamp = PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(static () => throw new IOException("gone"))).OnlyWhenPrinted().Build();

        FluentActions.Invoking(() => Stamper.Stamp(stamped, stamp)).Should().Throw<IOException>();

        (stamped.Changes?.IsEmpty ?? true).Should().BeTrue();
        Stamper.Find(stamped).Should().ContainSingle();
        stamped.Annotations.Should().ContainSingle();
    }

    /// <summary>The numbers of objects run out while the mark is put, once the one it replaces is gone.</summary>
    [Theory]
    [InlineData(PdfVisibility.OnlyWhenPrinted)]
    [InlineData(PdfVisibility.EverywhereAlike)]
    public void A_mark_replaced_where_no_number_is_left_stays(PdfVisibility visibility)
    {
        using var document = Open(ImposedDocument.Of(1));
        var record = new PdfDictionary(1);
        record.Set(PageMarks.Key, PageMarks.OfAnnotation(PdfMarkId.Stamp, isSeparator: false, new PdfArray(0)));
        var page = ((PdfDictionary)document.GetObject(new PdfObjectId(10))).Clone();
        page.Set(PageMarks.Key, PdfBoolean.True);
        page.Set(PdfName.Annots, new PdfArray([document.AddObject(record)]));
        document.SetObject(new PdfObjectId(10), page);
        document.SetObject(new PdfObjectId(2_147_483_640), PdfInteger.Create(1));
        var stamp = PdfStamp.CreateBuilder().Line("COPY").InLayer("Notes").Build() with { Visibility = visibility };

        FluentActions.Invoking(() => Stamper.Stamp(document, stamp)).Should().Throw<InvalidOperationException>().WithMessage("*2147483647*");

        document.GetObject(new PdfObjectId(10)).AsDictionary().GetArray(PdfName.Annots).Should().ContainSingle();
        document.Layers.Should().BeEmpty();
    }

    /// <summary>What its page was given a copy of is named again once the mark is taken back.</summary>
    [Fact]
    public void A_shared_list_named_again_weighs_no_more()
    {
        using var document = Limited(
            ImposedDocument.Of(["/Annots 5 0 R"], more: static file => file.WithObject(5, $"[{string.Concat(Enumerable.Repeat("6 0 R ", 1_000))}]").WithObject(6, "<< /Subtype /Text >>")), 20_000);

        for (var time = 0; time < 5; time++)
        {
            Stamp(document);
            Stamper.Remove(document, PdfMarkId.Stamp).Should().Be(1);
        }

        document.Changes!.CopiedLists.Should().Be(0);
        document.Changes.IsEmpty.Should().BeTrue();
    }

    /// <summary>The order of another configuration is an object, which each layer added is put in.</summary>
    [Fact]
    public void Layers_added_one_by_one_write_an_order_once()
    {
        const int Layers = 50;
        using var document = Open(ImposedDocument.Of([""], "/OCProperties << /OCGs [20 0 R] /D << /Order 21 0 R >> /Configs [<< /Name (E) /Order 21 0 R >>] >>", more: static file => file
            .WithObject(20, "<< /Type /OCG /Name (A) >>").WithObject(21, "[20 0 R]")));

        for (var layer = 0; layer < Layers; layer++)
        {
            _ = document.Layers.Add($"Layer {layer}");
        }

        document.Changes!.Count.Should().Be(Layers + 2, "a layer each, the catalog and the order");
        document.Layers.Configurations.Should().ContainSingle().Which.Panel.Should().HaveCount(Layers + 1);
        document.Layers.Default.Panel.Should().HaveCount(Layers + 1);
        document.GetObject(new PdfObjectId(21)).AsArray().Should().ContainSingle("what the file has is left as it is");
    }

    /// <summary>A layer is to be listed in a catalog no object is: the mark it would hold replaces none.</summary>
    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike, "Notes")]
    [InlineData(PdfVisibility.OnlyWhenPrinted, null)]
    public void A_mark_replaced_by_one_in_a_layer_nothing_can_list_stays(PdfVisibility visibility, string? layer)
    {
        using var document = Open(ImposedDocument.Of(
            ["/ADCP_Marks true /Annots [6 0 R]"], more: static file => file.WithObject(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id (stamp) >> >>"),
            trailer: "/Root << /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> >>"));
        var stamp = PdfStamp.CreateBuilder().Line("COPY").Build() with { Visibility = visibility, Layer = layer is null ? null : (PdfLayerName)layer };

        FluentActions.Invoking(() => Stamper.Stamp(document, stamp)).Should().Throw<InvalidOperationException>().WithMessage("*catalog*");

        (document.Changes?.IsEmpty ?? true).Should().BeTrue();
        Stamper.Find(document).Should().ContainSingle();
    }

    /// <summary>What says a document is signed, or certified, has the annotations of every page read: none else, but where the page says it has marks.</summary>
    [Theory]
    [InlineData("", 0)]
    [InlineData("/AcroForm << /SigFlags 2 >>", 0)]
    [InlineData("/AcroForm << /SigFlags 1 >>", 1)]
    [InlineData("/Perms << >>", 1)]
    public void Marks_of_a_page_that_says_nothing_are_those_of_a_signed_document(string catalog, int marks)
    {
        using var document = Open(ImposedDocument.Of(["/Annots [6 0 R]"], catalog, static file => file.WithObject(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id (stamp) >> >>")));

        Stamper.Find(document).Should().HaveCount(marks);

        using var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var saved = Open(output.ToArray());
        Stamper.Find(saved).Should().HaveCount(marks);
    }

    /// <summary>What pages were given copies of weighs still once an edit was undone.</summary>
    [Fact]
    public void A_copy_of_a_shared_list_weighs_still_after_an_edit_that_failed()
    {
        using var document = Open(ImposedDocument.Of(["/Annots 5 0 R", "/ADCP_Marks true /Annots [7 0 R]"], more: static file => file
            .WithObject(5, "[6 0 R]").WithObject(6, "<< /Subtype /Text >>").WithObject(7, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id (a) >> >>")));
        Stamp(document, 0);
        var weight = document.Changes!.CopiedLists;
        var stamp = PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(static () => throw new IOException("gone"))).OnlyWhenPrinted().KnownAs("a").OnPages(1).Build();

        FluentActions.Invoking(() => Stamper.Stamp(document, stamp)).Should().Throw<IOException>();

        weight.Should().BePositive();
        document.Changes.CopiedLists.Should().Be(weight);
    }

    /// <summary>Elements that share a long list past the limit, met once those of the marks were taken out: the marks stay, and their elements.</summary>
    [Fact]
    public void Marks_whose_structure_cannot_be_gone_through_are_not_replaced()
    {
        const int Elements = 100;
        using var document = Open(Claiming(
            2, "/Lang (en) /MarkInfo << /Marked true >> /StructTreeRoot 3 0 R",
            file =>
            {
                _ = file.WithObject(3, "<< /Type /StructTreeRoot /K [4 0 R] >>").WithObject(4, "<< /Type /StructElem /S /Document /P 3 0 R /K [] >>").WithObject(5, $"[{string.Concat(Enumerable.Repeat("0 ", 1_000))}]")
                    .WithObject(50, $"<< /Type /StructElem /S /Document /P 3 0 R /K [{string.Join(' ', Enumerable.Range(100, Elements).Select(static element => $"{element} 0 R"))}] >>");

                for (var element = 0; element < Elements; element++)
                {
                    _ = file.WithObject(100 + element, "<< /Type /StructElem /S /P /P 50 0 R /K 5 0 R >>");
                }
            }));
        Stamp(document);
        var root = ((PdfDictionary)document.GetObject(3)).Clone();
        root.Set(PdfName.Get("K"), new PdfArray([document.ReferenceTo(new PdfObjectId(4)), document.ReferenceTo(new PdfObjectId(50))]));
        document.SetObject(new PdfObjectId(3), root);
        using var output = new MemoryStream();
        _ = document.Save(output);
        using var stamped = Limited(output.ToArray(), 1_000_000);

        FluentActions.Invoking(() => Stamper.Stamp(stamped, PdfStamp.CreateBuilder().Line("COPY").Build())).Should().Throw<PdfLimitExceededException>();

        (stamped.Changes?.IsEmpty ?? true).Should().BeTrue();
        Stamper.Find(stamped).Should().ContainSingle();
    }

    /// <summary>Annotations long to parse, listed in turn by another name, are loaded again once the cache holds them no longer.</summary>
    [Fact]
    public void Annotations_loaded_again_weigh()
    {
        const int Annotations = 100;
        var file = ImposedDocument.Of([$"/ADCP_Marks true /Annots [{string.Concat(Enumerable.Repeat(string.Concat(Enumerable.Range(100, Annotations).Select(static at => $"{at} 0 R ")), 20))}]"], more: file =>
        {
            for (var at = 0; at < Annotations; at++)
            {
                _ = file.WithObject(100 + at, $"<< /Subtype /Text /Junk [{string.Concat(Enumerable.Repeat("0 ", 1_000))}] >>");
            }
        });
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 300_000 }, ObjectCacheCapacity = 32 };
        using var document = new PdfReader(options).Open(file);
        using var cached = new PdfReader(options with { ObjectCacheCapacity = 10_000 }).Open(file);

        FluentActions.Invoking(() => Stamper.Find(document)).Should().Throw<PdfLimitExceededException>();
        Stamper.Find(cached).Should().BeEmpty();
    }

    /// <summary>The layers, read for the first time once the mark was taken off, are past what may be decoded: the mark stays.</summary>
    [Fact]
    public void A_mark_replaced_by_one_whose_layer_is_looked_for_past_a_limit_stays()
    {
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var places = new Dictionary<int, (int, long, int)>
        {
            [1] = (1, file.Object(1, $"<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> /OCProperties << /OCGs [{string.Concat(Enumerable.Range(0, 8).Select(static at => $"{20 + at} 0 R {60 + at} 0 R "))}] /D << /Name (D) >> >> >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 300] >>"), 0),
            [3] = (1, file.Object(3, "<< /Type /Page /Parent 2 0 R /ADCP_Marks true /Annots [6 0 R] >>"), 0),
            [6] = (1, file.Object(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id (stamp) >> >>"), 0),
            [10] = (1, file.PaddedObjectStream(10, Layers(20), Decoded), 0),
            [11] = (1, file.PaddedObjectStream(11, Layers(60), Decoded), 0),
        };

        // Enough objects between the layers for none to be held when they are read.
        for (var number = 70; number < 150; number++)
        {
            places[number] = (1, file.Object(number, "(f)"), 0);
        }

        file.CompressedCrossReferenceStream(
            12, 150,
            number => number is >= 20 and < 28 ? (2, 10, number - 20) : number is >= 60 and < 68 ? (2, 11, number - 60) : places.GetValueOrDefault(number),
            "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions
        {
            ThrowOnLimit = true,
            ObjectCacheCapacity = 0,
            Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 },
        }).Open(file.Bytes);

        FluentActions.Invoking(() => Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").OnlyWhenPrinted().Build())).Should().Throw<PdfLimitExceededException>();

        (document.Changes?.IsEmpty ?? true).Should().BeTrue();
        Stamper.Find(document).Should().ContainSingle();

        static (int, string)[] Layers(int from) => [.. Enumerable.Range(from, 8).Select(static number => (number, $"<< /Type /OCG /Name (L{number}) /Junk ({new string('x', 50_000)}) >>"))];
    }

    /// <summary>The page tree is walked once for a mark replaced, whatever layer it was in: what is wrong with it is said once.</summary>
    [Fact]
    public void A_mark_replaced_has_the_pages_read_once()
    {
        using var document = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [9 0 R] /D << /Name (D) /Order [9 0 R] >> >> >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Repeat("10 0 R ", 27))}] /Count 27 >>")
            .WithObject(6, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Layers [9 0 R] /Id (stamp) >> >>")
            .WithObject(9, "<< /Type /OCG /Name (A) >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /ADCP_Marks true /Annots [6 0 R] >>").BuildClassic(1));
        _ = document.Pages.Count;

        Stamp(document, 0);

        document.Diagnostics.Should().ContainSingle(static said => said.Code == PdfDiagnosticCode.PagesRepeatsCut);
    }

    /// <summary>A list without a mark is gone through once for all the pages that say they have some.</summary>
    [Fact]
    public void A_list_of_no_mark_that_pages_share_is_read_once()
    {
        const int Annotations = 500;
        var file = ImposedDocument.Of([.. Enumerable.Repeat("/ADCP_Marks true /Annots 5 0 R", 200)], more: file =>
        {
            _ = file.WithObject(5, $"[{string.Concat(Enumerable.Range(1000, Annotations).Select(static at => $"{at} 0 R "))}]");

            for (var at = 0; at < Annotations; at++)
            {
                _ = file.WithObject(1000 + at, "<< /Subtype /Text /Contents (a note) >>");
            }
        });
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 }, ObjectCacheCapacity = 32 }).Open(file);

        Stamper.Find(document).Should().BeEmpty();
    }

    /// <summary>What was loaded again before a call weighs nothing in it.</summary>
    [Fact]
    public void What_was_loaded_again_before_is_not_weighed()
    {
        const int Objects = 100;
        var file = ImposedDocument.Of(["/ADCP_Marks true /Annots [6 0 R]"], more: file =>
        {
            _ = file.WithObject(6, "<< /Subtype /Text >>");

            for (var at = 0; at < Objects; at++)
            {
                _ = file.WithObject(1000 + at, $"[{string.Concat(Enumerable.Repeat("0 ", 1_000))}]");
            }
        });
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 100_000 }, ObjectCacheCapacity = 32 }).Open(file);
        using var counting = new MarksInFile(document);

        for (var at = 0; at < 20 * Objects; at++)
        {
            _ = document.GetObject(1000 + (at % Objects));
        }

        document.Reader.ReloadingCost.Should().BeGreaterThan(100_000);
        Stamper.Find(document).Should().BeEmpty();
    }

    /// <summary>A list a caller wrote, which no edit copied, is given back by none: what the others weigh stays.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_list_no_edit_copied_is_not_given_back(bool isListed, bool isAlone)
    {
        using var document = Open(ImposedDocument.Of(["/Annots 5 0 R", "/Annots 5 0 R"], more: static file => file
            .WithObject(5, "[6 0 R]").WithObject(6, "<< /Subtype /Text >>").WithObject(7, $"<< /Subtype /Watermark /ADCP_Marks << {Record} /Id (a) >> >>")));

        if (!isAlone)
        {
            Stamp(document, 0);
        }

        var weight = document.Changes?.CopiedLists ?? 0;
        var list = new PdfArray([document.ReferenceTo(new PdfObjectId(6)), document.ReferenceTo(new PdfObjectId(7))]);
        var page = document.Pages[(PdfPageIndex)1];
        var changed = page.Dictionary.Clone();
        changed.Set(PdfName.Annots, isListed ? document.AddObject(list) : list);
        changed.Set(PageMarks.Key, PdfBoolean.True);
        document.SetObject(page.Id!.Value, changed);

        Stamper.Remove(document, (PdfMarkId)"a").Should().Be(1);

        document.Changes!.CopiedLists.Should().BeInRange(isListed ? weight : 0, weight);
    }

    /// <summary>Each page of a signed document is asked whether it has marks: a list they share is gone through once.</summary>
    [Fact]
    public void A_list_the_pages_of_a_signed_document_share_is_read_once_to_copy_them()
    {
        const int Pages = 200;
        const int Annotations = 500;
        var file = ImposedDocument.Of([.. Enumerable.Repeat("/Annots 5 0 R", Pages)], "/AcroForm << /SigFlags 1 >>", file =>
        {
            _ = file.WithObject(5, $"[{string.Concat(Enumerable.Range(1000, Annotations).Select(static at => $"{at} 0 R "))}]");

            for (var at = 0; at < Annotations; at++)
            {
                _ = file.WithObject(1000 + at, "<< /Subtype /Text /Contents (a note) >>");
            }
        });
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 32 }).Open(file);
        var before = GC.GetAllocatedBytesForCurrentThread();

        _ = document.Pages.Extract(System.IO.Stream.Null, [.. Enumerable.Range(0, Pages).Select(static page => (PdfPageIndex)page)]);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000);
    }

    /// <summary>A configuration listed again and again is read once: one listed after it is read still.</summary>
    [Fact]
    public void A_name_is_given_that_no_configuration_has_however_many_times_one_is_listed()
    {
        using var document = Limited(
            ImposedDocument.Of(
                [""], $"/OCProperties << /OCGs [30 0 R] /D << >> /Configs [{string.Concat(Enumerable.Repeat("31 0 R ", 1_000))}32 0 R] >>",
                static file => file.WithObject(30, "<< /Type /OCG /Name (A) >>").WithObject(31, $"<< /Name ({new string('n', 100_000)}) >>").WithObject(32, "<< /Name (Layers) >>")),
            1_000_000);
        var before = GC.GetAllocatedBytesForCurrentThread();

        _ = document.Layers.Add("Notes");

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000);

        document.Catalog.GetDictionary(PdfName.Get("OCProperties")).GetDictionary(PdfName.Get("D")).GetText(PdfName.Get("Name")).Should().Be("Layers 2");
    }

    /// <summary>A stream listed as a configuration: nothing of it is a configuration's to change.</summary>
    [Fact]
    public void A_stream_listed_as_a_configuration_is_left_as_it_is()
    {
        using var document = Open(ImposedDocument.Of([""], "/OCProperties << /OCGs [20 0 R] /D << /Order [20 0 R] >> /Configs [40 0 R] >>", more: static file => file
            .WithObject(20, "<< /Type /OCG /Name (A) >>").WithObject(40, Stream("/Order [20 0 R]", "q Q"))));

        _ = document.Layers.Add("B");

        document.GetObject(new PdfObjectId(40)).Should().BeOfType<PdfStream>();
        document.Layers.Should().HaveCount(2);
    }

    private static void Stamp(PdfDocument document, int? page = null)
    {
        var stamp = PdfStamp.CreateBuilder().Drawing(10, 10, static canvas => canvas.Content.Rectangle(0, 0, 10, 10).Fill()).OnlyWhenPrinted();
        Stamper.Stamp(document, (page is { } index ? stamp.OnPages(index) : stamp).Build());
    }

    /// <summary>A document that claims PDF/UA-1, of blank pages.</summary>
    private static byte[] Claiming(int pages, string catalog, Action<TestPdfBuilder>? more = null) => ImposedDocument.Of([.. Enumerable.Repeat("", pages)], catalog + " /Metadata 9 0 R", more: file =>
    {
        more?.Invoke(file);
        _ = file.WithObject(9, Stream("/Type /Metadata /Subtype /XML", "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
            + "<rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"1\"/></rdf:RDF></x:xmpmeta>"));
    });

    private static string Stream(string entries, string data) => $"<< {entries} /Length {data.Length} >>\nstream\n{data}\nendstream";

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static PdfDocument Limited(byte[] file, int length) =>
        new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = length } }).Open(file);

    private static PdfDocument Reopened(PdfDocument document)
    {
        using var output = new MemoryStream();
        _ = document.Save(output);
        return Open(output.ToArray());
    }
}
