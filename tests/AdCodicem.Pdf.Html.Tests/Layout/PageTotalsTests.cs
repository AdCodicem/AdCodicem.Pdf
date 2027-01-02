using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Paint;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>The room kept for how many pages there are in the document and in each group, and when that is known.</summary>
public sealed class PageTotalsTests
{
    private readonly LayoutBench _bench = new();
    private readonly IElement _root = LayoutBench.Parse("<!doctype html><body><p>x");
    private readonly PageTotals _totals;

    public PageTotalsTests()
    {
        _bench.Build(_root);
        _totals = _bench.Totals();
    }

    [Fact]
    public void A_group_is_known_at_the_page_after_its_last_and_the_document_at_its_end()
    {
        Start(1);
        var all = Reserve("pages");
        Start(2, ("a", 2));
        var first = Reserve("-adcp-group-pages");
        Start(3, ("a", 2));
        Reserve("-adcp-group-pages").Should().BeSameAs(first);
        _totals.TakeEnded().Should().BeEmpty();
        Start(4, ("a", 4));
        var second = Reserve("-adcp-group-pages");

        _totals.TakeEnded().Should().Equal(new EndedTotal(first, 2));
        _totals.TakeEnded().Should().BeEmpty();
        _totals.End(5);
        _totals.TakeEnded().Should().Equal(new EndedTotal(all, 5), new EndedTotal(second, 2));
    }

    /// <summary>They are of one page both, and each has pages of its own.</summary>
    [Fact]
    public void Of_two_groups_that_start_on_a_page_the_outer_goes_on_when_the_inner_ends()
    {
        Start(1, ("a", 1), ("b", 1));
        var inner = Reserve("-adcp-group-pages");
        Start(2, ("a", 1));
        var outer = Reserve("-adcp-group-pages");
        outer.Should().NotBeSameAs(inner);
        _totals.TakeEnded().Should().Equal(new EndedTotal(inner, 1));
        Start(3, ("a", 1), ("b", 3));

        _totals.TakeEnded().Should().BeEmpty();
        Start(4);
        _totals.TakeEnded().Should().Equal(new EndedTotal(outer, 3));
    }

    /// <summary>A page that is in no group is in the document.</summary>
    [Fact]
    public void A_page_of_no_group_has_the_number_of_the_document()
    {
        Start(1);

        Reserve("-adcp-group-pages").Should().BeSameAs(Reserve("pages"));
    }

    /// <summary>A section is let go of though an element of it, which runs, asks.</summary>
    [Fact]
    public void The_element_that_asks_is_not_kept() => Reserve("pages").Reserved.Source.Element.Should().BeSameAs(_root);

    /// <summary>A run of thousands of groups holds the form of none that has ended.</summary>
    [Fact]
    public void A_form_that_is_drawn_is_let_go_of()
    {
        using var document = (GeneratedDocument)new PdfGenerator().Begin(new MemoryStream());
        document.AddPage(PdfPageSize.A4);
        var forms = new PageTotalForms(document);
        var ended = new EndedTotal(Reserve("pages"), 3);
        var laid = new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken).LayOut(ended.Total.Reserved, LayoutBench.Page).Fragment;
        var drawn = 0;
        forms.Of(new PageTotalFragment(ended.Total, laid));

        for (var time = 0; time < 2; time++)
        {
            forms.Fill([ended], Fill, TestContext.Current.CancellationToken);
        }

        drawn.Should().Be(1);

        FilledTotal Fill(EndedTotal total)
        {
            drawn++;
            return new FilledTotal(laid, LayoutUnit.Zero, Scale: 1);
        }
    }

    private void Start(int number, params (string Name, int First)[] groups) =>
        _totals.Start(new PageTraits(string.Empty, number, PageSide.Right, IsBlank: false, [.. groups.Select(group => new PageGroupPlace(group.Name, number - group.First + 1))]));

    private PageTotal Reserve(string counter)
    {
        var style = _bench.StyleOf($"content: counter({counter})");
        var box = new PageCounterBox(style, new BoxSource(_root.QuerySelector("p")!, string.Empty), (FunctionValue)style.Content.Content);

        return _totals.Reserve(box, _bench.Generated()).Total;
    }
}
