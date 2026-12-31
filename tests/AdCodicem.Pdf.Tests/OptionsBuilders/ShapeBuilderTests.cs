using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

/// <summary>What the builder of a shape has of every shape's, with the verbs of its own each derived class adds.</summary>
public abstract class ShapeBuilderTests<TShape, TBuilder>(params OptionsBuilderTests<TShape, TBuilder>.Verb[] own) : OptionsBuilderTests<TShape, TBuilder>([.. Common, .. own])
    where TShape : PdfShape
    where TBuilder : PdfShapeBuilder<TBuilder>
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));

    private static Verb[] Common =>
    [
        Of("KnownAs", builder => builder.KnownAs("a"), shape => shape with { Name = PdfAnnotationName.Create("a") }),
        Of("WithoutName", builder => builder.WithoutName(), shape => shape with { Name = null }),
        Of("Saying", builder => builder.Saying("To check"), shape => shape with { Contents = "To check" }),
        Of("WithoutContents", builder => builder.WithoutContents(), shape => shape with { Contents = null }),
        Of("At", builder => builder.At(Noon), shape => shape with { Date = Noon }),
        Of("WithoutDate", builder => builder.WithoutDate(), shape => shape with { Date = null }),
        Of("Unlocked", builder => builder.Unlocked(), shape => shape with { IsLocked = false }),
        Of("Locked", builder => builder.Locked(), shape => shape with { IsLocked = true }),
        Of("InLayer", builder => builder.InLayer("Review"), shape => shape with { Layer = (PdfLayerName)"Review" }),
        Of("WithoutLayer", builder => builder.WithoutLayer(), shape => shape with { Layer = null }),
        Of("EverywhereAlike", builder => builder.EverywhereAlike(), shape => shape with { Visibility = PdfVisibility.EverywhereAlike }),
        Of("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), shape => shape with { Visibility = PdfVisibility.OnlyWhenPrinted }),
        Of("OnlyOnScreen", builder => builder.OnlyOnScreen(), shape => shape with { Visibility = PdfVisibility.OnlyOnScreen }),
        Of("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), shape => shape with { Color = new PdfGrayColor(0.5) }),
        Of("Colored", builder => builder.Colored(new PdfRgbColor(0, 0, 1)), shape => shape with { Color = new PdfRgbColor(0, 0, 1) }),
        Of("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), shape => shape with { Color = new PdfCmykColor(1, 0, 0, 0) }),
        Of("By", builder => builder.By("Me Martin"), shape => shape with { Author = "Me Martin" }),
        Of("WithoutAuthor", builder => builder.WithoutAuthor(), shape => shape with { Author = null }),
        Of("About", builder => builder.About("Clause 4"), shape => shape with { Subject = "Clause 4" }),
        Of("WithoutSubject", builder => builder.WithoutSubject(), shape => shape with { Subject = null }),
        Of("Faded", builder => builder.Faded(0.5), shape => shape with { Opacity = PdfOpacity.Create(0.5) }),
        Of("Outlined", builder => builder.Outlined(2.5), shape => shape with { LineWidth = (PdfLength)2.5 }),
    ];

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfShape.Opacity), PdfOpacity.Opaque)];

    private static Verb Of(string name, Func<TBuilder, TBuilder> call, Func<PdfShape, PdfShape> expected) => new(name, call, shape => (TShape)expected(shape));
}

/// <summary>What the builder of a shape with an inside has of each of them.</summary>
public abstract class FilledShapeBuilderTests<TShape, TBuilder>(params OptionsBuilderTests<TShape, TBuilder>.Verb[] own) : ShapeBuilderTests<TShape, TBuilder>([.. Common, .. own])
    where TShape : PdfFilledShape
    where TBuilder : PdfFilledShapeBuilder<TBuilder>
{
    private static Verb[] Common =>
    [
        Of("Solid", builder => builder.Solid(), shape => shape with { LineStyle = PdfLineStyle.Solid }),
        Of("Dashed", builder => builder.Dashed(4, 2), shape => shape with { LineStyle = PdfLineStyle.Dashed(4, 2) }),
        Of("Unfilled", builder => builder.Unfilled(), shape => shape with { Fill = null }),
        Of("Filled", builder => builder.Filled(new PdfGrayColor(0.9)), shape => shape with { Fill = new PdfGrayColor(0.9) }),
        Of("Filled", builder => builder.Filled(new PdfRgbColor(1, 1, 0)), shape => shape with { Fill = new PdfRgbColor(1, 1, 0) }),
        Of("Filled", builder => builder.Filled(new PdfCmykColor(0, 0, 1, 0)), shape => shape with { Fill = new PdfCmykColor(0, 0, 1, 0) }),
    ];

    private static Verb Of(string name, Func<TBuilder, TBuilder> call, Func<PdfFilledShape, PdfFilledShape> expected) => new(name, call, shape => (TShape)expected(shape));
}

