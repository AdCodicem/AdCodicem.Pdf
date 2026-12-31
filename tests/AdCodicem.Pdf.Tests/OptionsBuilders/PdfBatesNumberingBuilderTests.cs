using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfBatesNumberingBuilderTests() : OptionsBuilderTests<PdfBatesNumbering, PdfBatesNumberingBuilder>(
    new("Prefixed", builder => builder.Prefixed("ABC"), numbering => numbering with { Prefix = "ABC" }),
    new("Suffixed", builder => builder.Suffixed("-EN"), numbering => numbering with { Suffix = "-EN" }),
    new("PaddedTo", builder => builder.PaddedTo(9), numbering => numbering with { Digits = 9 }),
    new("WidenOnOverflow", builder => builder.WidenOnOverflow(), numbering => numbering with { Overflow = PdfBatesOverflow.Widen }),
    new("RefuseOverflow", builder => builder.RefuseOverflow(), numbering => numbering with { Overflow = PdfBatesOverflow.Refuse }),
    new("KeepPageLabels", builder => builder.KeepPageLabels(), numbering => numbering with { PageLabels = PdfBatesPageLabels.Keep }),
    new("MirrorInPageLabels", builder => builder.MirrorInPageLabels(), numbering => numbering with { PageLabels = PdfBatesPageLabels.Mirror }),
    new("Drawing", builder => builder.Drawing(10, 20, Draw), numbering => numbering with { Drawing = new PdfBatesDrawing(10, 20, Draw) }),
    new("WithoutDrawing", builder => builder.WithoutDrawing(), numbering => numbering with { Drawing = null }),
    new("StyledAs", builder => builder.StyledAs(Large), numbering => numbering with { Style = Large }),
    new("StyledAs", builder => builder.StyledAs(style => style.OfSize(31)), numbering => numbering with { Style = numbering.Style with { Size = (PdfLength)31 } }),
    new("OnEveryPage", builder => builder.OnEveryPage(), numbering => numbering with { Pages = PdfPageSelection.EveryPage }),
    new("OnPages", builder => builder.OnPages(0..3, 5), numbering => numbering with { Pages = PdfPageSelection.Create(0..3, 5) }),
    new("KnownAs", builder => builder.KnownAs("second"), numbering => numbering with { Id = PdfMarkId.Create("second") }),
    new("Over", builder => builder.Over(), numbering => numbering with { Depth = PdfMarkDepth.Over }),
    new("Under", builder => builder.Under(), numbering => numbering with { Depth = PdfMarkDepth.Under }),
    new("InLayer", builder => builder.InLayer("Mentions"), numbering => numbering with { Layer = (PdfLayerName)"Mentions" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), numbering => numbering with { Layer = null }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), numbering => numbering with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), numbering => numbering with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), numbering => numbering with { Visibility = PdfVisibility.EverywhereAlike }),
    new("Faded", builder => builder.Faded(0.5), numbering => numbering with { Opacity = PdfOpacity.Create(0.5) }),
    new("AtTopLeft", builder => builder.AtTopLeft(1, 2), numbering => At(numbering, PdfMarkAnchor.TopLeft, 1, 2)),
    new("AtTopCenter", builder => builder.AtTopCenter(), numbering => At(numbering, PdfMarkAnchor.TopCenter, 0, 24)),
    new("AtTopRight", builder => builder.AtTopRight(), numbering => At(numbering, PdfMarkAnchor.TopRight, 24, 24)),
    new("AtMiddleLeft", builder => builder.AtMiddleLeft(), numbering => At(numbering, PdfMarkAnchor.MiddleLeft, 24, 0)),
    new("AtCenter", builder => builder.AtCenter(), numbering => At(numbering, PdfMarkAnchor.Center, 0, 0)),
    new("AtMiddleRight", builder => builder.AtMiddleRight(), numbering => At(numbering, PdfMarkAnchor.MiddleRight, 24, 0)),
    new("AtBottomLeft", builder => builder.AtBottomLeft(), numbering => At(numbering, PdfMarkAnchor.BottomLeft, 24, 24)),
    new("AtBottomCenter", builder => builder.AtBottomCenter(-3, 4), numbering => At(numbering, PdfMarkAnchor.BottomCenter, -3, 4)),
    new("AtBottomRight", builder => builder.AtBottomRight(), numbering => At(numbering, PdfMarkAnchor.BottomRight, 24, 24)),
    new("FromVisibleArea", builder => builder.FromVisibleArea(), numbering => numbering with { Place = numbering.Place with { Area = PdfMarkArea.VisibleArea } }),
    new("FromTrimBox", builder => builder.FromTrimBox(), numbering => numbering with { Place = numbering.Place with { Area = PdfMarkArea.TrimBox } }),
    new("FromMediaBox", builder => builder.FromMediaBox(), numbering => numbering with { Place = numbering.Place with { Area = PdfMarkArea.MediaBox } }))
{
    private static readonly PdfTextStyle Large = PdfTextStyle.CreateBuilder().OfSize(30).Build();

    private static readonly Action<IPdfCanvas, PdfBatesPage> Draw = (_, _) => { };

    protected override PdfBatesNumberingBuilder Create() => PdfBatesNumbering.CreateBuilder();

    protected override PdfBatesNumbering Defaults => new();

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord =>
    [
        (nameof(PdfBatesNumbering.Id), PdfMarkId.Stamp),
        (nameof(PdfBatesNumbering.Id), PdfMarkId.HeaderFooter),
        (nameof(PdfBatesNumbering.Id), PdfMarkId.Exhibit),
        (nameof(PdfBatesNumbering.Id), PdfMarkId.Bates),
        (nameof(PdfBatesNumbering.Opacity), PdfOpacity.Opaque),
    ];

    protected override PdfBatesNumberingBuilder ToBuilder(PdfBatesNumbering options) => options.ToBuilder();

    protected override PdfBatesNumbering Build(PdfBatesNumberingBuilder builder) => builder.Build();

    private static PdfBatesNumbering At(PdfBatesNumbering numbering, PdfMarkAnchor anchor, double horizontal, double vertical) =>
        numbering with { Place = numbering.Place with { Anchor = anchor, HorizontalOffset = horizontal, VerticalOffset = vertical } };

    [Fact]
    public void A_numbering_is_six_digits_at_the_bottom_right_unless_it_says_otherwise()
    {
        Defaults.Digits.Should().Be(6);
        Defaults.Id.Should().Be(PdfMarkId.Bates);
        Defaults.Place.Anchor.Should().Be(PdfMarkAnchor.BottomRight);
        (Defaults.Place.HorizontalOffset, Defaults.Place.VerticalOffset).Should().Be((24d, 24d));
    }

    [Fact]
    public void A_value_no_numbering_has_is_refused_by_the_verb_that_gives_it()
    {
        FluentActions.Invoking(() => Create().Prefixed(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Suffixed(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Prefixed("a\tb")).Should().Throw<ArgumentException>().WithMessage("*U+0009*");
        FluentActions.Invoking(() => Create().Suffixed("\udc00")).Should().Throw<ArgumentException>().WithMessage("*surrogate*");
        FluentActions.Invoking(() => Create().PaddedTo(0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Create().PaddedTo(20)).Should().Throw<ArgumentOutOfRangeException>();
        Create().PaddedTo(1).PaddedTo(19).Build().Digits.Should().Be(19);
        FluentActions.Invoking(() => Create().OnPages(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().OnPages()).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Defaults with { Overflow = (PdfBatesOverflow)2 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { PageLabels = (PdfBatesPageLabels)2 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { Style = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Place = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Pages = null! }).Should().Throw<ArgumentNullException>();
    }
}
