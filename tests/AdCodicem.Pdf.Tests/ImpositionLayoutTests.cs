using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using FsCheck;
using FsCheck.Fluent;
using static AdCodicem.Pdf.Tests.ImposedDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>What holds of every sheet an imposition lays, whatever its pages' boxes, those a hostile file writes among them.</summary>
public sealed class ImpositionLayoutTests
{
    private const double Close = 1e-6;

    private static readonly string[] Boxes =
    [
        "/MediaBox [0 0 595 842]",
        "/MediaBox [0 0 842 595]",
        "/MediaBox [0 0 612 792] /Rotate 90",
        "/MediaBox [-50 -60 150 240] /CropBox [0 0 100 100]",
        "/MediaBox [0 0 100 100] /Rotate 270 /UserUnit 2.5",
        "/MediaBox [0 0 20000 90]",
        "/MediaBox [0 0 0.001 0.002]",
        "/MediaBox [0 0 0 0]",
        "/MediaBox [100 100 0 0]",
        "/MediaBox [0 0 1e3 (a)]",
        "/MediaBox [-3000000000000000000000000000000000000000 0 3000000000000000000000000000000000000000 9]",
        $"/MediaBox [0 0 {new string('9', 300)} {new string('9', 300)}] /UserUnit {new string('9', 300)}",
        "/MediaBox [0 0 200 300] /UserUnit 0",
        "/MediaBox [0 0 200 300] /UserUnit -4",
        "/MediaBox [0 0 200 300] /Rotate 45",
    ];

    [Fact]
    public void Each_page_lies_once_within_its_cell_and_the_cells_within_the_sheet()
    {
        var layouts = Gen.OneOf<PdfImpositionLayout>(
            Gen.Constant<PdfImpositionLayout>(PdfImpositionLayout.Booklet),
            from columns in Gen.Choose(1, 4)
            from rows in Gen.Choose(1, 4)
            from down in Gen.Elements(PdfGridOrder.Across, PdfGridOrder.Down)
            select (PdfImpositionLayout)PdfImpositionLayout.Grid(columns, rows, down));
        var cases =
            from pages in Gen.Choose(1, 12).SelectMany(count => Gen.Elements(Boxes).ArrayOf(count))
            from layout in layouts
            from sheet in Gen.Elements<PdfImpositionSheet>(PdfImpositionSheet.FromPages, PdfImpositionSheet.Of(PdfPageSize.A4), PdfImpositionSheet.Of(PdfPageSize.A3.Landscape()))
            from margin in Gen.Elements(0d, 10, 28.3465)
            from spacing in Gen.Elements(0d, 5.5)
            from turns in Gen.Elements(true, false)
            from direction in Gen.Elements("", "/ViewerPreferences << /Direction /R2L >>")
            select (pages, options: new PdfImpositionOptions { Layout = layout, Sheet = sheet, Margin = margin, CellSpacing = spacing, TurnPages = turns, Borders = !turns }, direction);

        Check.One(Settings, Prop.ForAll(cases.ToArbitrary(), sample =>
        {
            var file = Of(sample.pages, sample.direction);
            using var document = new PdfReader().Open(file);
            var imposer = new PdfImposer(sample.options);
            var plan = imposer.Analyze(document);
            using var output = new MemoryStream();
            _ = imposer.Write(plan, output);

            Cells(plan).SelectMany(sheet => sheet).Where(page => page >= 0).Order().Should().Equal(Enumerable.Range(0, sample.pages.Length));

            foreach (var sheet in plan.Sheets)
            {
                sheet.Size.Should().Be(plan.Sheets[0].Size);

                for (var i = 0; i < sheet.Cells.Count; i++)
                {
                    var cell = sheet.Cells[i];
                    Holds(new PdfRectangle(0, 0, sheet.Size.Width, sheet.Size.Height), cell.Area).Should().BeTrue();
                    sheet.Cells.Take(i).Should().OnlyContain(other => Apart(other.Area, cell.Area));

                    if (cell is PdfImposedPage page)
                    {
                        Holds(cell.Area, page.Bounds).Should().BeTrue($"{page.Bounds} lies within {cell.Area}");
                        page.Scale.Should().BePositive();
                        page.Turned.Should().Be(page.Turned && sample.options.TurnPages);
                    }
                }
            }

            using var written = new PdfReader().Open(output.ToArray());
            written.Diagnostics.Should().BeEmpty();
            written.Pages.Count.Should().Be(plan.Sheets.Count);
            Enumerable.Range(0, plan.Sheets.Count).SelectMany(sheet => Drawn(written, sheet)).Should().Equal(Cells(plan).SelectMany(sheet => sheet).Where(page => page >= 0));
        }));
    }