public sealed class PdfSquareBuilderTests() : FilledShapeBuilderTests<PdfSquare, PdfSquareBuilder>
{
    private static readonly PdfRectangle Area = new(10, 20, 110, 80);

    protected override PdfSquareBuilder Create() => PdfSquare.CreateBuilder(Area);

    protected override PdfSquare Defaults => PdfSquare.In(Area);

    protected override PdfSquareBuilder ToBuilder(PdfSquare options) => options.ToBuilder();

    protected override PdfSquare Build(PdfSquareBuilder builder) => builder.Build();
}

public sealed class PdfCircleBuilderTests() : FilledShapeBuilderTests<PdfCircle, PdfCircleBuilder>
{
    private static readonly PdfRectangle Area = new(10, 20, 110, 80);

    protected override PdfCircleBuilder Create() => PdfCircle.CreateBuilder(Area);

    protected override PdfCircle Defaults => PdfCircle.In(Area);

    protected override PdfCircleBuilder ToBuilder(PdfCircle options) => options.ToBuilder();

    protected override PdfCircle Build(PdfCircleBuilder builder) => builder.Build();
}

public sealed class PdfPolygonBuilderTests() : FilledShapeBuilderTests<PdfPolygon, PdfPolygonBuilder>
{
    private static readonly PdfPoint[] Points = [new(10, 20), new(110, 20), new(60, 80)];

    protected override PdfPolygonBuilder Create() => PdfPolygon.CreateBuilder(Points);

    protected override PdfPolygon Defaults => PdfPolygon.Through(Points);

    protected override PdfPolygonBuilder ToBuilder(PdfPolygon options) => options.ToBuilder();

    protected override PdfPolygon Build(PdfPolygonBuilder builder) => builder.Build();
}

public sealed class PdfPolylineBuilderTests() : FilledShapeBuilderTests<PdfPolyline, PdfPolylineBuilder>(
[
    .. PdfLineEnding.KnownValues.Select(ending => new Verb("StartingIn", builder => builder.StartingIn(ending), shape => shape with { StartEnding = ending })),
    .. PdfLineEnding.KnownValues.Select(ending => new Verb("EndingIn", builder => builder.EndingIn(ending), shape => shape with { EndEnding = ending })),
])
{
    private static readonly PdfPoint[] Points = [new(10, 20), new(110, 20), new(60, 80)];

    protected override PdfPolylineBuilder Create() => PdfPolyline.CreateBuilder(Points);

    protected override PdfPolyline Defaults => PdfPolyline.Through(Points);

    protected override PdfPolylineBuilder ToBuilder(PdfPolyline options) => options.ToBuilder();

    protected override PdfPolyline Build(PdfPolylineBuilder builder) => builder.Build();
}

public sealed class PdfLineBuilderTests() : FilledShapeBuilderTests<PdfLine, PdfLineBuilder>(
[
    .. PdfLineEnding.KnownValues.Select(ending => new Verb("StartingIn", builder => builder.StartingIn(ending), shape => shape with { StartEnding = ending })),
    .. PdfLineEnding.KnownValues.Select(ending => new Verb("EndingIn", builder => builder.EndingIn(ending), shape => shape with { EndEnding = ending })),
    new Verb("Uncaptioned", builder => builder.Uncaptioned(), shape => shape with { IsCaptioned = false }),
    new Verb("Captioned", builder => builder.Captioned("12 m"), shape => shape with { Contents = "12 m", IsCaptioned = true }),
    new Verb("WithoutLeaders", builder => builder.WithoutLeaders(), shape => shape with { LeaderLength = 0 }),
    new Verb("WithLeaders", builder => builder.WithLeaders(-15), shape => shape with { LeaderLength = -15 }),
])
{
    private static readonly PdfPoint Start = new(10, 20);
    private static readonly PdfPoint End = new(110, 80);

    protected override PdfLineBuilder Create() => PdfLine.CreateBuilder(Start, End);

    protected override PdfLine Defaults => PdfLine.Between(Start, End);

    protected override PdfLineBuilder ToBuilder(PdfLine options) => options.ToBuilder();

    protected override PdfLine Build(PdfLineBuilder builder) => builder.Build();
}

public sealed class PdfInkBuilderTests() : ShapeBuilderTests<PdfInk, PdfInkBuilder>
{
    private static readonly PdfPoint[][] Strokes = [[new(10, 20), new(110, 20)], [new(60, 80)]];

    protected override PdfInkBuilder Create() => PdfInk.CreateBuilder(Strokes);

    protected override PdfInk Defaults => PdfInk.Along(Strokes);

    protected override PdfInkBuilder ToBuilder(PdfInk options) => options.ToBuilder();

    protected override PdfInk Build(PdfInkBuilder builder) => builder.Build();
}
