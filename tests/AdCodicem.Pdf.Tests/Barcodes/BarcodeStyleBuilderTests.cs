using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Tests.OptionsBuilders;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests.Barcodes;

public sealed class MatrixBarcodeStyleBuilderTests() : OptionsBuilderTests<MatrixBarcodeStyle, MatrixBarcodeStyleBuilder>(
    new("Colored", builder => builder.Colored(Blue), style => style with { Color = Blue }),
    new("BackgroundAsNeeded", builder => builder.OnBackground(PdfColor.White).BackgroundAsNeeded(), style => style with { Background = new BarcodeBackgroundAsNeeded() }),
    new("WithoutBackground", builder => builder.WithoutBackground(), style => style with { Background = new BarcodeNoBackground() }),
    new("OnBackground", builder => builder.OnBackground(PdfColor.White), style => style with { Background = new BarcodeColorBackground(PdfColor.White) }),
    new("NarrowBars", builder => builder.NarrowBars(0.1), style => style with { Narrowing = (BarcodeNarrowing)0.1 }),
    new("NarrowBars", builder => builder.NarrowBars(0), style => style with { Narrowing = BarcodeNarrowing.None }))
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
            FluentActions.Invoking(() => Defaults with { Narrowing = BarcodeNarrowing.CreateUnchecked(narrowing) }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Narrowing");
            FluentActions.Invoking(() => Create().NarrowBars(narrowing)).Should().Throw<ValueObjectException>();
        }

        ((double)Create().NarrowBars(0.5).Build().Narrowing).Should().Be(0.5);
    }
}

public sealed class LinearBarcodeStyleBuilderTests() : OptionsBuilderTests<LinearBarcodeStyle, LinearBarcodeStyleBuilder>(
    new("Colored", builder => builder.Colored(Blue), style => style with { Color = Blue }),
    new("BackgroundAsNeeded", builder => builder.OnBackground(PdfColor.White).BackgroundAsNeeded(), style => style with { Background = new BarcodeBackgroundAsNeeded() }),
    new("WithoutBackground", builder => builder.WithoutBackground(), style => style with { Background = new BarcodeNoBackground() }),
    new("OnBackground", builder => builder.OnBackground(PdfColor.White), style => style with { Background = new BarcodeColorBackground(PdfColor.White) }),
    new("NarrowBars", builder => builder.NarrowBars(0.1), style => style with { Narrowing = (BarcodeNarrowing)0.1 }),
    new("NarrowBars", builder => builder.NarrowBars(0), style => style with { Narrowing = BarcodeNarrowing.None }),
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
        FluentActions.Invoking(() => Defaults with { Narrowing = BarcodeNarrowing.CreateUnchecked(1) }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Narrowing");
        FluentActions.Invoking(() => Create().NarrowBars(1)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => new BarcodeShownText(null!)).Should().Throw<ArgumentNullException>().WithParameterName("font");
        FluentActions.Invoking(() => new BarcodeColorBackground(null!)).Should().Throw<ArgumentNullException>().WithParameterName("color");
    }
}

/// <summary>What the narrowing of a code's bars owes as a value object.</summary>
public sealed class BarcodeNarrowingContract : ValueObjectContract<BarcodeNarrowing, double>
{
    /// <inheritdoc/>
    protected override bool DerivesRejectedValues => true;

    /// <inheritdoc/>
    protected override IEnumerable<double> AcceptedValues => [0, 0.1, 0.5, double.Epsilon];

    /// <inheritdoc/>
    protected override IEnumerable<double> RejectedValues => [-0.01, 0.5000001, 1, double.NaN, double.PositiveInfinity, double.NegativeInfinity];

    [Fact]
    public void The_default_narrows_nothing()
    {
        BarcodeNarrowing narrowing = default;

        narrowing.Should().Be(BarcodeNarrowing.None);
        (LinearBarcodeStyle.Default.Narrowing, MatrixBarcodeStyle.Default.Narrowing).Should().Be((BarcodeNarrowing.None, BarcodeNarrowing.None));
    }
}
