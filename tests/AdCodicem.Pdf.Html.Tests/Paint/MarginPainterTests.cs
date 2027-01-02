using System.Buffers;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Paint;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Text;

namespace AdCodicem.Pdf.Html.Tests.Paint;

public class MarginPainterTests
{
    /// <summary>Whether it is drawn in the page, or in a form that pages share.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_drawing_of_a_margin_that_is_cancelled_stops(bool isShared)
    {
        var placed = LayoutBench.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + new StringBuilder().Insert(0, "<div></div>", 2_100)))!);
        using var document = (GeneratedDocument)new PdfGenerator(fonts: ShapingBench.Fonts).Begin(Stream.Null);
        var page = new GeneratedPage(document, new ArrayBufferWriter<byte>(), PdfPageSize.A4, PdfPageRotation.None);
        var margins = new MarginPainter(document, page, new PageSheet(800, 1000, default, default, default, PdfPageRotation.None), new PageTotalForms(document), new CancellationToken(canceled: true));

        margins.Invoking(painter => painter.Paint([new MarginFragment(PageMarginBox.TopLeft, placed, isShared)])).Should().Throw<OperationCanceledException>();
    }
}
