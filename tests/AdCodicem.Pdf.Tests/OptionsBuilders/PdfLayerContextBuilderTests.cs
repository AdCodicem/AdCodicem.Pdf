using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfLayerContextBuilderTests() : OptionsBuilderTests<PdfLayerContext, PdfLayerContextBuilder>(
    new("AtZoom", builder => builder.AtZoom(2), context => context with { Zoom = (PdfMagnification)2 }),
    new("WithoutZoom", builder => builder.WithoutZoom(), context => context with { Zoom = null }),
    new("InLanguage", builder => builder.InLanguage("fr-FR"), context => context with { Language = PdfLanguage.Create("fr-FR") }),
    new("WithoutLanguage", builder => builder.WithoutLanguage(), context => context with { Language = null }),
    new("ForIndividual", builder => builder.ForIndividual("Ann"), context => context with { Individual = "Ann" }),
    new("WithoutIndividual", builder => builder.WithoutIndividual(), context => context with { Individual = null }),
    new("HoldingTitle", builder => builder.HoldingTitle("Clerk"), context => context with { Title = "Clerk" }),
    new("WithoutTitle", builder => builder.WithoutTitle(), context => context with { Title = null }),
    new("InOrganization", builder => builder.InOrganization("Acme"), context => context with { Organization = "Acme" }),
    new("WithoutOrganization", builder => builder.WithoutOrganization(), context => context with { Organization = null }))
{
    protected override PdfLayerContextBuilder Create() => PdfLayerContext.CreateBuilder();

    protected override PdfLayerContext Defaults => PdfLayerContext.Default;

    protected override PdfLayerContextBuilder ToBuilder(PdfLayerContext options) => options.ToBuilder();

    protected override PdfLayerContext Build(PdfLayerContextBuilder builder) => builder.Build();
}
