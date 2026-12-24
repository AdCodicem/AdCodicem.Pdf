using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>A document whose page tree lists a page object again: every strategy that places the boundaries itself splits it (#1214).</summary>
public class SplitRepeatedPagesTests
{
    private const string Labels = "/PageLabels << /Nums [0 << /S /r >> 3 << /S /D >>] >>";

    /// <summary>The pages of each part, counted from 0, by the objects <paramref name="kids"/> the tree lists.</summary>
    [Theory]
    [InlineData("count", "a b a", "0 1|2", 2, 1)]
    [InlineData("count", "a a b", "0|1 2", 1, 1)]
    [InlineData("outline", "a b a c", "0 1|2 3", 2, 1)]
    [InlineData("labels", "a b a c", "0 1|2|3", 2, 1)]
    [InlineData("separator", "a b a c", "0 1|2 3", 2, 1)]
    [InlineData("size", "a b a c", "0 1|2 3", 2, 1)]
    [InlineData("size", "a a a", "0|1|2", 1, 1)]
    [InlineData("outline", "a b c b b a", "0 1 2|3|4 5", 3, 1)]
    public void A_page_the_part_holds_already_starts_another_whatever_the_strategy(string strategy, string kids, string parts, int first, int part)
    {
        using var document = Listing(kids, strategy == "outline" ? "/Outlines << /First 50 0 R >>" : strategy == "labels" ? Labels : string.Empty);
        var splitter = Splitter(strategy);

        var plan = splitter.Analyze(document);

        Pages(plan).Should().Be(parts);
        var starts = parts.Split('|').Length - (strategy == "labels" ? 2 : 1);
        plan.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PageRepeated).Which.Should().Match<PdfOperationEntry>(entry =>
            entry.PageIndex == (PdfPageIndex)first && entry.Part == part
            && entry.Message == $"The page tree lists again {starts} page{(starts == 1 ? "" : "s")} the part before holds: each starts another part, page {first + 1} the first.");
        Widths(splitter, plan).Should().Be(string.Join('|', parts.Split('|').Select(pages => string.Concat(pages.Split(' ').Select(page => kids.Split(' ')[int.Parse(page, CultureInfo.InvariantCulture)])))));
    }

    [Theory]
    [InlineData("outline", "a b a", "No bookmark of level 1 leads to a page of the document: only the pages its tree lists again start a part.")]
    [InlineData("separator", "a b a", "No separator lies between two pages of the document: only the pages its tree lists again start a part.")]
    [InlineData("separator", "s s", "Every page is a separator: only the pages its tree lists again start a part.")]
    [InlineData("labels", "a b a", "The style and the prefix of the pages' labels never change: only the pages its tree lists again start a part.")]
    public void A_document_split_nowhere_else_says_so(string strategy, string kids, string message)
    {
        using var document = Listing(kids);

        var plan = Splitter(strategy).Analyze(document);

        plan.Parts.Should().HaveCount(2);
        plan.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SplitBoundaryMissing).Which.Message.Should().Be(message);
        plan.Report.Count(PdfOperationCode.PageRepeated).Should().Be(1);
    }

    [Theory]
    [InlineData("count", "a b a")]
    [InlineData("separator", "a s b s a")]
    public void A_page_repeated_in_another_part_starts_none(string strategy, string kids)
    {
        using var document = Listing(kids);
        var splitter = strategy == "count" ? new PdfSplitter(split => split.SplitByPageCount(2)) : Splitter(strategy);

        var plan = splitter.Analyze(document);

        plan.Report.Contains(PdfOperationCode.PageRepeated).Should().BeFalse();
        Pages(plan).Should().Be(strategy == "count" ? "0 1|2" : "0|2|4");
    }

    [Fact]
    public void Pages_written_in_the_tree_itself_repeat_none()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [<< /Type /Page /Parent 2 0 R >> << /Type /Page /Parent 2 0 R >>] /Count 2 /MediaBox [0 0 10 10] >>")
            .BuildClassic(rootNumber: 1));

        foreach (var strategy in new[] { "size", "count", "labels" })
        {
            var plan = Splitter(strategy).Analyze(document);

            Pages(plan).Should().Be("0 1", strategy);
            plan.Report.Contains(PdfOperationCode.PageRepeated).Should().BeFalse(strategy);
        }
    }

    [Fact]
    public void The_part_a_repeated_page_starts_has_the_bookmark_s_title_and_the_bookmarks_of_its_own_pages()
    {
        // Three bookmarks: All opens the document on a, with one below it on b and one on c, past the page listed again.
        using var document = Listing("a b a c", "/Outlines 50 0 R", (50, "<< /First 51 0 R >>"),
            (51, "<< /Title (All) /Dest [10 0 R /Fit] /First 52 0 R >>"),
            (52, "<< /Title (B) /Dest [11 0 R /Fit] /Next 53 0 R >>"), (53, "<< /Title (C) /Dest [12 0 R /Fit] >>"));
        var splitter = Splitter("outline");

        var plan = splitter.Analyze(document);
        var written = Write(splitter, plan);

        plan.Parts.Select(part => part.FileName).Should().Equal("1-All.pdf", "2-All.pdf");
        written.Select(part => SplitByOutlineTests.Shown(part.Outline.Items)).Should().Equal("All>0 {B>1 C>2-All.pdf#page-4}", "All>0 {C>1}");
        written.ForEach(part => part.Dispose());
    }

    [Theory]
    [InlineData(200, 200)]
    [InlineData(201, 200)]
    [InlineData(100_000, 200)]
    public void The_parts_a_repeated_page_starts_take_no_more_than_the_start_of_a_long_title(int length, int taken)
    {
        using var document = Listing("a b a b", "/Outlines 50 0 R", (50, "<< /First 51 0 R >>"), (51, $"<< /Title ({new string('t', length)}) /Dest [10 0 R /Fit] >>"));

        Splitter("outline").Analyze(document).Parts.Select(part => part.Title.Length).Should().Equal(length, taken);
    }

    [Fact]
    public void A_long_title_that_starts_with_spaces_is_not_cut_to_them()
    {
        using var document = Listing("a a", "/Outlines 50 0 R", (50, "<< /First 51 0 R >>"), (51, $"<< /Title ({new string(' ', 250)}Real) /Dest [10 0 R /Fit] >>"));

        Splitter("outline").Analyze(document).Parts[1].Title.Should().Be("Real");
    }

    [Fact]
    public void A_title_as_long_as_a_part_takes_is_left_as_it_is()
    {
        // Ended by half a character, which a cut would take off.
        var title = new string('t', 199) + '\uD83D';

        SplitPages.Again(title).Should().Be(title);
    }

    [Theory]
    [InlineData("a a b c d", false, "0|1 2 3|4", 1)]
    [InlineData("a b a c d", true, "0 1|2 3 4", 0)]
    public void A_bookmark_that_opens_no_part_is_in_the_one_with_the_page_of_the_bookmark_below_it(string kids, bool joined, string pages, int holder)
    {
        using var document = Listing(kids, "/Outlines 50 0 R", (50, "<< /First 51 0 R >>"),
            (51, "<< /Title (Chap) /First 52 0 R /Next 53 0 R >>"), (52, "<< /Title (Below) /Dest [11 0 R /Fit] >>"),
            (53, $"<< /Title (One) /Dest [{(joined ? 12 : 13)} 0 R /Fit] >>"));
        var splitter = new PdfSplitter(split => _ = joined ? split.SplitByOutline().JoinFrontMatter() : split.SplitByOutline());

        var plan = splitter.Analyze(document);
        var written = Write(splitter, plan);

        Pages(plan).Should().Be(pages);
        SplitByOutlineTests.Shown(written[holder].Outline.Items).Should().Be("Chap {Below>1}");
        written.ForEach(part => part.Dispose());
    }

    [Fact]
    public void A_long_title_is_not_cut_in_the_middle_of_a_character()
    {
        var title = string.Concat(Enumerable.Repeat("0074", 199)) + "D83DDE00" + "0074";
        using var document = Listing("a a", "/Outlines 50 0 R", (50, "<< /First 51 0 R >>"), (51, $"<< /Title <FEFF{title}> /Dest [10 0 R /Fit] >>"));

        Splitter("outline").Analyze(document).Parts[1].Title.Should().Be(new string('t', 199));
    }

    [Fact]
    public void The_bookmarks_that_open_one_part_are_reported_where_it_starts()
    {
        using var document = Listing("a b a c", "/Outlines 50 0 R", (50, "<< /First 51 0 R >>"),
            (51, "<< /Title (All) /Dest [10 0 R /Fit] /Next 52 0 R >>"),
            (52, "<< /Title (C) /Dest [12 0 R /Fit] /Next 53 0 R >>"), (53, "<< /Title (C2) /Dest [12 0 R /Fit] >>"));

        var plan = Splitter("outline").Analyze(document);

        Pages(plan).Should().Be("0 1|2|3");
        plan.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SplitBoundariesJoined).Should().Match<PdfOperationEntry>(entry => entry.Part == 2 && entry.PageIndex == (PdfPageIndex)3);
    }

    [Fact]
    public void The_bookmarks_of_a_part_the_front_matter_joins_go_with_the_page_they_lead_to()
    {
        using var document = Listing("a b a c d", "/Outlines 50 0 R", (50, "<< /First 51 0 R >>"),
            (51, "<< /Title (One) /Dest [12 0 R /Fit] /Next 52 0 R >>"), (52, "<< /Title (Two) /Dest [12 0 R /Fit] >>"));
        var joined = new PdfSplitter(split => split.SplitByOutline().JoinFrontMatter());

        var plan = joined.Analyze(document);
        var written = Write(joined, plan);

        Pages(plan).Should().Be("0 1|2 3 4");
        plan.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SplitBoundariesJoined).Part.Should().Be(1);
        written.Select(part => SplitByOutlineTests.Shown(part.Outline.Items)).Should().Equal(string.Empty, "One>1 Two>1");
        written.ForEach(part => part.Dispose());
    }

    [Fact]
    public void The_front_matter_a_repeated_page_cuts_carries_and_reports_no_bookmark()
    {
        using var document = Listing("a b a c", "/Outlines 50 0 R", (50, "<< /First 51 0 R >>"), (51, "<< /Title (One) /Dest [12 0 R /Fit] >>"));
        var splitter = Splitter("outline");
        var plan = splitter.Analyze(document);

        var result = splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream()));

        Pages(plan).Should().Be("0 1|2|3");
        result.Parts.Should().AllSatisfy(part => part.Report.Contains(PdfOperationCode.OutlineItemDropped).Should().BeFalse());
    }

    [Theory]
    [InlineData("1-3", "Part 0 takes page 3, a page object its tree lists twice, taken already under another index: copied twice from one part, it would share its content with itself. Name it in another range instead.*")]
    [InlineData("1,1", "Part 0 names page 1 twice: a page taken twice from one part would share its content with itself. Name it in another range instead.*")]
    public void A_range_that_names_a_page_twice_is_refused_with_what_its_caller_can_do(string range, string message)
    {
        using var document = Listing("a b a");

        FluentActions.Invoking(() => new PdfSplitter(split => split.SplitByRanges(range)).Analyze(document))
            .Should().Throw<ArgumentException>().WithMessage(message).WithParameterName("document");

        Pages(new PdfSplitter(split => split.SplitByRanges("1-2", "3")).Analyze(document)).Should().Be("0 1|2");
    }

    /// <summary>Splits in one run of pages where the tree repeats none: <c>s</c> is a separator.</summary>
    private static PdfSplitter Splitter(string strategy) => new(split => _ = strategy switch
    {
        "count" => split.SplitByPageCount(3),
        "outline" => split.SplitByOutline(),
        "labels" => split.SplitByLabels(),
        "separator" => split.SplitBySeparator(page => page.MediaBox.Width == 'S'),
        _ => split.SplitBySize(1_000_000),
    });

    /// <summary>
    /// A document whose tree lists the pages <paramref name="kids"/> names by a letter: <c>a</c> is object 10, <c>b</c> 11,
    /// each as wide as its letter's capital.
    /// </summary>
    internal static PdfDocument Listing(string kids, string catalog = "", params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder().WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>");
        var names = kids.Split(' ');
        var listed = new StringBuilder();

        foreach (var name in names)
        {
            listed.Append(CultureInfo.InvariantCulture, $"{10 + name[0] - 'a'} 0 R ");
        }

        builder.WithObject(2, $"<< /Type /Pages /Kids [{listed}] /Count {names.Length} >>");

        foreach (var name in names.Distinct())
        {
            builder.WithObject(10 + name[0] - 'a', $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {(int)char.ToUpperInvariant(name[0])} 10] >>");
        }

        if (catalog.Contains("50 0 R", StringComparison.Ordinal) && objects.Length == 0)
        {
            builder.WithObject(50, "<< /Title (All) /Dest [10 0 R /Fit] >>");
        }

        foreach (var (number, body) in objects)
        {
            builder.WithObject(number, body);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static string Pages(IPdfSplitPlan plan) =>
        string.Join('|', plan.Parts.Select(part => string.Join(' ', part.Pages.Select(page => page.Value))));

    private static string Widths(PdfSplitter splitter, IPdfSplitPlan plan)
    {
        var parts = Write(splitter, plan);
        var widths = string.Join('|', parts.Select(part => string.Concat(part.Pages.Select(page => (char)((int)page.MediaBox.Width + 32)))));
        parts.ForEach(part => part.Dispose());
        return widths;
    }

    private static List<PdfDocument> Write(PdfSplitter splitter, IPdfSplitPlan plan)
    {
        var files = new List<MemoryStream>();
        _ = splitter.Write(plan, PdfSplitOutput.To(_ =>
        {
            files.Add(new MemoryStream());
            return files[^1];
        }));
        return [.. files.Select(file => new PdfReader().Open(file.ToArray()))];
    }
}
