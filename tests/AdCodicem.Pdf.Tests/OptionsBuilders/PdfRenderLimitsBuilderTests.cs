using AdCodicem.Pdf.Html;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfRenderLimitsBuilderTests() : OptionsBuilderTests<PdfRenderLimits, PdfRenderLimitsBuilder>(
    [new("CapPages", builder => builder.CapPages(9), limits => limits with { MaxPages = 9 })])
{
    protected override PdfRenderLimitsBuilder Create() => PdfRenderLimits.CreateBuilder();

    protected override PdfRenderLimits Defaults => PdfRenderLimits.Default;

    protected override PdfRenderLimitsBuilder ToBuilder(PdfRenderLimits options) => options.ToBuilder();

    protected override PdfRenderLimits Build(PdfRenderLimitsBuilder builder) => builder.Build();
}
