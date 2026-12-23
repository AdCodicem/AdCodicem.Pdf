using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfReaderOptionsBuilderTests() : OptionsBuilderTests<PdfReaderOptions, PdfReaderOptionsBuilder>(
    new("CacheObjects", builder => builder.CacheObjects(100), options => options with { ObjectCacheCapacity = 100 }),
    new("KeepDiagnostics", builder => builder.KeepDiagnostics(7), options => options with { DiagnosticCapacity = 7 }),
    new("AcceptEncrypted", builder => builder.AcceptEncrypted(), options => options with { ThrowOnEncrypted = false }),
    new("RefuseEncrypted", builder => builder.RefuseEncrypted(), options => options with { ThrowOnEncrypted = true }),
    new("Limit", builder => builder.Limit(limits => limits.CapNestingDepth(9)), options => options with { Limits = options.Limits with { MaxNestingDepth = 9 } }),
    new("WithoutLimits", builder => builder.WithoutLimits(), options => options with { Limits = PdfReaderLimits.Unbounded }),
    new("ThrowOnLimit", builder => builder.ThrowOnLimit(), options => options with { ThrowOnLimit = true }),
    new("ReportLimits", builder => builder.ReportLimits(), options => options with { ThrowOnLimit = false }))
{
    protected override PdfReaderOptionsBuilder Create() => PdfReaderOptions.CreateBuilder();

    protected override PdfReaderOptions Defaults => PdfReaderOptions.Default;

    protected override PdfReaderOptionsBuilder ToBuilder(PdfReaderOptions options) => options.ToBuilder();

    protected override PdfReaderOptions Build(PdfReaderOptionsBuilder builder) => builder.Build();
}
