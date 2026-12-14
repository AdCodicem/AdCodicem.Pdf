using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's catalog table, the row of <c>/URI</c>: the base's dictionary kept, each other part's relative URI actions made
/// absolute against that part's own base (<c>UriMerge</c>, <c>UriBaseRewriter</c>), resolved as RFC 3986 resolves a
/// reference (<c>UriReference</c>).
/// </summary>
public class UriMergeTests
{
    private const string RfcBase = "http://a/b/c/d;p?q";

    private static readonly PdfName Uri = PdfName.Get("URI");
    private static readonly string[] BoundReferences = ["a", "b", "c", "d", "e"];

    // RFC 3986, 5.4.1 and 5.4.2: every example whose reference has no scheme.
    [Theory]
    [InlineData("g", "http://a/b/c/g")]
    [InlineData("./g", "http://a/b/c/g")]
    [InlineData("g/", "http://a/b/c/g/")]
    [InlineData("/g", "http://a/g")]
    [InlineData("//g", "http://g")]
    [InlineData("?y", "http://a/b/c/d;p?y")]
    [InlineData("g?y", "http://a/b/c/g?y")]
    [InlineData("#s", "http://a/b/c/d;p?q#s")]
    [InlineData("g#s", "http://a/b/c/g#s")]
    [InlineData("g?y#s", "http://a/b/c/g?y#s")]
    [InlineData(";x", "http://a/b/c/;x")]
    [InlineData("g;x", "http://a/b/c/g;x")]
    [InlineData("g;x?y#s", "http://a/b/c/g;x?y#s")]
    [InlineData("", "http://a/b/c/d;p?q")]
    [InlineData(".", "http://a/b/c/")]
    [InlineData("./", "http://a/b/c/")]
    [InlineData("..", "http://a/b/")]
    [InlineData("../", "http://a/b/")]
    [InlineData("../g", "http://a/b/g")]
    [InlineData("../..", "http://a/")]
    [InlineData("../../", "http://a/")]
    [InlineData("../../g", "http://a/g")]
    [InlineData("../../../g", "http://a/g")]
    [InlineData("../../../../g", "http://a/g")]
    [InlineData("/./g", "http://a/g")]
    [InlineData("/../g", "http://a/g")]
    [InlineData("g.", "http://a/b/c/g.")]
    [InlineData(".g", "http://a/b/c/.g")]
    [InlineData("g..", "http://a/b/c/g..")]
    [InlineData("..g", "http://a/b/c/..g")]
    [InlineData("./../g", "http://a/b/g")]
    [InlineData("./g/.", "http://a/b/c/g/")]
    [InlineData("g/./h", "http://a/b/c/g/h")]
    [InlineData("g/../h", "http://a/b/c/h")]
    [InlineData("g;x=1/./y", "http://a/b/c/g;x=1/y")]
    [InlineData("g;x=1/../y", "http://a/b/c/y")]
    [InlineData("g?y/./x", "http://a/b/c/g?y/./x")]
    [InlineData("g?y/../x", "http://a/b/c/g?y/../x")]
    [InlineData("g#s/./x", "http://a/b/c/g#s/./x")]
    [InlineData("g#s/../x", "http://a/b/c/g#s/../x")]
    public void A_reference_resolves_as_RFC_3986_resolves_it(string reference, string resolved)
    {
        UriReference.HasScheme(reference).Should().BeFalse();
        UriReference.Resolve(RfcBase, reference).Should().Be(resolved);
    }

