using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The structure element a bookmark leads to (<c>/SD</c>), which PDF/UA-2 asks of every destination within its document, where an
/// outline is put in a document or an assembly is given one (#1212): kept where its bookmark is, its loss marked and reported,
/// and the claim removed where a bookmark names none.
/// </summary>
public class OutlinePdfUA2Tests
{
    private const string Root = "/Outlines 20 0 R";
    private const string Names = "/Names << /Dests << /Names [(bare) [4 0 R /Fit] (held) 23 0 R (nowhere) [99 0 R /Fit] (structured) << /D [4 0 R /Fit] /SD [14 0 R /Fit] >>] >> >>";

    private static readonly PdfName Sd = PdfName.Get("SD");

    [Fact]
    public void The_element_a_bookmark_leads_to_is_marked_in_the_json_and_reported()
    {
        using var document = Structured();

        var json = document.Outline.ToJson();
        _ = PdfOutline.FromJson(Encoding.UTF8.GetBytes(json), out var report);

        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)1));
        json.Should().Contain("\"partial\": true");
        report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.OutlineActionShortened);
    }

    [Fact]
    public void An_action_whose_structure_destination_is_null_holds_no_more()
    {
        using var document = Outlined("/A << /S /GoTo /D [4 0 R /Fit] /SD null >>");

        document.Outline.ToJson().Should().NotContain("partial");
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_bookmark_that_leads_where_it_did_keeps_its_element_and_the_claim(PdfSaveMode mode)
    {
        using var document = Structured();

        document.SetOutline(new PdfOutline([document.Outline.Items[0] with { Title = "Another" }, new PdfOutlineItem("Site", PdfOutlineTarget.ToUri("https://example.org/")), new PdfOutlineItem("Heading")]));
        var (saved, report) = Saved(document, mode);

        using (saved)
        {
            Action(saved).ContainsKey(Sd).Should().BeTrue();
            Packet(saved).Should().Contain("pdfuaid:part");
            report.Entries.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_bookmark_given_a_page_takes_the_claim_out_and_leaves_the_rest_of_the_metadata(PdfSaveMode mode)
    {
        using var document = Structured();

        document.SetOutline(PdfOutline.FromJson(Encoding.UTF8.GetBytes(document.Outline.ToJson()), out _));
        var (saved, report) = Saved(document, mode);

        using (saved)
        {
            saved.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)1));
            Packet(saved).Should().NotContain("pdfuaid:part").And.NotContain("pdfuaid:rev").And.Contain("Two pages");
            var metadata = (PdfStream)saved.Catalog!.Get(PdfName.Metadata)!;
            (metadata.Dictionary.GetName(PdfName.Type), metadata.Dictionary.GetName(PdfName.Subtype)).Should().Be((PdfName.Metadata, PdfName.Get("XML")));
            report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved
                && entry.Message == "The PDF/UA-2 claim was removed: an outline item leads to page 1, and names no structure element there (ISO 14289-2, 8.8).");
        }
    }

    [Fact]
    public void Another_page_given_to_a_bookmark_takes_its_element_and_the_claim()
    {
        using var document = Structured();
        var outline = document.Outline;

        document.SetOutline(new PdfOutline([outline.Items[0] with { Target = PdfOutlineTarget.ToPage((PdfPageIndex)0) }]));
        document.SetOutline(new PdfOutline([outline.Items[0] with { Target = PdfOutlineTarget.ToPage((PdfPageIndex)1), Title = "Again" }]));

        document.PendingReport.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.ConformanceClaimRemoved, PdfOperationCode.OutlineActionShortened);
        Packet(document).Should().NotContain("pdfuaid:part");
    }

    [Fact]
    public void A_structure_destination_a_caller_set_to_null_is_none()
    {
        // The parser drops an entry whose value is null: only a caller's dictionary holds one.
        using var document = Open(PdfUA2Document.Build(
            catalog: $"{Root} {Names}",
            objects: ["<< /Type /Outlines /First 21 0 R /Last 21 0 R /Count 1 >>", "<< /Title (Second) /Parent 20 0 R /A 22 0 R >>", "<< /S /GoTo /D [4 0 R /Fit] >>", "<< /D [4 0 R /Fit] >>"]));

        foreach (var number in new[] { 22, 23 })
        {
            var held = ((PdfDictionary)document.GetObject(number)).Clone();
            held.Set(Sd, PdfNull.Instance);
            document.SetObject(new PdfObjectId(number, 0), held);
        }

        document.Outline.ToJson().Should().NotContain("partial");
        document.SetOutline(new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToNamedDestination("held"))]));

        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ConformanceClaimRemoved);
    }

    [Theory]
    [InlineData("structured", null)]
    [InlineData("nowhere", null)]
    [InlineData("lacking", null)]
    [InlineData("bare", "(bare)")]
    [InlineData("held", "(held)")]
    public void A_name_keeps_the_claim_where_its_destination_names_an_element_or_leads_nowhere(string name, string? broken)
    {
        using var document = Open(PdfUA2Document.Build(catalog: Names, objects: ["null", "null", "null", "<< /D [4 0 R /Fit] /SD null >>"]));
        var outline = new PdfOutline([
            new PdfOutlineItem("First", PdfOutlineTarget.ToNamedDestination("structured")),
            new PdfOutlineItem("A", PdfOutlineTarget.ToNamedDestination(name)),
            new PdfOutlineItem("B", PdfOutlineTarget.ToNamedDestination(name))]);

        var (report, merged) = Assembled(outline, document);
        document.SetOutline(outline);

        using (merged)
        {
            foreach (var (entries, written) in new[] { (document.PendingReport.Entries, document), (report.Entries, merged) })
            {
                entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message).Should().Equal(broken is null
                    ? []
                    : [$"The PDF/UA-2 claim was removed: an outline item leads to the named destination {broken}, which names no structure element (ISO 14289-2, 8.8)."]);
                Packet(written).Contains("pdfuaid:part", StringComparison.Ordinal).Should().Be(broken is null);
            }
        }
    }

    [Theory]
    [InlineData("<< /D [4 0 R /Fit] /SD [14 0 R /Fit] >>", false)]
    [InlineData("[4 0 R /Fit]", true)]
    public void A_destination_many_names_share_is_read_for_each(string held, bool broken)
    {
        using var document = Open(PdfUA2Document.Build(
            catalog: "/Names << /Dests << /Names [(a) 20 0 R (b) 20 0 R (c) 21 0 R] >> >>", objects: [held, "20 0 R"]));
        var outline = new PdfOutline([.. "cab".Select(name => new PdfOutlineItem("T", PdfOutlineTarget.ToNamedDestination(name.ToString())))]);

        var (report, merged) = Assembled(outline, document);
        document.SetOutline(outline);

        merged.Dispose();
        Fallen(document.PendingReport).Should().Be(broken);
        Fallen(report).Should().Be(broken);
    }

    [Fact]
    public void A_long_key_that_reads_as_a_short_name_is_looked_at_once_however_many_bookmarks_lead_by_it()
    {
        // Language escapes, which the text leaves out: 100,000 bytes that read as one letter.
        var key = $"FEFF{string.Concat(Enumerable.Repeat("001B0065006E001B", 12_500))}0041";
        using var document = Open(PdfUA2Document.Build(catalog: $"/Names << /Dests << /Names [<{key}> << /D [4 0 R /Fit] /SD [14 0 R /Fit] >>] >> >>"));
        var item = new PdfOutlineItem("T", PdfOutlineTarget.ToNamedDestination("A"));
        var outline = new PdfOutline([.. Enumerable.Repeat(item, 2_000)]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        document.SetOutline(outline);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Packet(document).Should().Contain("pdfuaid:part");
        document.PendingReport.Entries.Should().BeEmpty();
        allocated.Should().BeLessThan(50_000_000, "the key is made a text of 200,000 bytes for each reading of it, 800 MB for 2,000 items");
    }

    [Fact]
    public void A_value_many_names_share_is_looked_at_once_for_its_element()
    {
        // More large values than the cache holds, each let go of before another name comes back to it.
        const int values = 70;
        const int names = 1_400;
        var padding = string.Concat(Enumerable.Repeat("0 ", 10_000));
        var tree = string.Join(' ', Enumerable.Range(0, names).Select(at => string.Create(CultureInfo.InvariantCulture, $"({at:D4}) {20 + (at % values)} 0 R")));
        var file = PdfUA2Document.Build(
            catalog: $"/Names << /Dests << /Names [{tree}] >> >>",
            objects: [.. Enumerable.Repeat($"<< /D [4 0 R /Fit] /SD [14 0 R /Fit] /Padding [{padding}] >>", values)]);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(file);
        var outline = new PdfOutline([.. Enumerable.Range(0, names).Select(at => new PdfOutlineItem("T", PdfOutlineTarget.ToNamedDestination(at.ToString("D4", CultureInfo.InvariantCulture))))]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        document.SetOutline(outline);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Packet(document).Should().Contain("pdfuaid:part");
        allocated.Should().BeLessThan(100_000_000, "the values are read twice, for their page and for their element, not once for each name");
    }

    [Fact]
    public void An_assembly_given_an_outline_that_leads_to_a_page_keeps_no_claim()
    {
        using var document = Structured();

        var (report, merged) = Assembled(document.Outline, document);
        var (own, carried) = Assembled(null, document);
        var (none, heading) = Assembled(new PdfOutline([new PdfOutlineItem("Heading")]), document);

        using (merged)
        using (carried)
        using (heading)
        {
            Packet(merged).Should().NotContain("pdfuaid:part").And.Contain("Two pages");
            report.Entries.Select(entry => entry.Code).Should().BeEquivalentTo([PdfOperationCode.OutlineActionShortened, PdfOperationCode.ConformanceClaimRemoved]);
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
                .Which.Message.Should().Be("The PDF/UA-2 claim was removed: an outline item leads to page 1, and names no structure element there (ISO 14289-2, 8.8).");
            Packet(carried).Should().Contain("pdfuaid:part");
            Fallen(own).Should().BeFalse("the document's own bookmark names an element");
            Packet(heading).Should().Contain("pdfuaid:part");
            Fallen(none).Should().BeFalse();
        }
    }

    [Fact]
    public void A_part_s_title_that_takes_the_claim_out_is_reported_with_its_part()
    {
        using var document = Structured();
        var nested = new PdfAssemblyPartOptions { Title = "Part" };

        Broken(PdfAssemblyOptions.Default, null, nested, nested).Should().Be(1);
        Broken(PdfAssemblyOptions.Default, nested).Should().BeNull("a document of one part names none");
        Broken(new PdfAssemblyOptions { OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)1)) }, null, null).Should().BeNull("the caller gave the opening");
        Broken(new PdfAssemblyOptions { Outline = new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)1))]) }, null, nested).Should().BeNull("the caller gave the outline");

        int? Broken(PdfAssemblyOptions options, params PdfAssemblyPartOptions?[] parts)
        {
            var assembler = new PdfAssembler(options);
            var report = assembler.Write(assembler.Analyze([.. parts.Select(part => PdfAssemblyPart.FromDocument(document, part))]), new MemoryStream());
            return report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Which.Part;
        }
    }

    [Theory]
    [InlineData("[1 /Fit]")]
    [InlineData("(bare)")]
    public void A_link_made_internal_that_takes_the_claim_out_is_reported_with_the_part_that_holds_it(string place)
    {
        using var other = Open(PdfUA2Document.Build(catalog: Names, objects: ["null", "null", "null", "[4 0 R /Fit]"]));
        using var linking = Open(PdfUA2Document.Build(
            catalog: Root, objects: ["<< /Type /Outlines /First 21 0 R /Last 21 0 R /Count 1 >>", $"<< /Title (Other) /Parent 20 0 R /A << /S /GoToR /F (a.pdf) /D {place} >> >>"]));
        using var silent = Structured();
        var assembler = new PdfAssembler();

        var report = assembler.Write(
            assembler.Analyze(
            [
                PdfAssemblyPart.FromDocument(other, new PdfAssemblyPartOptions { Names = ["a.pdf"] }),
                PdfAssemblyPart.FromDocument(linking),
                PdfAssemblyPart.FromDocument(silent),
                PdfAssemblyPart.FromDocument(linking),
            ]),
            new MemoryStream());

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
            .Which.Part.Should().Be(1, "it is the first to hold one");
    }

    [Fact]
    public void A_part_s_title_or_an_opening_given_takes_the_claim_out()
    {
        using var document = Structured();
        var nested = new PdfAssemblyPartOptions { Title = "Part" };
        var opening = new PdfAssemblyOptions { OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)1)) };

        Told(PdfAssemblyOptions.Default, nested).Should().Equal(Item(0));
        Told(opening, [null]).Should().Equal("The PDF/UA-2 claim was removed: the opening given leads to page 1, and names no structure element there (ISO 14289-2, 8.8).");
        Told(opening, nested).Should().Equal([Item(0)], "a claim is removed once, for its first reason");
        Told(PdfAssemblyOptions.Default, null, nested).Should().Equal(Item(2));
        Told(PdfAssemblyOptions.Default, nested, nested).Should().Equal([Item(0)], "the first title is told");
        Told(new PdfAssemblyOptions { PageOrder = PdfPageOrder.Collate() }, null, nested).Should().Equal([Item(1)], "the page is named by its place in the document");
        Told(PdfAssemblyOptions.Default, nested with { Outline = PdfOutlinePlacement.Keep }).Should().BeEmpty("no bookmark carries the title");
        Told(new PdfAssemblyOptions { Outline = PdfOutline.Empty }, nested).Should().BeEmpty("the caller's outline stands in for every part's");

        static string Item(int page) => $"The PDF/UA-2 claim was removed: an outline item leads to page {page}, and names no structure element there (ISO 14289-2, 8.8).";

        List<string> Told(PdfAssemblyOptions options, params PdfAssemblyPartOptions?[] parts)
        {
            var assembler = new PdfAssembler(options);
            var output = new MemoryStream();
            var report = assembler.Write(assembler.Analyze([.. parts.Select(part => PdfAssemblyPart.FromDocument(document, part))]), output);
            using var merged = Open(output.ToArray());
            Packet(merged).Contains("pdfuaid:part", StringComparison.Ordinal).Should().Be(!Fallen(report));
            return [.. report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message)];
        }
    }

    [Fact]
    public void Several_items_that_name_no_element_take_the_claim_out_once_for_the_first()
    {
        const string prefix = "The PDF/UA-2 claim was removed: an outline item leads to";
        const string suffix = "(ISO 14289-2, 8.8).";
        var pages = new PdfOutline([Item(PdfOutlineTarget.ToPage((PdfPageIndex)1)), Item(PdfOutlineTarget.ToPage((PdfPageIndex)0))]);
        var names = new PdfOutline([Item(PdfOutlineTarget.ToNamedDestination("aa")), Item(PdfOutlineTarget.ToNamedDestination("b"))]);

        // The second key is "b" in UTF-16BE: an item names it by its text.
        const string catalog = "/Names << /Dests << /Names [(aa) [4 0 R /Fit] <FEFF0062> [4 0 R /Fit]] >> >>";

        Told(pages).Should().AllBe($"{prefix} page 1, and names no structure element there {suffix}");
        Told(names).Should().AllBe($"{prefix} the named destination (aa), which names no structure element {suffix}");
        Told(new PdfOutline([names.Items[1]])).Should().AllSatisfy(message => message.Should().StartWith($"{prefix} the named destination "));

        static PdfOutlineItem Item(PdfOutlineTarget target) => new("A", target);

        string[] Told(PdfOutline outline)
        {
            using var document = Open(PdfUA2Document.Build(catalog: catalog));
            var (report, merged) = Assembled(outline, document);
            merged.Dispose();
            document.SetOutline(outline);
            return [.. new[] { report, document.PendingReport }.Select(told => told.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Which.Message)];
        }
    }

    [Fact]
    public void Metadata_reached_through_another_object_loses_the_claim_where_it_is()
    {
        using var document = Open(PdfUA2Document.Build(objects: ["9 0 R"], catalog: "/Metadata 20 0 R"));

        document.SetOutline(new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)1))]));

        Packet(document).Should().NotContain("pdfuaid:part");
        Encoding.UTF8.GetString(((PdfStream)document.GetObject(9)).Decode().Span).Should().NotContain("pdfuaid:part");
    }

    [Fact]
    public void The_claim_alone_is_taken_out_of_metadata_that_is_encoded_and_claims_pdf_a_too()
    {
        using var document = Open(PdfUA2Document.Build());
        var packet = Packet(document).Replace(
            "<pdfuaid:part>", "<pdfaid:part xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">4</pdfaid:part><pdfuaid:part>", StringComparison.Ordinal);
        using var encoded = new MemoryStream();

        using (var zlib = new ZLibStream(encoded, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(Encoding.UTF8.GetBytes(packet));
        }

        var entries = new PdfDictionary();
        entries.Set(PdfName.Filter, PdfName.Get("FlateDecode"));
        entries.Set(PdfName.Get("Own"), PdfInteger.Create(7));
        document.SetObject(new PdfObjectId(9, 0), new PdfStream(entries, PdfStreamData.FromMemory(encoded.ToArray())));

        document.SetOutline(new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)1))]));

        Packet(document).Should().Contain("<pdfaid:part").And.Contain("Two pages").And.NotContain("pdfuaid:part");
        ((PdfStream)document.GetObject(9)).Dictionary.Select(entry => entry.Key.Value).Should().BeEquivalentTo("Type", "Subtype", "Own");
    }

    [Fact]
    public void The_claim_is_read_once_however_many_items_the_outline_has()
    {
        const int items = 2_000;
        using var document = Open(PdfUA2Document.Build(catalog: Names));
        var outline = new PdfOutline([.. Enumerable.Repeat(new PdfOutlineItem("A", PdfOutlineTarget.ToNamedDestination("structured")), items)]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        document.SetOutline(outline);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Packet(document).Should().Contain("pdfuaid:part");
        allocated.Should().BeLessThan(12_000_000, "the packet is not parsed again for each item");
    }

    [Fact]
    public void Pages_inserted_under_a_title_take_the_claim_out_and_name_where_they_land()
    {
        using var document = Structured();
        using var inserted = Structured();

        document.Pages.Insert((PdfPageIndex)1, inserted, new PdfAssemblyPartOptions { Title = "Inserted" });

        document.PendingReport.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
            .Which.Message.Should().StartWith("The PDF/UA-2 claim was removed: an outline item leads to page 1,");
        Packet(document).Should().NotContain("pdfuaid:part");
    }

    [Theory]
    [InlineData("/S /GoToR /F (b.pdf) /D [1 /Fit]", "a page, and names no structure element there")]
    [InlineData("/S /URI /URI (b.pdf)", "a page, and names no structure element there")]
    [InlineData("/S /GoToR /F (b.pdf) /D (lacking)", "a page, and names no structure element there")]
    [InlineData("/S /GoToR /F (b.pdf) /D (bare)", "the named destination (bare~2), which names no structure element")]
    [InlineData("/S /GoToR /F (b.pdf) /D /held", "the named destination (held~2), which names no structure element")]
    [InlineData("/S /URI /URI (b.pdf#nameddest=b%61re)", "the named destination (bare~2), which names no structure element")]
    [InlineData("/S /GoToR /F (b.pdf) /D (structured)", null)]
    [InlineData("/S /GoToR /F (b.pdf#nameddest=bare) /D (structured)", null)]
    [InlineData("/S /GoToR /F (c.pdf) /D [1 /Fit]", null)]
    public void A_link_to_another_part_made_internal_takes_the_claim_out_where_it_names_no_element(string action, string? broken)
    {
        string[] objects = ["<< /Type /Outlines /First 21 0 R /Last 21 0 R /Count 1 >>", $"<< /Title (Second) /Parent 20 0 R /A << {action} >> >>", "null", "[4 0 R /Fit]"];
        using var bookmarked = Open(PdfUA2Document.Build(catalog: $"{Root} {Names}", objects: objects));
        using var linked = Open(PdfUA2Document.Build(catalog: Names, objects: ["null", $"<< {action} >>", "null", "[4 0 R /Fit]"]));
        using var other = Open(PdfUA2Document.Build(catalog: Names, objects: ["null", "null", "null", "[4 0 R /Fit]"]));
        var link = ((PdfDictionary)linked.GetObject(7)).Clone();
        link.Set(PdfName.Get("A"), linked.GetObject(21));
        linked.SetObject(new PdfObjectId(7, 0), link);

        foreach (var first in new[] { bookmarked, linked })
        {
            var assembler = new PdfAssembler();
            var output = new MemoryStream();
            var report = assembler.Write(
                assembler.Analyze([PdfAssemblyPart.FromDocument(first, new PdfAssemblyPartOptions { Names = ["a.pdf"] }), PdfAssemblyPart.FromDocument(other, new PdfAssemblyPartOptions { Names = ["b.pdf"] })]), output);
            using var merged = Open(output.ToArray());

            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message).Should().Equal(broken is null
                ? []
                : [$"The PDF/UA-2 claim was removed: a link to another part, made internal, leads to {broken} (ISO 14289-2, 8.8)."]);
            Packet(merged).Contains("pdfuaid:part", StringComparison.Ordinal).Should().Be(broken is null);
        }
    }

    [Fact]
    public void A_long_key_that_reads_as_a_short_name_is_read_once_however_many_links_of_another_part_name_it()
    {
        const int links = 2_000;
        var key = $"FEFF{string.Concat(Enumerable.Repeat("001B0065006E001B", 12_500))}0041";
        var annotations = string.Concat(Enumerable.Repeat("<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /GoToR /F (b.pdf) /D (A) >> >> ", links));
        using var first = PdfSplitterTests.Document(1, "", (10, $"/Annots [{annotations}]"));
        using var second = PdfSplitterTests.Document(1, $"/Names << /Dests << /Names [<{key}> [10 0 R /Fit]] >> >>");
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromDocument(first), PdfAssemblyPart.FromDocument(second, new PdfAssemblyPartOptions { Names = ["b.pdf"] })]);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var report = assembler.Write(plan, new MemoryStream());
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        report.Entries.Count(entry => entry.Code == PdfOperationCode.LinkMadeInternal).Should().Be(links);
        allocated.Should().BeLessThan(100_000_000, "the key is made a text of 200,000 bytes for each reading of it, 400 MB for 2,000 links");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void A_claim_of_another_part_of_PDF_UA_stays(int part)
    {
        using var document = Open(Replaced("<pdfuaid:part>2<", $"<pdfuaid:part>{part}<", part == 1 ? "1.7" : "2.0"));
        var outline = new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)1))]);

        var (report, merged) = Assembled(outline, document);
        document.SetOutline(outline);

        using (merged)
        {
            Packet(merged).Should().Contain($"<pdfuaid:part>{part}<");
            report.Entries.Should().BeEmpty();
        }

        document.PendingReport.Entries.Should().BeEmpty();
        Packet(document).Should().Contain($"<pdfuaid:part>{part}<");
        document.Changes!.Holds(9).Should().BeFalse("the metadata is not written again");
    }

    [Fact]
    public void Metadata_that_does_not_parse_is_left_out_where_it_makes_the_claim()
    {
        using var claiming = Open(Replaced("</rdf:Description>", "</rdf:Descriptiom>"));
        using var silent = Open(Replaced("<pdfuaid:part>2</pdfuaid:part>", "<pdfuaid:pari>2</pdfuaid:part>"));
        var outline = new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)1))]);

        claiming.SetOutline(outline);
        silent.SetOutline(outline);

        claiming.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse();
        claiming.PendingReport.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved
            && entry.Message.StartsWith("The PDF/UA-2 claim no longer holds: an outline item leads to page 1") && entry.Message.EndsWith("the metadata was left out."));
        silent.Catalog!.ContainsKey(PdfName.Metadata).Should().BeTrue();
        silent.PendingReport.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Metadata_a_caller_put_in_the_catalog_itself_loses_the_claim_there()
    {
        using var document = Structured();
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Metadata, document.GetObject(9));
        document.SetObject(new PdfObjectId(1, 0), catalog);

        document.SetOutline(new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)1))]));

        document.Catalog!.GetRaw(PdfName.Metadata).Should().BeOfType<PdfStream>();
        Packet(document).Should().NotContain("pdfuaid:part").And.Contain("Two pages");
    }

    [Fact]
    public void A_document_without_metadata_claims_nothing()
    {
        using var document = Open(Replaced("/Metadata 9 0 R", "/Metadatb 9 0 R"));

        document.SetOutline(new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)1))]));

        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_guard_the_metadata_reaches_refuses_the_edit_where_the_caller_asked_and_is_reported_otherwise()
    {
        var file = PdfUA2Document.Build();
        var limits = PdfReaderLimits.Default with { MaxStreamLength = 200 };
        var outline = new PdfOutline([new PdfOutlineItem("A", PdfOutlineTarget.ToPage((PdfPageIndex)1))]);
        using var told = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        using var thrown = new PdfReader(new PdfReaderOptions { Limits = limits, ThrowOnLimit = true }).Open(file);

        told.SetOutline(outline);

        FluentActions.Invoking(() => thrown.SetOutline(outline)).Should().Throw<PdfLimitExceededException>();
        thrown.Catalog!.ContainsKey(PdfName.Outlines).Should().BeFalse("nothing is changed");
        told.Outline.Count.Should().Be(1);
        told.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.LimitStreamLength);
    }

    private static PdfDocument Structured() => Outlined("/A << /S /GoTo /D [4 0 R /Fit] /SD [14 0 R /Fit] >>");

    private static PdfDocument Outlined(string leads) => Open(PdfUA2Document.Build(
        catalog: Root, objects: ["<< /Type /Outlines /First 21 0 R /Last 21 0 R /Count 1 >>", $"<< /Title (Second) /Parent 20 0 R {leads} >>"]));

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    /// <summary>The document with a text of the same length in place of another.</summary>
    private static byte[] Replaced(string text, string with, string version = "2.0")
    {
        var file = Encoding.Latin1.GetString(PdfUA2Document.Build());
        with.Length.Should().Be(text.Length);
        file.Should().Contain(text);
        return Encoding.Latin1.GetBytes(file.Replace(text, with, StringComparison.Ordinal).Replace("%PDF-2.0", $"%PDF-{version}", StringComparison.Ordinal));
    }

    private static PdfDictionary Action(PdfDocument document) =>
        document.Catalog!.GetDictionary(PdfName.Outlines)!.GetDictionary(PdfName.First)!.GetDictionary(PdfName.Get("A"))!;

    private static string Packet(PdfDocument document) => Encoding.UTF8.GetString(((PdfStream)document.Catalog!.Get(PdfName.Metadata)!).Decode().Span);

    private static bool Fallen(PdfOperationReport report) => report.Entries.Any(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);

    private static (PdfDocument Saved, PdfOperationReport Report) Saved(PdfDocument document, PdfSaveMode mode)
    {
        var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode });
        return (Open(output.ToArray()), result.Report);
    }

    private static (PdfOperationReport Report, PdfDocument Merged) Assembled(PdfOutline? outline, PdfDocument document)
    {
        var assembler = new PdfAssembler(new PdfAssemblyOptions { Outline = outline });
        var output = new MemoryStream();
        var report = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromDocument(document)]), output);
        return (report, Open(output.ToArray()));
    }
}
