using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfLinkBuilderTests() : OptionsBuilderTests<PdfLink, PdfLinkBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), link => link with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), link => link with { Name = null }),
    new("Saying", builder => builder.Saying("The contract"), link => link with { Contents = "The contract" }),
    new("WithoutContents", builder => builder.WithoutContents(), link => link with { Contents = null }),
    new("At", builder => builder.At(Noon), link => link with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), link => link with { Date = null }),
    new("Unlocked", builder => builder.Unlocked(), link => link with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), link => link with { IsLocked = true }),
    new("InLayer", builder => builder.InLayer("Review"), link => link with { Layer = (PdfLayerName)"Review" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), link => link with { Layer = null }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), link => link with { Visibility = PdfVisibility.EverywhereAlike }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), link => link with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), link => link with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("Unframed", builder => builder.Unframed(), link => link with { Frame = null }),
    new("Framed", builder => builder.Framed(2, new PdfRgbColor(1, 0, 0)), link => link with { Frame = new PdfLinkFrame((PdfLength)2, new PdfRgbColor(1, 0, 0)) }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly PdfRectangle Area = new(10, 20, 110, 32);
    private static readonly PdfLinkTarget Target = PdfLinkTarget.ToPage((PdfPageIndex)1);

    protected override PdfLinkBuilder Create() => PdfLink.CreateBuilder(Area, Target);

    protected override PdfLink Defaults => PdfLink.In(Area, Target);

    protected override PdfLinkBuilder ToBuilder(PdfLink options) => options.ToBuilder();

    protected override PdfLink Build(PdfLinkBuilder builder) => builder.Build();
}
