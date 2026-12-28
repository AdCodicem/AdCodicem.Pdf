using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfTextBlockOptionsBuilderTests() : OptionsBuilderTests<PdfTextBlockOptions, PdfTextBlockOptionsBuilder>(
    new("AlignLeft", builder => builder.AlignLeft(), options => options with { Alignment = PdfTextAlignment.Left }),
    new("AlignCenter", builder => builder.AlignCenter(), options => options with { Alignment = PdfTextAlignment.Center }),
    new("AlignRight", builder => builder.AlignRight(), options => options with { Alignment = PdfTextAlignment.Right }),
    new("SpaceLinesBy", builder => builder.SpaceLinesBy(1.5), options => options with { LineSpacing = 1.5 }))
{
    protected override PdfTextBlockOptionsBuilder Create() => PdfTextBlockOptions.CreateBuilder();

    protected override PdfTextBlockOptions Defaults => PdfTextBlockOptions.Default;

    protected override PdfTextBlockOptionsBuilder ToBuilder(PdfTextBlockOptions options) => options.ToBuilder();

    protected override PdfTextBlockOptions Build(PdfTextBlockOptionsBuilder builder) => builder.Build();
}
