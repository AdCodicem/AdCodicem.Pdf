using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's catalog table, the rows of the name trees no other slice owns: <c>/AP</c>, <c>/Templates</c>, <c>/Pages</c>,
/// <c>/Renditions</c>, <c>/AlternatePresentations</c> and <c>/JavaScript</c> merged by key, a later colliding key renamed;
/// <c>/IDS</c> and <c>/URLS</c> unioned (<c>NamesMerge</c>).
/// </summary>
public class NamesMergeTests
{
    private static readonly PdfName AP = PdfName.Get("AP");
    private static readonly PdfName JavaScript = PdfName.Get("JavaScript");
    private static readonly PdfName Urls = PdfName.Get("URLS");
    private static readonly PdfName Templates = PdfName.Get("Templates");

    [Theory]
    [InlineData("AP")]
    [InlineData("Templates")]
    [InlineData("Pages")]
    [InlineData("Renditions")]
    [InlineData("AlternatePresentations")]
    public void A_later_part_s_colliding_key_is_renamed_and_the_base_keeps_its_own(string tree)
    {
        using var first = Named($"<< /{tree} << /Names [(b) 6 0 R (a) 7 0 R] >> >>", "<< /Order 1 >>", "<< /Order 2 >>");
        using var second = Named($"<< /{tree} << /Names [(a) 6 0 R (c) 7 0 R] >> >>", "<< /Order 3 >>", "<< /Order 4 >>");

        var (result, merged) = Write(Whole(first), Whole(second));

        using (merged)
        {
            Pairs(merged, PdfName.Get(tree)).Should().Equal("a=2", "a~2=3", "b=1", "c=4");
        }

        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.NameRenamed);
        entry.Part.Should().Be(1);
        entry.Message.Should().Be($"The key \"a\" of the name tree /Names /{tree} collided with one kept: it was renamed \"a~2\".");
    }

    [Fact]
    public void A_renamed_key_never_lands_on_one_a_later_part_holds()
    {
        using var first = Named("<< /AP << /Names [(a) 6 0 R] >> >>", "<< /Order 1 >>");
        using var second = Named("<< /AP << /Names [(a) 6 0 R] >> >>", "<< /Order 2 >>");
        using var third = Named("<< /AP << /Names [(a~2) 6 0 R] >> >>", "<< /Order 3 >>");

        var (result, merged) = Write(Whole(first), Whole(second), Whole(third));

        using (merged)
        {
            Pairs(merged, AP).Should().Equal("a=1", "a~2=3", "a~3=2");
        }

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().EndWith("it was renamed \"a~3\".");
    }

    [Fact]
    public void A_later_part_s_tree_is_carried_where_the_base_has_none()
    {
        using var first = Named("<< /URLS << /Names [(u) 6 0 R] >> >>", "<< /Order 1 >>");
        using var second = Named("<< /AP << /Names [(a) 6 0 R] >> /URLS << /Names [(v) 6 0 R] >> >>", "<< /Order 2 >>");

        var (result, merged) = Write(Whole(first), Whole(second));

        using (merged)
        {
            Pairs(merged, AP).Should().Equal("a=2");
            Pairs(merged, Urls).Should().Equal("u=1", "v=2");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_key_is_renamed_as_it_is_written_and_a_long_one_is_quoted_cut()
    {
        // A hexadecimal key stays hexadecimal; a key in UTF-16 takes its suffix in UTF-16 (NameKeys).
        var key = new string('k', 300);
        using var first = Named($"<< /AP << /Names [<6B> 6 0 R ({key}) 6 0 R] >> >>", "<< /Order 1 >>");
        using var second = Named($"<< /AP << /Names [<6B> 6 0 R ({key}) 6 0 R] >> >>", "<< /Order 2 >>");

        var (result, merged) = Write(Whole(first), Whole(second));

        using (merged)
        {
            var renamed = NameTreeReader.Read(merged, merged.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(AP), out _).Single(pair => pair.Key.ToText() == "k~2").Key;
            renamed.IsHexadecimal.Should().BeTrue();
        }

        result.Report.Entries.Should().HaveCount(2);
        result.Report.Entries[1].Message.Length.Should().BeLessThan(2 * key.Length, "each key is quoted as PdfString describes it, cut");
    }

    [Fact]
    public void A_key_whose_entry_names_nothing_is_left_to_the_next_part_that_holds_it()
    {
        // The first part's entry names an object the file lacks, and is left out: the key is free for the second's.
        using var first = Named("<< /AP << /Names [(a) 40 0 R (b) 6 0 R] >> >>", "<< /Order 1 >>");
        using var second = Named("<< /AP << /Names [(a) 6 0 R] >> >>", "<< /Order 2 >>");

        var (result, merged) = Write(Whole(first), Whole(second));

        using (merged)
        {
            Pairs(merged, AP).Should().Equal("a=2", "b=1");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("IDS")]
    [InlineData("URLS")]
    public void A_unioned_tree_keeps_a_key_as_the_part_met_first_gave_it(string tree)
    {
        // The first part's (c) names nothing: the second part's is kept in its place.
        using var first = Named($"<< /{tree} << /Names [(a) 6 0 R (c) 40 0 R] >> >>", "<< /Order 1 >>");
        using var second = Named($"<< /{tree} << /Names [(a) 6 0 R (b) 7 0 R (c) 8 0 R] >> >>", "<< /Order 2 >>", "<< /Order 3 >>", "<< /Order 4 >>");

        var (result, merged) = Write(Whole(first), Whole(second));

        using (merged)
        {
            Pairs(merged, PdfName.Get(tree)).Should().Equal("a=1", "b=3", "c=4");
            Orders(merged).Should().NotContain(2, "what the second part's (a) names is not carried");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Each_part_s_scripts_are_carried_and_reported_with_their_count()
    {
        using var first = Named("<< /JavaScript << /Names [(init) 6 0 R] >> >>", "<< /S /JavaScript /JS (app.alert\\(1\\)) /Order 1 >>");
        using var second = Named(
            "<< /JavaScript << /Names [(init) 6 0 R (more) 7 0 R] >> >>",
            "<< /S /JavaScript /JS (app.alert\\(2\\)) /Order 2 >>",
            "<< /S /JavaScript /JS (app.alert\\(3\\)) /Order 3 >>");

        var (result, merged) = Write(Whole(first), Whole(second));

        using (merged)
        {
            Pairs(merged, JavaScript).Should().Equal("init=1", "init~2=2", "more=3");
        }

        result.Report.Entries.Select(entry => (entry.Code, entry.Part)).Should().Equal(
            (PdfOperationCode.ActiveContentCarried, 0),
            (PdfOperationCode.NameRenamed, 1),
            (PdfOperationCode.ActiveContentCarried, 1));
        result.Report.Entries[2].Message.Should().Be(
            "The document's scripts (/Names /JavaScript), 2 of them, were carried as written; the library never runs them.");
    }

    [Fact]
    public void A_copy_of_pages_carries_the_document_s_scripts_and_reports_them()
    {
        using var document = Named("<< /JavaScript << /Names [(init) 6 0 R (gone) 40 0 R] >> >>", "<< /S /JavaScript /JS (1) /Order 1 >>");

        var (result, merged) = Write(new PageAssemblyWriter.Part(document, [1]));

        using (merged)
        {
            Pairs(merged, JavaScript).Should().Equal("init=1");
        }

        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.ActiveContentCarried);
        entry.Part.Should().BeNull();
        entry.Message.Should().Contain("1 of them");
    }

    [Fact]
    public void Scripts_that_all_name_nothing_are_neither_written_nor_reported()
    {
        using var document = Named("<< /JavaScript << /Names [(gone) 40 0 R] >> >>");

        var (result, merged) = Write(Whole(document));

        using (merged)
        {
            merged.Catalog!.ContainsKey(PdfName.Names).Should().BeFalse("no tree has an entry left");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_named_page_follows_its_page_or_goes_with_it()
    {
        // Pages 3 and 5 are named; page 5 is not copied.
        using var document = Named("<< /Pages << /Names [(first) 3 0 R (last) 5 0 R] >> >>");

        var (result, merged) = Write(new PageAssemblyWriter.Part(document, [0, 1]));

        using (merged)
        {
            var pairs = NameTreeReader.Read(merged, merged.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(PdfName.Pages), out _);
            pairs.Should().ContainSingle().Which.Key.ToText().Should().Be("first");
            ((PdfReference)pairs[0].Value).Id.Should().Be(merged.Pages[(PdfPageIndex)0].Id);
        }

        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.PageReferenceDropped);
    }

    [Fact]
    public void A_template_page_is_carried_without_its_parent()
    {
        using var document = Named("<< /Templates << /Names [(form) 6 0 R] >> >>", "<< /Type /Template /Parent 2 0 R /Order 1 >>");

        var (result, merged) = Write(Whole(document));

        using (merged)
        {
            var template = (PdfDictionary)NameTreeReader.Read(merged, merged.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(Templates), out _)[0].Value.Resolve();
            template.ContainsKey(PdfName.Parent).Should().BeFalse();
            template.GetInteger(PdfName.Get("Order")).Should().Be(1);
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_names_dictionary_written_as_an_object_of_its_own_is_read_through()
    {
        using var document = Named("6 0 R", "<< /URLS << /Names [(a) 7 0 R] >> >>", "<< /Order 1 >>");

        var (result, merged) = Write(Whole(document));

        using (merged)
        {
            Pairs(merged, Urls).Should().Equal("a=1");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_tree_of_names_no_merge_owns_is_still_dropped_and_reported()
    {
        using var document = Named("<< /Unknown << /Names [(a) 6 0 R] >> /URLS << /Names [(a) 6 0 R] >> >>", "<< /Order 1 >>");

        var (result, merged) = Write(Whole(document));

        using (merged)
        {
            var names = merged.Catalog!.GetDictionary(PdfName.Names)!;
            names.ContainsKey(PdfName.Get("Unknown")).Should().BeFalse();
            names.ContainsKey(Urls).Should().BeTrue();
        }

        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.CatalogEntryDropped);
        entry.Message.Should().Contain("/Names /Unknown");
    }

    [Theory]
    [InlineData("<< /AP 6 0 R >>", "<< /Kids 6 0 R >>")]
    [InlineData("<< /AP (no tree) >>")]
    [InlineData("<< /AP << /Names [] >> >>")]
    public void A_tree_that_holds_no_pair_writes_nothing(string names, params string[] objects)
    {
        using var document = Named(names, objects);

        var (result, merged) = Write(Whole(document), Whole(document));

        using (merged)
        {
            merged.Catalog!.ContainsKey(PdfName.Names).Should().BeFalse();
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Keys_that_read_alike_in_two_encodings_collide_and_the_later_keeps_its_encoding()
    {
        // The first part's key in UTF-16BE, the second's in PDFDocEncoding: viewers read both as "init".
        using var first = Named("<< /JavaScript << /Names [<FEFF0069006E00690074> 6 0 R] >> >>", "<< /S /JavaScript /JS (1) /Order 1 >>");
        using var second = Named("<< /JavaScript << /Names [(init) 6 0 R] >> >>", "<< /S /JavaScript /JS (2) /Order 2 >>");

        var (result, merged) = Write(Whole(first), Whole(second));

        using (merged)
        {
            var pairs = NameTreeReader.Read(merged, merged.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(JavaScript), out _);
            pairs.Select(pair => pair.Key.Bytes.ToArray()).Should().BeEquivalentTo(
                [
                    new byte[] { 0xFE, 0xFF, 0, (byte)'i', 0, (byte)'n', 0, (byte)'i', 0, (byte)'t' },
                    "init~2"u8.ToArray(),
                ],
                options => options.WithStrictOrdering());
        }

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.NameRenamed).Which.Part.Should().Be(1);
    }

    [Fact]
    public void What_a_tree_s_walk_leaves_out_is_reported_on_its_document_once()
    {
        // Two kids hold (a): a viewer running every script of the tree runs both, the merge carries one; /AP is no tree.
        using var document = Named(
            "<< /JavaScript << /Kids [6 0 R 7 0 R] >> /AP (no tree) >>",
            "<< /Names [(a) 8 0 R] >>",
            "<< /Names [(a) 9 0 R] >>",
            "<< /S /JavaScript /JS (1) /Order 1 >>",
            "<< /S /JavaScript /JS (2) /Order 2 >>");

        var (_, merged) = Write(Whole(document), Whole(document));

        using (merged)
        {
            Pairs(merged, JavaScript).Should().Equal("a=1", "a~2=1");
        }

        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.NameTreeEntriesIgnored).Select(diagnostic => diagnostic.Message)
            .Should().Equal(
                "The name tree /Names /JavaScript holds 1 key(s) met again, 0 pair(s) whose key is no string and 0 node(s) met again or no dictionary: what they hold is not read, and a merge carries none of it.",
                "The name tree /Names /AP holds 0 key(s) met again, 0 pair(s) whose key is no string and 1 node(s) met again or no dictionary: what they hold is not read, and a merge carries none of it.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_assembly_reports_what_a_part_s_trees_left_out_under_the_part(bool held)
    {
        var bytes = NamedBytes("<< /JavaScript << /Kids [6 0 R 6 0 R] >> >>", "<< /Names [(a) 7 0 R] >>", "<< /S /JavaScript /JS (1) /Order 1 >>");
        using var document = new PdfReader().Open(bytes);
        var part = held ? PdfAssemblyPart.FromDocument(document) : PdfAssemblyPart.FromStream(() => new MemoryStream(bytes));
        var assembler = new PdfAssembler();

        var report = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(NamedBytes("<< >>"))), part]), new MemoryStream());

        report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.NameTreeEntriesIgnored)
            .Which.Part.Should().Be(1, "the analysis and the copy read the tree, and it is told once");
    }

    [Fact]
    public void The_trees_written_are_balanced_and_sorted()
    {
        var keys = Enumerable.Range(0, 300).Select(i => $"({i:D3}) 6 0 R");
        using var first = Named($"<< /AP << /Names [{string.Join(' ', keys.Reverse())}] >> >>", "<< /Order 1 >>");

        var (_, merged) = Write(Whole(first));

        using (merged)
        {
            var root = (PdfDictionary)merged.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(AP)!.Resolve();
            root.ContainsKey(PdfName.Kids).Should().BeTrue("three hundred pairs are written as more than one leaf");
            Pairs(merged, AP).Should().BeInAscendingOrder(StringComparer.Ordinal).And.HaveCount(300);
        }
    }

    [Fact]
    public void A_unioned_tree_s_digests_are_written_in_the_order_of_their_bytes_and_a_renamed_tree_s_keys_in_that_of_their_text()
    {
        // Digests that start 83, 96 and F2 read as … (U+2026), Œ (U+0152) and ò (U+00F2): by text in the order ò, Œ, …, by bytes
        // in the order they are given.
        using var first = Named(
            "<< /IDS << /Names [<83AA> 6 0 R <96AA> 7 0 R <F2AA> 8 0 R] >> /AP << /Names [<83AA> 6 0 R <96AA> 7 0 R <F2AA> 8 0 R] >> >>",
            "<< /Order 1 >>",
            "<< /Order 2 >>",
            "<< /Order 3 >>");

        var (_, merged) = Write(Whole(first));

        using (merged)
        {
            Keys(PdfName.Get("IDS")).Should().Equal("83AA", "96AA", "F2AA");
            Keys(AP).Should().Equal("F2AA", "96AA", "83AA");
        }

        List<string> Keys(PdfName tree) =>
            [.. NameTreeReader.Read(merged, merged.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(tree), out _).Select(pair => Convert.ToHexString(pair.Key.Bytes.Span))];
    }

    /// <summary>The pairs of the output's tree <paramref name="tree"/>, each its key and the <c>/Order</c> of what it names.</summary>
    private static List<string> Pairs(PdfDocument merged, PdfName tree)
    {
        var pairs = NameTreeReader.Read(merged, merged.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(tree), out _);
        return pairs.Select(pair => $"{pair.Key.ToText()}={((PdfDictionary)pair.Value.Resolve()).GetInteger(PdfName.Get("Order"))}").ToList();
    }

    /// <summary>The <c>/Order</c> of every object of the output that has one.</summary>
    private static List<long> Orders(PdfDocument merged)
    {
        var orders = new List<long>();
        var size = merged.Trailer.GetInteger(PdfName.Size, 0);

        for (var number = 1; number < size; number++)
        {
            if (merged.GetObject(number) is PdfDictionary { } dictionary && dictionary.GetInteger(PdfName.Get("Order")) is { } order)
            {
                orders.Add(order);
            }
        }

        return orders;
    }

    private static PageAssemblyWriter.Part Whole(PdfDocument document) => new(document, [0, 1, 2]);

    /// <summary>A three-page document whose catalog's <c>/Names</c> is <paramref name="names"/>, objects 6 and on given in order.</summary>
    private static PdfDocument Named(string names, params string[] objects) => new PdfReader().Open(NamedBytes(names, objects));

    /// <summary>The bytes of the document <see cref="Named"/> opens.</summary>
    private static byte[] NamedBytes(string names, params string[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Names {names} >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>");

        for (var page = 3; page <= 5; page++)
        {
            builder.WithObject(page, "<< /Type /Page /Parent 2 0 R >>");
        }

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(6 + i, objects[i]);
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    private static (PdfSaveResult Result, PdfDocument Merged) Write(params PageAssemblyWriter.Part[] parts)
    {
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default);
        return (result, new PdfReader().Open(output.ToArray()));
    }
}