    [Theory]
    [InlineData("http://a/b/c", "g", "http://a/b/g")]
    [InlineData("http://a", "g", "http://a/g")]
    [InlineData("http://a?q", "g", "http://a/g")]
    [InlineData("urn:example:a", "g", "urn:g")]
    [InlineData("urn:a/b", "../../x", "urn:/x")]
    [InlineData("http://a/b/", "//h/./x/../y?z#f", "http://h/y?z#f")]
    [InlineData("http://A:80/%7Eb/", "C%2Fd", "http://A:80/%7Eb/C%2Fd")]
    [InlineData("x:", "../g", "x:g")]
    [InlineData("urn:a", "./g", "urn:g")]
    [InlineData("urn:a", "..", "urn:")]
    [InlineData("urn:a", ".", "urn:")]
    public void A_base_s_parts_take_the_place_RFC_3986_gives_them_and_nothing_is_normalized(string baseUri, string reference, string resolved) =>
        UriReference.Resolve(baseUri, reference).Should().Be(resolved);

    [Theory]
    [InlineData("http://a", true)]
    [InlineData("g:h", true)]
    [InlineData("mailto:someone@example.com", true)]
    [InlineData(":g", false)]
    [InlineData("g/h:i", false)]
    [InlineData("g?h:i", false)]
    [InlineData("#h:i", false)]
    [InlineData("g", false)]
    [InlineData("", false)]
    public void A_reference_has_a_scheme_where_a_colon_comes_before_any_delimiter(string reference, bool scheme)
    {
        UriReference.HasScheme(reference).Should().Be(scheme);
        UriReference.HasScheme(Encoding.ASCII.GetBytes(reference)).Should().Be(scheme, "a URI's bytes read as its characters");
    }

    [Theory]
    [InlineData("x:/a", "..//g", "x:/.//g")]
    [InlineData("x:/a", "/..//g", "x:/.//g")]
    [InlineData("x:/a/b", ".//g", "x:/a//g")]
    [InlineData("http://a/b", "/..//g", "http://a//g")]
    public void A_path_that_would_read_as_an_authority_is_written_behind_a_dot_segment(string baseUri, string reference, string resolved) =>
        UriReference.Resolve(baseUri, reference).Should().Be(resolved);

    [Fact]
    public void A_reference_of_any_length_resolves_its_dot_segments_in_one_pass()
    {
        // Each step consumes input and takes back no more than it gave: a quadratic walk would not end here.
        var climbs = string.Concat(Enumerable.Repeat("x/../", 200_000));
        var stays = string.Concat(Enumerable.Repeat("/.", 200_000));

        UriReference.Resolve("http://a/b/", climbs + "g").Should().Be("http://a/b/g");
        UriReference.Resolve("http://a/b/", "y" + stays + "/g").Should().Be("http://a/b/y/g");
        UriReference.Resolve("http://a/b/", string.Concat(Enumerable.Repeat("../", 200_000)) + "g").Should().Be("http://a/g");
    }

