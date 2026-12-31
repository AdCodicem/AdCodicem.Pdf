using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.ValueObjects;
using NSubstitute;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfStampBuilderTests() : OptionsBuilderTests<PdfStamp, PdfStampBuilder>(
    new("Line", builder => builder.Line("DRAFT"), stamp => With(stamp, new PdfStampLine((PdfStampText)"DRAFT"))),
    new("Line", builder => builder.Line("DRAFT", Large), stamp => With(stamp, new PdfStampLine((PdfStampText)"DRAFT", Large))),
    new("Rule", builder => builder.Rule(), stamp => With(stamp, new PdfStampRule())),
    new("Rule", builder => builder.Rule(2, Red), stamp => With(stamp, new PdfStampRule(2, Red))),
    new("Drawing", builder => builder.Drawing(10, 20, Draw), stamp => With(stamp, new PdfStampDrawing(10, 20, Draw))),
    new("Drawing", builder => builder.Drawing(10, 20, DrawPage), stamp => With(stamp, new PdfStampPerPageDrawing(10, 20, DrawPage))),
    new("StyledAs", builder => builder.StyledAs(Large), stamp => stamp with { Style = Large }),
    new("StyledAs", builder => builder.StyledAs(style => style.OfSize(31)), stamp => stamp with { Style = stamp.Style with { Size = (PdfLength)31 } }),
    new("Unframed", builder => builder.Unframed(), stamp => stamp with { Frame = PdfStampFrame.None }),
    new("Framed", builder => builder.Framed(PdfLineFrame.Default), stamp => stamp with { Frame = PdfLineFrame.Default }),
    new("Framed", builder => builder.Framed(frame => frame.Rounded()), stamp => stamp with { Frame = PdfLineFrame.Default with { Corners = PdfFrameCorners.Rounded } }),
    new("Turned", builder => builder.Turned(45), stamp => stamp with { Angle = PdfMarkAngle.Create(45) }),
    new("Turned", builder => builder.Turned(0), stamp => stamp with { Angle = PdfMarkAngle.None }),
    new("Page", builder => builder.Page(Letterhead), stamp => With(stamp, new PdfStampPage(Letterhead))),
    new("Page", builder => builder.Page(Letterhead, (PdfPageIndex)2), stamp => With(stamp, new PdfStampPage(Letterhead, (PdfPageIndex)2))),
    new("Page", builder => builder.Page(Letterhead, (PdfPageIndex)2, PdfStampSize.FitPage), stamp => With(stamp, new PdfStampPage(Letterhead, (PdfPageIndex)2, PdfStampSize.FitPage))),
    new("Image", builder => builder.Image(Logo), stamp => With(stamp, new PdfStampImage(Logo))),
    new("Image", builder => builder.Image(Logo, PdfStampSize.Wide(90)), stamp => With(stamp, new PdfStampImage(Logo, PdfStampSize.Wide(90)))),
    new("OnEveryPage", builder => builder.OnEveryPage(), stamp => stamp with { Pages = PdfPageSelection.EveryPage }),
    new("OnPages", builder => builder.OnPages(0..3, 5), stamp => stamp with { Pages = PdfPageSelection.Create(0..3, 5) }),
    new("KnownAs", builder => builder.KnownAs("copy"), stamp => stamp with { Id = PdfMarkId.Create("copy") }),
    new("Over", builder => builder.Over(), stamp => stamp with { Depth = PdfMarkDepth.Over }),
    new("Under", builder => builder.Under(), stamp => stamp with { Depth = PdfMarkDepth.Under }),
    new("InLayer", builder => builder.InLayer("Mentions"), stamp => stamp with { Layer = (PdfLayerName)"Mentions" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), stamp => stamp with { Layer = null }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), stamp => stamp with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), stamp => stamp with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), stamp => stamp with { Visibility = PdfVisibility.EverywhereAlike }),
    new("Faded", builder => builder.Faded(0.5), stamp => stamp with { Opacity = PdfOpacity.Create(0.5) }),
    new("AtTopLeft", builder => builder.AtTopLeft(1, 2), stamp => At(stamp, PdfMarkAnchor.TopLeft, 1, 2)),
    new("AtTopCenter", builder => builder.AtTopCenter(), stamp => At(stamp, PdfMarkAnchor.TopCenter, 0, 24)),
    new("AtTopRight", builder => builder.AtTopRight(), stamp => At(stamp, PdfMarkAnchor.TopRight, 24, 24)),
    new("AtMiddleLeft", builder => builder.AtMiddleLeft(), stamp => At(stamp, PdfMarkAnchor.MiddleLeft, 24, 0)),
    new("AtCenter", builder => builder.AtCenter(), stamp => At(stamp, PdfMarkAnchor.Center, 0, 0)),
    new("AtMiddleRight", builder => builder.AtMiddleRight(), stamp => At(stamp, PdfMarkAnchor.MiddleRight, 24, 0)),
    new("AtBottomLeft", builder => builder.AtBottomLeft(), stamp => At(stamp, PdfMarkAnchor.BottomLeft, 24, 24)),
    new("AtBottomCenter", builder => builder.AtBottomCenter(-3, 4), stamp => At(stamp, PdfMarkAnchor.BottomCenter, -3, 4)),
    new("AtBottomRight", builder => builder.AtBottomRight(), stamp => At(stamp, PdfMarkAnchor.BottomRight, 24, 24)),
    new("FromVisibleArea", builder => builder.FromVisibleArea(), stamp => stamp with { Place = stamp.Place with { Area = PdfMarkArea.VisibleArea } }),
    new("FromTrimBox", builder => builder.FromTrimBox(), stamp => stamp with { Place = stamp.Place with { Area = PdfMarkArea.TrimBox } }),
    new("FromMediaBox", builder => builder.FromMediaBox(), stamp => stamp with { Place = stamp.Place with { Area = PdfMarkArea.MediaBox } }))
{
    private static readonly IPdfDocument Letterhead = Substitute.For<IPdfDocument>();
    private static readonly PdfImageSource Logo = PdfImageSource.FromFile("logo.png");
    private static readonly PdfTextStyle Large = PdfTextStyle.CreateBuilder().OfSize(30).Build();
    private static readonly PdfColor Red = new PdfRgbColor(1, 0, 0);
    private static readonly Action<IPdfCanvas> Draw = _ => { };
    private static readonly Action<IPdfCanvas, PdfMarkPage> DrawPage = (_, _) => { };

    protected override PdfStampBuilder Create() => PdfStamp.CreateBuilder().Line("COPY");

    protected override PdfStamp Defaults => new([new PdfStampLine((PdfStampText)"COPY")]);

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord =>
    [
        (nameof(PdfStamp.Id), PdfMarkId.Stamp),
        (nameof(PdfStamp.Id), PdfMarkId.HeaderFooter),
        (nameof(PdfStamp.Id), PdfMarkId.Exhibit),
        (nameof(PdfStamp.Id), PdfMarkId.Bates),
        (nameof(PdfStamp.Opacity), PdfOpacity.Opaque),
    ];

    protected override PdfStampBuilder ToBuilder(PdfStamp options) => options.ToBuilder();

    protected override PdfStamp Build(PdfStampBuilder builder) => builder.Build();

    private static PdfStamp With(PdfStamp stamp, PdfStampElement element) => stamp with { Elements = [.. stamp.Elements, element] };

    private static PdfStamp At(PdfStamp stamp, PdfMarkAnchor anchor, double horizontal, double vertical) =>
        stamp with { Place = stamp.Place with { Anchor = anchor, HorizontalOffset = horizontal, VerticalOffset = vertical } };

    [Fact]
    public void A_stamp_with_nothing_on_it_or_on_no_page_is_not_built()
    {
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Build()).Should().Throw<InvalidOperationException>().WithMessage("*nothing on it*");
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Rule().Build()).Should().Throw<InvalidOperationException>().WithMessage("*nothing on it*");
        FluentActions.Invoking(() => new PdfStamp([])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStamp([null!])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStamp([new PdfStampRule()])).Should().Throw<ArgumentException>().WithMessage("*rules alone*");
        FluentActions.Invoking(() => new PdfStamp(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Pages = PdfPageSelection.Create() }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Defaults with { Pages = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().OnPages()).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_mark_refuses_what_it_cannot_be()
    {
        FluentActions.Invoking(() => Defaults with { Depth = (PdfMarkDepth)2 }).Should().Throw<ArgumentOutOfRangeException>();
#pragma warning disable VO0010 // What a caller that never sets an identifier would give.
        FluentActions.Invoking(() => Defaults with { Id = default }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStampLine(default)).Should().Throw<ArgumentException>();
#pragma warning restore VO0010
        FluentActions.Invoking(() => Defaults with { Style = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Frame = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Place = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfMarkPlace.Center with { Anchor = (PdfMarkAnchor)9 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfMarkPlace.Center with { Area = (PdfMarkArea)3 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfMarkPlace.Center with { HorizontalOffset = double.NaN }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfMarkPlace.Center with { VerticalOffset = double.PositiveInfinity }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().KnownAs(" ")).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Faded(1.1)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Turned(double.NaN)).Should().Throw<ValueObjectException>();
    }

    [Fact]
    public void An_element_refuses_what_draws_nothing()
    {
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Line(" ")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStampLine((PdfStampText)" ")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Line("COPY", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Line("{nobody}")).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => new PdfStampRule(0)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfStampRule(double.NaN)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfStampRule { Color = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Color");
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Rule(1, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfStampDrawing(0, 1, Draw)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfStampDrawing(1, -1, Draw)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfStampDrawing(double.NaN, 1, Draw)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfStampDrawing(1, double.NaN, Draw)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfStampDrawing(1, 1, (Action<IPdfCanvas>)null!)).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("{{x}} {piece}", 6)]
    [InlineData("{page} {piece-page}", 7)]
    [InlineData("{piece-pages}", 0)]
    public void A_field_of_a_piece_is_refused_with_its_place(string text, int position)
    {
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Line(text)).Should().Throw<ArgumentException>().WithMessage($"*position {position} of*").WithParameterName(nameof(text));
        FluentActions.Invoking(() => new PdfStamp([new PdfStampLine((PdfStampText)text)])).Should().Throw<ArgumentException>().WithMessage($"*position {position} of*").WithParameterName("Elements");
    }

    [Fact]
    public void Two_stamps_that_hold_the_same_are_equal()
    {
        var stamp = PdfStamp.CreateBuilder().Line("COPY").Line("of the original").Under().Build();
        var same = PdfStamp.CreateBuilder().Line("COPY").Line("of the original").Under().Build();
        same.Should().Be(stamp);
        same.GetHashCode().Should().Be(stamp.GetHashCode());
        PdfStamp[] others =
        [
            stamp with { Depth = PdfMarkDepth.Over },
            stamp with { Pages = PdfPageSelection.Create(0) },
            stamp with { Elements = [stamp.Elements[0]] },
            stamp with { Style = Large },
            stamp with { Frame = PdfLineFrame.Default },
            stamp with { Place = PdfMarkPlace.Center with { VerticalOffset = 1 } },
            stamp with { Angle = PdfMarkAngle.Create(1) },
        ];
        others.Should().NotContain(stamp);
        stamp.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void A_watermark_is_one_large_line_across_the_page()
    {
        var watermark = PdfStamp.Watermark("COPY");
        watermark.Elements.Should().Equal(new PdfStampLine((PdfStampText)"COPY"));
        watermark.Style.Size.Value.Should().Be(144);
        watermark.Angle.Value.Should().Be(45);
        watermark.Opacity.Value.Should().Be(0.3);
        watermark.Id.Should().Be(PdfMarkId.Stamp);
        FluentActions.Invoking(() => PdfStamp.Watermark(null!)).Should().Throw<ArgumentNullException>();
    }
}
