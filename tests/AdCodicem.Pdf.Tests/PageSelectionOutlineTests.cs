using System.Diagnostics;
using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using NSubstitute;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <c>outline:</c> names in a <see cref="PdfPageSelection"/>: the pages of a bookmark, up to the next one of its level.</summary>
public class PageSelectionOutlineTests
{
    /// <summary>Ten pages: a cover without a bookmark, two parts, and what follows them.</summary>
    private static readonly Bookmark[] CaseFile =
    [
        new(1, "Annexes", 2),
        new(2, "Exhibit 1", 2),
        new(3, "Cover", 2),
        new(2, "Exhibit 2", 4),
        new(1, "Terms, conditions", 6),
        new(2, "Exhibit 3", 7),
        new(2, "A/B", 8),
        new(1, "Nowhere", null),
        new(2, "Exhibit 1", 9),
        new(1, "Annexes", 9),
        new(2, "Second", 9),
        new(1, "Table:odd", 9),
        new(1, "Early", 1),
    ];

    [Theory]
    [InlineData("outline:Early", new[] { 1 })]
    [InlineData("outline:Annexes", new[] { 2, 3, 4, 5 })]
    [InlineData("outline:Annexes/Exhibit 1", new[] { 2, 3 })]
    [InlineData("outline:Annexes/Exhibit 1/Cover", new[] { 2, 3, 4, 5, 6, 7, 8, 9 })]
    [InlineData("outline:Annexes/Exhibit 2", new[] { 4, 5, 6 })]
    [InlineData("outline:Annexes/Second", new[] { 9 })]
    [InlineData(@"outline:Annexes/Exhibit 2,!outline:Terms\, conditions", new[] { 4, 5 })]
    [InlineData(@"outline:Terms\, conditions", new[] { 6, 7, 8 })]
    [InlineData(@"outline:Terms\, conditions/A\/B", new[] { 8 })]
    [InlineData("outline:Nowhere/Exhibit 1", new[] { 9 })]
    [InlineData(@"outline:Table\:odd", new[] { 9 })]
    [InlineData("outline:Annexes:odd", new[] { 2, 4 })]
    [InlineData("1-z,!outline:Annexes", new[] { 0, 1, 6, 7, 8, 9 })]
    [InlineData("outline:Annexes/Exhibit 2,1,outline:Early", new[] { 4, 5, 6, 0, 1 })]
    public void A_bookmark_names_its_pages_to_the_next_one_of_its_level(string text, int[] pages)
    {
        using var document = Open(10, CaseFile);
        var selection = PdfPageSelection.Parse(text);

        PageSelectionTests.Pages(selection, document).Should().Equal(pages);
        selection.ToString().Should().Be(text);
        PdfPageSelection.Parse(selection.ToString()).Should().Be(selection);
    }

    [Fact]
    public void A_bookmark_whose_view_is_an_object_of_its_own_names_its_pages()
    {
        using var document = PdfSplitterTests.Document(3, "/Outlines << /First 90 0 R >>",
            (90, "<< /Title (A) /Next 91 0 R /Dest [10 0 R 92 0 R] >>"), (91, "<< /Title (B) /Dest [12 0 R /XYZ 93 0 R 93 0 R 93 0 R] >>"), (92, "/Fit"), (93, "0"));

        PageSelectionTests.Pages(PdfPageSelection.Parse("outline:B"), document).Should().Equal(1, 2);
    }

    [Theory]
    [InlineData("outline:Annexes/Third", "which the document's outline does not hold")]
    [InlineData("outline:annexes", "which the document's outline does not hold")]
    [InlineData("outline:Exhibit 1", "which the document's outline does not hold")]
    [InlineData("outline:Annexes/Exhibit 1/Cover/Deeper", "which the document's outline does not hold")]
    [InlineData("outline:Nowhere", "which leads to no page of the document")]
    public void A_bookmark_the_document_lacks_or_that_leads_nowhere_is_refused(string text, string reason)
    {
        using var document = Open(10, CaseFile);

        FluentActions.Invoking(() => PdfPageSelection.Parse(text).Resolve(document)).Should().Throw<ArgumentException>()
            .WithMessage($"The selection names the bookmark '{text["outline:".Length..]}', {reason}.*").WithParameterName("document");
    }

