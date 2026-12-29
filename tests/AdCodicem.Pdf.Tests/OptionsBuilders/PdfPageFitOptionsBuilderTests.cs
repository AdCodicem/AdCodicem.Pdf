using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfPageFitOptionsBuilderTests() : OptionsBuilderTests<PdfPageFitOptions, PdfPageFitOptionsBuilder>(
    new("KeepMargins", builder => builder.KeepMargins(5), options => options with { Margin = 5 }),
    new("ShrinkOrGrow", builder => builder.ShrinkOrGrow(), options => options with { Scale = PdfPageFitScale.ShrinkOrGrow }),
    new("OnlyShrink", builder => builder.OnlyShrink(), options => options with { Scale = PdfPageFitScale.OnlyShrink }),
    new("FillPage", builder => builder.FillPage(), options => options with { Scale = PdfPageFitScale.FillPage }),
    new("AlignCenter", builder => builder.AlignCenter(), options => options with { HorizontalAlignment = PdfHorizontalAlignment.Center }),
    new("AlignLeft", builder => builder.AlignLeft(), options => options with { HorizontalAlignment = PdfHorizontalAlignment.Left }),
    new("AlignRight", builder => builder.AlignRight(), options => options with { HorizontalAlignment = PdfHorizontalAlignment.Right }),
    new("AlignMiddle", builder => builder.AlignMiddle(), options => options with { VerticalAlignment = PdfVerticalAlignment.Middle }),
    new("AlignTop", builder => builder.AlignTop(), options => options with { VerticalAlignment = PdfVerticalAlignment.Top }),
    new("AlignBottom", builder => builder.AlignBottom(), options => options with { VerticalAlignment = PdfVerticalAlignment.Bottom }))
{
    protected override PdfPageFitOptionsBuilder Create() => PdfPageFitOptions.CreateBuilder();

    protected override PdfPageFitOptions Defaults => PdfPageFitOptions.Default;

    protected override PdfPageFitOptionsBuilder ToBuilder(PdfPageFitOptions options) => options.ToBuilder();

    protected override PdfPageFitOptions Build(PdfPageFitOptionsBuilder builder) => builder.Build();
}
