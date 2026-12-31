using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfUnderlineBuilderTests() : OptionsBuilderTests<PdfUnderline, PdfUnderlineBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), underline => underline with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), underline => underline with { Name = null }),
    new("Saying", builder => builder.Saying("To check"), underline => underline with { Contents = "To check" }),
    new("WithoutContents", builder => builder.WithoutContents(), underline => underline with { Contents = null }),
    new("At", builder => builder.At(Noon), underline => underline with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), underline => underline with { Date = null }),
    new("Unlocked", builder => builder.Unlocked(), underline => underline with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), underline => underline with { IsLocked = true }),
    new("InLayer", builder => builder.InLayer("Review"), underline => underline with { Layer = (PdfLayerName)"Review" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), underline => underline with { Layer = null }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), underline => underline with { Visibility = PdfVisibility.EverywhereAlike }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), underline => underline with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), underline => underline with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), underline => underline with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfRgbColor(1, 0, 0)), underline => underline with { Color = new PdfRgbColor(1, 0, 0) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), underline => underline with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("By", builder => builder.By("Me Martin"), underline => underline with { Author = "Me Martin" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), underline => underline with { Author = null }),
    new("About", builder => builder.About("Clause 4"), underline => underline with { Subject = "Clause 4" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), underline => underline with { Subject = null }),
    new("Faded", builder => builder.Faded(0.5), underline => underline with { Opacity = PdfOpacity.Create(0.5) }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly PdfQuad[] Quads = [new(new PdfRectangle(10, 20, 110, 32))];

    protected override PdfUnderlineBuilder Create() => PdfUnderline.CreateBuilder(Quads);

    protected override PdfUnderline Defaults => PdfUnderline.Over(Quads);

    protected override PdfUnderlineBuilder ToBuilder(PdfUnderline options) => options.ToBuilder();

    protected override PdfUnderline Build(PdfUnderlineBuilder builder) => builder.Build();

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfUnderline.Opacity), PdfOpacity.Opaque)];
}
