using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Style;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>The sheet of a page and where its content goes (CSS Paged Media 3, sections 3 and 7).</summary>
public sealed class PageSheetTests
{
    private const double PixelsPerMillimeter = 96 / 25.4;

    private static PageSheet Of(string declarations, string root = "") => new PageStyleBench($"@page {{ {declarations} }}", root).SheetOf();

    private static string Write(PageArea area) => string.Create(CultureInfo.InvariantCulture, $"{area.Left:0.##} {area.Top:0.##} {area.Width:0.##} {area.Height:0.##}");

    [Theory]
    [InlineData("A5", 148, 210)]
    [InlineData("A4", 210, 297)]
    [InlineData("a4", 210, 297)]
    [InlineData("A3", 297, 420)]
    [InlineData("B5", 176, 250)]
    [InlineData("B4", 250, 353)]
    [InlineData("JIS-B5", 182, 257)]
    [InlineData("JIS-B4", 257, 364)]
    [InlineData("letter", 215.9, 279.4)]
    [InlineData("legal", 215.9, 355.6)]
    [InlineData("ledger", 279.4, 431.8)]
    [InlineData("A4 portrait", 210, 297)]
    [InlineData("A4 landscape", 297, 210)]
    [InlineData("landscape A4", 297, 210)]
    [InlineData("10cm", 100, 100)]
    [InlineData("10cm 20cm", 100, 200)]
    [InlineData("calc(5cm + 50mm) 20cm", 100, 200)]
    public void Size_gives_the_sheet(string size, double width, double height)
    {
        var page = Of($"size: {size}");

        page.Width.Should().BeApproximately(width * PixelsPerMillimeter, 1e-3);
        page.Height.Should().BeApproximately(height * PixelsPerMillimeter, 1e-3);
    }

    /// <summary>The sheet of the options is that of <c>auto</c>, which a word alone turns.</summary>
    [Theory]
    [InlineData("auto", 300, 200)]
    [InlineData("portrait", 200, 300)]
    [InlineData("landscape", 300, 200)]
    public void The_sheet_of_the_options_holds_until_size_says_otherwise(string size, double width, double height)
    {
        var options = PdfRenderOptions.CreateBuilder().OnPagesOf(new PdfPageSize(300, 200)).KeepMargins(10).Build();
        var page = new PageStyleBench($"@page {{ size: {size} }}", options: options).SheetOf();

        (page.Width * 0.75).Should().BeApproximately(width, 1e-9);
        (page.Height * 0.75).Should().BeApproximately(height, 1e-9);
        page.Margins.Top.Should().BeApproximately(40 / 3.0, 0.02);
    }

    [Theory]
    [InlineData("size: 20em 30em; margin: 1em", "font-size: 10px", "10 10 180 280")]
    [InlineData("font-size: 2em; size: 20em 30em; margin: 1em", "font-size: 10px", "20 20 360 560")]
    [InlineData("size: 20rem 30rem; margin: 0", "font-size: 10px", "0 0 200 300")]
    [InlineData("size: var(--w) 300px; margin: var(--m)", "--w: 200px; --m: 7px", "7 7 186 286")]
    public void Lengths_are_those_of_the_page_whose_font_is_from_the_root(string declarations, string root, string content) =>
        Write(Of(declarations, root).Content).Should().Be(content);

