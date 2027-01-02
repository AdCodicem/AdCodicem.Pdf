using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Style;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>What the pagination is given for each page of a document.</summary>
public sealed class DocumentPagesTests
{
    [Fact]
    public void Each_page_has_its_sheet_and_its_margins()
    {
        var pages = new PageStyleBench(
            """
            @page { size: 800px 1000px; margin: 100px; @top-left { content: "a"; width: 10vw } }
            @page :left { size: 1000px 800px; @top-right { content: "b"; width: 10vw } }
            """).Pages;
        var left = PageStyleBench.First with { Number = 2, Side = PageSide.Left };

        pages.Of(PageStyleBench.First).Content.Should().Be(new PageArea(100, 100, 600, 800));
        pages.Of(left).Content.Should().Be(new PageArea(100, 100, 800, 600));
        pages.Of(left with { Number = 4 }).Should().BeSameAs(pages.Of(left));

        // A share of the page is one of the first page's area, whichever page the margins are of.
        pages.MarginBoxesOf(left, new NoText()).Select(box => (box.Box, box.BorderBox)).Should().Equal(
            (PageMarginBox.TopLeft, new PageArea(100, 0, 60, 100)), (PageMarginBox.TopRight, new PageArea(840, 0, 60, 100)));
        pages.MarginBoxesOf(PageStyleBench.First, new NoText()).Should().ContainSingle();
    }

    [Fact]
    public void Each_page_has_its_style_and_those_of_its_margins()
    {
        var pages = new PageStyleBench("@page { margin: 50px; counter-increment: c 2; @top-left { content: 'a' } }").Pages;

        var (context, boxes) = pages.StylesOf(PageStyleBench.First);

        context.ValueOf("counter-increment").Should().Be("c 2");
        boxes.Select(box => box.Box).Should().Equal(PageMarginBox.TopLeft);
    }

    /// <summary>What a page has is not what the one before it had.</summary>
    [Fact]
    public void The_margins_of_a_page_are_its_own()
    {
        var pages = new PageStyleBench("@page :left { @top-left { content: 'a' } } @page :right { @top-right { content: 'b' } } @page { @top-center { content: 'c' } }").Pages;
        var left = PageStyleBench.First with { Number = 2, Side = PageSide.Left };
        List<PlacedMarginBox> Of(PageTraits page) => pages.MarginBoxesOf(page, new NoText());

        var first = Of(left);
        first.Select(box => box.Box).Should().Equal(PageMarginBox.TopLeft, PageMarginBox.TopCenter);
        Of(PageStyleBench.First).Select(box => box.Box).Should().Equal(PageMarginBox.TopCenter, PageMarginBox.TopRight);
        var again = Of(left with { Number = 4 });
        again.Select(box => box.Box).Should().Equal(PageMarginBox.TopLeft, PageMarginBox.TopCenter);
        again[0].Style.Should().BeSameAs(first[0].Style);
    }

    /// <summary>A document may have a hundred thousand pages: nothing is kept of one that is let go, and those with the same rules have one style.</summary>
    [Fact]
    public void Nothing_is_kept_of_a_page_that_is_let_go()
    {
        var pages = new PageStyleBench("@page { margin: 50px }").Pages;
        var page = Ask();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        page.IsAlive.Should().BeFalse();
        GC.KeepAlive(pages);

        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference Ask()
        {
            var traits = PageStyleBench.First with { Number = 2 };
            pages.Of(traits);

            return new WeakReference(traits);
        }
    }

    /// <summary>The boxes may wait for the count of the pages: they are then asked for once every sheet was, past the limit of steps or not.</summary>
    [Fact]
    public void The_margins_of_a_page_are_those_of_its_sheet_however_late_they_are_asked_for()
    {
        var options = PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapSelectorMatchingSteps(10)).Build();
        var pages = new PageStyleBench("@page { size: 400px; margin: 50px; @top-left { content: 'a' } }", options: options).Pages;
        var traits = Enumerable.Range(1, 3).Select(number => PageStyleBench.First with { Number = number }).ToArray();
        var widths = traits.Select(page => pages.Of(page).Width).ToArray();

        widths[0].Should().Be(400);
        widths[2].Should().NotBe(400);
        traits.Select(page => pages.MarginBoxesOf(page, new NoText()).Count).Should().Equal(widths.Select(width => width == 400 ? 1 : 0));
        traits.Select(page => pages.Of(page).Width).Should().Equal(widths);
    }

    [Fact]
    public void Margins_may_be_asked_for_first() =>
        new PageStyleBench("@page { @top-left { content: 'a' } }").Pages.MarginBoxesOf(PageStyleBench.First, new NoText()).Should().ContainSingle();

    [Fact]
    public void What_is_wrong_with_a_page_is_said_once_for_all_that_have_it()
    {
        var bench = new PageStyleBench("@page { margin: 5000px }");

        for (var number = 1; number <= 10; number++)
        {
            bench.Pages.Of(PageStyleBench.First with { Number = number });
        }

        bench.Findings.All.Should().ContainSingle();
    }

    private sealed class NoText : IPageMarginContents
    {
        public (double Least, double Most) WidthsOf(in PageMarginStyle box) => (0, 0);

        public double HeightOf(in PageMarginStyle box, double width) => 0;
    }
}