    [Fact]
    public void A_later_part_s_relative_actions_are_made_absolute_against_its_own_base_and_reported()
    {
        using var first = Document("/URI << /Base (http://first.example/docs/) >>", "/Annots [4 0 R]", Link("(kept.html)"));
        using var second = Document(
            "/URI 6 0 R",
            "/Annots [4 0 R 5 0 R] /AA << /O << /S /URI /URI (../open.html) >> >>",
            Link("(sub/page.html#part)"),
            Link("(https://elsewhere.example/a)"),
            "<< /Base (https://second.example/a/b#ignored) >>");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            merged.Catalog!.GetDictionary(Uri)!.GetText(PdfName.Get("Base")).Should().Be("http://first.example/docs/", "the base's is the output's");
            LinksOf(merged, 0).Should().Equal("kept.html");
            LinksOf(merged, 1).Should().Equal("https://second.example/a/sub/page.html#part", "https://elsewhere.example/a");
            var open = merged.Pages[(PdfPageIndex)1].Dictionary.GetDictionary(PdfName.Get("AA"))!.GetDictionary(PdfName.Get("O"))!;
            open.GetText(Uri).Should().Be("https://second.example/open.html");
        }

        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.UriBaseResolved);
        entry.Part.Should().Be(1);
        entry.Message.Should().Be(
            "The part's relative URI actions, 2 of them, were made absolute against its own base URI (/URI /Base), which the output does not keep.");
    }

    [Fact]
    public void A_URI_held_as_an_object_of_its_own_is_written_resolved_in_its_action()
    {
        using var first = Document(string.Empty, string.Empty);
        using var second = Document(
            "/URI << /Base (http://b.example/) >>",
            "/Annots [4 0 R]",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A 5 0 R >>",
            "<< /S /URI /URI 6 0 R >>",
            "(x.html)");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var action = ((PdfDictionary)merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Resolved(0)).GetDictionary(PdfName.Get("A"))!;
            action.GetRaw(Uri).Should().BeOfType<PdfString>().Which.ToText().Should().Be("http://b.example/x.html");
            Objects(merged).OfType<PdfString>().Should().BeEmpty("the string the action no longer names is not written");
        }
    }

    [Theory]
    [InlineData("/URI << /Base (relative/) >>")]
    [InlineData("/URI << /Base /Name >>")]
    [InlineData("/URI << >>")]
    [InlineData("/URI << /Base <FEFF0068007400740070003A002F002F0062002F> >>")]
    [InlineData("/URI << /Base <EFBBBF687474703A2F2F622F> >>")]
    [InlineData("/URI << /Base <687474703A2F2F62002F> >>")]
    [InlineData("/URI << /Base <687474703A2F2F627F2F> >>")]
    [InlineData("/URI << /Base <687474703A2F2F621F2F> >>")]
    [InlineData("/URI << /Base (http://b.example/\\n) >>")]
    [InlineData("/URI << /Base (C:\\\\docs\\\\) >>")]
    [InlineData("/URI << /Base (C:/docs/) >>")]
    [InlineData("/URI << /Base (http://b.example\\\\docs\\\\) >>")]
    [InlineData("/URI << /Base ( http://b.example/) >>")]
    [InlineData("/URI << /Base (1http://b.example/) >>")]
    [InlineData("/URI << /Base (ht_tp://b.example/) >>")]
    public void A_later_part_s_URI_with_no_base_to_resolve_against_is_dropped_and_reported(string entries)
    {
        using var first = Document(string.Empty, string.Empty);
        using var second = Document(entries, "/Annots [4 0 R]", Link("(x.html)"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            merged.Catalog!.ContainsKey(Uri).Should().BeFalse();
            LinksOf(merged, 1).Should().Equal("x.html");
        }

        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.CatalogEntryDropped);
        entry.Part.Should().Be(1);
    }

    [Fact]
    public void A_base_with_a_space_or_a_byte_past_ASCII_resolves_byte_for_byte()
    {
        // A viewer reads the base's bytes as it reads the URI written from them: neither is escaped.
        using var first = Document(string.Empty, string.Empty);
        using var second = Document("/URI << /Base <687474703A2F2F622E6578616D706C652F5069E863657320312F> >>", "/Annots [4 0 R]", Link("(x.pdf)"));

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            LinksOf(merged, 1).Should().Equal("http://b.example/Pi\u00E8ces 1/x.pdf");
        }
    }

    [Fact]
    public void A_URI_that_names_nothing_is_none()
    {
        using var first = Document("/URI 9 0 R", string.Empty);
        using var second = Document("/URI 9 0 R", "/Annots [4 0 R]", Link("(x.html)"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            merged.Catalog!.ContainsKey(Uri).Should().BeFalse();
            LinksOf(merged, 1).Should().Equal("x.html");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_base_that_resolves_nothing_is_left_out_unreported()
    {
        using var first = Document(string.Empty, string.Empty);
        using var second = Document("/URI << /Base (http://b.example/) >>", "/Annots [4 0 R]", Link("(mailto:someone@example.com)"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            merged.Catalog!.ContainsKey(Uri).Should().BeFalse();
            LinksOf(merged, 1).Should().Equal("mailto:someone@example.com");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_copy_of_pages_keeps_its_document_s_base_and_its_relative_actions()
    {
        using var document = Document("/URI << /Base (http://b.example/) >>", "/Annots [4 0 R]", Link("(x.html)"));
        var output = new MemoryStream();

        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        extracted.Catalog!.GetDictionary(Uri)!.GetText(PdfName.Get("Base")).Should().Be("http://b.example/");
        LinksOf(extracted, 0).Should().Equal("x.html");
        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Only_a_URI_action_is_resolved()
    {
        using var first = Document(string.Empty, string.Empty);
        using var second = Document(
            "/URI << /Base (http://b.example/) >>",
            "/Annots [4 0 R]",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Contents 5 0 R /A << /S /Launch /URI (x.html) /Next [<< /S /URI /URI (y.html) >>] >> >>",
            "(z.html)");

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            var action = ((PdfDictionary)merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Resolved(0)).GetDictionary(PdfName.Get("A"))!;
            action.GetText(Uri).Should().Be("x.html");
            ((PdfDictionary)action.GetArray(PdfName.Get("Next"))!.Resolved(0)).GetText(Uri).Should().Be("http://b.example/y.html");
            ((PdfDictionary)merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Resolved(0)).GetText(PdfName.Contents)
                .Should().Be("z.html", "a string of its own is no action");
        }
    }

    [Fact]
    public void What_the_search_for_a_relative_action_left_is_never_walked_again()
    {
        // The search stops at the first relative action it meets, here the last of the array: the one before it, left
        // unread, is resolved in the copy alone and counted once.
        using var first = Document(string.Empty, string.Empty);
        using var second = Document(
            "/URI << /Base (http://b.example/) >>",
            "/Annots [4 0 R]",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /URI /URI (http://a.example/) /Next [<< /S /URI /URI (x.html) >> << /S /URI /URI (y.html) >>] >> >>");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var next = ((PdfDictionary)merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Resolved(0)).GetDictionary(PdfName.Get("A"))!.GetArray(PdfName.Get("Next"))!;
            ((PdfDictionary)next.Resolved(0)).GetText(Uri).Should().Be("http://b.example/x.html");
            ((PdfDictionary)next.Resolved(1)).GetText(Uri).Should().Be("http://b.example/y.html");
        }

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("2 of them");
    }

    [Fact]
    public void A_part_whose_base_is_the_output_s_keeps_its_relative_actions_unreported()
    {
        using var first = Document("/URI << /Base (http://b.example/docs/#top) >>", string.Empty);
        using var second = Document("/URI << /Base (http://b.example/docs/) >>", "/Annots [4 0 R]", Link("(x.html)"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            merged.Catalog!.GetDictionary(Uri)!.GetText(PdfName.Get("Base")).Should().Be("http://b.example/docs/#top");
            LinksOf(merged, 1).Should().Equal("x.html");
        }

        result.Report.Entries.Should().BeEmpty("the part's links read against the base they were written against");
    }

    [Theory]
    [InlineData("/URI << /Base (http://first.example/) >>", "")]
    [InlineData("/URI << /Base (http://first.example/) >>", "/URI << >>")]
    [InlineData("/URI << /Base (relative/) >>", "")]
    public void A_later_part_with_no_base_of_its_own_reports_its_relative_actions_read_against_the_output_s(string baseEntries, string entries)
    {
        // A base the output keeps is reported whether it resolves a reference or not: a viewer may read one against it.
        using var first = Document(baseEntries, string.Empty);
        using var second = Document(
            entries,
            "/Annots [4 0 R 5 0 R 6 0 R]",
            Link("(x.html)"),
            Link("(https://elsewhere.example/)"),
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /URI /URI (y.html) /Next << /S /URI /URI (z.html) >> >> >>");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            LinksOf(merged, 1).Should().Equal("x.html", "https://elsewhere.example/", "y.html");
        }

        var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.UriBaseChanged).Which;
        entry.Part.Should().Be(1);
        entry.Message.Should().Be(
            "The part's relative URI actions, 3 of them, have no base URI of their own: carried as written, they read against the output's, the base part's (/URI /Base).");
        result.Report.Entries.Should().HaveCount(entries.Length == 0 ? 1 : 2, "a /URI that gives no base is reported dropped as well");
    }

    [Theory]
    [InlineData("/URI << /Base (http://first.example/) >>", "(https://elsewhere.example/)")]
    [InlineData("", "(x.html)")]
    [InlineData("/URI << /Base /Name >>", "(x.html)")]
    public void A_later_part_s_actions_are_not_reported_where_no_base_changes_for_them(string baseEntries, string uri)
    {
        using var first = Document(baseEntries, string.Empty);
        using var second = Document(string.Empty, "/Annots [4 0 R]", Link(uri));

        var (result, merged) = Merge(first, second);
        merged.Dispose();

        result.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/URI << /Base (http://b.example/) >>", "<FEFF0078002E00680074006D006C>")]
    [InlineData("/URI << /Base (http://b.example/) >>", "<EFBBBF782E68746D6C>")]
    [InlineData("/URI << /Base (http://b.example/) >>", "()")]
    [InlineData("", "<FEFF0078002E00680074006D006C>")]
    [InlineData("", "<EFBBBF782E68746D6C>")]
    [InlineData("", "()")]
    public void A_URI_that_is_empty_or_text_with_a_byte_order_mark_is_carried_as_written(string entries, string uri)
    {
        using var first = Document("/URI << /Base (http://first.example/) >>", string.Empty);
        using var second = Document(entries, "/Annots [4 0 R]", Link(uri));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var action = ((PdfDictionary)merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Resolved(0)).GetDictionary(PdfName.Get("A"))!;
            ((PdfString)action.Get(Uri)!).Bytes.ToArray().Should().Equal(Convert.FromHexString(uri[1..^1]));
        }

        result.Report.Entries.Should().BeEmpty("neither nothing nor text is a relative URI");
    }

    [Fact]
    public void An_action_two_links_share_and_one_another_names_next_are_each_resolved_once()
    {
        using var first = Document(string.Empty, string.Empty);
        using var second = Document(
            "/URI << /Base (http://b.example/) >>",
            "/Annots [4 0 R 5 0 R]",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A 6 0 R >>",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A 6 0 R >>",
            "<< /S /URI /URI (x.html) /Next 7 0 R >>",
            "<< /S /URI /URI (y.html) >>");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var annotations = merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!;
            var actions = annotations.Select(annotation => ((PdfDictionary)annotation.Resolve()).GetRaw(PdfName.Get("A"))).ToList();
            actions[0].Should().BeOfType<PdfReference>().Which.Id.Should().Be(((PdfReference)actions[1]!).Id, "the action is still one object");
            LinksOf(merged, 1).Should().Equal("http://b.example/x.html", "http://b.example/x.html");
            ((PdfDictionary)actions[0]!.Resolve()).GetDictionary(PdfName.Get("Next"))!.GetText(Uri).Should().Be("http://b.example/y.html");
        }

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("2 of them");
    }

    [Fact]
    public void An_action_an_object_stream_holds_is_resolved()
    {
        using var first = Document(string.Empty, string.Empty);
        var builder = Builder("/URI << /Base (http://b.example/) >>", "/Annots [4 0 R]", [Link("(x.html)")]);
        using var second = new PdfReader().Open(builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [1, 4]));

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            LinksOf(merged, 1).Should().Equal("http://b.example/x.html");
        }
    }

    [Fact]
    public void An_action_a_merge_carries_after_this_one_is_counted()
    {
        // The reports are made once every merge has carried what it keeps, so that one later in the table is counted.
        using var first = Document(string.Empty, string.Empty);
        using var second = Document(
            "/URI << /Base (http://b.example/) >> /PieceInfo << /S /URI /URI (carried.html) >>",
            "/Annots [4 0 R]",
            Link("(x.html)"));
        var parts = new[] { new PageAssemblyWriter.Part(first, [0]), new PageAssemblyWriter.Part(second, [0]) };
        var output = new MemoryStream();

        var result = PageAssemblyWriter.Write(parts, output, null, default, merges: [new UriMerge(), new CarryAfter()]);

        using var merged = new PdfReader().Open(output.ToArray());
        merged.Catalog!.GetDictionary(PdfName.Get("PieceInfo"))!.GetText(Uri).Should().Be("http://b.example/carried.html");
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.UriBaseResolved)
            .Which.Message.Should().Contain("2 of them");
    }

    [Theory]
    [InlineData("(C:\\\\docs\\\\)")]
    [InlineData("(relative/)")]
    [InlineData("(http://b.example/docs/)")]
    public void A_later_part_whose_base_is_written_as_the_output_s_is_neither_changed_nor_reported(string written)
    {
        using var first = Document($"/URI << /Base {written} >>", string.Empty);
        using var second = Document($"/URI << /Base {written} >>", "/Annots [4 0 R]", Link("(x.html)"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            LinksOf(merged, 1).Should().Equal("x.html");
        }

        result.Report.Entries.Should().BeEmpty("the part's links read against the base they were written against");
    }

    [Theory]
    [InlineData("/URI", "http://b.example/x.html")]
    [InlineData("/Launch", "x.html")]
    public void An_action_whose_type_is_an_object_of_its_own_is_judged_by_it(string type, string resolved)
    {
        using var first = Document(string.Empty, string.Empty);
        using var second = Document(
            "/URI << /Base (http://b.example/) >>",
            "/Annots [4 0 R]",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S 5 0 R /URI (x.html) >> >>",
            type);

        var (_, merged) = Merge(first, second);

        using (merged)
        {
            LinksOf(merged, 1).Should().Equal(resolved);
        }
    }

    [Fact]
    public void A_type_many_actions_name_as_an_object_of_its_own_is_read_once_for_the_part()
    {
        // The object cache keeps nothing: each action that read the name again would read its 50,000 bytes from the file.
        var actions = string.Concat(Enumerable.Repeat(" << /S 5 0 R /URI (x) >>", 40));
        using var first = Document(string.Empty, string.Empty);
        var source = new CountingSource(Builder(
            "/URI << /Base (http://b.example/) >>",
            "/Annots [4 0 R]",
            [$"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S 5 0 R /URI (x) /Next [{actions}] >> >>", "/" + new string('a', 50_000)]).BuildClassic(rootNumber: 1));
        using var second = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0 }).Open(source, ownsSource: false);
        var before = source.BytesRead;

        var (result, merged) = Merge(first, second);
        merged.Dispose();

        (source.BytesRead - before).Should().BeLessThan(500_000, "the name is read a few times, not once an action");
        result.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/URI << /Base (http://first.example/) >>", "", "(x)")]
    [InlineData("", "/URI << /Base (http://b.example/) >>", "(x)")]
    [InlineData("", "/URI << /Base (http://b.example/) >>", "(x:)")]
    [InlineData("", "/URI << /Base (http://b.example/) >>", "<FEFF>")]
    public void A_URI_many_actions_name_as_an_object_of_its_own_is_read_once_for_the_part(string baseEntries, string entries, string uri)
    {
        // The object cache keeps nothing: each action that read the string again would read its 50,000 bytes from the file.
        var padded = uri[0] == '<' ? $"<FEFF{new string('a', 50_000)}>" : uri[0] + new string('a', 50_000) + uri[1..];
        var actions = string.Concat(Enumerable.Repeat(" << /S /URI /URI 5 0 R >>", 40));
        using var first = Document(baseEntries, string.Empty);
        var source = new CountingSource(Builder(
            entries,
            "/Annots [4 0 R]",
            [$"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /URI /URI 5 0 R /Next [{actions}] >> >>", padded]).BuildClassic(rootNumber: 1));
        using var second = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0 }).Open(source, ownsSource: false);
        var before = source.BytesRead;

        var (result, merged) = Merge(first, second);
        merged.Dispose();

        (source.BytesRead - before).Should().BeLessThan(500_000, "the string is read a few times, not once an action");
        result.Report.Entries.Should().HaveCount(uri == "(x)" ? 1 : 0);
        result.Report.Entries.Should().OnlyContain(entry => entry.Message.Contains("41 of them", StringComparison.Ordinal));
    }

    [Fact]
    public void A_value_of_many_containers_is_walked_whole_and_the_next_one_as_well()
    {
        // The walk's memory of a large value is let go rather than kept for every later one.
        var actions = string.Concat(Enumerable.Repeat(" << /S /URI /URI (y.html) >>", 1_100));
        using var first = Document(string.Empty, string.Empty);
        using var second = Document(
            "/URI << /Base (http://b.example/) >>",
            "/Annots [4 0 R 5 0 R]",
            $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /URI /URI (x.html) /Next [{actions}] >> >>",
            Link("(z.html)"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            LinksOf(merged, 1).Should().Equal("http://b.example/x.html", "http://b.example/z.html");
        }

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("1102 of them");
    }

    [Theory]
    [InlineData("/x.html")]
    [InlineData("7")]
    [InlineData("[(x.html)]")]
    public void An_action_whose_URI_is_no_string_is_carried_as_written(string uri)
    {
        using var first = Document("/URI << /Base (http://first.example/) >>", string.Empty);
        using var second = Document("/URI << /Base (http://b.example/) >>", "/Annots [4 0 R]", Link(uri));

        var (result, merged) = Merge(first, second);
        merged.Dispose();

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_value_a_caller_made_hold_itself_is_walked_once()
    {
        // The copier refuses to write what nests without end; the walk before it must end first.
        using var first = Document("/URI << /Base (http://first.example/) >>", string.Empty);
        using var second = Document(string.Empty, "/Annots [4 0 R]", Link("(x.html)"));
        var annotation = ((PdfDictionary)second.GetObject(4)).Clone();
        annotation.Set(PdfName.Get("Self"), annotation);
        second.SetObject(new PdfObjectId(4), annotation);

        FluentActions.Invoking(() => Merge(first, second)).Should().Throw<PdfWriteException>();
    }

    [Theory]
    [InlineData(144, false, 3)]
    [InlineData(143, false, 2)]
    [InlineData(144, true, 3)]
    public void Past_the_object_bound_a_part_s_relative_actions_are_carried_as_written_and_the_guard_reported(int bound, bool throwOnLimit, int resolved)
    {
        // Each resolution reads and writes the base again, and counts at the most it may write: 45 bytes, a one-byte
        // reference, and two. The third is counted at 96 + 48 = 144: at a bound of 144 it is made, at 143 it is not.
        const string Base = "http://b.example/a-path-long-enough-to-count/";
        var options = new PdfReaderOptions { ThrowOnLimit = throwOnLimit, Limits = PdfReaderLimits.Default with { MaxObjectLength = bound } };
        using var first = Document(string.Empty, string.Empty);
        using var second = new PdfReader(options).Open(Builder(
            $"/URI << /Base ({Base}) >>",
            "/Annots [4 0 R 5 0 R 6 0 R 7 0 R 8 0 R]",
            [Link("(a)"), Link("(b)"), Link("(c)"), Link("(d)"), Link("(e)")]).BuildClassic(rootNumber: 1));

        if (throwOnLimit)
        {
            FluentActions.Invoking(() => Merge(first, second)).Should().Throw<PdfLimitExceededException>()
                .Which.Message.Should().Contain("PdfReaderLimits.MaxObjectLength");
            return;
        }

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            LinksOf(merged, 1).Should().Equal(BoundReferences.Select((reference, i) => i < resolved ? Base + reference : reference));
        }

        second.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.LimitObject)
            .Which.Message.Should().Contain("PdfReaderLimits.MaxObjectLength");
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Be(
            $"The part's relative URI actions, {resolved} of them, were made absolute against its own base URI (/URI /Base), which the output does not keep; those after them, past PdfReaderLimits.MaxObjectLength, were carried as written.");
    }

    [Fact]
    public void A_part_whose_first_relative_action_would_pass_the_object_bound_has_them_all_carried_as_written()
    {
        // 45 bytes of base, a reference of 82 and two make 129, past a bound of 128 the part's objects stay within.
        const string Reference = "a-reference-long-enough-to-pass-the-bound-on-its-first-use-and-then-some-more-x.ht";
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } };
        using var first = Document(string.Empty, string.Empty);
        using var second = new PdfReader(options).Open(Builder(
            "/URI << /Base (http://b.example/a-path-long-enough-to-count/) >>",
            "/Annots [4 0 R]",
            ["<< /Subtype /Link /Rect [0 0 1 1] /A << /S /URI /URI 5 0 R /Next << /S /URI /URI (s) >> >> >>", $"({Reference})"]).BuildClassic(rootNumber: 1));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            LinksOf(merged, 1).Should().Equal(Reference);
            var action = ((PdfDictionary)merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Resolved(0)).GetDictionary(PdfName.Get("A"))!;
            action.GetDictionary(PdfName.Get("Next"))!.GetText(Uri).Should().Be("s", "a shorter action the copy reaches after the bound is carried as written too");
        }

        second.Diagnostics.Should().ContainSingle(report => report.Code == PdfDiagnosticCode.LimitObject);

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Be(
            "The part's relative URI actions were carried as written, though the output does not keep its base URI (/URI /Base): making the first absolute would pass PdfReaderLimits.MaxObjectLength.");
    }

    /// <summary>A link annotation whose action goes to <paramref name="uri"/>, a string as a file writes it.</summary>
    private static string Link(string uri) => $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /URI /URI {uri} >> >>";

    /// <summary>The URI of each link of page <paramref name="page"/>, in order.</summary>
    private static List<string> LinksOf(PdfDocument document, int page) =>
        document.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots)!
            .Select(annotation => Encoding.Latin1.GetString(((PdfString)((PdfDictionary)annotation.Resolve()).GetDictionary(PdfName.Get("A"))!.Get(Uri)!).Bytes.Span))
            .ToList();

    /// <summary>Every object of <paramref name="document"/>, by number.</summary>
    private static List<PdfObject> Objects(PdfDocument document)
    {
        var objects = new List<PdfObject>();
        var size = document.Trailer.GetInteger(PdfName.Size, 0);

        for (var number = 1; number < size; number++)
        {
            objects.Add(document.GetObject(number));
        }

        return objects;
    }

    /// <summary>A one-page document: <paramref name="entries"/> on its catalog, <paramref name="page"/> on its page, objects 4 and on given in order.</summary>
    private static PdfDocument Document(string entries, string page, params string[] objects) =>
        new PdfReader().Open(Builder(entries, page, objects).BuildClassic(rootNumber: 1));

    /// <summary>The builder of <see cref="Document"/>'s document.</summary>
    private static TestPdfBuilder Builder(string entries, string page, string[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {entries} >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        builder.WithObject(3, $"<< /Type /Page /Parent 2 0 R {page} >>");

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(4 + i, objects[i]);
        }

        return builder;
    }

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(params PdfDocument[] documents)
    {
        var parts = documents.Select(document => new PageAssemblyWriter.Part(document, [0])).ToArray();
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default);
        return (result, new PdfReader().Open(output.ToArray()));
    }

    /// <summary>A merge after <c>UriMerge</c> in the table: carries a later part's <c>/PieceInfo</c> as it collects.</summary>
    private sealed class CarryAfter : CatalogMerge
    {
        private static readonly PdfName Key = PdfName.Get("PieceInfo");

        public override bool Owns(PdfName key) => key == Key;

        public override void Collect(in CatalogPart part, CatalogOutput output)
        {
            if (!part.Source.IsBase && part.Source.Catalog.GetRaw(Key) is { } value)
            {
                output.Catalog.Set(Key, part.Copier.Carry(value, part.Buffer));
            }
        }
    }
}
