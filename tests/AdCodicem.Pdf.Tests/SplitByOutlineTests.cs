using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's split by bookmark (#1113): the parts, their titles, what the plan reports, and the outline each part is written with.
/// <see cref="OutlineSplitTests"/> has where the bookmarks cut, <see cref="CrossPartLinksTests"/> where links across parts lead.
/// </summary>
public class SplitByOutlineTests
{
    [Fact]
    public void Each_top_bookmark_opens_a_part_titled_by_it_whose_outline_is_its_subtree()
    {
        using var document = Outlined(5, "A>1 {A.1>2} B>3 {B.1>3 B.2>4}");
        var splitter = new PdfSplitter(split => split.SplitByOutline());

        var plan = splitter.Analyze(document);

        plan.Parts.Select(part => (part.Title, part.FileName, Pages(part))).Should().Equal(
            ("Page 1", "1-Page 1.pdf", "1"), ("A", "2-A.pdf", "2,3"), ("B", "3-B.pdf", "4,5"));
        Outlines(splitter, plan).Should().Equal("", "A>0 {A.1>1}", "B>0 {B.1>0 B.2>1}");
    }

    [Fact]
    public void The_pages_before_the_first_bookmark_are_a_part_of_their_own_or_start_the_first_and_either_is_reported()
    {
        using var document = Outlined(4, "A>2 B>3");

        var apart = new PdfSplitter(split => split.SplitByOutline()).Analyze(document);
        var joined = new PdfSplitter(split => split.SplitByOutline().JoinFrontMatter());
        var plan = joined.Analyze(document);

        apart.Parts.Select(part => (part.Title, Pages(part))).Should().Equal(("Pages 1-2", "1,2"), ("A", "3"), ("B", "4"));
        apart.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.SplitFrontMatter && entry.Part == 0 && entry.PageIndex == (PdfPageIndex)0
            && entry.Message == "2 pages come before the first bookmark of level 1: a part holds what precedes it.");
        plan.Parts.Select(part => (part.Title, Pages(part))).Should().Equal(("A", "1,2,3"), ("B", "4"));
        plan.Report.Entries.Should().ContainSingle().Which.Message.Should().Be("2 pages come before the first bookmark of level 1: the part it opens starts there.");
        Outlines(joined, plan).Should().Equal("A>2", "B>0");
    }

    [Fact]
    public void A_bookmark_whose_view_is_an_object_of_its_own_opens_a_part()
    {
        using var document = PdfSplitterTests.Document(3, "/Outlines << /First 90 0 R >>",
            (90, "<< /Title (A) /Next 91 0 R /Dest [10 0 R 92 0 R] >>"), (91, "<< /Title (B) /Dest [12 0 R /XYZ 93 0 R 93 0 R 93 0 R] >>"), (92, "/Fit"), (93, "0"));
        var splitter = new PdfSplitter(split => split.SplitByOutline());

        var plan = splitter.Analyze(document);

        plan.Parts.Select(part => (part.Title, Pages(part))).Should().Equal(("A", "1"), ("B", "2,3"));
        Outlines(splitter, plan).Should().Equal("A>0", "B>0");
    }

    [Fact]
    public void Bookmarks_on_one_page_open_one_part_that_has_them_all_and_is_titled_by_the_first()
    {
        using var document = Outlined(3, "A>0 B>1 {B.1>1} C>1 D>2");
        var splitter = new PdfSplitter(split => split.SplitByOutline());

        var plan = splitter.Analyze(document);

        plan.Parts.Select(part => (part.Title, Pages(part))).Should().Equal(("A", "1"), ("B", "2"), ("D", "3"));
        plan.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.SplitBoundariesJoined && entry.Part == 1 && entry.PageIndex == (PdfPageIndex)1
            && entry.Message == "2 bookmarks of level 1 lead to page 2: they open one part.");
        Outlines(splitter, plan).Should().Equal("A>0", "B>0 {B.1>0} C>0", "D>0");
    }

    [Fact]
    public void Bookmarks_out_of_page_order_open_parts_in_page_order_and_are_counted()
    {
        using var document = Outlined(3, "A>2 B>0 C>1");

        var plan = new PdfSplitter(split => split.SplitByOutline()).Analyze(document);

        plan.Parts.Select(part => part.Title).Should().Equal("B", "C", "A");
        plan.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.SplitBoundariesReordered
            && entry.Message == "2 bookmarks lead to a page before one an earlier bookmark leads to: the parts are in the order of the pages.");
    }

    [Fact]
    public void A_bookmark_that_leads_nowhere_goes_with_the_first_below_it_that_does_in_its_place()
    {
        using var document = Outlined(3, "A>0 X {X.1 X.2>1} B>1 Y {Y.1}");
        var splitter = new PdfSplitter(split => split.SplitByOutline());

        var plan = splitter.Analyze(document);

        plan.Parts.Select(part => (part.Title, Pages(part))).Should().Equal(("A", "1"), ("B", "2,3"));
        plan.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.OutlineItemDropped && entry.Message == "1 outline item is in no part's outline: above level 1, or leading to no page.");
        Outlines(splitter, plan).Should().Equal("A>0", "X {X.1 X.2>0} B>0");
    }

    [Fact]
    public void A_deeper_level_cuts_and_the_bookmarks_above_it_are_in_no_part()
    {
        using var document = Outlined(4, "A>0 {A.1>0 A.2>1 {A.2.1>1}} B>2 {B.1>3}");
        var splitter = new PdfSplitter(split => split.SplitByOutline(2));

        var plan = splitter.Analyze(document);

        plan.Parts.Select(part => (part.Title, Pages(part))).Should().Equal(("A.1", "1"), ("A.2", "2,3"), ("B.1", "4"));
        plan.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutlineItemDropped)
            .Which.Message.Should().StartWith("2 outline items are in no part's outline: above level 2");
        Outlines(splitter, plan).Should().Equal("A.1>0", "A.2>0 {A.2.1>0}", "B.1>0");
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("X {X.1}", 1)]
    [InlineData("A>1", 2)]
    public void A_document_no_bookmark_cuts_is_one_part_with_its_outline_and_says_so(string outline, int level)
    {
        using var document = Outlined(3, outline);
        var splitter = new PdfSplitter(split => split.SplitByOutline(level));

        var plan = splitter.Analyze(document);

        plan.Parts.Should().ContainSingle().Which.Title.Should().Be("Pages 1-3");
        plan.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.SplitBoundaryMissing && entry.Message == $"No bookmark of level {level} leads to a page of the document: one part holds it whole.");
        Outlines(splitter, plan).Should().Equal(outline);
    }

    [Fact]
    public void A_document_of_one_page_without_bookmark_misses_no_boundary()
    {
        using var document = Outlined(1, "");

        new PdfSplitter(split => split.SplitByOutline()).Analyze(document).Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_blank_title_is_replaced_by_the_pages()
    {
        using var document = PdfSplitterTests.Document(2, "/Outlines 90 0 R",
            (90, "<< /First 91 0 R >>"), (91, "<< /Title ( ) /Dest [10 0 R /Fit] /Next 92 0 R >>"), (92, "<< /Title (../b:c) /Dest [12 0 R /Fit] >>"));

        var plan = new PdfSplitter(split => split.SplitByOutline()).Analyze(document);

        plan.Parts.Select(part => part.Title).Should().Equal("Page 1", "../b:c");
        plan.Parts[1].FileName.Should().NotContainAny("/", ":");
    }

    [Fact]
    public void A_cyclic_outline_ends_and_each_part_has_its_bookmarks_once()
    {
        // A's sibling is B, whose sibling is A again; B's child is A.
        using var document = PdfSplitterTests.Document(2, "/Outlines 90 0 R",
            (90, "<< /First 91 0 R >>"), (91, "<< /Title (A) /Dest [10 0 R /Fit] /Next 92 0 R >>"), (92, "<< /Title (B) /Dest [12 0 R /Fit] /Next 91 0 R /First 92 0 R >>"));
        var splitter = new PdfSplitter(split => split.SplitByOutline());

        var plan = splitter.Analyze(document);

        plan.Parts.Select(part => part.Title).Should().Equal("A", "B");
        Outlines(splitter, plan).Should().Equal("A>0", "B>0");
    }

    [Fact]
    public void Bookmarks_the_parts_share_are_written_with_one_of_them()
    {
        const int Count = 60;
        var objects = new List<(int, string)> { (900, "<< /First 1000 0 R >>") };

        for (var at = 0; at < Count; at++)
        {
            var last = at == Count - 1;
            objects.Add((1000 + at, $"<< /Title (T) /Dest [{10 + (2 * at)} 0 R /Fit] /First 2000 0 R {(last ? "" : $"/Next {1001 + at} 0 R")} >>"));
            objects.Add((2000 + at, $"<< /Title (c) /Dest (n) {(last ? "" : $"/Next {2001 + at} 0 R")} >>"));
        }

        using var document = PdfSplitterTests.Document(Count, "/Outlines 900 0 R /Names << /Dests << /Names [(n) [10 0 R /Fit]] >> >>", [.. objects]);
        var splitter = new PdfSplitter(split => split.SplitByOutline());
        var files = new List<MemoryStream>();
        _ = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ =>
        {
            files.Add(new MemoryStream());
            return files[^1];
        }));

        var counts = files.Select(file =>
        {
            using var part = new PdfReader().Open(file.ToArray());
            return part.Outline.Count;
        }).ToList();
        counts.Should().Equal([Count + 1, .. Enumerable.Repeat(1, Count - 1)]);
    }

    [Fact]
    public void What_follows_the_bookmark_that_opens_a_part_is_not_read_with_it()
    {
        using var document = PdfSplitterTests.Document(
            2,
            "/Outlines 90 0 R",
            (90, "<< /First 91 0 R /Last 92 0 R >>"),
            (91, "<< /Title (A) /Parent 90 0 R /Next 92 0 R /Dest [10 0 R /Fit] >>"),
            (92, "<< /Title (B) /Parent 90 0 R /Next 93 0 R /Dest [12 0 R /Fit] >>"),
            (93, "(no item)"));
        var splitter = new PdfSplitter(split => split.SplitByOutline());

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream()));

        result.Parts.Should().HaveCount(2).And.OnlyContain(part => part.Report.Entries.Count == 0);
    }

    [Fact]
    public void A_part_s_bookmarks_keep_what_their_objects_say()
    {
        using var document = PdfSplitterTests.Document(2, "/Outlines 90 0 R",
            (90, "<< /First 91 0 R >>"), (91, "<< /Title (A) /Dest [10 0 R /Fit] /Next 92 0 R >>"),
            (92, "<< /Title (B) /Dest [12 0 R /XYZ 1 2 3] /First 93 0 R /Count -1 /C [1 0 0] /F 2 >>"), (93, "<< /Title (Site) /A << /S /URI /URI (https://example.org/) >> >>"));
        var splitter = new PdfSplitter(split => split.SplitByOutline());

        var item = Write(splitter, splitter.Analyze(document))[1].Outline.Items.Should().ContainSingle().Subject;

        item.Should().Match<PdfOutlineItem>(read => read.IsBold && !read.IsOpen && read.Color == new PdfRgbColor(1, 0, 0));
        item.Target.Should().Be(PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.XYZ, Left = 1, Top = 2, Zoom = (PdfMagnification)3 }));
        item.Children.Should().ContainSingle().Which.Target.Should().Be(PdfOutlineTarget.ToUri("https://example.org/"));
    }

    [Fact]
    public void An_outline_a_limit_cut_is_reported_by_the_plan()
    {
        using var whole = Outlined(3, "A>0 B>1 C>2");
        var file = new MemoryStream();
        _ = whole.Save(file);
        using var document = new PdfReader(reader => reader.Limit(limits => limits.CapOutlineLength(500))).Open(file.ToArray());

        var plan = new PdfSplitter(split => split.SplitByOutline()).Analyze(document);

        plan.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutlineCut);
        plan.Parts.Count.Should().BeLessThan(3);
    }

    [Fact]
    public void A_level_below_one_and_an_undefined_policy_are_refused()
    {
        FluentActions.Invoking(() => PdfSplitStrategy.ByOutline(0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("level");
        FluentActions.Invoking(() => new PdfSplitOptions { FrontMatter = (PdfSplitFrontMatter)9 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("FrontMatter");
        FluentActions.Invoking(() => new PdfSplitOptions { CrossPartLinks = (PdfCrossPartLinks)9 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("CrossPartLinks");
        PdfSplitStrategy.ByOutline().Level.Should().Be(1);
    }

    /// <summary>
    /// A document whose outline is <paramref name="outline"/>: each item its title, then <c>&gt;</c> and the page it leads to,
    /// from 0, then the items below it between braces.
    /// </summary>
    internal static PdfDocument Outlined(int pages, string outline)
    {
        using var bare = PdfSplitterTests.Document(pages);
        var at = 0;
        bare.SetOutline(new PdfOutline(Parsed(outline.Replace("{", "{ ", StringComparison.Ordinal).Replace("}", " }", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries), ref at)));
        var file = new MemoryStream();
        _ = bare.Save(file);
        return new PdfReader().Open(file.ToArray());
    }

    /// <summary>Gives an outline as <see cref="Outlined"/> reads one, an item that opens another file as its title, <c>&gt;</c>, the file, <c>#</c> and the name.</summary>
    internal static string Shown(IReadOnlyList<PdfOutlineItem> items) => string.Join(' ', items.Select(item =>
        item.Title
        + item.Target switch
        {
            PdfPageTarget page => $">{(int)page.Destination.Page}",
            PdfRemoteTarget { Destination: string name } remote => $">{remote.File}#{name}",
            null => string.Empty,
            var other => $">{other}",
        }
        + (item.Children.Count > 0 ? $" {{{Shown(item.Children)}}}" : string.Empty)));

    internal static List<PdfDocument> Write(PdfSplitter splitter, IPdfSplitPlan plan)
    {
        var files = new List<MemoryStream>();
        _ = splitter.Write(plan, PdfSplitOutput.To(_ =>
        {
            files.Add(new MemoryStream());
            return files[^1];
        }));
        return [.. files.Select(file => new PdfReader().Open(file.ToArray()))];
    }

    private static List<string> Outlines(PdfSplitter splitter, IPdfSplitPlan plan) => [.. Write(splitter, plan).Select(part => Shown(part.Outline.Items))];

    private static string Pages(PdfSplitPart part) => string.Join(',', part.Pages.Select(page => (int)page + 1));

    /// <summary>Reads items up to a closing brace, or to the end.</summary>
    private static List<PdfOutlineItem> Parsed(string[] words, ref int at)
    {
        var items = new List<PdfOutlineItem>();

        while (at < words.Length && words[at++] is not "}" and var word)
        {
            var named = word.Split('>');
            var item = new PdfOutlineItem(named[0], named.Length > 1 ? PdfOutlineTarget.ToPage((PdfPageIndex)int.Parse(named[1], CultureInfo.InvariantCulture)) : null);

            if (at < words.Length && words[at] == "{")
            {
                at++;
                item = item with { Children = Parsed(words, ref at) };
            }

            items.Add(item);
        }

        return items;
    }
}
