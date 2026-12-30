using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Tests.OptionsBuilders;

namespace AdCodicem.Pdf.Tests.Barcodes;

public sealed class DataMatrixOptionsBuilderTests() : OptionsBuilderTests<DataMatrixOptions, DataMatrixOptionsBuilder>(
    new("AsSquare", builder => builder.AsSquare(), options => options with { Shape = DataMatrixShape.Square }),
    new("AsRectangle", builder => builder.AsRectangle(), options => options with { Shape = DataMatrixShape.Rectangle }),
    new("DeclareEncoding", builder => builder.DeclareEncoding(), options => options with { DeclareEncoding = true }),
    new("LeaveEncodingUndeclared", builder => builder.LeaveEncodingUndeclared(), options => options with { DeclareEncoding = false }))
{
    protected override DataMatrixOptionsBuilder Create() => DataMatrixOptions.CreateBuilder();

    protected override DataMatrixOptions Defaults => DataMatrixOptions.Default;

    protected override DataMatrixOptionsBuilder ToBuilder(DataMatrixOptions options) => options.ToBuilder();

    protected override DataMatrixOptions Build(DataMatrixOptionsBuilder builder) => builder.Build();

    [Fact]
    public void Options_refuse_what_is_none()
    {
        FluentActions.Invoking(() => Defaults with { Shape = (DataMatrixShape)2 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Shape");
        (Defaults.Shape, Defaults.DeclareEncoding).Should().Be((DataMatrixShape.Square, true));
    }
}