    [Theory]
    [InlineData("outline:", 8, "a bookmark's title is expected.")]
    [InlineData("1,outline::odd", 10, "a bookmark's title is expected.")]
    [InlineData("outline:/a", 8, "a bookmark's title is expected.")]
    [InlineData("outline:a//b", 10, "a bookmark's title is expected.")]
    [InlineData("outline:a/", 10, "a bookmark's title is expected.")]
    [InlineData(@"outline:a\", 10, "a backslash*none follows.")]
    public void A_path_without_a_title_is_an_error_where_it_is_missing(string text, int position, string message)
    {
        PdfPageSelection.TryParse(text, out _, out var error).Should().BeFalse();

        error!.Position.Should().Be(position);
        error.Message.Should().Match(message);
    }

    [Fact]
    public void The_next_bookmark_is_the_next_by_its_page_whatever_the_order_of_the_outline()
    {
        using var document = Open(10, [new(1, "e", 8), new(1, "d", 6), new(1, "c", 4), new(1, "b", 2), new(1, "a", 0)]);

        PageSelectionTests.Pages(PdfPageSelection.Parse("outline:a"), document).Should().Equal(0, 1);
        PageSelectionTests.Pages(PdfPageSelection.Parse("outline:d"), document).Should().Equal(6, 7);
        PageSelectionTests.Pages(PdfPageSelection.Parse("outline:e"), document).Should().Equal(8, 9);
    }

    [Fact]
    public void A_bookmark_to_a_page_the_document_lacks_leads_to_no_page_and_ends_none()
    {
        // As an outline the caller made may hold, a destination being a page number until it is written.
        var document = Substitute.For<IPdfDocument>();
        _ = document.Pages.Count.Returns(3);
        _ = document.Outline.Returns(new PdfOutline([To("in", 1), To("past", 3), To("far", 7), To("before", -1)]));

        PdfPageSelection.Parse("outline:in").Resolve(document).Select(page => (int)page).Should().Equal(1, 2);

        foreach (var title in new[] { "past", "before" })
        {
            FluentActions.Invoking(() => PdfPageSelection.Parse("outline:" + title).Resolve(document)).Should().Throw<ArgumentException>()
                .WithMessage("*leads to no page of the document.*");
        }

        static PdfOutlineItem To(string title, int page) => new(title, new PdfPageTarget(new PdfDestination(PdfPageIndex.CreateUnchecked(page))));
    }

    [Fact]
    public void A_named_destination_and_an_action_lead_a_bookmark_as_a_page_does()
    {
        using var document = PageLabelTests.Open(
            4,
            "<< /Type /Catalog /Pages 2 0 R /Dests << /Two [9 0 R /Fit] >> /Outlines 4 0 R >>",
            "<< /First 5 0 R /Last 6 0 R >>",
            "<< /Title (Named) /Dest /Two /Next 6 0 R >>",
            "<< /Title (Action) /A << /S /GoTo /D [10 0 R /Fit] >> >>",
            "<< >>");

        PageSelectionTests.Pages(PdfPageSelection.Parse("outline:Named"), document).Should().Equal(1);
        PageSelectionTests.Pages(PdfPageSelection.Parse("outline:Action"), document).Should().Equal(2, 3);
    }

    [Fact]
    public void Bookmarks_named_many_times_or_nested_deep_are_looked_for_in_one_walk()
    {
        using var document = Open(2, [.. Enumerable.Range(1, 20_000).Select(level => new Bookmark(level, "a", 1))]);
        var many = PdfPageSelection.Parse(string.Join(',', Enumerable.Repeat("outline:a/a", 5_000)));
        var deep = PdfPageSelection.Parse("outline:a" + string.Concat(Enumerable.Repeat("/a", 19_999)));
        _ = document.Outline;
        _ = many.Resolve(document);
        var before = GC.GetAllocatedBytesForCurrentThread();

        _ = many.Resolve(document, out var repeated);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(10_000_000);
        repeated.Should().Be((PdfPageIndex)1);
        PageSelectionTests.Pages(deep, document).Should().Equal(1);
    }

    [Fact]
    public void The_bookmarks_of_the_top_level_cover_a_real_document_from_the_first_one_on()
    {
        var covered = 0;

        // Encrypted documents wait for M16, which reads what their encryption hides.
        foreach (var path in Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Features.Contains("outlines")))
        {
            using var document = new PdfReader().Open(Corpus.Read(path));

            if (document.Outline.Items is not { Count: > 0 } items)
            {
                continue;
            }

            var pages = new HashSet<int>();
            var titles = new HashSet<string>(StringComparer.Ordinal);

            foreach (var item in items.Where(item => item.Title.Length > 0 && titles.Add(item.Title)))
            {
                var text = "outline:" + string.Concat(item.Title.Select(character => @"\" + character));

                try
                {
                    var named = PageSelectionTests.Pages(PdfPageSelection.Parse(text), document);
                    named.Should().Equal(Enumerable.Range(named[0], named.Length), $"{path}: {item.Title}");
                    pages.UnionWith(named);
                }
                catch (ArgumentException refused)
                {
                    refused.Message.Should().Contain("which leads to no page of the document", path);
                }
            }

            if (pages.Count > 0 && titles.Count == items.Count)
            {
                pages.Order().Should().Equal(Enumerable.Range(pages.Min(), document.Pages.Count - pages.Min()), path);
                covered++;
            }
        }

        covered.Should().BeGreaterThan(10);
    }

    /// <summary>A document of <paramref name="pages"/> pages whose outline holds <paramref name="bookmarks"/>, in order, each under the last one a level up.</summary>
    private static PdfDocument Open(int pages, Bookmark[] bookmarks)
    {
        // Objects: the catalog, the page tree, an empty one, the outline (4), the bookmarks from 5, then the pages.
        var firstPage = bookmarks.Length + 5;
        var next = new int[bookmarks.Length];
        var firstBelow = new int[bookmarks.Length + 1];
        var last = new List<int>();

        for (var at = 0; at < bookmarks.Length; at++)
        {
            var level = bookmarks[at].Level;

            if (last.Count >= level)
            {
                next[last[level - 1]] = at + 5;
                last.RemoveRange(level - 1, last.Count - level + 1);
            }
            else
            {
                firstBelow[level == 1 ? 0 : last[level - 2] + 1] = at + 5;
            }

            last.Add(at);
        }

        var bodies = bookmarks.Select((bookmark, at) => string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Title ({bookmark.Title}) {(bookmark.Page is { } page ? $"/Dest [{firstPage + page} 0 R /Fit]" : "")} {Link("Next", next[at])} {Link("First", firstBelow[at + 1])} >>"));
        return PageLabelTests.Open(pages, ["<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>", $"<< {Link("First", firstBelow[0])} >>", .. bodies]);

        static string Link(string key, int number) => number == 0 ? string.Empty : $"/{key} {number} 0 R";
    }

    private sealed record Bookmark(int Level, string Title, int? Page);

    /// <summary>What a selection must take little time for, whatever the machine: run apart (<see cref="TimingCollection"/>).</summary>
    [Collection(TimingCollection.Name)]
    [Trait("Category", "timing")]
    public class Time
    {
        [Fact]
        public void A_long_title_many_bookmarks_share_is_looked_for_once()
        {
            // One title the reader keeps once: compared for each bookmark, it would be thirteen billion characters read.
            var title = new string('t', 65_000);
            var document = Substitute.For<IPdfDocument>();
            _ = document.Pages.Count.Returns(3);
            _ = document.Outline.Returns(new PdfOutline(Enumerable.Range(0, 200_000).Select(_ => new PdfOutlineItem(title))));
            var selection = PdfPageSelection.Parse("outline:" + new string('t', 64_999) + "u");
            var started = Stopwatch.GetTimestamp();

            FluentActions.Invoking(() => selection.Resolve(document)).Should().Throw<ArgumentException>();

            Stopwatch.GetElapsedTime(started).Should().BeLessThan(TimeSpan.FromSeconds(1));
        }
    }
}
