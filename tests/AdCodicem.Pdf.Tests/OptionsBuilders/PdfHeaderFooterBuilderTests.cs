using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfHeaderFooterBuilderTests() : OptionsBuilderTests<PdfHeaderFooter, PdfHeaderFooterBuilder>(
    new("Header", builder => builder.Header(Draft), mark => With(mark, Draft, mark.Footer)),
    new("Header", builder => builder.Header(header => header.Right("{title}")), mark => With(mark, mark.Header with { Right = (PdfStampText)"{title}" }, mark.Footer)),
    new("Footer", builder => builder.Footer(Draft), mark => With(mark, mark.Header, Draft)),
    new("Footer", builder => builder.Footer(footer => footer.Right("{pages}")), mark => With(mark, mark.Header, mark.Footer with { Right = (PdfStampText)"{pages}" })),
    new("StyledAs", builder => builder.StyledAs(Large), mark => mark with { Style = Large }),
    new("StyledAs", builder => builder.StyledAs(style => style.OfSize(31)), mark => mark with { Style = mark.Style with { Size = (PdfLength)31 } }),
    new("KeepMargins", builder => builder.KeepMargins(50, 0), mark => mark with { SideMargin = 50, EdgeMargin = 0 }),
    new("IncludeFirstPage", builder => builder.IncludeFirstPage(), mark => mark with { SkipFirstPage = false }),
    new("SkipFirstPage", builder => builder.SkipFirstPage(), mark => mark with { SkipFirstPage = true }),
    new("OnEveryPage", builder => builder.OnEveryPage(), mark => mark with { Pages = PdfPageSelection.EveryPage }),
    new("OnPages", builder => builder.OnPages(0..3, 5), mark => mark with { Pages = PdfPageSelection.Create(0..3, 5) }),
    new("KnownAs", builder => builder.KnownAs("odd"), mark => mark with { Id = PdfMarkId.Create("odd") }),
    new("Over", builder => builder.Over(), mark => mark with { Depth = PdfMarkDepth.Over }),
    new("Under", builder => builder.Under(), mark => mark with { Depth = PdfMarkDepth.Under }),
    new("InLayer", builder => builder.InLayer("Mentions"), mark => mark with { Layer = (PdfLayerName)"Mentions" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), mark => mark with { Layer = null }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), mark => mark with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), mark => mark with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), mark => mark with { Visibility = PdfVisibility.EverywhereAlike }),
    new("Faded", builder => builder.Faded(0.5), mark => mark with { Opacity = PdfOpacity.Create(0.5) }))
{
    private static readonly PdfTextStyle Large = PdfTextStyle.CreateBuilder().OfSize(30).Build();
    private static readonly PdfHeaderFooterSlots Draft = PdfHeaderFooterSlots.CreateBuilder().Left("DRAFT").Build();

    protected override PdfHeaderFooterBuilder Create() => PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("{page}"));

    protected override PdfHeaderFooter Defaults => new(PdfHeaderFooterSlots.Empty, PdfHeaderFooterSlots.Empty with { Center = (PdfStampText)"{page}" });

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord =>
    [
        (nameof(PdfHeaderFooter.Id), PdfMarkId.Stamp),
        (nameof(PdfHeaderFooter.Id), PdfMarkId.HeaderFooter),
        (nameof(PdfHeaderFooter.Id), PdfMarkId.Exhibit),
        (nameof(PdfHeaderFooter.Id), PdfMarkId.Bates),
        (nameof(PdfHeaderFooter.Opacity), PdfOpacity.Opaque),
    ];

    protected override PdfHeaderFooterBuilder ToBuilder(PdfHeaderFooter options) => options.ToBuilder();

    protected override PdfHeaderFooter Build(PdfHeaderFooterBuilder builder) => builder.Build();

    private static PdfHeaderFooter With(PdfHeaderFooter mark, PdfHeaderFooterSlots header, PdfHeaderFooterSlots footer) => new(header, footer)
    {
        Id = mark.Id,
        Depth = mark.Depth,
        Opacity = mark.Opacity,
        Layer = mark.Layer,
        Visibility = mark.Visibility,
        Style = mark.Style,
        SideMargin = mark.SideMargin,
        EdgeMargin = mark.EdgeMargin,
        SkipFirstPage = mark.SkipFirstPage,
        Pages = mark.Pages,
    };

    [Fact]
    public void Two_that_hold_the_same_are_equal_and_hash_alike()
    {
        var (first, second) = (Create().Header(Draft).OnPages(0..3).Build(), Create().Header(Draft).OnPages(0..3).Build());
        first.Should().Be(second);
        first.GetHashCode().Should().Be(second.GetHashCode());
        first.Should().NotBe(second with { SideMargin = 25 });
        first.GetHashCode().Should().NotBe((second with { SideMargin = 25 }).GetHashCode());
    }

    [Fact]
    public void A_header_and_a_footer_refuse_what_they_cannot_be()
    {
        FluentActions.Invoking(() => PdfHeaderFooter.CreateBuilder().Build()).Should().Throw<InvalidOperationException>().WithMessage("*says anything*");
        FluentActions.Invoking(() => PdfHeaderFooter.CreateBuilder().Header(_ => { }).Build()).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => new PdfHeaderFooter(PdfHeaderFooterSlots.Empty, PdfHeaderFooterSlots.Empty)).Should().Throw<ArgumentException>().WithMessage("*say nothing*");
        FluentActions.Invoking(() => new PdfHeaderFooter(null!, Draft)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfHeaderFooter(Draft, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Style = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { SideMargin = -1 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { EdgeMargin = double.NaN }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { EdgeMargin = double.MaxValue }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { Pages = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Pages = PdfPageSelection.Create() }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Create().Header((PdfHeaderFooterSlots)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Header((Action<PdfHeaderFooterSlotsBuilder>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Footer((PdfHeaderFooterSlots)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Footer((Action<PdfHeaderFooterSlotsBuilder>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().StyledAs((PdfTextStyle)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().StyledAs((Action<PdfTextStyleBuilder>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().OnPages()).Should().Throw<ArgumentException>();
    }
}
