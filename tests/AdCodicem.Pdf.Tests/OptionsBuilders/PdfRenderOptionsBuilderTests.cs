using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfRenderOptionsBuilderTests() : OptionsBuilderTests<PdfRenderOptions, PdfRenderOptionsBuilder>(
    new("LoadResources", builder => builder.LoadResources(resources => resources.AllowFolder("a")), options => options with { Resources = options.Resources with { Places = [.. options.Resources.Places, new HtmlFolderPlace("a")] } }),
    new("RefuseResources", builder => builder.RefuseResources(), options => options with { Resources = HtmlResourceOptions.Default }),
    new("AddStylesheet", builder => builder.AddStylesheet("p { margin: 0 }"), options => options with { Stylesheets = [.. options.Stylesheets, HtmlStylesheet.FromText("p { margin: 0 }")] }),
    new("AddStylesheetFile", builder => builder.AddStylesheetFile("a.css"), options => options with { Stylesheets = [.. options.Stylesheets, HtmlStylesheet.FromFile("a.css")] }),
    new("OnPagesOf", builder => builder.OnPagesOf(PdfPageSize.Letter), options => options with { PageSize = PdfPageSize.Letter }),
    new("KeepMargins", builder => builder.KeepMargins(36), options => options with { Margins = new PdfPageMargins(36) }),
    new("KeepMargins", builder => builder.KeepMargins(1, 2, 3, 4), options => options with { Margins = new PdfPageMargins(1, 2, 3, 4) }),
    new("AssumeResolution", builder => builder.AssumeResolution((PdfResolution)600), options => options with { Resolution = (PdfResolution)600 }),
    new("HyphenateWith", builder => builder.HyphenateWith(Hyphenator), options => options with { Hyphenator = Hyphenator }),
    new("HyphenateNothing", builder => builder.HyphenateNothing(), options => options with { Hyphenator = NoHyphenator.Instance }),
    new("GenerateWith", builder => builder.GenerateWith(generation => generation.WritePdf20()), options => options with { Generation = options.Generation with { Version = PdfOutputVersion.Pdf20 } }),
    new("ReserveCounterDigits", builder => builder.ReserveCounterDigits(6), options => options with { ReservedCounterDigits = 6 }),
    new("KeepFindings", builder => builder.KeepFindings(7), options => options with { FindingCapacity = 7 }),
    new("Limit", builder => builder.Limit(limits => limits.CapPages(9)), options => options with { Limits = options.Limits with { MaxPages = 9 } }),
    new("WithoutLimits", builder => builder.WithoutLimits(), options => options with { Limits = PdfRenderLimits.Unbounded }),
    new("ThrowOnLimit", builder => builder.ThrowOnLimit(), options => options with { ThrowOnLimit = true }),
    new("ReportLimits", builder => builder.ReportLimits(), options => options with { ThrowOnLimit = false }))
{
    private static readonly IPdfHyphenator Hyphenator = Substitute.For<IPdfHyphenator>();

    /// <summary>No hyphenator named is the state a caller starts from: one who wants none says so with <c>HyphenateNothing</c>.</summary>
    protected override IReadOnlyCollection<string> NullsLeftToTheRecord => [nameof(PdfRenderOptions.Hyphenator)];

    protected override PdfRenderOptionsBuilder Create() => PdfRenderOptions.CreateBuilder();

    protected override PdfRenderOptions Defaults => PdfRenderOptions.Default;

    protected override PdfRenderOptionsBuilder ToBuilder(PdfRenderOptions options) => options.ToBuilder();

    protected override PdfRenderOptions Build(PdfRenderOptionsBuilder builder) => builder.Build();
}
