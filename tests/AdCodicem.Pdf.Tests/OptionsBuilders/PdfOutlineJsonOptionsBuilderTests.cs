using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfOutlineJsonOptionsBuilderTests() : OptionsBuilderTests<PdfOutlineJsonOptions, PdfOutlineJsonOptionsBuilder>(
    new("CapDepth", builder => builder.CapDepth(11), options => options with { MaxDepth = 11 }),
    new("CapItems", builder => builder.CapItems(12), options => options with { MaxItems = 12 }),
    new("CapTitleLength", builder => builder.CapTitleLength(13), options => options with { MaxTitleLength = 13 }))
{
    [Fact]
    public void An_import_takes_the_bounds_a_callback_sets()
    {
        var json = """{"version":1,"items":[{"title":"AB"}]}"""u8.ToArray();

        PdfOutline.FromJson(json, out _, options => options.CapTitleLength(2)).Count.Should().Be(1);
        ((Action)(() => PdfOutline.FromJson(json, out _, options => options.CapTitleLength(1)))).Should().Throw<JsonException>();
    }

    protected override PdfOutlineJsonOptionsBuilder Create() => PdfOutlineJsonOptions.CreateBuilder();

    protected override PdfOutlineJsonOptions Defaults => PdfOutlineJsonOptions.Default;

    protected override PdfOutlineJsonOptionsBuilder ToBuilder(PdfOutlineJsonOptions options) => options.ToBuilder();

    protected override PdfOutlineJsonOptions Build(PdfOutlineJsonOptionsBuilder builder) => builder.Build();
}
