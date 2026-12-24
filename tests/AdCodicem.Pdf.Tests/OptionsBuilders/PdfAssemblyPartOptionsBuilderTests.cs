using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfAssemblyPartOptionsBuilderTests() : OptionsBuilderTests<PdfAssemblyPartOptions, PdfAssemblyPartOptionsBuilder>(
    new("Take", builder => builder.Take(PdfPageRange.Of((PdfPageIndex)3), PdfPageRange.Of((PdfPageIndex)1)), options => options with { Pages = [PdfPageRange.Of((PdfPageIndex)3), PdfPageRange.Of((PdfPageIndex)1)] }),
    new("TakeEveryPage", builder => builder.TakeEveryPage(), options => options with { Pages = null }),
    new("Titled", builder => builder.Titled("T"), options => options with { Title = "T" }),
    new("WithoutTitle", builder => builder.WithoutTitle(), options => options with { Title = null }),
    new("KnownAs", builder => builder.KnownAs("a.pdf", "set/b.pdf"), options => options with { Names = ["a.pdf", "set/b.pdf"] }),
    new("WithoutOtherNames", builder => builder.WithoutOtherNames(), options => options with { Names = [] }),
    new("NestOutline", builder => builder.NestOutline(), options => options with { Outline = PdfOutlinePlacement.Nest }),
    new("KeepOutline", builder => builder.KeepOutline(), options => options with { Outline = PdfOutlinePlacement.Keep }),
    new("DropOutline", builder => builder.DropOutline(), options => options with { Outline = PdfOutlinePlacement.Drop }),
    new("PrefixLabels", builder => builder.PrefixLabels("A-"), options => options with { LabelPrefix = "A-" }),
    new("WithoutLabelPrefix", builder => builder.WithoutLabelPrefix(), options => options with { LabelPrefix = null }),
    new("GroupFieldsUnder", builder => builder.GroupFieldsUnder("group"), options => options with { FieldGroupName = "group" }),
    new("WithoutFieldGroupName", builder => builder.WithoutFieldGroupName(), options => options with { FieldGroupName = null }))
{
    [Fact]
    public void The_pages_of_a_part_are_taken_as_a_list_or_as_a_selection_read_from_text()
    {
        PdfPageSelection list = [0..3, 5, ^1];
        PdfPageSelection range = [0..3];
        PdfPageSelection last = [^1];

        PdfAssemblyPartOptions.CreateBuilder().Take(0..3, 5, ^1).Build().Pages.Should().Be(list);
        PdfAssemblyPartOptions.CreateBuilder().Take(0..3).Build().Pages.Should().Be(range);
        PdfAssemblyPartOptions.CreateBuilder().Take(^1).Build().Pages.Should().Be(last);
        PdfAssemblyPartOptions.CreateBuilder().Take(PdfPageSelection.Parse("1-3,6,z")).Build().Pages.Should().Be(PdfPageSelection.Parse("1-3,6,z"));
    }

    [Fact]
    public void The_names_of_a_part_are_its_own_copy_and_compared_by_value()
    {
        string[] names = ["a.pdf", "b.pdf"];
        var options = PdfAssemblyPartOptions.CreateBuilder().KnownAs(names).Build();
        names[0] = "c.pdf";

        options.Names.Should().Equal("a.pdf", "b.pdf");
        options.Should().Be(new PdfAssemblyPartOptions { Names = ["a.pdf", "b.pdf"] });
        options.GetHashCode().Should().Be(new PdfAssemblyPartOptions { Names = ["a.pdf", "b.pdf"] }.GetHashCode());
        options.Should().NotBe(new PdfAssemblyPartOptions { Names = ["b.pdf", "a.pdf"] });
        options.Should().NotBe(PdfAssemblyPartOptions.Default);
    }

    protected override PdfAssemblyPartOptionsBuilder Create() => PdfAssemblyPartOptions.CreateBuilder();

    protected override PdfAssemblyPartOptions Defaults => PdfAssemblyPartOptions.Default;

    protected override PdfAssemblyPartOptionsBuilder ToBuilder(PdfAssemblyPartOptions options) => options.ToBuilder();

    protected override PdfAssemblyPartOptions Build(PdfAssemblyPartOptionsBuilder builder) => builder.Build();
}
