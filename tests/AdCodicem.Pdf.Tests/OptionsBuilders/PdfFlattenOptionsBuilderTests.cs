using AdCodicem.Pdf.Annotations;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfFlattenOptionsBuilderTests() : OptionsBuilderTests<PdfFlattenOptions, PdfFlattenOptionsBuilder>(
    new("Everything", builder => builder.AsPrinted().Everything(), options => options with { Mode = PdfFlattenMode.Everything }),
    new("AsPrinted", builder => builder.AsPrinted(), options => options with { Mode = PdfFlattenMode.AsPrinted }),
    new("AsShown", builder => builder.AsShown(), options => options with { Mode = PdfFlattenMode.AsShown }),
    new("EveryAnnotation", builder => builder.Only(Durand).EveryAnnotation(), options => options with { Filter = PdfAnnotationFilter.Default }),
    new("Only", builder => builder.Only(Durand), options => options with { Filter = Durand }),
    new("Only", builder => builder.Only(filter => filter.By("Durand")), options => options with { Filter = Durand }),
    new("KeepLayers", builder => builder.ApplyLayers().KeepLayers(), options => options with { KeepsLayers = true }),
    new("ApplyLayers", builder => builder.ApplyLayers(), options => options with { KeepsLayers = false }),
    new("DrawMissingAppearances", builder => builder.LeaveMissingAppearances().DrawMissingAppearances(), options => options with { DrawsMissingAppearances = true }),
    new("LeaveMissingAppearances", builder => builder.LeaveMissingAppearances(), options => options with { DrawsMissingAppearances = false }))
{
    private static readonly PdfAnnotationFilter Durand = PdfAnnotationFilter.CreateBuilder().By("Durand").Build();

    protected override PdfFlattenOptionsBuilder Create() => PdfFlattenOptions.CreateBuilder();

    protected override PdfFlattenOptions Defaults => PdfFlattenOptions.Default;

    protected override PdfFlattenOptionsBuilder ToBuilder(PdfFlattenOptions options) => options.ToBuilder();

    protected override PdfFlattenOptions Build(PdfFlattenOptionsBuilder builder) => builder.Build();

    [Fact]
    public void A_mode_or_a_filter_that_is_none_is_refused()
    {
        FluentActions.Invoking(() => new PdfFlattenOptions { Mode = (PdfFlattenMode)3 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Mode");
        FluentActions.Invoking(() => new PdfFlattenOptions { Filter = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Only((PdfAnnotationFilter)null!)).Should().Throw<ArgumentNullException>().WithParameterName("filter");
        FluentActions.Invoking(() => Create().Only((Action<PdfAnnotationFilterBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
    }
}