    /// <summary>What Chromium 159 and WeasyPrint 70 print, on a sheet of 800 by 1000 CSS pixels.</summary>
    [Theory]
    [InlineData("margin: 50px", "50 50 700 900")]
    [InlineData("margin: 10% 5%", "40 100 720 800")]
    [InlineData("margin: calc(10% + 1px)", "81 101 638 798")]
    [InlineData("margin: auto", "0 0 800 1000")]
    [InlineData("margin: auto; width: 400px; height: 500px", "200 250 400 500")]
    [InlineData("margin: 50px auto 50px 50px; width: 300px", "50 50 300 900")]
    [InlineData("margin: 50px 50px 50px auto; width: 300px", "450 50 300 900")]
    [InlineData("margin: auto; width: 900px", "-50 0 900 1000")]
    [InlineData("margin: auto; width: 50%; height: 50%", "200 250 400 500")]
    [InlineData("margin: -50px", "-50 -50 900 1100")]
    [InlineData("margin: 50px; border: 10px solid; padding: 20px", "80 80 640 840")]
    [InlineData("margin: 0; padding: 10%", "80 100 640 800")]
    [InlineData("margin: auto; width: 400px; padding: 50px; box-sizing: border-box", "250 50 300 900")]
    [InlineData("margin: auto; width: 900px; height: 500px; max-width: 300px; min-height: 600px", "250 200 300 600")]
    [InlineData("margin: auto; max-width: 300px; max-height: 100px; min-height: 200px", "250 400 300 200")]
    [InlineData("margin: 10px; width: max-content; height: min-content", "10 10 780 980")]
    public void The_content_is_what_the_margins_leave(string declarations, string content)
    {
        var page = Of($"size: 800px 1000px; {declarations}");

        Write(page.Content).Should().Be(content);
        (page.Width, page.Height).Should().Be((800, 1000));
    }

    /// <summary>Where nothing is left to <c>auto</c>, the sheet is what the page comes to rather than a margin being lost (section 3).</summary>
    [Theory]
    [InlineData("margin: 50px; width: 400px; height: 500px", "500 600")]
    [InlineData("margin: 50px; width: 300px", "400 1000")]
    [InlineData("margin: 50px; width: 900px; padding: 10px; border: 1px solid", "1022 1000")]
    [InlineData("margin: 50px; max-width: 300px", "400 1000")]
    public void The_sheet_gives_way_to_what_is_asked_for(string declarations, string sheet)
    {
        var page = Of($"size: 800px 1000px; {declarations}");

        string.Create(CultureInfo.InvariantCulture, $"{page.Width:0.##} {page.Height:0.##}").Should().Be(sheet);
        (page.Content.Left + page.Content.Width + page.Margins.Right + page.Border.Right + page.Padding.Right).Should().BeApproximately(page.Width, 1e-6);
    }

    [Theory]
    [InlineData("upright", 0)]
    [InlineData("rotate-left", 270)]
    [InlineData("rotate-right", 90)]
    public void Orientation_turns_a_page_that_is_laid_out_as_it_was(string orientation, int degrees)
    {
        var page = Of($"size: 800px 1000px; margin: 10px; page-orientation: {orientation}");

        page.Rotation.Value.Should().Be(degrees);
        Write(page.Content).Should().Be("10 10 780 980");
    }

    /// <summary>A page whose own margins leave no room keeps its sheet: nothing says what it is (section 3), and Chromium takes its own page, sheet and all.</summary>
    [Theory]
    [InlineData("margin: 500px")]
    [InlineData("margin: 0 500px")]
    [InlineData("margin: 1e300%")]
    [InlineData("margin: 0; padding: 1e300%")]
    [InlineData("margin: 0 0 0 30000px; width: 300px")]
    [InlineData("margin: 30000px 0 0 0; height: 300px")]
    [InlineData("margin: 500px 0")]
    [InlineData("margin: 0 399.8px")]
    [InlineData("margin: 499.8px 0")]
    [InlineData("margin: 0; padding: 500px")]
    [InlineData("margin: auto; width: 0")]
    [InlineData("margin: auto; height: 0")]
    [InlineData("margin: -100px; width: 190px")]
    [InlineData("margin: -1e300%")]
    [InlineData("margin: 0 0 -1e30px")]
    [InlineData("margin: 0 -18403px 0 0")]
    public void A_page_without_room_has_the_margins_of_the_options_and_is_reported(string declarations)
    {
        var bench = new PageStyleBench($"@page {{ margin: 1px }}\n@page :first {{ size: 800px 1000px; border: 1px solid; {declarations}; page-orientation: rotate-left }}");
        var page = bench.SheetOf();

        (page.Width, page.Height, page.Border, page.Padding, page.Rotation.Value).Should().Be((800, 1000, default, default, 270));
        page.Margins.Left.Should().BeApproximately(20 * PixelsPerMillimeter, 1e-3);
        ShouldReport(bench, "no room", 2);
    }

