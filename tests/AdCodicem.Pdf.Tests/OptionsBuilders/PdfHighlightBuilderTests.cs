using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfHighlightBuilderTests() : OptionsBuilderTests<PdfHighlight, PdfHighlightBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), highlight => highlight with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), highlight => highlight with { Name = null }),
    new("Saying", builder => builder.Saying("To check"), highlight => highlight with { Contents = "To check" }),
    new("WithoutContents", builder => builder.WithoutContents(), highlight => highlight with { Contents = null }),
    new("At", builder => builder.At(Noon), highlight => highlight with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), highlight => highlight with { Date = null }),
    new("Unlocked", builder => builder.Unlocked(), highlight => highlight with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), highlight => highlight with { IsLocked = true }),
    new("InLayer", builder => builder.InLayer("Review"), highlight => highlight with { Layer = (PdfLayerName)"Review" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), highlight => highlight with { Layer = null }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), highlight => highlight with { Visibility = PdfVisibility.EverywhereAlike }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), highlight => highlight with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), highlight => highlight with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), highlight => highlight with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfRgbColor(1, 0, 0)), highlight => highlight with { Color = new PdfRgbColor(1, 0, 0) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), highlight => highlight with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("By", builder => builder.By("Me Martin"), highlight => highlight with { Author = "Me Martin" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), highlight => highlight with { Author = null }),
    new("About", builder => builder.About("Clause 4"), highlight => highlight with { Subject = "Clause 4" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), highlight => highlight with { Subject = null }),
    new("Faded", builder => builder.Faded(0.5), highlight => highlight with { Opacity = PdfOpacity.Create(0.5) }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly PdfQuad[] Quads = [new(new PdfRectangle(10, 20, 110, 32))];

    protected override PdfHighlightBuilder Create() => PdfHighlight.CreateBuilder(Quads);

    protected override PdfHighlight Defaults => PdfHighlight.Over(Quads);

    protected override PdfHighlightBuilder ToBuilder(PdfHighlight options) => options.ToBuilder();

    protected override PdfHighlight Build(PdfHighlightBuilder builder) => builder.Build();

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfHighlight.Opacity), PdfOpacity.Opaque)];
}
