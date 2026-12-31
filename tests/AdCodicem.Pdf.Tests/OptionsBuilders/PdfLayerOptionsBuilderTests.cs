using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfLayerOptionsBuilderTests() : OptionsBuilderTests<PdfLayerOptions, PdfLayerOptionsBuilder>(
    new("Everywhere", builder => builder.Everywhere(), options => options with { Visibility = PdfVisibility.EverywhereAlike }),
    new("PrintedOnly", builder => builder.PrintedOnly(), options => options with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("ShownOnly", builder => builder.ShownOnly(), options => options with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("Visible", builder => builder.Visible(), options => options with { IsVisible = true }),
    new("Hidden", builder => builder.Hidden(), options => options with { IsVisible = false }),
    new("Unlocked", builder => builder.Unlocked(), options => options with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), options => options with { IsLocked = true }),
    new("ListedInPanel", builder => builder.ListedInPanel(), options => options with { IsListedInPanel = true }),
    new("LeftOutOfPanel", builder => builder.LeftOutOfPanel(), options => options with { IsListedInPanel = false }))
{
    protected override PdfLayerOptionsBuilder Create() => PdfLayerOptions.CreateBuilder();

    protected override PdfLayerOptions Defaults => PdfLayerOptions.Default;

    protected override PdfLayerOptionsBuilder ToBuilder(PdfLayerOptions options) => options.ToBuilder();

    protected override PdfLayerOptions Build(PdfLayerOptionsBuilder builder) => builder.Build();
}
