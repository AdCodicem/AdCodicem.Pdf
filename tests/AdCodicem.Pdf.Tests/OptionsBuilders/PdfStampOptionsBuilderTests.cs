using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfStampOptionsBuilderTests() : OptionsBuilderTests<PdfStampOptions, PdfStampOptionsBuilder>(
    new("RefuseConformanceLoss", builder => builder.RefuseConformanceLoss(), options => options with { Conformance = PdfConformancePolicy.RefuseConformanceLoss }),
    new("RemoveBrokenClaims", builder => builder.RemoveBrokenClaims(), options => options with { Conformance = PdfConformancePolicy.RemoveBrokenClaims }),
    new("ReplaceMarks", builder => builder.ReplaceMarks(), options => options with { ReplacesMarks = true }),
    new("RefuseReplacement", builder => builder.RefuseReplacement(), options => options with { ReplacesMarks = false }))
{
    protected override PdfStampOptionsBuilder Create() => PdfStampOptions.CreateBuilder();

    protected override PdfStampOptions Defaults => PdfStampOptions.Default;

    protected override PdfStampOptionsBuilder ToBuilder(PdfStampOptions options) => options.ToBuilder();

    protected override PdfStampOptions Build(PdfStampOptionsBuilder builder) => builder.Build();
}
