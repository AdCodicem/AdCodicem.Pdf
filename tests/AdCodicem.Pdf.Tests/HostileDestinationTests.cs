using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fourth slice against what a hostile file holds: what it names once and refers to many times, and what it nests as
/// deep as the reader allows, costs the copy of its pages, their destinations, links and outline, no more than the file's
/// size — in the report, in memory and in the document written — and never fails a write.
/// </summary>
public class HostileDestinationTests
{
    private static readonly PdfName Annots = PdfName.Get("Annots");
    private static readonly PdfName Dest = PdfName.Get("Dest");

    // ---- Looked up once, quoted cut ----

    [Fact]
    public void A_link_listed_many_times_is_reported_once_and_its_key_quoted_cut()
    {
        var bytes = Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots [{Repeat("4 0 R", 200)}] >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest 5 0 R >>",
            $"({new string('k', 100_000)})");

        var (written, report) = Extract(bytes, 0);

        using (written)
        {
            written.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(Annots).Should().BeFalse();
            var removed = report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkRemoved, "a link the array lists twice is one link").Subject;
            removed.Message.Should().Contain("(the first 127 of 100000 bytes)").And.NotContain(new string('k', 128));
        }
    }

    [Fact]
    public void Many_links_naming_one_long_key_give_messages_that_do_not_grow_with_it()
    {
        var bytes = Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots [{Repeat("<< /Subtype /Link /Rect [0 0 1 1] /Dest 4 0 R >>", 200)}] >>",
            $"({new string('k', 100_000)})");

        var (written, report) = Extract(bytes, 0);

        using (written)
        {
            report.Count(PdfOperationCode.LinkRemoved).Should().Be(200, "each link is a link of its own");
            long characters = 0;

            foreach (var entry in report.Entries)
            {
                entry.Message.Length.Should().BeLessThan(600);
                characters += entry.Message.Length;
            }

            characters.Should().BeLessThan(bytes.Length);
        }
    }

    [Fact]
    public void Outline_items_naming_one_long_key_hold_no_copy_of_it()
    {
        const int items = 200;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [5 0 R [3 0 R /Fit]] >> >> /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Outlines /First 6 0 R /Count {items} >>",
            $"({new string('k', 1_000_000)})",
        };

        for (var i = 0; i < items; i++)
        {
            bodies.Add($"<< /Title (i{i}) /Parent 4 0 R /Dest 5 0 R {(i + 1 < items ? $"/Next {7 + i} 0 R" : string.Empty)} >>");
        }

        var bytes = Build([.. bodies]);
        using var document = new PdfReader().Open(bytes);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        result.Report.Entries.Should().BeEmpty("every item lands");
        allocated.Should().BeLessThan(bytes.Length * 20L, "the key is read once, whatever number of items name it");
    }

    [Fact]
    public void A_named_destination_left_out_is_quoted_cut()
    {
        var bytes = Build(
            $"<< /Type /Catalog /Pages 2 0 R /Dests << /{new string('n', 1_000)} [4 0 R /Fit] >> /Names << /Dests << /Names [({new string('s', 1_000)}) [4 0 R /Fit]] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var (written, report) = Extract(bytes, 0);

        using (written)
        {
            var messages = Messages(report, PdfOperationCode.NamedDestinationRemoved);
            messages.Should().HaveCount(2);
            messages.Should().Contain(message => message.Contains("/" + new string('n', 127) + " (the first 127 of 1000 bytes)", StringComparison.Ordinal));
            messages.Should().Contain(message => message.Contains("(" + new string('s', 127) + " (the first 127 of 1000 bytes))", StringComparison.Ordinal));
        }
    }

    // ---- Written once ----

    [Fact]
    public void A_destination_by_page_index_that_many_links_name_is_written_once_with_what_a_destination_holds()
    {
        var bytes = Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots [{Repeat("<< /Subtype /Link /Rect [0 0 1 1] /Dest 4 0 R >>", 100)} {Repeat("<< /Subtype /Link /Rect [0 0 1 1] /A << /S /GoTo /D 4 0 R >> >>", 100)}] >>",
            $"[0 /XYZ 1 2 [3] {Repeat("0", 50_000)}]");

        var (written, output) = ExtractBytes(bytes, 0);

        using (written)
        {
            output.Should().BeLessThan(bytes.Length, "the destination is written once, cut to its operands");
            var page = written.Pages[(PdfPageIndex)0];
            var links = page.Dictionary.GetArray(Annots)!;
            links.Count.Should().Be(200);
            var first = links[0].AsDictionary()!.GetRaw(Dest).Should().BeOfType<PdfReference>().Subject;

            for (var i = 0; i < 100; i++)
            {
                links[i].AsDictionary()!.GetRaw(Dest).Should().BeOfType<PdfReference>().Which.Id.Should().Be(first.Id);
                var action = links[100 + i].AsDictionary()!.GetDictionary(PdfName.Get("A"))!;
                action.GetRaw(PdfName.Get("D")).Should().BeOfType<PdfReference>().Which.Id.Should().Be(first.Id);
            }

            var destination = first.Resolve().Should().BeOfType<PdfArray>().Subject;
            destination.Count.Should().Be(6, "a page, a type and four numbers");
            destination[0].Should().BeOfType<PdfReference>().Which.Id.Should().Be(page.Id);
            destination[4].Should().BeSameAs(PdfNull.Instance, "a container is no number");
        }
    }

    [Fact]
    public void A_long_name_that_many_links_name_is_written_once_as_the_tree_s_string()
    {
        var name = new string('n', 100_000);
        var bytes = Build(
            $"<< /Type /Catalog /Pages 2 0 R /Dests << /{name} [3 0 R /Fit] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots [{Repeat("<< /Subtype /Link /Rect [0 0 1 1] /Dest 4 0 R >>", 200)}] >>",
            $"/{name}");

        var (written, output) = ExtractBytes(bytes, 0);

        using (written)
        {
            output.Should().BeLessThan(bytes.Length * 2L, "the key is written in the tree and once more for the links");
            var links = written.Pages[(PdfPageIndex)0].Dictionary.GetArray(Annots)!;
            links.Count.Should().Be(200);
            var key = links[0].AsDictionary()!.GetRaw(Dest).Should().BeOfType<PdfReference>().Subject;
            key.Resolve().Should().BeOfType<PdfString>().Which.Bytes.Length.Should().Be(name.Length);
            links[199].AsDictionary()!.GetRaw(Dest).Should().BeOfType<PdfReference>().Which.Id.Should().Be(key.Id);
        }
    }

    [Fact]
    public void A_value_many_named_destinations_share_is_written_once()
    {
        var keys = new StringBuilder();

        for (var i = 0; i < 200; i++)
        {
            keys.Append(CultureInfo.InvariantCulture, $"/k{i} 4 0 R ");
        }

        var bytes = Build(
            $"<< /Type /Catalog /Pages 2 0 R /Dests << {keys} >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /D [3 0 R /XYZ {Repeat("0", 50_000)}] >>");

        var (written, output) = ExtractBytes(bytes, 0);

        using (written)
        {
            output.Should().BeLessThan(bytes.Length * 2L);
            var tree = written.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(PdfName.Dests)!;
            var pairs = NameTreeReader.Read(written, tree, out _);
            pairs.Should().HaveCount(200);
            pairs[0].Value.Should().BeOfType<PdfReference>().Which.Id.Should().Be(pairs[199].Value.Should().BeOfType<PdfReference>().Subject.Id);
        }
    }

    [Fact]
    public void An_annotations_array_pages_share_is_filtered_once_and_written_once()
    {
        const int pages = 40;
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder();

        for (var i = 0; i <= pages; i++)
        {
            kids.Append(CultureInfo.InvariantCulture, $"{10 + i} 0 R ");
            builder.WithObject(10 + i, i < pages ? "<< /Type /Page /Parent 2 0 R /Annots 5 0 R >>" : "<< /Type /Page /Parent 2 0 R >>");
        }

        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {pages + 1} /MediaBox [0 0 10 10] >>");
        builder.WithObject(5, $"[<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [{10 + pages} 0 R /Fit] >> ({new string('x', 100_000)})]");
        var bytes = builder.BuildClassic(rootNumber: 1);
        var indexes = new int[pages];

        for (var i = 0; i < pages; i++)
        {
            indexes[i] = i;
        }

        var (written, output) = ExtractBytes(bytes, indexes);

        using (written)
        {
            output.Should().BeLessThan(bytes.Length * 2L);
            var shared = written.Pages[(PdfPageIndex)0].Dictionary.GetRaw(Annots).Should().BeOfType<PdfReference>().Subject;
            shared.Resolve().Should().BeOfType<PdfArray>().Which.Should().ContainSingle().Which.Should().BeOfType<PdfString>();
            written.Pages[(PdfPageIndex)(pages - 1)].Dictionary.GetRaw(Annots).Should().BeOfType<PdfReference>().Which.Id.Should().Be(shared.Id);
        }
    }

    [Fact]
    public void An_annotations_array_pages_share_whose_every_link_goes_is_left_out_of_each_page()
    {
        var (written, report) = Extract(
            Build(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>",
                "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>",
                "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>",
                "<< /Type /Page /Parent 2 0 R >>",
                "[<< /Subtype /Link /Rect [0 0 1 1] /Dest [5 0 R /Fit] >>]"),
            0,
            1);

        using (written)
        {
            written.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(Annots).Should().BeFalse();
            written.Pages[(PdfPageIndex)1].Dictionary.ContainsKey(Annots).Should().BeFalse();
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkRemoved, "the array is filtered once").Which.PageIndex.Should().Be((PdfPageIndex)0);
        }
    }

    // ---- Through chains of references and shared actions ----

    [Fact]
    public void References_chained_to_one_long_name_share_what_it_is_written_as()
    {
        var name = new string('n', 100_000);
        var bodies = new List<string> { $"<< /Type /Catalog /Pages 2 0 R /Dests << /{name} [3 0 R /Fit] >> >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>" };
        bodies.Add($"<< /Type /Page /Parent 2 0 R /Annots [{Numbered("<< /Subtype /Link /Rect [0 0 1 1] /Dest {0} 0 R >>", 6, 200)}] >>");
        bodies.Add("null");
        bodies.Add($"/{name}");
        bodies.AddRange(Enumerable.Repeat("5 0 R", 200));
        var bytes = Build([.. bodies]);

        var (written, output) = ExtractBytes(bytes, 0);

        using (written)
        {
            output.Should().BeLessThan(bytes.Length * 2L, "a chain of references reaches one object, written as it lands once");
            var links = written.Pages[(PdfPageIndex)0].Dictionary.GetArray(Annots)!;
            links[0].AsDictionary()!.GetRaw(Dest)!.Resolve().Should().BeOfType<PdfString>();
        }
    }

    [Fact]
    public void References_chained_to_one_missing_long_key_look_it_up_once()
    {
        var bodies = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>" };
        bodies.Add($"<< /Type /Page /Parent 2 0 R /Annots [{Numbered("<< /Subtype /Link /Rect [0 0 1 1] /Dest {0} 0 R >>", 6, 200)}] >>");
        bodies.Add("null");
        bodies.Add($"({new string('k', 1_000_000)})");
        bodies.AddRange(Enumerable.Repeat("5 0 R", 200));

        Allocated(Build([.. bodies]), 0).Should().BeLessThan(20L, "per byte of the file");
    }

    [Fact]
    public void Links_sharing_one_go_to_action_look_its_destination_up_once()
    {
        var bytes = Build(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots [{Repeat("<< /Subtype /Link /Rect [0 0 1 1] /A 5 0 R >>", 200)}] >>",
            "null",
            $"<< /S /GoTo /D ({new string('k', 1_000_000)}) >>");

        Allocated(bytes, 0).Should().BeLessThan(20L, "per byte of the file");
    }

    [Fact]
    public void Outline_items_sharing_one_go_to_action_look_its_destination_up_once()
    {
        const int items = 200;
        var key = new string('k', 1_000_000);
        var bodies = new List<string>
        {
            $"<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [({key}) [3 0 R /Fit]] >> >> /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Outlines /First 6 0 R /Last {5 + items} 0 R /Count {items} >>",
            $"<< /S /GoTo /D ({key}) >>",
        };

        for (var i = 0; i < items; i++)
        {
            bodies.Add($"<< /Title (i{i}) /Parent 4 0 R /A 5 0 R {(i + 1 < items ? $"/Next {7 + i} 0 R" : string.Empty)} >>");
        }

        Allocated(Build([.. bodies]), 0).Should().BeLessThan(20L, "per byte of the file");
    }

    [Fact]
    public void An_annotations_array_pages_reach_through_chains_is_filtered_once_and_written_once()
    {
        const int pages = 40;
        var left = 3 + pages;
        var array = left + 1 + pages;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{Numbered("{0} 0 R", 3, pages + 1)}] /Count {pages + 1} /MediaBox [0 0 10 10] >>",
        };

        for (var i = 0; i < pages; i++)
        {
            bodies.Add($"<< /Type /Page /Parent 2 0 R /Annots {left + 1 + i} 0 R >>");
        }

        bodies.Add("<< /Type /Page /Parent 2 0 R >>");
        bodies.AddRange(Enumerable.Repeat($"{array} 0 R", pages));
        bodies.Add($"[<< /Subtype /Link /Rect [0 0 1 1] /Dest [{left} 0 R /Fit] >> ({new string('x', 100_000)})]");
        var bytes = Build([.. bodies]);
        var indexes = new int[pages];

        for (var i = 0; i < pages; i++)
        {
            indexes[i] = i;
        }

        var (written, output) = ExtractBytes(bytes, indexes);

        using (written)
        {
            output.Should().BeLessThan(bytes.Length * 2L);
        }
    }

    [Fact]
    public void Named_destinations_whose_values_chain_to_one_object_share_it()
    {
        var bodies = new List<string>
        {
            $"<< /Type /Catalog /Pages 2 0 R /Dests << {Numbered("/a{0} {0} 0 R", 5, 200)} >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /D [3 0 R /XYZ 0 0 0 ({new string('x', 100_000)})] >>",
        };
        bodies.AddRange(Enumerable.Repeat("4 0 R", 200));
        var bytes = Build([.. bodies]);

        var (written, output) = ExtractBytes(bytes, 0);

        using (written)
        {
            output.Should().BeLessThan(bytes.Length * 2L);
            var pairs = NameTreeReader.Read(written, written.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(PdfName.Dests), out _);
            pairs.Should().HaveCount(200);
            pairs[0].Value.Should().BeOfType<PdfReference>().Which.Id.Should().Be(pairs[199].Value.Should().BeOfType<PdfReference>().Subject.Id);
        }
    }

    [Theory]
    [InlineData("7 0 R", 0)]
    [InlineData("[7 0 R]", 1)]
    public void An_outline_item_reached_through_a_chain_stays_and_one_that_is_no_dictionary_is_reported(string sixth, int dropped)
    {
        var (written, report) = Extract(
            Build(
                "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
                "<< /Type /Page /Parent 2 0 R >>",
                "<< /Type /Outlines /First 5 0 R >>",
                "<< /Title (first) /Parent 4 0 R /Dest [3 0 R /Fit] /Next 6 0 R >>",
                sixth,
                "<< /Title (second) /Parent 4 0 R /Dest [3 0 R /Fit] >>"),
            0);

        using (written)
        {
            var first = written.Catalog!.GetDictionary(PdfName.Outlines)!.GetDictionary(PdfName.First)!;
            first.ContainsKey(PdfName.Get("Next")).Should().Be(dropped == 0);
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(dropped);
        }
    }

    // ---- Nothing read again ----

    // Each test lists, before each use of a large object, references starting chains of a ring larger than the reader's cache,
    // each start used once: each start's walk reads objects the cache let go, so that a large object read again is parsed again.

    [Theory]
    [InlineData("listed")]
    [InlineData("chained")]
    [InlineData("named")]
    public void A_large_object_every_page_reaches_is_read_once(string how)
    {
        // The large object is an annotation every page lists, one every page reaches through an object of its own whose value
        // is a reference to it, or the key a link of each page names.
        const int pages = 40;
        var large = new string('x', 4_000_000);
        var firstRing = 3 + pages;
        var ring = RingSize(pages * StartsPerUse);
        var big = firstRing + ring;
        var firstOwn = big + 1;
        var bodies = new List<string>
        {
            how == "named"
                ? $"<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Names [({large}) [3 0 R /Fit]] >> >> >>"
                : "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{Numbered("{0} 0 R", 3, pages)}] /Count {pages} /MediaBox [0 0 10 10] >>",
        };

        for (var page = 0; page < pages; page++)
        {
            var last = how == "listed" ? big : firstOwn + page;
            bodies.Add($"<< /Type /Page /Parent 2 0 R /Annots [{Starts(firstRing, ring, page)}{last} 0 R] >>");
        }

        Ring(bodies, firstRing, ring);
        bodies.Add(how == "named" ? $"({large})" : $"<< /Subtype /Text /Rect [0 0 1 1] /Contents ({large}) >>");

        for (var page = 0; how != "listed" && page < pages; page++)
        {
            bodies.Add(how == "named" ? $"<< /Subtype /Link /Rect [0 0 1 1] /Dest {big} 0 R >>" : $"{big} 0 R");
        }

        var all = new int[pages];

        for (var page = 0; page < pages; page++)
        {
            all[page] = page;
        }

        Allocated(Build([.. bodies]), all).Should().BeLessThan(20, "a large object is parsed once, not once a page");
    }

    [Theory]
    [InlineData("held")]
    [InlineData("direct")]
    [InlineData("object")]
    public void A_large_destination_many_named_destinations_name_is_read_once(string how)
    {
        // Each key names the large value itself, or a value of its own, direct or an object of its own, whose /D names the
        // large destination.
        const int keys = 40;
        const int firstRing = 5;
        var ring = RingSize(keys * StartsPerUse);
        var big = firstRing + ring;
        var firstValue = big + 1;
        var dests = new StringBuilder();

        for (var key = 0; key < keys; key++)
        {
            var value = how switch
            {
                "held" => $"{big} 0 R",
                "direct" => $"<< /D {big} 0 R >>",
                _ => $"{firstValue + key} 0 R",
            };
            dests.Append(CultureInfo.InvariantCulture, $"/a{key} {value} ");

            for (var at = 0; at < StartsPerUse; at++)
            {
                dests.Append(CultureInfo.InvariantCulture, $"/c{key}_{at} {Start(firstRing, ring, key, at)} 0 R ");
            }
        }

        var bodies = new List<string>
        {
            $"<< /Type /Catalog /Pages 2 0 R /Dests << {dests} >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "null",
        };

        Ring(bodies, firstRing, ring);
        var large = new string('x', 4_000_000);
        bodies.Add(how == "held" ? $"<< /D [3 0 R /XYZ 0 0 0] /Pad ({large}) >>" : $"[3 0 R /XYZ 0 0 0 ({large})]");

        for (var key = 0; how == "object" && key < keys; key++)
        {
            bodies.Add($"<< /D {big} 0 R >>");
        }

        Allocated(Build([.. bodies]), 0).Should().BeLessThan(20, "a large destination is parsed once, not once a key");
    }

    [Fact]
    public void A_large_count_many_outline_items_name_is_read_once()
    {
        // Every 260th item of one list names the large object as its /Count; the items between name destinations that start
        // chains.
        const int larges = 40;
        const int between = 260;
        const int items = larges * between;
        const int firstRing = 6;
        var ring = RingSize(items);
        var big = firstRing + ring;
        var firstItem = big + 1;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Outlines /First {firstItem} 0 R >>",
            "null",
        };

        Ring(bodies, firstRing, ring);
        bodies.Add($"({new string('x', 4_000_000)})");

        for (var item = 0; item < items; item++)
        {
            var next = item + 1 < items ? $"/Next {firstItem + item + 1} 0 R" : string.Empty;
            bodies.Add(item % between == 0
                ? $"<< /Title (b) /Dest [3 0 R /Fit] /Count {big} 0 R {next} >>"
                : $"<< /Title (c) /Dest {Start(firstRing, ring, 0, item)} 0 R {next} >>");
        }

        Allocated(Build([.. bodies]), 0).Should().BeLessThan(20, "a large count is parsed once, not once an item");
    }

    [Fact]
    public void An_extract_canceled_while_a_name_s_stream_is_copied_stops_before_the_next_name()
    {
        // Name /a's destination names a stream, the read of whose last byte cancels the extract as its data is copied, once
        // the part's names are carried: the extract stops there, reading nothing after.
        var bytes = Build(
            "<< /Type /Catalog /Pages 2 0 R /Dests << /a 5 0 R /b [3 0 R /XYZ 7 0 R 0 0] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "null",
            "<< /D [3 0 R /Fit 6 0 R] >>",
            $"<< /Length 1000000 >>\nstream\n{new string('x', 1_000_000)}\nendstream",
            new string(' ', 1_000_000) + "42");
        using var cancellation = new CancellationTokenSource();
        var source = new CancelingSource(bytes, cancellation, cancelAt: 0);
        using var document = new PdfReader().Open(source, ownsSource: true);
        source.CancelAtByte = bytes.AsSpan().IndexOf("\nendstream"u8) - 1;

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0], cancellationToken: cancellation.Token))
            .Should().Throw<OperationCanceledException>();

        source.BytesSinceCancel.Should().BeLessThan(500_000, "the extract stops once the stream's data is copied, reading nothing after");
    }

    [Fact]
    public void A_count_every_outline_item_names_is_read_once_while_the_cache_lets_it_go()
    {
        // Every item names one count, its value past white space that only its own read covers; under a small cache the
        // items read between two of them let it go.
        const int items = 1_000;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Outlines /First 6 0 R >>",
            new string(' ', 1_000_000) + "3",
        };

        for (var item = 0; item < items; item++)
        {
            bodies.Add($"<< /Title (i) /Dest [3 0 R /Fit] /Count 5 0 R {(item + 1 < items ? $"/Next {7 + item} 0 R" : string.Empty)} >>");
        }

        var bytes = Build([.. bodies]);
        var source = new CountingSource(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        source.Watched = bytes.AsSpan().IndexOf("\n5 0 obj"u8) + 500_000;

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().BeEmpty("every item lands");
        source.WatchedReads.Should().BeLessThan(4, "a count is read once, not once an item");
    }

    [Theory]
    [InlineData("outline items")]
    [InlineData("links")]
    [InlineData("names of the tree")]
    [InlineData("names of the catalog")]
    public void An_extract_canceled_among_thousands_of_destinations_stops_at_the_next_one(string what)
    {
        // Thousands of outline items, links or named destinations, the hundredth past white space that no other read reaches:
        // a read of its end cancels the extract, which stops at the next one rather than reading every one left.
        const int count = 20_000;
        const int watched = 100;
        var bodies = new List<string>
        {
            what switch
            {
                "outline items" => "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
                "names of the tree" => "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 4 0 R >> >>",
                "links" => "<< /Type /Catalog /Pages 2 0 R >>",
                _ => "<< /Type /Catalog /Pages 2 0 R /Dests 4 0 R >>",
            },
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            what == "links" ? $"<< /Type /Page /Parent 2 0 R /Annots [{Numbered("{0} 0 R", 5, count)}] >>" : "<< /Type /Page /Parent 2 0 R >>",
            what switch
            {
                "outline items" => "<< /Type /Outlines /First 5 0 R >>",
                "names of the tree" => $"<< /Names [{Numbered("(k{0:D5}) {0} 0 R", 5, count)}] >>",
                "links" => "null",
                _ => $"<< {Numbered("/k{0:D5} {0} 0 R", 5, count)} >>",
            },
        };

        for (var at = 0; at < count; at++)
        {
            var body = what switch
            {
                "outline items" => $"<< /Title (i) /Dest [3 0 R /Fit] {(at + 1 < count ? $"/Next {6 + at} 0 R" : string.Empty)} >>",
                "links" => "<< /Subtype /Link /Rect [0 0 1 1] /Dest [3 0 R /Fit] >>",
                _ => "[3 0 R /Fit]",
            };

            bodies.Add(at == watched ? new string(' ', 1_000_000) + body : body);
        }

        var bytes = Build([.. bodies]);
        using var cancellation = new CancellationTokenSource();
        var source = new CancelingSource(bytes, cancellation, cancelAt: 0);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        var padded = bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes($"\n{5 + watched} 0 obj")) + 1_000_000;
        source.CancelAtByte = padded + bytes.AsSpan(padded).IndexOfAnyExcept((byte)' ', (byte)'\n', (byte)'\r');

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0], cancellationToken: cancellation.Token))
            .Should().Throw<OperationCanceledException>();

        source.BytesSinceCancel.Should().BeLessThan(count, $"the extract stops at the next of its {what}, not at their end");
    }

    [Theory]
    [InlineData("39 0 R 40 0 R 41 0 R 42 0 R 43 0 R 41 0 R 40 0 R 39 0 R", "cut loop cut")]
    [InlineData("41 0 R 42 0 R 43 0 R 40 0 R 39 0 R 41 0 R", "cut loop cut")]
    public void Links_reaching_one_destination_by_different_paths_are_each_judged_by_their_own(string annots, string kept)
    {
        // The destination names a page not copied. Object 6 starts a chain of 33 objects to it, which reads as null; object 7
        // one of 32, which reaches it; object 38 is its own value. The links reach it directly, through 7, through 6, through
        // 38 and through 37, in turn.
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots [{annots}] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "[4 0 R /Fit]",
        };

        for (var number = 6; number <= 37; number++)
        {
            bodies.Add(number == 37 ? "5 0 R" : $"{number + 1} 0 R");
        }

        bodies.Add("38 0 R");
        bodies.Add("<< /Subtype /Link /Rect [0 0 1 1] /Dest 5 0 R /T (direct) >>");
        bodies.Add("<< /Subtype /Link /Rect [0 0 1 1] /Dest 7 0 R /T (chain) >>");
        bodies.Add("<< /Subtype /Link /Rect [0 0 1 1] /Dest 6 0 R /T (cut) >>");
        bodies.Add("<< /Subtype /Link /Rect [0 0 1 1] /Dest 38 0 R /T (loop) >>");
        bodies.Add("<< /Subtype /Link /Rect [0 0 1 1] /Dest 37 0 R /T (one) >>");
        var (written, report) = Extract(Build([.. bodies]), 0);

        using (written)
        {
            var list = written.Pages[(PdfPageIndex)0].Dictionary.GetArray(Annots)!;
            var titles = new List<string>();

            for (var at = 0; at < list.Count; at++)
            {
                titles.Add(list.Resolved(at).AsDictionary()!.GetText(PdfName.Get("T"))!);
            }

            string.Join(' ', titles).Should().Be(kept);
            report.Count(PdfOperationCode.LinkRemoved).Should().Be(3, "the direct, chained and one-hop links are three links");
        }
    }

    [Fact]
    public void A_link_listed_through_several_references_is_reported_once()
    {
        var (written, report) = Extract(
            Build(
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
                "<< /Type /Page /Parent 2 0 R /Annots [6 0 R 7 0 R 8 0 R 6 0 R] >>",
                "<< /Type /Page /Parent 2 0 R >>",
                "null",
                "8 0 R",
                "8 0 R",
                "<< /Subtype /Link /Rect [0 0 1 1] /Dest [4 0 R /Fit] >>"),
            0);

        using (written)
        {
            written.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(Annots).Should().BeFalse();
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkRemoved)
                .Which.ObjectId.Should().Be(new PdfObjectId(8, 0), "the link is the object the references reach");
        }
    }

    [Theory]
    [InlineData("held")]
    [InlineData("cut")]
    public void A_large_object_of_a_chain_every_page_passes_through_is_read_once(string how)
    {
        // Each page lists an object of its own whose value is a reference to a large object, white space then a reference to
        // an annotation, or to a chain cut past the length a resolution follows. Counting the reads of the large object's
        // middle tells a chain followed once from one followed again for each page, which neither time nor allocation does.
        const int pages = 40;
        var firstRing = 3 + pages;
        var ring = RingSize(pages * StartsPerUse);
        var large = firstRing + ring;
        var held = large + 1;
        var firstOwn = held + 1;
        var tail = firstOwn + pages;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{Numbered("{0} 0 R", 3, pages)}] /Count {pages} /MediaBox [0 0 10 10] >>",
        };

        for (var page = 0; page < pages; page++)
        {
            bodies.Add($"<< /Type /Page /Parent 2 0 R /Annots [{Starts(firstRing, ring, page)}{firstOwn + page} 0 R] >>");
        }

        Ring(bodies, firstRing, ring);
        bodies.Add(new string(' ', 4_000_000) + $"{(how == "cut" ? tail : held)} 0 R");
        bodies.Add("<< /Subtype /Text /Rect [0 0 1 1] >>");

        for (var page = 0; page < pages; page++)
        {
            bodies.Add($"{large} 0 R");
        }

        for (var at = 0; at < PdfReference.MaxChainLength; at++)
        {
            bodies.Add($"{tail + at + 1} 0 R");
        }

        bodies.Add("<< /Subtype /Text /Rect [0 0 1 1] >>");
        var bytes = Build([.. bodies]);
        var all = new PdfPageIndex[pages];

        for (var page = 0; page < pages; page++)
        {
            all[page] = (PdfPageIndex)page;
        }

        var source = new CountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: true);
        var header = Encoding.ASCII.GetBytes($"\n{large} 0 obj");
        source.Watched = bytes.AsSpan().IndexOf(header) + header.Length + 2_000_000;

        _ = document.Pages.Extract(new MemoryStream(), all);

        source.WatchedReads.Should().BeLessThan(pages / 8, "a chain is followed once, not once a page");
    }

    [Fact]
    public void A_large_destination_many_names_share_is_read_once_while_the_cache_lets_it_go()
    {
        // The catalog's /Dests gives, in turn, a name to one large destination, its value past white space that only its own
        // read covers, then names to destinations of their own; under a small cache these let it go between two of its names.
        const int shared = 40;
        const int own = 100;
        var large = 5;
        var firstOwn = large + 1;
        var names = new StringBuilder();

        for (var group = 0; group < shared; group++)
        {
            names.Append(CultureInfo.InvariantCulture, $"/s{group:D3} {large} 0 R ");

            for (var at = 0; at < own; at++)
            {
                names.Append(CultureInfo.InvariantCulture, $"/o{group:D3}{at:D3} {firstOwn + (group * own) + at} 0 R ");
            }
        }

        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Dests 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< {names}>>",
            new string(' ', 1_000_000) + "[3 0 R /Fit]",
        };

        for (var at = 0; at < shared * own; at++)
        {
            bodies.Add("[3 0 R /Fit]");
        }

        var bytes = Build([.. bodies]);
        var source = new CountingSource(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        source.Watched = bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes($"\n{large} 0 obj")) + 500_000;

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().BeEmpty("every name lands on page 0");
        source.WatchedReads.Should().BeLessThan(shared / 4, "a destination many names share is looked at once, not once a name");
    }

    [Fact]
    public void A_large_link_every_page_lists_is_read_once_while_the_cache_lets_it_go()
    {
        // Each page lists annotations of its own, then one link every page lists, its dictionary past white space that only
        // its own read covers; under a small cache the annotations let it go between pages.
        const int pages = 40;
        const int own = 100;
        var firstAnnotation = 3 + pages;
        var link = firstAnnotation + (pages * own);
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{Numbered("{0} 0 R", 3, pages)}] /Count {pages} /MediaBox [0 0 10 10] >>",
        };

        for (var page = 0; page < pages; page++)
        {
            bodies.Add($"<< /Type /Page /Parent 2 0 R /Annots [{Numbered("{0} 0 R", firstAnnotation + (page * own), own)}{link} 0 R] >>");
        }

        for (var at = 0; at < pages * own; at++)
        {
            bodies.Add("<< /Subtype /Text /Rect [0 0 1 1] >>");
        }

        bodies.Add(new string(' ', 1_000_000) + "<< /Subtype /Link /Rect [0 0 1 1] /Dest [3 0 R /Fit] >>");
        var bytes = Build([.. bodies]);
        var source = new CountingSource(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        source.Watched = bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes($"\n{link} 0 obj")) + 500_000;

        var result = document.Pages.Extract(new MemoryStream(), Indexes(Enumerable.Range(0, pages).ToArray()));

        result.Report.Entries.Should().BeEmpty("the link lands on page 0");
        source.WatchedReads.Should().BeLessThan(pages / 3, "a link is looked up once, and read a fixed number of times, not once a page");
    }

    [Theory]
    [InlineData("loop")]
    [InlineData("long")]
    public void A_cut_chain_every_page_passes_through_is_followed_once_while_the_record_has_room(string how)
    {
        // Each page lists annotations of its own, then an object of its own whose value is a reference to a large object,
        // white space then a reference into a chain that loops, or runs past the length a resolution follows. Under a small
        // cache the annotations let the large object go between pages, and the record has room for every page's cut: the
        // document is told of each, described from the links already followed, not from the chain read again.
        const int pages = 40;
        const int own = 100;
        var firstAnnotation = 3 + pages;
        var large = firstAnnotation + (pages * own);
        var tail = large + 1;
        var tailLength = how == "loop" ? 2 : PdfReference.MaxChainLength + 1;
        var firstStart = tail + tailLength;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{Numbered("{0} 0 R", 3, pages)}] /Count {pages} /MediaBox [0 0 10 10] >>",
        };

        for (var page = 0; page < pages; page++)
        {
            bodies.Add($"<< /Type /Page /Parent 2 0 R /Annots [{Numbered("{0} 0 R", firstAnnotation + (page * own), own)}{firstStart + page} 0 R] >>");
        }

        for (var at = 0; at < pages * own; at++)
        {
            bodies.Add("<< /Subtype /Text /Rect [0 0 1 1] >>");
        }

        bodies.Add(new string(' ', 4_000_000) + $"{tail} 0 R");

        for (var at = 0; at < tailLength - 1; at++)
        {
            bodies.Add($"{tail + at + 1} 0 R");
        }

        bodies.Add(how == "loop" ? $"{tail} 0 R" : "<< /Subtype /Text /Rect [0 0 1 1] >>");

        for (var page = 0; page < pages; page++)
        {
            bodies.Add($"{large} 0 R");
        }

        var bytes = Build([.. bodies]);
        var source = new CountingSource(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        var header = Encoding.ASCII.GetBytes($"\n{large} 0 obj");
        source.Watched = bytes.AsSpan().IndexOf(header) + header.Length + 2_000_000;

        _ = document.Pages.Extract(new MemoryStream(), Indexes(Enumerable.Range(0, pages).ToArray()));

        source.WatchedReads.Should().BeLessThan(pages / 8, "a cut chain is followed once, not once a page");
        var cuts = new List<string>();

        foreach (var diagnostic in document.Diagnostics)
        {
            if (diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut)
            {
                cuts.Add(diagnostic.Message);
            }
        }

        var described = how == "loop"
            ? $"loops back to object {tail} 0"
            : $"leads from reference to reference past the {PdfReference.MaxChainLength} a resolution follows";
        cuts.Should().HaveCount(pages, "each page's start is told of once")
            .And.Contain($"A reference names object {firstStart} 0, whose chain of references {described}: the reference reads as null.");
    }

    [Theory]
    [InlineData("5 0 R", "")]
    [InlineData("6 0 R", "")]
    [InlineData("5 0 R", " /Next 6 0 R")]
    [InlineData("5 0 R", " /First 6 0 R")]
    [InlineData("9 0 R", "")]
    [InlineData("5 0 R", " /Next 9 0 R")]
    public void An_outline_item_a_missing_object_or_a_cut_chain_names_reads_as_null_and_ends_its_list(string first, string next)
    {
        // Objects 6 and 7 name each other: a reference to either reads as null, as a resolution reads it, the list ending
        // there, and the document is told of the cut chain. Object 9 is one the file lacks, which reads as null too.
        using var document = new PdfReader().Open(Build(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Outlines /First {first} >>",
            $"<< /Title (a) /Parent 4 0 R /Dest [3 0 R /Fit]{next} >>",
            "7 0 R",
            "6 0 R"));
        var output = new MemoryStream();

        var report = document.Pages.Extract(output, [(PdfPageIndex)0]).Report;

        using var written = new PdfReader().Open(output.ToArray());
        var outlines = written.Catalog!.GetDictionary(PdfName.Outlines);
        var cut = first == "6 0 R" || next.Contains("6 0 R", StringComparison.Ordinal);
        (outlines?.GetInteger(PdfName.Count)).Should().Be(first == "5 0 R" ? 1 : null, "only item 5 is an item");
        report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(0, "null is the end of a list, no item left out");
        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut).Should().Be(cut);
    }

    // ---- Never deeper than the source ----

    [Theory]
    [InlineData("<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>", "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest 5 0 R >>", "[0 /XYZ {0}]")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest 5 0 R >>] >>", "null", "[0 /XYZ {0}]")]
    [InlineData("<< /Type /Page /Parent 2 0 R /Annots 5 0 R >>", "<< /Type /Page /Parent 2 0 R >>", "[<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [4 0 R /Fit] >> {0}]")]
    public void A_value_nested_as_deep_as_the_reader_allows_is_written_no_deeper(string page, string fourth, string fifth)
    {
        for (var nesting = 120; nesting <= 128; nesting++)
        {
            var bytes = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, fourth.StartsWith("<< /Type /Page ", StringComparison.Ordinal)
                    ? "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>"
                    : "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
                .WithObject(3, page)
                .WithObject(4, fourth)
                .WithObject(5, string.Format(CultureInfo.InvariantCulture, fifth, new string('[', nesting) + new string(']', nesting)))
                .BuildClassic(rootNumber: 1);
            using var document = new PdfReader().Open(bytes);

            var act = () => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

            act.Should().NotThrow($"a value nested {nesting} deep is read as the reader reads it");
        }
    }

    [Theory]
    [InlineData("[3 0 R /XYZ {0}]")]
    [InlineData("<< /D [3 0 R /XYZ {0}] >>")]
    public void A_named_destination_of_a_dests_of_its_own_nested_as_deep_as_the_reader_allows_is_written_no_deeper(string value)
    {
        for (var nesting = 120; nesting <= 128; nesting++)
        {
            var bytes = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Dests 4 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
                .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
                .WithObject(4, "<< /K " + string.Format(CultureInfo.InvariantCulture, value, new string('[', nesting) + new string(']', nesting)) + " >>")
                .BuildClassic(rootNumber: 1);
            using var document = new PdfReader().Open(bytes);

            var act = () => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

            act.Should().NotThrow($"a value nested {nesting} deep is read as the reader reads it");
        }
    }

    // ---- An outline item written inside another ----

    [Fact]
    public void An_outline_item_written_inside_another_is_left_out_and_reported()
    {
        var (written, report) = Extract(
            Build(
                "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
                "<< /Type /Page /Parent 2 0 R >>",
                "<< /Type /Outlines /First 5 0 R >>",
                "<< /Title (kept) /Parent 4 0 R /Dest [3 0 R /Fit] /Next << /Title (inside) /Dest [3 0 R /Fit] >> /First << /Title (below) >> >>"),
            0);

        using (written)
        {
            var root = written.Catalog!.GetDictionary(PdfName.Outlines)!;
            root.GetDictionary(PdfName.First)!.GetText(PdfName.Get("Title")).Should().Be("kept");
            root.GetDictionary(PdfName.First)!.ContainsKey(PdfName.First).Should().BeFalse();
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(2);
        }

        var (alone, dropped) = Extract(
            Build(
                "<< /Type /Catalog /Pages 2 0 R /Outlines << /First << /Title (inside) /Dest [3 0 R /Fit] >> >> >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
                "<< /Type /Page /Parent 2 0 R >>"),
            0);

        using (alone)
        {
            alone.Catalog!.ContainsKey(PdfName.Outlines).Should().BeFalse();
            dropped.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutlineItemDropped)
                .Which.Message.Should().Contain("inside another");
        }

        var (bare, label) = Extract(
            Build(
                "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
                "<< /Type /Page /Parent 2 0 R >>",
                "<< /Type /Outlines /First 5 0 R >>",
                "<< /Title (label) /Parent 4 0 R /First << /Title (inside) /Dest [3 0 R /Fit] >> >>"),
            0);

        using (bare)
        {
            bare.Catalog!.ContainsKey(PdfName.Outlines).Should().BeFalse("a label whose items were left out goes with them");
            label.Count(PdfOperationCode.OutlineItemDropped).Should().Be(2);
        }
    }

    [Theory]
    [InlineData("[7 0 R]")]
    [InlineData("8 0 R")]
    [InlineData("42")]
    public void A_label_whose_only_item_is_no_dictionary_is_left_out_with_it(string sixth)
    {
        var (written, report) = Extract(
            Build(
                "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
                "<< /Type /Page /Parent 2 0 R >>",
                "<< /Type /Outlines /First 5 0 R >>",
                "<< /Title (label) /Parent 4 0 R /First 6 0 R >>",
                sixth,
                "<< /Title (inside) /Parent 5 0 R /Dest [3 0 R /Fit] >>",
                "42"),
            0);

        using (written)
        {
            written.Catalog!.ContainsKey(PdfName.Outlines).Should().BeFalse("a label whose items were left out goes with them");
            report.Count(PdfOperationCode.OutlineItemDropped).Should().Be(2);
        }
    }

    /// <summary>Starts chains for the uses of a large object, past the reader's cache (see <see cref="Starts"/>).</summary>
    private const int StartsPerUse = 256;

    /// <summary>Gives the size of a ring giving <paramref name="starts"/> starts each read past the reader's cache: odd, so that starts 32 apart never meet.</summary>
    private static int RingSize(int starts) => Math.Max(starts, 8_300) | 1;

    /// <summary>
    /// Gives the references of use <paramref name="use"/>'s starts, each 32 objects from the last in the ring that begins at
    /// object <paramref name="first"/>: a walk from each reads 32 objects no other start read.
    /// </summary>
    private static string Starts(int first, int ring, int use)
    {
        var text = new StringBuilder();

        for (var at = 0; at < StartsPerUse; at++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{Start(first, ring, use, at)} 0 R ");
        }

        return text.ToString();
    }

    /// <summary>Gives the number of start <paramref name="at"/> of use <paramref name="use"/> (see <see cref="Starts"/>).</summary>
    private static int Start(int first, int ring, int use, int at) => first + (int)(((long)use * StartsPerUse + at) * 32 % ring);

    /// <summary>Adds a ring of <paramref name="size"/> objects from <paramref name="first"/>, each a reference to the next.</summary>
    private static void Ring(List<string> bodies, int first, int size)
    {
        for (var at = 0; at < size; at++)
        {
            bodies.Add($"{first + ((at + 1) % size)} 0 R");
        }
    }

    /// <summary>Gives the bytes an extract of <paramref name="indexes"/> allocates for each byte of the file.</summary>
    private static long Allocated(byte[] bytes, params int[] indexes)
    {
        using var document = new PdfReader().Open(bytes);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        _ = document.Pages.Extract(new MemoryStream(), Indexes(indexes));
        return (GC.GetAllocatedBytesForCurrentThread() - allocated) / bytes.Length;
    }

    /// <summary>Repeats <paramref name="format"/>, its <c>{0}</c> numbered from <paramref name="first"/>.</summary>
    private static string Numbered(string format, int first, int count)
    {
        var text = new StringBuilder();

        for (var i = 0; i < count; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{string.Format(CultureInfo.InvariantCulture, format, first + i)} ");
        }

        return text.ToString();
    }

    private static List<string> Messages(PdfOperationReport report, PdfOperationCode code)
    {
        var messages = new List<string>();

        foreach (var entry in report.Entries)
        {
            if (entry.Code == code)
            {
                messages.Add(entry.Message);
            }
        }

        return messages;
    }

    private static (PdfDocument Document, PdfOperationReport Report) Extract(byte[] bytes, params int[] indexes)
    {
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();
        var result = document.Pages.Extract(output, Indexes(indexes));
        return (new PdfReader().Open(output.ToArray()), result.Report);
    }

    private static (PdfDocument Document, long Length) ExtractBytes(byte[] bytes, params int[] indexes)
    {
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();
        _ = document.Pages.Extract(output, Indexes(indexes));
        return (new PdfReader().Open(output.ToArray()), output.Length);
    }

    private static PdfPageIndex[] Indexes(int[] indexes)
    {
        var pages = new PdfPageIndex[indexes.Length];

        for (var i = 0; i < indexes.Length; i++)
        {
            pages[i] = (PdfPageIndex)indexes[i];
        }

        return pages;
    }

    private static string Repeat(string what, int times)
    {
        var text = new StringBuilder();

        for (var i = 0; i < times; i++)
        {
            text.Append(what).Append(' ');
        }

        return text.ToString();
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
}
