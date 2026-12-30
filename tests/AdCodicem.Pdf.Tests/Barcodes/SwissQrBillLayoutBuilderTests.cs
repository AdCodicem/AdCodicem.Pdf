using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Tests.OptionsBuilders;

namespace AdCodicem.Pdf.Tests.Barcodes;

public sealed class SwissQrBillLayoutBuilderTests() : OptionsBuilderTests<SwissQrBillLayout, SwissQrBillLayoutBuilder>(
    new("WithScissors", builder => builder.OnPerforatedPaper().WithScissors(), layout => layout with { Scissors = true }),
    new("OnPerforatedPaper", builder => builder.OnPerforatedPaper(), layout => layout with { Scissors = false }),
    new("At", builder => builder.At(10, -20), layout => layout with { X = 10, Y = -20 }))
{
    protected override SwissQrBillLayoutBuilder Create() => SwissQrBillLayout.CreateBuilder();

    protected override SwissQrBillLayout Defaults => SwissQrBillLayout.Default;

    protected override SwissQrBillLayoutBuilder ToBuilder(SwissQrBillLayout options) => options.ToBuilder();

    protected override SwissQrBillLayout Build(SwissQrBillLayoutBuilder builder) => builder.Build();

    [Fact]
    public void A_place_no_reader_holds_is_refused_by_its_name()
    {
        FluentActions.Invoking(() => Create().At(double.NaN, 0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("x");
        FluentActions.Invoking(() => Create().At(0, 1e39)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("y");
        FluentActions.Invoking(() => Defaults with { X = double.PositiveInfinity }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("X");
        FluentActions.Invoking(() => Defaults with { Y = double.NaN }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Y");
    }
}
