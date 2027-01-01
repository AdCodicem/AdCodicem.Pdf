using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfImagePageOptionsBuilderTests() : OptionsBuilderTests<PdfImagePageOptions, PdfImagePageOptionsBuilder>(
    new("LimitToA4", builder => builder.LimitToA4(), options => options with { PageSize = PdfImagePageSize.TrueSizeUpToA4 }),
    new("KeepTrueSize", builder => builder.KeepTrueSize(), options => options with { PageSize = PdfImagePageSize.TrueSize }),
    new("FitTo", builder => builder.FitTo(PdfRectangle.Letter, 36), options => options with { PageSize = PdfImagePageSize.Fit(PdfRectangle.Letter, 36) }),
    new("FollowExif", builder => builder.FollowExif(), options => options with { Orientation = PdfImageOrientation.Exif }),
    new("IgnoreExif", builder => builder.IgnoreExif(), options => options with { Orientation = PdfImageOrientation.AsStored }),
    new("AssumeResolution", builder => builder.AssumeResolution((PdfResolution)300), options => options with { FallbackResolution = (PdfResolution)300 }),
    new("AllowLosslessRewrites", builder => builder.AllowLosslessRewrites(), options => options with { AllowLosslessRewrites = true }),
    new("RefuseRewrites", builder => builder.RefuseRewrites(), options => options with { AllowLosslessRewrites = false }),
    new("KeepMetadata", builder => builder.KeepMetadata(), options => options with { Metadata = PdfImageMetadataPolicy.Keep }),
    new("StripMetadata", builder => builder.StripMetadata(), options => options with { Metadata = PdfImageMetadataPolicy.Strip }))
{
    protected override PdfImagePageOptionsBuilder Create() => PdfImagePageOptions.CreateBuilder();

    protected override PdfImagePageOptions Defaults => PdfImagePageOptions.Default;

    protected override PdfImagePageOptionsBuilder ToBuilder(PdfImagePageOptions options) => options.ToBuilder();

    protected override PdfImagePageOptions Build(PdfImagePageOptionsBuilder builder) => builder.Build();
}
