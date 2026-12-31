using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfExhibitStampBuilderTests() : OptionsBuilderTests<PdfExhibitStamp, PdfExhibitStampBuilder>(
    new("Line", builder => builder.Line("{piece}"), stamp => With(stamp, new PdfStampLine((PdfStampText)"{piece}"))),
    new("Line", builder => builder.Line("{piece}", Large), stamp => With(stamp, new PdfStampLine((PdfStampText)"{piece}", Large))),
    new("Drawing", builder => builder.Drawing(10, 20, Draw), stamp => stamp with { Drawing = new PdfExhibitDrawing(10, 20, Draw) }),
    new("WithoutDrawing", builder => builder.WithoutDrawing(), stamp => stamp with { Drawing = null }),
    new("LeavePagesUnnumbered", builder => builder.LeavePagesUnnumbered(), stamp => stamp with { PageNumbers = null }),
    new("NumberPages", builder => builder.NumberPages("{piece-page}/{piece-pages}"), stamp => stamp with { PageNumbers = (PdfStampText)"{piece-page}/{piece-pages}" }),
    new("OnFirstPage", builder => builder.OnFirstPage(), stamp => stamp with { Extent = PdfExhibitExtent.FirstPage }),
    new("OnEveryPage", builder => builder.OnEveryPage(), stamp => stamp with { Extent = PdfExhibitExtent.EveryPage }),
    new("WithoutSeparators", builder => builder.WithoutSeparators(), stamp => stamp with { Separators = null }),
    new("InsertSeparators", builder => builder.InsertSeparators(), stamp => stamp with { Separators = (PdfStampText)"{piece}" }),
    new("InsertSeparators", builder => builder.InsertSeparators("Exhibit {piece}"), stamp => stamp with { Separators = (PdfStampText)"Exhibit {piece}" }),
    new("StyledAs", builder => builder.StyledAs(Large), stamp => stamp with { Style = Large }),
    new("StyledAs", builder => builder.StyledAs(style => style.OfSize(31)), stamp => stamp with { Style = stamp.Style with { Size = (PdfLength)31 } }),
    new("Unframed", builder => builder.Unframed(), stamp => stamp with { Frame = PdfStampFrame.None }),
    new("Framed", builder => builder.Framed(PdfLineFrame.Default), stamp => stamp with { Frame = PdfLineFrame.Default }),
    new("Framed", builder => builder.Framed(frame => frame.Rounded()), stamp => stamp with { Frame = PdfLineFrame.Default with { Corners = PdfFrameCorners.Rounded } }),
    new("KnownAs", builder => builder.KnownAs("other"), stamp => stamp with { Id = PdfMarkId.Create("other") }),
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
    private static readonly PdfTextStyle Large = PdfTextStyle.CreateBuilder().OfSize(30).Build();

    private static readonly Action<IPdfCanvas, PdfExhibitPage> Draw = (_, _) => { };

    protected override PdfExhibitStampBuilder Create() => PdfExhibitStamp.CreateBuilder().Line("Exhibit");

    protected override PdfExhibitStamp Defaults => new([new PdfStampLine((PdfStampText)"Exhibit")]);

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord =>
    [
        (nameof(PdfExhibitStamp.Id), PdfMarkId.Stamp),
        (nameof(PdfExhibitStamp.Id), PdfMarkId.HeaderFooter),
        (nameof(PdfExhibitStamp.Id), PdfMarkId.Exhibit),
        (nameof(PdfExhibitStamp.Id), PdfMarkId.Bates),
        (nameof(PdfExhibitStamp.Opacity), PdfOpacity.Opaque),
    ];

    protected override PdfExhibitStampBuilder ToBuilder(PdfExhibitStamp options) => options.ToBuilder();

    protected override PdfExhibitStamp Build(PdfExhibitStampBuilder builder) => builder.Build();

    private static PdfExhibitStamp With(PdfExhibitStamp stamp, PdfStampLine line) => stamp with { Lines = [.. stamp.Lines, line] };

    private static PdfExhibitStamp At(PdfExhibitStamp stamp, PdfMarkAnchor anchor, double horizontal, double vertical) =>
        stamp with { Place = stamp.Place with { Anchor = anchor, HorizontalOffset = horizontal, VerticalOffset = vertical } };

    [Fact]
    public void An_exhibit_stamp_refuses_what_it_cannot_be()
    {
        FluentActions.Invoking(() => PdfExhibitStamp.CreateBuilder().Build()).Should().Throw<InvalidOperationException>().WithMessage("*says nothing*");
        FluentActions.Invoking(() => new PdfExhibitStamp([])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfExhibitStamp([null!])).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfExhibitStamp(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Style = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Frame = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Place = null! }).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Defaults with { Extent = (PdfExhibitExtent)2 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Defaults with { PageNumbers = (PdfStampText)" " }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Defaults with { Separators = (PdfStampText)" " }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Defaults with { Separators = (PdfStampText)"{piece} {piece-page}" }).Should().Throw<ArgumentException>().WithMessage("*position 8*no page of the piece*");
        FluentActions.Invoking(() => Create().InsertSeparators("{piece-page}")).Should().Throw<ArgumentException>().WithParameterName("text");
        FluentActions.Invoking(() => Create().InsertSeparators(" ")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Create().NumberPages("")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Create().Line(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Line("A", null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().StyledAs((PdfTextStyle)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().StyledAs((Action<PdfTextStyleBuilder>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Framed((PdfLineFrame)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Create().Framed((Action<PdfLineFrameBuilder>)null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void The_lines_given_are_copied()
    {
        var lines = new List<PdfStampLine> { new((PdfStampText)"A") };
        var stamp = new PdfExhibitStamp(lines);
        lines.Clear();
        stamp.Lines.Should().ContainSingle();
    }

    [Fact]
    public void Two_exhibit_stamps_that_hold_the_same_are_equal()
    {
        static PdfExhibitStamp Built() => PdfExhibitStamp.French("Martin").ToBuilder().InsertSeparators().Build();
        var stamp = Built();
        var same = Built();
        same.Should().NotBeSameAs(stamp).And.Be(stamp);
        same.GetHashCode().Should().Be(stamp.GetHashCode());
        PdfExhibitStamp[] others =
        [
            stamp with { Depth = PdfMarkDepth.Under },
            stamp with { Lines = [stamp.Lines[0]] },
            stamp with { Lines = [.. stamp.Lines, stamp.Lines[0]] },
            stamp with { Style = stamp.Style with { Size = (PdfLength)40 } },
            stamp with { Frame = PdfStampFrame.None },
            stamp with { Place = PdfMarkPlace.Center },
            stamp with { Extent = PdfExhibitExtent.EveryPage },
            stamp with { PageNumbers = null },
            stamp with { Separators = null },
            stamp with { Drawing = new PdfExhibitDrawing(1, 1, Draw) },
        ];
        stamp.Equals(stamp).Should().BeTrue();
        others.Should().NotContain(stamp);
        others.Select(other => other.GetHashCode()).Should().NotContain(stamp.GetHashCode());
        stamp.Equals(null).Should().BeFalse();
    }

    /// <summary>The wording settled with the maintainer (ADR 74): nothing else in the library writes French.</summary>
    [Fact]
    public void The_french_preset_is_the_firm_the_piece_and_the_date_in_a_frame()
    {
        var expected = PdfExhibitStamp.CreateBuilder().Line("Martin {{& Cie}}").Line("Pièce n°\u00A0{piece}").NumberPages("p. {piece-page}/{piece-pages}").Framed(PdfLineFrame.Default);
        PdfExhibitStamp.French("Martin {& Cie}").Should().Be(expected.Build());
        PdfExhibitStamp.French("Martin {& Cie}", new DateOnly(2026, 2, 3)).Should().Be(expected.Line("03/02/2026").Build());
        FluentActions.Invoking(() => PdfExhibitStamp.French(" ")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => PdfExhibitStamp.French(null!, default)).Should().Throw<ArgumentNullException>();
    }
}
