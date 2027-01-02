using AdCodicem.Pdf.Html;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfRenderLimitsBuilderTests() : OptionsBuilderTests<PdfRenderLimits, PdfRenderLimitsBuilder>(
    [
        new("CapDocumentLength", builder => builder.CapDocumentLength(9), limits => limits with { MaxDocumentLength = 9 }),
        new("CapNodes", builder => builder.CapNodes(9), limits => limits with { MaxNodes = 9 }),
        new("CapBoxDepth", builder => builder.CapBoxDepth(9), limits => limits with { MaxBoxDepth = 9 }),
        new("CapPages", builder => builder.CapPages(9), limits => limits with { MaxPages = 9 }),
        new("CapLayoutPasses", builder => builder.CapLayoutPasses(9), limits => limits with { MaxLayoutPasses = 9 }),
        new("CapTableColumns", builder => builder.CapTableColumns(9), limits => limits with { MaxTableColumns = 9 }),
        new("CapSelectorMatchingSteps", builder => builder.CapSelectorMatchingSteps(9), limits => limits with { MaxSelectorMatchingSteps = 9 }),
        new("CapSelectorDepth", builder => builder.CapSelectorDepth(9), limits => limits with { MaxSelectorDepth = 9 }),
        new("CapShapingStepsPerCharacter", builder => builder.CapShapingStepsPerCharacter(9), limits => limits with { MaxShapingStepsPerCharacter = 9 }),
        new("CapCustomPropertyExpansion", builder => builder.CapCustomPropertyExpansion(9), limits => limits with { MaxCustomPropertyExpansion = 9 }),
        new("CapResourceCount", builder => builder.CapResourceCount(9), limits => limits with { MaxResourceCount = 9 }),
        new("CapResourceLength", builder => builder.CapResourceLength(9), limits => limits with { MaxResourceLength = 9 }),
        new("CapTotalResourceLength", builder => builder.CapTotalResourceLength(9), limits => limits with { MaxTotalResourceLength = 9 }),
        new("CapTotalStylesheetLength", builder => builder.CapTotalStylesheetLength(10), limits => limits with { MaxTotalStylesheetLength = 10 }),
        new("CapImportDepth", builder => builder.CapImportDepth(9), limits => limits with { MaxImportDepth = 9 }),
    ])
{
    protected override PdfRenderLimitsBuilder Create() => PdfRenderLimits.CreateBuilder();

    protected override PdfRenderLimits Defaults => PdfRenderLimits.Default;

    protected override PdfRenderLimitsBuilder ToBuilder(PdfRenderLimits options) => options.ToBuilder();

    protected override PdfRenderLimits Build(PdfRenderLimitsBuilder builder) => builder.Build();
}
