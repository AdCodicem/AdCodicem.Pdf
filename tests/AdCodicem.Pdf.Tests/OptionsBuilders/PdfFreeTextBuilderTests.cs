using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfFreeTextBuilderTests() : OptionsBuilderTests<PdfFreeText, PdfFreeTextBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), text => text with { Name = PdfAnnotationName.Create("a") }),
    new("Saying", builder => builder.Saying("Other"), text => text with { Contents = "Other" }),
    new("At", builder => builder.At(Noon), text => text with { Date = Noon }),
    new("Unlocked", builder => builder.Unlocked(), text => text with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), text => text with { IsLocked = true }),
    new("InLayer", builder => builder.InLayer("Review"), text => text with { Layer = "Review" }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), text => text with { Visibility = PdfAnnotationVisibility.EverywhereAlike }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), text => text with { Visibility = PdfAnnotationVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), text => text with { Visibility = PdfAnnotationVisibility.OnlyOnScreen }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), text => text with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfRgbColor(0, 0, 1)), text => text with { Color = new PdfRgbColor(0, 0, 1) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), text => text with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("By", builder => builder.By("Me Martin"), text => text with { Author = "Me Martin" }),
    new("About", builder => builder.About("Clause 4"), text => text with { Subject = "Clause 4" }),
    new("Faded", builder => builder.Faded(0.5), text => text with { Opacity = PdfOpacity.Create(0.5) }),
    new("StyledAs", builder => builder.StyledAs(Large), text => text with { Style = Large }),
    new("StyledAs", builder => builder.StyledAs(style => style.OfSize(30)), text => text with { Style = text.Style with { Size = 30 } }),
    new("AlignedLeft", builder => builder.AlignedLeft(), text => text with { Alignment = PdfTextAlignment.Left }),
    new("AlignedCenter", builder => builder.AlignedCenter(), text => text with { Alignment = PdfTextAlignment.Center }),
    new("AlignedRight", builder => builder.AlignedRight(), text => text with { Alignment = PdfTextAlignment.Right }),
    new("Unframed", builder => builder.Unframed(), text => text with { Frame = PdfStampFrame.None }),
    new("Framed", builder => builder.Framed(PdfLineFrame.Default), text => text with { Frame = PdfLineFrame.Default }),
    new("Framed", builder => builder.Framed(frame => frame.Padded(2)), text => text with { Frame = PdfLineFrame.Default with { Padding = 2 } }),
    new("Plain", builder => builder.Plain(), text => text with { Kind = PdfFreeTextKind.Plain }),
    new("PointingAt", builder => builder.PointingAt(Tip), text => text with { Kind = new PdfCalloutFreeText(Tip) }),
    new("PointingAt", builder => builder.PointingAt(Tip, PdfLineEnding.Circle), text => text with { Kind = new PdfCalloutFreeText(Tip) { Ending = PdfLineEnding.Circle } }),
    new("Typewritten", builder => builder.Typewritten(), text => text with { Kind = PdfFreeTextKind.Typewritten }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly PdfRectangle Area = new(10, 20, 110, 62);
    private static readonly PdfPoint Tip = new(150, 150);
    private static readonly PdfTextStyle Large = PdfTextStyle.CreateBuilder().OfSize(30).Build();

    protected override PdfFreeTextBuilder Create() => PdfFreeText.CreateBuilder(Area, "To check");

    protected override PdfFreeText Defaults => PdfFreeText.In(Area, "To check");

    protected override PdfFreeTextBuilder ToBuilder(PdfFreeText options) => options.ToBuilder();

    protected override PdfFreeText Build(PdfFreeTextBuilder builder) => builder.Build();

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfFreeText.Opacity), PdfOpacity.Opaque)];
}
