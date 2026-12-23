using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's first slice: a selection of pages, written as text or as a collection expression, and the pages it names in a document.
/// </summary>
public class PageSelectionTests
{
    private const string Plain = "<< /Type /Catalog /Pages 2 0 R >>";
    private const string Labeled = "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>";

    /// <summary>i, ii, iii, then 1, 2, A-1, A-2, then 1 again.</summary>
    private const string Labels = "<< /Nums [0 << /S /r >> 3 << /S /D >> 5 << /S /D /P (A-) >> 7 << /S /D >>] >>";

    [Theory]
    [InlineData("1", new[] { 0 })]
    [InlineData("007", new[] { 6 })]
    [InlineData("1-3", new[] { 0, 1, 2 })]
    [InlineData("3-1", new[] { 2, 1, 0 })]
    [InlineData("z", new[] { 9 })]
    [InlineData("r1,r10", new[] { 9, 0 })]
    [InlineData("8-z", new[] { 7, 8, 9 })]
    [InlineData("r3-r2", new[] { 7, 8 })]
    [InlineData("z-r3", new[] { 9, 8, 7 })]
    [InlineData("2-7:odd", new[] { 2, 4, 6 })]
    [InlineData("2-7:even", new[] { 1, 3, 5 })]
    [InlineData("z-1:even", new[] { 9, 7, 5, 3, 1 })]
    [InlineData("3:even,1", new[] { 0 })]
    [InlineData("1-5,!2-3", new[] { 0, 3, 4 })]
    [InlineData("1-4,!z,!1-z:odd", new[] { 1, 3 })]
    [InlineData("1-3,!2,2", new[] { 0, 2, 1 })]
    [InlineData("1,1-2,1", new[] { 0, 1 })]
    [InlineData("1,!1", new int[0])]
    public void A_text_names_pages_from_one_in_the_order_written(string text, int[] pages)
    {
        using var document = PageLabelTests.Open(10, Plain);

        Pages(PdfPageSelection.Parse(text), document).Should().Equal(pages);
    }

    [Fact]
    public void A_collection_expression_names_pages_as_C_sharp_counts_them()
    {
        using var document = PageLabelTests.Open(10, Plain);
        var parsed = PdfPageSelection.Parse("z");

        Pages([0..3, 5, ^1], document).Should().Equal(0, 1, 2, 5, 9);
        Pages([^3..], document).Should().Equal(7, 8, 9);
        Pages([0..^8, .. parsed, (PdfPageIndex)4], document).Should().Equal(0, 1, 9, 4);
        Pages([new PdfPageRange((PdfPageIndex)2, (PdfPageIndex)3), 3..3, 10..], document).Should().Equal([2, 3], "a range that is empty names no page");
        Pages([], document).Should().BeEmpty();
        Pages([default(PdfPageSelectionItem)], document).Should().Equal(0);
    }

    [Theory]
    [InlineData("label:ii", new[] { 1 })]
    [InlineData("label:ii..2", new[] { 1, 2, 3, 4 })]
    [InlineData("label:A-1..1", new[] { 5, 6, 7 })]
    [InlineData("label:1", new[] { 3 })]
    [InlineData("label:A-2..iii", new[] { 6, 5, 4, 3, 2 })]
    [InlineData("label:i..A-2:odd,!label:1", new[] { 0, 2, 4, 6 })]
    [InlineData(@"label:\i\i\i", new[] { 2 })]
    public void A_label_names_the_first_page_that_shows_it_and_a_run_goes_to_the_next_that_shows_the_other(string text, int[] pages)
    {
        using var document = PageLabelTests.Open(8, Labeled, Labels);

        Pages(PdfPageSelection.Parse(text), document).Should().Equal(pages);
    }

    [Fact]
    public void A_document_without_labels_shows_its_page_numbers()
    {
        using var document = PageLabelTests.Open(4, Plain);

        Pages(PdfPageSelection.Parse("label:2..3"), document).Should().Equal(1, 2);
    }

