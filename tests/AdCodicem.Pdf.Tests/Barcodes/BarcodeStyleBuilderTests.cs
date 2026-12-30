using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Tests.OptionsBuilders;

namespace AdCodicem.Pdf.Tests.Barcodes;

public sealed class MatrixBarcodeStyleBuilderTests() : OptionsBuilderTests<MatrixBarcodeStyle, MatrixBarcodeStyleBuilder>(
    new("Colored", builder => builder.Colored(Blue), style => style with { Color = Blue }),
    new("BackgroundAsNeeded", builder => builder.OnBackground(PdfColor.White).BackgroundAsNeeded(), style => style with { Background = new BarcodeBackgroundAsNeeded() }),
    new("WithoutBackground", builder => builder.WithoutBackground(), style => style with { Background = new BarcodeNoBackground() }),
    new("OnBackground", builder => builder.OnBackground(PdfColor.White), style => style with { Background = new BarcodeColorBackground(PdfColor.White) }),
    new("NarrowBars", builder => builder.NarrowBars(0.1), style => style with { Narrowing = 0.1 }))
{
    private static readonly PdfColor Blue = new PdfRgbColor(0, 0, 1);

    protected override MatrixBarcodeStyleBuilder Create() => MatrixBarcodeStyle.CreateBuilder();

    protected override MatrixBarcodeStyle Defaults => MatrixBarcodeStyle.Default;

    protected override MatrixBarcodeStyleBuilder ToBuilder(MatrixBarcodeStyle options) => options.ToBuilder();

    protected override MatrixBarcodeStyle Build(MatrixBarcodeStyleBuilder builder) => builder.Build();

    [Fact]
    public void A_background_is_as_needed_by_default() => Defaults.Background.Should().Be(new BarcodeBackgroundAsNeeded());

    [Fact]
    public void A_style_refuses_what_is_none()
    {
        FluentActions.Invoking(() => Defaults with { Color = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Color");
        FluentActions.Invoking(() => Defaults with { Background = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Background");

        foreach (var narrowing in new[] { -0.01, 0.51, double.NaN })
        {
            FluentActions.Invoking(() => Defaults with { Narrowing = narrowing }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Narrowing");
        }

        (Defaults with { Narrowing = 0.5 }).Narrowing.Should().Be(0.5);
    }
}

public sealed class LinearBarcodeStyleBuilderTests() : OptionsBuilderTests<LinearBarcodeStyle, LinearBarcodeStyleBuilder>(
    new("Colored", builder => builder.Colored(Blue), style => style with { Color = Blue }),
    new("BackgroundAsNeeded", builder => builder.OnBackground(PdfColor.White).BackgroundAsNeeded(), style => style with { Background = new BarcodeBackgroundAsNeeded() }),
    new("WithoutBackground", builder => builder.WithoutBackground(), style => style with { Background = new BarcodeNoBackground() }),
    new("OnBackground", builder => builder.OnBackground(PdfColor.White), style => style with { Background = new BarcodeColorBackground(PdfColor.White) }),
    new("NarrowBars", builder => builder.NarrowBars(0.1), style => style with { Narrowing = 0.1 }),
    new("ShowText", builder => builder.ShowText(), style => style with { Text = LinearBarcodeStyle.Default.Text }),
    new("HideText", builder => builder.HideText(), style => style with { Text = new BarcodeNoText() }),
    new("TextInFont", builder => builder.TextInFont(Courier), style => style with { Text = new BarcodeShownText(Courier) }))
{
    private static readonly PdfColor Blue = new PdfRgbColor(0, 0, 1);
    private static readonly PdfTextFont Courier = PdfTextFont.Standard(PdfStandardFont.Courier);

    protected override LinearBarcodeStyleBuilder Create() => LinearBarcodeStyle.CreateBuilder();

    protected override LinearBarcodeStyle Defaults => LinearBarcodeStyle.Default;

    protected override LinearBarcodeStyleBuilder ToBuilder(LinearBarcodeStyle options) => options.ToBuilder();

    protected override LinearBarcodeStyle Build(LinearBarcodeStyleBuilder builder) => builder.Build();

    [Fact]
    public void A_background_is_as_needed_by_default() => Defaults.Background.Should().Be(new BarcodeBackgroundAsNeeded());

    [Fact]
    public void A_style_refuses_what_is_none()
    {
        FluentActions.Invoking(() => Defaults with { Color = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Color");
        FluentActions.Invoking(() => Defaults with { Background = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Background");
        FluentActions.Invoking(() => Defaults with { Text = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Text");
        FluentActions.Invoking(() => Defaults with { Narrowing = 1 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Narrowing");
        FluentActions.Invoking(() => new BarcodeShownText(null!)).Should().Throw<ArgumentNullException>().WithParameterName("font");
        FluentActions.Invoking(() => new BarcodeColorBackground(null!)).Should().Throw<ArgumentNullException>().WithParameterName("color");
    }
}