    /// <summary>A label is given a size and no margin: those of the options, 2 cm, are then what is too large.</summary>
    [Theory]
    [InlineData("62mm 29mm", 62, 29)]
    [InlineData("29mm 62mm", 29, 62)]
    [InlineData("100mm 40mm", 100, 40)]
    public void A_sheet_too_small_for_the_margins_of_the_options_has_none(string size, double width, double height)
    {
        var bench = new PageStyleBench($"@page {{ size: {size} }}");
        var page = bench.SheetOf();

        page.Margins.Should().Be(default(EdgeLengths));
        page.Content.Width.Should().BeApproximately(width * PixelsPerMillimeter, 1e-3);
        page.Content.Height.Should().BeApproximately(height * PixelsPerMillimeter, 1e-3);
        ShouldReport(bench, "no room", 1);
    }

    [Theory]
    [InlineData("size: 0")]
    [InlineData("size: 2px 100px")]
    [InlineData("size: 100px 2px")]
    public void A_sheet_smaller_than_a_PDF_has_is_that_of_the_options_and_is_reported(string declarations)
    {
        var bench = new PageStyleBench($"@page {{ margin: 0; {declarations} }}");
        var page = bench.SheetOf();

        (page.Width * 0.75).Should().BeApproximately(PdfPageSize.A4.Width, 1e-9);
        (page.Height * 0.75).Should().BeApproximately(PdfPageSize.A4.Height, 1e-9);
        page.Margins.Left.Should().BeApproximately(20 * PixelsPerMillimeter, 1e-3);
        ShouldReport(bench, "3 points", 1);
    }

    /// <summary>What is wrong is said of a rule that has to do with it, not of the last that says anything.</summary>
    [Theory]
    [InlineData("@page { margin: 5000px }\n@page :first { color: red; --a: 1px; background: lime }", 1)]
    [InlineData("@page { margin: 5000px !important }\n@page :first { margin: 1px }", 1)]
    [InlineData("@layer a, b; @layer a { @page { margin: 5000px !important } }\n@layer b { @page { margin: 1px !important } }", 1)]
    [InlineData("@page { margin: 5000px !important }\n@page :first { margin: 6000px !important }", 2)]
    [InlineData("@page { all: unset }\n@page :first { color: red; margin-inline-start: 5000px }", 2)]
    [InlineData("@layer a { @page { margin: 5000px } }\n@page { all: revert-layer }", 2)]
    [InlineData("@page { border: 9000px solid }\n@page :first { color: red }", 1)]
    [InlineData("@page { width: 1px; padding: 9000px }\n@page { @top-left { margin: 1px } }", 1)]
    public void What_is_wrong_is_reported_at_the_rule_that_sizes_the_page(string css, int line)
    {
        var bench = new PageStyleBench(css);
        bench.SheetOf();

        ShouldReport(bench, "no room", line);
    }

    [Fact]
    public void A_sheet_cut_and_without_room_is_reported_as_both()
    {
        var bench = new PageStyleBench("@page { size: 30000px; margin: 20000px }");

        bench.SheetOf().Width.Should().Be(19_200);
        bench.Findings.All.Select(finding => finding.Message).Should().SatisfyRespectively(
            first => first.Should().Contain("no room"), second => second.Should().Contain("14,400"));
    }