    [Fact]
    public void A_page_whose_box_lies_past_what_a_number_holds_is_laid_all_the_same()
    {
        var zeros = new string('0', 307);

        // Its sides are brought back to the most a reader holds, which leaves nothing between them.
        var (output, _, plan) = Impose(
            Of([$"/UserUnit 1000 /MediaBox [1{zeros} 1{zeros} 2{zeros} 2{zeros}]"]), options => options.AsGrid(1, 1).OnSheets(PdfPageSize.A4));

        plan.Sheets.Should().ContainSingle().Which.Cells.Should().ContainSingle().Which.Should().BeOfType<PdfImposedPage>()
            .Which.Scale.Should().BePositive().And.BeLessThan(double.PositiveInfinity);
        using var written = new PdfReader().Open(output);
        written.Pages.Count.Should().Be(1);
    }

    [Theory]
    [InlineData(3, 0.3, 20_001, 14_400)]
    [InlineData(47, 0, 0.01, 3)]
    public void A_sheet_made_from_pages_is_within_the_bounds_to_the_last_digit(int columns, double margin, double width, double expected)
    {
        // Added up, the sides of these cells come to a digit past the bound they were made for.
        var box = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/MediaBox [0 0 {width} 100]");

        var (_, _, plan) = Impose(Of([box]), options => options.AsGrid(columns, 1).KeepMargins(margin).KeepPagesUpright());

        plan.Sheets[0].Size.Width.Should().Be(expected);
    }

    [Fact]
    public void The_sheets_are_the_pages_of_the_output_and_a_page_lies_on_its_own()
    {
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        var tree = BalancedPageTree.Reserve(writer, 2);

        var pages = new SheetPages(tree, new ImposedPages([], [0, 0, 1], [], Borders: false, Flattens: false));

        pages.Count.Should().Be(2);
        pages.PageAt(1).Should().Be(tree.PageAt(1)).And.Be(pages.Page(2));
        pages.Position(1).Should().Be(0);
    }

    [Fact]
    public void A_page_too_small_for_a_sheet_is_given_the_least_one()
    {
        var (_, _, plan) = Impose(Of(["/MediaBox [0 0 1 1]"]), options => options.AsGrid(1, 1));

        plan.Sheets[0].Size.Should().Be(new PdfPageSize(3, 3));
        plan.Sheets[0].Cells[0].Should().Be(new PdfImposedPage(new(0, 0, 3, 3), (PdfPageIndex)0, new(1, 1, 2, 2), 1, Turned: false));
    }

    private static Config Settings =>
        Config.QuickThrowOnFailure.WithMaxTest(300).WithReplay(0x5EED_1314UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    private static bool Holds(PdfRectangle outer, PdfRectangle inner) =>
        inner.Left >= outer.Left - Close && inner.Bottom >= outer.Bottom - Close && inner.Right <= outer.Right + Close && inner.Top <= outer.Top + Close
        && inner.Width >= 0 && inner.Height >= 0;

    private static bool Apart(PdfRectangle one, PdfRectangle other) =>
        one.Right <= other.Left + Close || other.Right <= one.Left + Close || one.Top <= other.Bottom + Close || other.Top <= one.Bottom + Close;
}
