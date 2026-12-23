using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfAssemblyPartOptionsBuilderTests() : OptionsBuilderTests<PdfAssemblyPartOptions, PdfAssemblyPartOptionsBuilder>(
    new("Take", builder => builder.Take(PdfPageRange.Of((PdfPageIndex)3), PdfPageRange.Of((PdfPageIndex)1)), options => options with { Pages = [PdfPageRange.Of((PdfPageIndex)3), PdfPageRange.Of((PdfPageIndex)1)] }),
    new("TakeEveryPage", builder => builder.TakeEveryPage(), options => options with { Pages = null }),
    new("Titled", builder => builder.Titled("T"), options => options with { Title = "T" }),
    new("WithoutTitle", builder => builder.WithoutTitle(), options => options with { Title = null }),
    new("NestOutline", builder => builder.NestOutline(), options => options with { Outline = PdfOutlinePlacement.Nest }),
    new("KeepOutline", builder => builder.KeepOutline(), options => options with { Outline = PdfOutlinePlacement.Keep }),
    new("DropOutline", builder => builder.DropOutline(), options => options with { Outline = PdfOutlinePlacement.Drop }),
    new("PrefixLabels", builder => builder.PrefixLabels("A-"), options => options with { LabelPrefix = "A-" }),
    new("WithoutLabelPrefix", builder => builder.WithoutLabelPrefix(), options => options with { LabelPrefix = null }),
    new("GroupFieldsUnder", builder => builder.GroupFieldsUnder("group"), options => options with { FieldGroupName = "group" }),
    new("WithoutFieldGroupName", builder => builder.WithoutFieldGroupName(), options => options with { FieldGroupName = null }))
{
    protected override PdfAssemblyPartOptionsBuilder Create() => PdfAssemblyPartOptions.CreateBuilder();

    protected override PdfAssemblyPartOptions Defaults => PdfAssemblyPartOptions.Default;

    protected override PdfAssemblyPartOptionsBuilder ToBuilder(PdfAssemblyPartOptions options) => options.ToBuilder();

    protected override PdfAssemblyPartOptions Build(PdfAssemblyPartOptionsBuilder builder) => builder.Build();
}
