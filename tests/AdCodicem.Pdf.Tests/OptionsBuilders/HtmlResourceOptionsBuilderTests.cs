using AdCodicem.Pdf.Html;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class HtmlResourceOptionsBuilderTests() : OptionsBuilderTests<HtmlResourceOptions, HtmlResourceOptionsBuilder>(
    new("AllowFolder", builder => builder.AllowFolder("templates"), options => Allowing(options, new HtmlFolderPlace("templates"))),
    new("AllowEmbedded", builder => builder.AllowEmbedded(typeof(HtmlResourceOptionsBuilderTests).Assembly, "Templates."), options => Allowing(options, new HtmlEmbeddedPlace(typeof(HtmlResourceOptionsBuilderTests).Assembly, "Templates."))),
    new("AskResolver", builder => builder.AskResolver(Resolver), options => Allowing(options, new HtmlResolverPlace(Resolver))))
{
    private static readonly IHtmlResourceResolver Resolver = Substitute.For<IHtmlResourceResolver>();

    protected override HtmlResourceOptionsBuilder Create() => HtmlResourceOptions.CreateBuilder();

    protected override HtmlResourceOptions Defaults => HtmlResourceOptions.Default;

    protected override HtmlResourceOptionsBuilder ToBuilder(HtmlResourceOptions options) => options.ToBuilder();

    protected override HtmlResourceOptions Build(HtmlResourceOptionsBuilder builder) => builder.Build();

    private static HtmlResourceOptions Allowing(HtmlResourceOptions options, HtmlResourcePlace place) => options with { Places = [.. options.Places, place] };
}
