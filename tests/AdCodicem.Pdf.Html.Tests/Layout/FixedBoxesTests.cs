using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>What stays at one place of each page.</summary>
public class FixedBoxesTests
{
    private static readonly PageSheet Sheet = SheetOf(100);

    private readonly BlockLayout _blocks = new(new PlainLines(), TestContext.Current.CancellationToken) { MostAgain = 105 };
    private readonly FixedBoxes _boxes = new();
    private readonly List<Box> _first = [];

    [Theory]
    [InlineData("<p id=a style='margin: 0; height: 150px'></p><div id=f style='position: fixed; bottom: 0; height: 10px'></div>", "a 0 100, f 90 10 | a 0 50, f 90 10")]
    [InlineData("<div id=f style='position: fixed; top: 5px'>f</div><p id=a style='break-before: right; margin: 0'>a</p><p id=b style='break-before: right; margin: 0'>b</p>", "a 0 20, f 5 20 | f 5 20 | b 0 20, f 5 20")]
    [InlineData("<p id=a style='margin: 0; height: 90px'>a<b id=f style='position: fixed; height: 50%'></b></p><p id=b style='margin: 0; height: 90px'></p>", "a 0 90, b 90 10, f 0 50 | b 0 80, f 0 50")]
    [InlineData("<div id=f style='position: fixed; height: 130px'></div><p id=a style='margin: 0'>a</p>", "a 0 20, f 0 130")]
    public void Each_page_has_the_fixed_boxes_those_before_them_in_the_document_too(string body, string expected) => PageBench.Say(body).Should().Be(expected);

    [Fact]
    public void A_fixed_box_goes_by_the_sheet_of_each_page()
    {
        var pages = new PageBench { HeightOf = static page => page.Number % 2 == 0 ? 60 : 100 }.PagesOf("<p style='height: 300px'></p><div id=f style='position: fixed; bottom: 0; height: 10px'></div>");

        pages.ConvertAll(static page => PageBench.PlacesIn(page.Fixed.Single().Boxes[0]).Single().Top).Should().Equal(90, 50, 90, 50);
        pages[2].Fixed[0].Should().BeSameAs(pages[0].Fixed[0], "the pages of one sheet share the drawing");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(4, 2)]
    [InlineData(5, 3)]
    [InlineData(int.MaxValue, 3)]
    public void One_of_a_section_is_on_the_pages_from_where_that_starts(int started, int count)
    {
        _boxes.Add(FixedOf(1), after: 0);
        _boxes.Add(FixedOf(1), after: 2);
        _boxes.Add(FixedOf(1), after: 4);

        // That with the head is on every page.
        On(started).Should().HaveCount(Math.Max(1, count));
        _first.Should().HaveCount(Math.Max(1, count));

        On(started);
        _first.Should().HaveCount(Math.Max(1, count), "each is told of once");
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(64, 64)]
    [InlineData(65, 65)]
    [InlineData(5000, 65)]
    public void Past_so_many_they_are_drawn_together(int count, int parts)
    {
        _boxes.Add(FixedOf(count), after: 0);

        var on = On(0);

        on.Should().HaveCount(parts);
        on.SelectMany(static part => part.Boxes).Select(static box => box.Fragment.Order).Should().BeInAscendingOrder().And.HaveCount(count);
    }

    /// <summary>Each section has one: the parts a page has do not grow with them, nor what is drawn again.</summary>
    [Fact]
    public void Those_of_many_sections_stay_few_parts()
    {
        var drawn = 0;
        var known = new HashSet<FixedPart>();

        for (var section = 1; section <= 3000; section++)
        {
            _boxes.Add(FixedOf(1), after: section);
            var on = On(section + 1);
            on.Count.Should().BeLessThan(FixedBoxes.MostApart + 13);
            on.Sum(static part => part.Boxes.Count).Should().Be(section);
            drawn += on.Where(known.Add).Sum(static part => part.Boxes.Count);
        }

        drawn.Should().BeLessThan(3000 * 13);
    }

    /// <summary>The first after those drawn apart is alone, until another comes.</summary>
    [Fact]
    public void Two_past_so_many_are_one_part()
    {
        for (var section = 1; section <= FixedBoxes.MostApart + 2; section++)
        {
            _boxes.Add(FixedOf(1), after: section);
            On(section + 1);
        }

        On(int.MaxValue).Should().HaveCount(FixedBoxes.MostApart + 1).And.Subject.Last().Boxes.Should().HaveCount(2);
    }

    [Fact]
    public void The_first_page_has_them_where_no_more_may_be_laid_out_again()
    {
        _boxes.Add(FixedOf(1), after: 0);

        _boxes.On(Sheet, isRightToLeft: false, started: 0, new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken) { MostAgain = -1 }, static _ => { }).Should().ContainSingle();
    }

    [Fact]
    public void Only_so_many_sheets_are_kept()
    {
        _boxes.Add(FixedOf(1), after: 0);
        var first = On(0)[0];

        for (var sheet = 1; sheet < FixedBoxes.MostSheets; sheet++)
        {
            On(0, SheetOf(100 + sheet));
        }

        On(0)[0].Should().BeSameAs(first);

        for (var sheet = 1; sheet <= FixedBoxes.MostSheets; sheet++)
        {
            On(0, SheetOf(200 + sheet));
        }

        On(0)[0].Should().NotBeSameAs(first);
    }

    /// <summary>One of every page, on sheets that are all unlike, would be laid out for each.</summary>
    [Fact]
    public void A_document_lays_out_so_many_again_then_has_them_where_they_were()
    {
        _boxes.Add(FixedOf(10), after: 0);
        IReadOnlyList<FixedPart> last = [];

        // Each is laid out twice, once to know how wide it is; the first sheet is not again.
        for (var sheet = 0; sheet < 12; sheet++)
        {
            last = On(0, SheetOf(100 + sheet));
        }

        _blocks.LaidOutAgain.Should().Be(120);
        _blocks.IsOverAgain.Should().BeTrue();
        On(0, SheetOf(10))[0].Should().BeSameAs(last[0]);
        On(0, SheetOf(103))[0].Should().NotBeSameAs(last[0], "it was laid out for that sheet");
    }

    private static PageSheet SheetOf(double width) => new(width, 100, default, default, default, PdfPageRotation.None);

    private IReadOnlyList<FixedPart> On(int started, PageSheet? sheet = null) => _boxes.On(sheet ?? Sheet, isRightToLeft: false, started, _blocks, box => _first.Add(box.Box));

    private static IReadOnlyList<FixedBox> FixedOf(int count)
    {
        var bench = new LayoutBench();
        bench.BodyOf(string.Concat(Enumerable.Repeat("<i style='position: fixed'>f</i>", count)));

        return bench.Fixed;
    }
}
