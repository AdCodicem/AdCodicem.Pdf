using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfLineFrameBuilderTests() : OptionsBuilderTests<PdfLineFrame, PdfLineFrameBuilder>(
    new("Squared", builder => builder.Squared(), frame => frame with { Corners = PdfFrameCorners.Squared }),
    new("Rounded", builder => builder.Rounded(), frame => frame with { Corners = PdfFrameCorners.Rounded }),
    new("SingleLined", builder => builder.SingleLined(), frame => frame with { Lines = PdfFrameLines.One }),
    new("DoubleLined", builder => builder.DoubleLined(), frame => frame with { Lines = PdfFrameLines.Two }),
    new("Colored", builder => builder.Colored(Red), frame => frame with { Color = Red }),
    new("Colored", builder => builder.Colored(Ink), frame => frame with { Color = Ink }),
    new("Colored", builder => builder.Colored(PdfColor.White), frame => frame with { Color = PdfColor.White }),
    new("Unfilled", builder => builder.Unfilled(), frame => frame with { Fill = null }),
    new("Filled", builder => builder.Filled(PdfColor.White), frame => frame with { Fill = PdfColor.White }),
    new("Filled", builder => builder.Filled(Red), frame => frame with { Fill = Red }),
    new("Filled", builder => builder.Filled(Ink), frame => frame with { Fill = Ink }),
    new("Padded", builder => builder.Padded(9), frame => frame with { Padding = 9 }))
{
    private static readonly PdfColor Red = new PdfRgbColor(1, 0, 0);
    private static readonly PdfColor Ink = new PdfCmykColor(0, 0, 0, 1);

    protected override PdfLineFrameBuilder Create() => PdfLineFrame.CreateBuilder();

    protected override PdfLineFrame Defaults => PdfLineFrame.Default;

    protected override PdfLineFrameBuilder ToBuilder(PdfLineFrame options) => options.ToBuilder();

    protected override PdfLineFrame Build(PdfLineFrameBuilder builder) => builder.Build();

    [Fact]
    public void A_frame_refuses_what_is_no_frame()
    {
        FluentActions.Invoking(() => Defaults with { Corners = (PdfFrameCorners)2 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { Lines = (PdfFrameLines)(-1) }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { Color = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Color");
        FluentActions.Invoking(() => Defaults with { Padding = -1 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { Padding = double.NaN }).Should().Throw<ArgumentOutOfRangeException>();
        (Defaults with { Padding = 0 }).Padding.Should().Be(0);
    }
}
