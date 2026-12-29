using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfReaderLimitsBuilderTests() : OptionsBuilderTests<PdfReaderLimits, PdfReaderLimitsBuilder>(
    new("CapDecodedStreamLength", builder => builder.CapDecodedStreamLength(11), options => options with { MaxDecodedStreamLength = 11 }),
    new("CapStreamLength", builder => builder.CapStreamLength(12), options => options with { MaxStreamLength = 12 }),
    new("CapObjectLength", builder => builder.CapObjectLength(13), options => options with { MaxObjectLength = 13 }),
    new("CapXRefSectionLength", builder => builder.CapXRefSectionLength(14), options => options with { MaxXRefSectionLength = 14 }),
    new("CapXRefSectionCount", builder => builder.CapXRefSectionCount(15), options => options with { MaxXRefSectionCount = 15 }),
    new("CapTrailerLength", builder => builder.CapTrailerLength(16), options => options with { MaxTrailerLength = 16 }),
    new("CapIndexEntries", builder => builder.CapIndexEntries(17), options => options with { MaxIndexEntries = 17 }),
    new("CapFilterChainLength", builder => builder.CapFilterChainLength(18), options => options with { MaxFilterChainLength = 18 }),
    new("CapRebuildReadPasses", builder => builder.CapRebuildReadPasses(19), options => options with { MaxRebuildReadPasses = 19 }),
    new("CapObjectStreamDecodePasses", builder => builder.CapObjectStreamDecodePasses(20), options => options with { MaxObjectStreamDecodePasses = 20 }),
    new("CapNestingDepth", builder => builder.CapNestingDepth(21), options => options with { MaxNestingDepth = 21 }),
    new("CapNestedLoads", builder => builder.CapNestedLoads(22), options => options with { MaxNestedLoads = 22 }),
    new("CapContentCheckLength", builder => builder.CapContentCheckLength(23), options => options with { MaxContentCheckLength = 23 }),
    new("CapSignatureClassifications", builder => builder.CapSignatureClassifications(24), options => options with { MaxSignatureClassifications = 24 }),
    new("CapPageLabelLength", builder => builder.CapPageLabelLength(25), options => options with { MaxPageLabelLength = 25 }),
    new("CapProfileDecodeLength", builder => builder.CapProfileDecodeLength(26), options => options with { MaxProfileDecodeLength = 26 }),
    new("CapOutlineLength", builder => builder.CapOutlineLength(27), options => options with { MaxOutlineLength = 27 }),
    new("CapPortfolioLength", builder => builder.CapPortfolioLength(28), options => options with { MaxPortfolioLength = 28 }),
    new("CapImagePieces", builder => builder.CapImagePieces(27), options => options with { MaxImagePieces = 27 }),
    new("CapSplitCatalogEntries", builder => builder.CapSplitCatalogEntries(28), options => options with { MaxSplitCatalogEntries = 28 }),
    new("CapGeometryCopies", builder => builder.CapGeometryCopies(41), options => options with { MaxGeometryCopies = 41 }),
    new("CapResourceSearchMemory", builder => builder.CapResourceSearchMemory(29), options => options with { MaxResourceSearchMemory = 29 }),
    new("CapFontLength", builder => builder.CapFontLength(30), options => options with { MaxFontLength = 30 }),
    new("CapCharstringOperations", builder => builder.CapCharstringOperations(31), options => options with { MaxCharstringOperations = 31 }))
{
    protected override PdfReaderLimitsBuilder Create() => PdfReaderLimits.CreateBuilder();

    protected override PdfReaderLimits Defaults => PdfReaderLimits.Default;

    protected override PdfReaderLimitsBuilder ToBuilder(PdfReaderLimits options) => options.ToBuilder();

    protected override PdfReaderLimits Build(PdfReaderLimitsBuilder builder) => builder.Build();
}
