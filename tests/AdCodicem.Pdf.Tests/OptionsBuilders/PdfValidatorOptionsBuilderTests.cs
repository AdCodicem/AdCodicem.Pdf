using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfValidatorOptionsBuilderTests() : OptionsBuilderTests<PdfValidatorOptions, PdfValidatorOptionsBuilder>(
    new("ValidateAgainst", builder => builder.ValidateAgainst(Other), options => options with { Profile = Other }),
    new("KeepFindings", builder => builder.KeepFindings(3), options => options with { FindingCapacity = 3 }),
    new("CheckContent", builder => builder.CheckContent(), options => options with { IncludeContentRules = true }),
    new("SkipContent", builder => builder.SkipContent(), options => options with { IncludeContentRules = false }))
{
    private static readonly ValidationProfile Other = new("other", 1, [], []);

    protected override PdfValidatorOptionsBuilder Create() => PdfValidatorOptions.CreateBuilder();

    protected override PdfValidatorOptions Defaults => PdfValidatorOptions.Default;

    protected override PdfValidatorOptionsBuilder ToBuilder(PdfValidatorOptions options) => options.ToBuilder();

    protected override PdfValidatorOptions Build(PdfValidatorOptionsBuilder builder) => builder.Build();
}
