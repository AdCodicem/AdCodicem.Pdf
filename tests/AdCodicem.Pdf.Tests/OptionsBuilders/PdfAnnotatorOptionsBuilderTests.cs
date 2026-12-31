using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfAnnotatorOptionsBuilderTests() : OptionsBuilderTests<PdfAnnotatorOptions, PdfAnnotatorOptionsBuilder>(
    new("RefuseConformanceLoss", builder => builder.RefuseConformanceLoss(), options => options with { Conformance = PdfConformancePolicy.RefuseConformanceLoss }),
    new("RemoveBrokenClaims", builder => builder.RemoveBrokenClaims(), options => options with { Conformance = PdfConformancePolicy.RemoveBrokenClaims }))
{
    protected override PdfAnnotatorOptionsBuilder Create() => PdfAnnotatorOptions.CreateBuilder();

    protected override PdfAnnotatorOptions Defaults => PdfAnnotatorOptions.Default;

    protected override PdfAnnotatorOptionsBuilder ToBuilder(PdfAnnotatorOptions options) => options.ToBuilder();

    protected override PdfAnnotatorOptions Build(PdfAnnotatorOptionsBuilder builder) => builder.Build();
}