    [Fact]
    public void A_backslash_keeps_a_label_s_comma_its_dots_its_colon_and_itself()
    {
        using var document = PageLabelTests.Open(4, Labeled, @"<< /Nums [0 << /P (a,b) >> 1 << /P (a..b) >> 2 << /P (a:odd) >> 3 << /P (a\\) >>] >>");

        Pages(PdfPageSelection.Parse(@"label:a\\,label:a\:odd,label:a\..b,label:a\,b"), document).Should().Equal(3, 2, 1, 0);
        Pages(PdfPageSelection.Parse(@"label:a\\:even"), document).Should().Equal([3], "the backslash is escaped itself, so that the colon is not");
    }

    [Fact]
    public void A_label_cut_at_the_guard_is_found_as_it_is_shown()
    {
        // Letters: page 1 is A 30 times, shown 5 times.
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxPageLabelLength = 5 } };
        using var document = PageLabelTests.Open(2, options, Labeled, "<< /Nums [0 << /S /D >> 1 << /S /A /St 755 >>] >>");

        Pages(PdfPageSelection.Parse("label:AAAAA"), document).Should().Equal(1);
    }

    [Theory]
    [InlineData("11", "The selection names page 11, past the last page, 10.*")]
    [InlineData("1-2147483647", "The selection names page 2147483647, past the last page, 10.*")]
    [InlineData("r11", "The selection names page 11 from the end, and the document has 10 pages.*")]
    [InlineData("1,!11", "The selection names page 11, past the last page, 10.*")]
    [InlineData("r2147483647", "The selection names page 2147483647 from the end, and the document has 10 pages.*")]
    public void A_page_the_document_lacks_is_refused(string text, string message)
    {
        using var document = PageLabelTests.Open(10, Plain);

        FluentActions.Invoking(() => PdfPageSelection.Parse(text).Resolve(document)).Should().Throw<ArgumentOutOfRangeException>().WithMessage(message).WithParameterName("document");
    }

    [Fact]
    public void A_range_the_document_lacks_is_refused_as_C_sharp_refuses_it()
    {
        using var one = PageLabelTests.Open(1, Plain);
        using var none = PageLabelTests.Open(0, Plain);

        foreach (var range in (Range[])[0..2, 1..0, ^2.., 2..])
        {
            FluentActions.Invoking(() => PdfPageSelection.Create(range).Resolve(one)).Should().Throw<ArgumentOutOfRangeException>()
                .WithMessage($"The selection names the pages {range}, counted from 0, and the document has 1 page.*");
        }

        FluentActions.Invoking(() => PdfPageSelection.Create(^0).Resolve(one)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfPageSelection.Create(0..1).Resolve(none)).Should().Throw<ArgumentOutOfRangeException>().WithMessage("*has 0 pages.*");
        FluentActions.Invoking(() => PdfPageSelection.Create(^1).Resolve(none)).Should().Throw<ArgumentOutOfRangeException>().WithMessage("The selection names a page, z, and the document has none.*");
        FluentActions.Invoking(() => PdfPageSelection.Create(-1)).Should().Throw<ArgumentOutOfRangeException>();
        Pages(PdfPageSelection.Create(..), none).Should().BeEmpty();
    }

    [Fact]
    public void A_label_no_page_shows_is_refused_by_the_text_it_stands_for()
    {
        using var document = PageLabelTests.Open(8, Labeled, Labels);

        foreach (var text in (string[])[@"label:x\,y", @"label:i..x\,y"])
        {
            FluentActions.Invoking(() => PdfPageSelection.Parse(text).Resolve(document)).Should().Throw<ArgumentException>()
                .WithMessage("The selection names the label 'x,y', which no page of the document shows.*").WithParameterName("document");
        }

        FluentActions.Invoking(() => PdfPageSelection.Parse("1").Resolve(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void A_page_taken_out_and_named_again_many_times_keeps_its_last_place()
    {
        using var document = PageLabelTests.Open(3, Plain);
        var text = "1-3" + string.Concat(Enumerable.Repeat(",!1,1,!3-2,2-3", 50));

        var pages = PdfPageSelection.Parse(text).Resolve(document, out var repeated);

        pages.Select(page => (int)page).Should().Equal(0, 1, 2);
        repeated.Should().BeNull();
    }

    [Fact]
    public void A_page_never_taken_out_keeps_its_place_while_another_comes_and_goes()
    {
        using var document = PageLabelTests.Open(3, Plain);

        Pages(PdfPageSelection.Parse("1-3" + string.Concat(Enumerable.Repeat(",!1,1", 50))), document).Should().Equal(1, 2, 0);
    }

    [Fact]
    public void Pages_taken_out_and_named_again_hold_no_more_memory()
    {
        using var document = PageLabelTests.Open(1_000, Plain);
        var selection = PdfPageSelection.Parse("1-z" + string.Concat(Enumerable.Repeat(",!1-z,1-z", 1_000)));
        _ = selection.Resolve(document);

        Allocated(() => selection.Resolve(document)).Should().BeLessThan(100_000, "a million pages are named, a thousand at once");
    }

    [Fact]
    public void No_text_is_made_for_a_label_of_another_length()
    {
        // The labels are b10000 to b29998, then the one sought, one character shorter.
        using var document = PageLabelTests.Open(20_000, Labeled, "<< /Nums [0 << /S /D /P (b) /St 10000 >> 19999 << /P (aaaaa) >>] >>");
        var selection = PdfPageSelection.Parse("label:aaaaa");
        Pages(selection, document).Should().Equal(19_999);

        Allocated(() => selection.Resolve(document)).Should().BeLessThan(300_000);
    }

    [Fact]
    public void A_label_cut_before_a_surrogate_pair_is_found_as_it_is_shown()
    {
        // The label is abcd and an emoji, which the guard, at 5, would cut in two.
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxPageLabelLength = 5 } };
        using var document = PageLabelTests.Open(1, options, Labeled, "<< /Nums [0 << /P <FEFF0061006200630064D83DDE00> >>] >>");
        document.Pages.Labels.GetLabel((PdfPageIndex)0).Should().Be("abcd");

        Pages(PdfPageSelection.Parse("label:abcd"), document).Should().Equal(0);
    }

    [Fact]
    public void Labels_named_again_and_again_are_looked_for_once()
    {
        // Each of the labels named is the last page's: looked for by each item, they would cost the pages times the items.
        using var document = PageLabelTests.Open(20_000, Labeled, "<< /Nums [0 << /P (b) >> 19999 << /P (a) >>] >>");
        var selection = PdfPageSelection.Parse(string.Join(',', Enumerable.Repeat("label:a", 8_000)));
        _ = document.Pages.Labels;
        _ = selection.Resolve(document);

        Allocated(() => selection.Resolve(document)).Should().BeLessThan(5_000_000);
    }

    [Theory]
    [InlineData("1-3,2", 1)]
    [InlineData("3,2,1,2,3", 2)]
    [InlineData("1-3", null)]
    [InlineData("1-3,!2,2", null)]
    [InlineData("1-3,2,!2", null)]
    [InlineData("1-3,2,!2,2", null)]
    public void A_page_named_twice_is_given_once_and_told(string text, int? repeated)
    {
        using var document = PageLabelTests.Open(5, Plain);

        _ = PdfPageSelection.Parse(text).Resolve(document, out var page);

        ((int?)page).Should().Be(repeated);
    }

    [Theory]
    [InlineData("", 0, "a page is expected*")]
    [InlineData(",", 0, "a page is expected*")]
    [InlineData("1,", 2, "a page is expected*")]
    [InlineData("1,,2", 2, "a page is expected*")]
    [InlineData("1, 2", 2, "a page is expected*")]
    [InlineData("0", 0, "a page is expected*")]
    [InlineData("r0", 0, "a page is expected*")]
    [InlineData("r", 0, "a page is expected*")]
    [InlineData("1-", 2, "a page is expected*")]
    [InlineData("-1", 0, "a page is expected*")]
    [InlineData("Z", 0, "a page is expected*")]
    [InlineData("1,title:Annexes", 2, "a page is expected*")]
    [InlineData("1,!", 3, "a page is expected*")]
    [InlineData("1,!!2", 3, "a page is expected*")]
    [InlineData("1,2147483648", 2, "a page number is at most 2147483647.")]
    [InlineData("r99999999999999999999999999", 0, "a page number is at most 2147483647.")]
    [InlineData("!1", 0, "an exclusion*cannot come first*")]
    [InlineData("1-2-3", 3, "a comma, :odd, :even or the end is expected here.")]
    [InlineData("1:Odd", 1, "a comma, :odd, :even or the end is expected here.")]
    [InlineData("12 ", 2, "a comma, :odd, :even or the end is expected here.")]
    [InlineData("zz", 1, "a comma, :odd, :even or the end is expected here.")]
    [InlineData("label:", 6, "a label is expected.")]
    [InlineData("1,label::odd", 8, "a label is expected.")]
    [InlineData("label:..iv", 6, "a label is expected.")]
    [InlineData("label:iv..", 10, "the run's last label is expected.")]
    [InlineData(@"label:iv\", 9, "a backslash*none follows.")]
    public void A_text_that_is_no_selection_is_refused_where_it_stops_being_one(string text, int position, string message)
    {
        PdfPageSelection.TryParse(text, out var selection, out var error).Should().BeFalse();

        selection.Should().BeNull();
        error!.Position.Should().Be(position);
        error.Message.Should().Match(message);
        PdfPageSelection.TryParse(text, out _).Should().BeFalse();
        FluentActions.Invoking(() => PdfPageSelection.Parse(text)).Should().Throw<PdfPageSelectionException>()
            .WithMessage(string.Create(CultureInfo.InvariantCulture, $"The page selection is wrong at position {position}: {error.Message}")).Which.Error.Should().Be(error);
    }

    [Fact]
    public void A_null_text_is_refused()
    {
        FluentActions.Invoking(() => PdfPageSelection.TryParse(null!, out _)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfPageSelection.Parse(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfPageSelectionException(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void A_text_is_read_up_to_its_bounds_and_refused_past_them()
    {
        var most = string.Join(',', Enumerable.Repeat("1", PdfPageSelection.MaxItems));
        PdfPageSelection.Parse(most).Items.Should().HaveCount(PdfPageSelection.MaxItems);
        PdfPageSelection.TryParse(most + ",1", out _, out var items).Should().BeFalse();
        items!.Position.Should().Be(most.Length + 1);
        items.Message.Should().Be("a selection's text holds at most 10000 items.");

        var longest = "label:" + new string('a', PdfPageSelection.MaxTextLength - 6);
        PdfPageSelection.TryParse(longest, out _).Should().BeTrue();
        PdfPageSelection.TryParse(longest + "a", out _, out var length).Should().BeFalse();
        length.Should().Be(new PdfPageSelectionError(PdfPageSelection.MaxTextLength, "a selection's text is at most 65536 characters."));
    }

    [Fact]
    public void A_selection_is_compared_by_its_items_and_written_as_its_text()
    {
        const string text = @"3-1,r2,z,2-z:odd,!label:i\,..iv:even,!7";
        var selection = PdfPageSelection.Parse(text);

        selection.ToString().Should().Be(text);
        PdfPageSelection.Parse("001-1").ToString().Should().Be("1");
        PdfPageSelection.Create(0..3, 5, ^1, 2..^0).ToString().Should().Be("0..3,6,z,2..^0");
        selection.Equals(PdfPageSelection.Parse(text)).Should().BeTrue();
        selection.GetHashCode().Should().Be(PdfPageSelection.Parse(text).GetHashCode());
        selection.Equals((object)PdfPageSelection.Parse("1")).Should().BeFalse();
        selection.Equals((object)text).Should().BeFalse();
        selection.Items.Should().HaveCount(6);
        PdfPageSelection spread = [.. selection];
        spread.Equals(selection).Should().BeTrue();
        spread.Equals(null).Should().BeFalse();
    }

    private static long Allocated(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    internal static int[] Pages(PdfPageSelection selection, PdfDocument document) => [.. selection.Resolve(document).Select(page => (int)page)];
}
