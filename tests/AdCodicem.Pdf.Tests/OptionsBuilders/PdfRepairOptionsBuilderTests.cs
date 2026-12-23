using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfRepairOptionsBuilderTests() : OptionsBuilderTests<PdfRepairOptions, PdfRepairOptionsBuilder>(
    new("RepairConservatively", builder => builder.RepairConservatively(), options => options with { Mode = PdfRepairMode.Conservative }),
    new("Rebuild", builder => builder.Rebuild(), options => options with { Mode = PdfRepairMode.Rebuild }),
    new("AllowInvalidatingSignatures", builder => builder.AllowInvalidatingSignatures(), options => options with { AllowInvalidatingSignatures = true }),
    new("ProtectSignatures", builder => builder.ProtectSignatures(), options => options with { AllowInvalidatingSignatures = false }),
    new("SetDocumentId", builder => builder.SetDocumentId(new PdfDocumentId([1], [2])), options => options with { DocumentId = new PdfDocumentId([1], [2]) }),
    new("KeepDocumentId", builder => builder.KeepDocumentId(), options => options with { DocumentId = null }),
    new("CheckContent", builder => builder.CheckContent(), options => options with { IncludeContentRules = true }),
    new("SkipContent", builder => builder.SkipContent(), options => options with { IncludeContentRules = false }))
{
    protected override PdfRepairOptionsBuilder Create() => PdfRepairOptions.CreateBuilder();

    protected override PdfRepairOptions Defaults => PdfRepairOptions.Default;

    protected override PdfRepairOptionsBuilder ToBuilder(PdfRepairOptions options) => options.ToBuilder();

    protected override PdfRepairOptions Build(PdfRepairOptionsBuilder builder) => builder.Build();
}
