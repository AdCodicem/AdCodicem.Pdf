using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfAnnotationFilterBuilderTests() : OptionsBuilderTests<PdfAnnotationFilter, PdfAnnotationFilterBuilder>(
    new("OnPages", builder => builder.OnPages(0..2, 5), filter => filter with { Pages = [0..2, 5] }),
    new("OnEveryPage", builder => builder.OnPages(5).OnEveryPage(), filter => filter with { Pages = PdfPageSelection.EveryPage }),
    new("OfSubtype", builder => builder.OfSubtype(PdfAnnotationSubtype.Link, PdfAnnotationSubtype.Text), filter => filter with { Subtypes = [PdfAnnotationSubtype.Link, PdfAnnotationSubtype.Text] }),
    new("OfAnySubtype", builder => builder.OfSubtype(PdfAnnotationSubtype.Link).OfAnySubtype(), filter => filter with { Subtypes = [] }),
    new("By", builder => builder.By("Me Martin", "Me Durand"), filter => filter with { Authors = ["Me Martin", "Me Durand"] }),
    new("ByAnyone", builder => builder.By("Me Martin").ByAnyone(), filter => filter with { Authors = [] }),
    new("Before", builder => builder.Before(Noon), filter => filter with { Before = Noon }),
    new("After", builder => builder.After(Noon), filter => filter with { After = Noon }),
    new("AtAnyTime", builder => builder.Before(Noon).After(Noon).AtAnyTime(), filter => filter with { Before = null, After = null }),
    new("Matching", builder => builder.Matching(Condition), filter => filter with { Condition = Condition }),
    new("WithoutCondition", builder => builder.Matching(Condition).WithoutCondition(), filter => filter with { Condition = null }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly Func<PdfAnnotation, bool> Condition = static annotation => annotation.Contents is null;

    protected override PdfAnnotationFilterBuilder Create() => PdfAnnotationFilter.CreateBuilder();

    protected override PdfAnnotationFilter Defaults => PdfAnnotationFilter.Default;

    protected override PdfAnnotationFilterBuilder ToBuilder(PdfAnnotationFilter options) => options.ToBuilder();

    protected override PdfAnnotationFilter Build(PdfAnnotationFilterBuilder builder) => builder.Build();

    [Fact]
    public void A_condition_that_says_nothing_is_refused()
    {
        FluentActions.Invoking(() => Create().OfSubtype()).Should().Throw<ArgumentException>().WithParameterName("subtypes");
        FluentActions.Invoking(() => Create().OfSubtype(PdfAnnotationSubtype.Text, new PdfAnnotationSubtype?().GetValueOrDefault())).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Create().By()).Should().Throw<ArgumentException>().WithParameterName("authors");
        FluentActions.Invoking(() => Create().By("a", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Pages = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Subtypes = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Authors = null! }).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void A_filter_keeps_what_it_was_given_and_is_compared_by_it()
    {
        var authors = new List<string> { "Me Martin" };
        var filter = Defaults with { Authors = authors };
        authors.Add("Me Durand");

        filter.Authors.Should().Equal("Me Martin");
        filter.Should().Be(Create().By("Me Martin").Build()).And.NotBe(Defaults);
    }
}