    /// <summary>What is asked for is too large, and what it comes to is not: nothing is cut.</summary>
    [Fact]
    public void A_sheet_that_comes_to_less_is_not_said_to_be_cut()
    {
        ShouldReport(Sized("size: 30000px 1px"), "3 points", 1);
        Sized("size: 30000px 100px; margin: 0; width: 100px").Findings.All.Should().BeEmpty();

        static PageStyleBench Sized(string declarations)
        {
            var bench = new PageStyleBench($"@page {{ {declarations} }}");
            bench.SheetOf().Width.Should().BeLessThan(19_200);

            return bench;
        }
    }

    private static void ShouldReport(PageStyleBench bench, string message, int line)
    {
        var finding = bench.Findings.All.Should().ContainSingle().Which;
        (finding.Severity, finding.Code, finding.Line).Should().Be((PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LayoutPageAdjusted, line));
        finding.Message.Should().Contain(message);
    }

    [Theory]
    [InlineData("margin: 0 399px", 2)]
    [InlineData("margin: 0 -18400px 0 0", 19200)]
    [InlineData("size: 4px 100px; margin: 0", 4)]
    public void A_page_with_little_room_or_much_is_as_it_is_asked_for(string declarations, double width)
    {
        var bench = new PageStyleBench($"@page {{ size: 800px 1000px; {declarations} }}");

        bench.SheetOf().Content.Width.Should().Be(width);
        bench.Findings.All.Should().BeEmpty();
    }

    /// <summary>The least a PDF may have, 3 points, and the least room, a pixel, are enough.</summary>
    [Theory]
    [InlineData("size: 100px 4px; margin: 0", "0 0 100 4")]
    [InlineData("margin: 0 399.5px", "399.5 0 1 1000")]
    [InlineData("margin: 499.5px 0", "0 499.5 800 1")]
    public void The_least_a_page_may_have_is_enough(string declarations, string content)
    {
        var bench = new PageStyleBench($"@page {{ size: 800px 1000px; {declarations} }}");

        Write(bench.SheetOf().Content).Should().Be(content);
        bench.Findings.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData("4px 100px", "0 0 4 100")]
    [InlineData("100px 4px", "0 0 100 4")]
    public void The_smallest_sheet_is_kept_without_the_margins_of_the_options(string size, string content)
    {
        var bench = new PageStyleBench($"@page {{ size: {size} }}");

        Write(bench.SheetOf().Content).Should().Be(content);
        ShouldReport(bench, "no room", 1);
    }

    /// <summary>A roll of paper is cut at what a PDF may have, 200 inches, rather than lost (ISO 32000-1, Annex C).</summary>
    [Theory]
    [InlineData("size: 300px 30000px; margin: 10px", "10 10 280 19180", 300, 19200)]
    [InlineData("size: 30000px 300px; margin: 10px", "10 10 19180 280", 19200, 300)]
    [InlineData("size: 300px; margin: 10px; height: 30000px", "10 10 280 19180", 300, 19200)]
    [InlineData("size: 300px; margin: 10px; width: 30000px", "10 10 19180 280", 19200, 300)]
    [InlineData("size: 300px 30000px; margin: 1%", "3 192 294 18816", 300, 19200)]
    [InlineData("size: 1e30px; margin: 0", "0 0 19200 19200", 19200, 19200)]
    public void A_page_larger_than_a_PDF_has_is_cut_and_reported(string declarations, string content, double width, double height)
    {
        var bench = new PageStyleBench($"@page {{ {declarations} }}");
        var page = bench.SheetOf();

        Write(page.Content).Should().Be(content);
        (page.Width, page.Height).Should().Be((width, height));
        bench.Findings.All.Should().ContainSingle().Which.Message.Should().Contain("14,400");
    }

    [Fact]
    public void The_longest_sheet_is_taken_as_it_is()
    {
        var bench = new PageStyleBench("@page { size: 200in }");

        bench.SheetOf().Width.Should().Be(19_200);
        bench.Findings.All.Should().BeEmpty();
    }
}
