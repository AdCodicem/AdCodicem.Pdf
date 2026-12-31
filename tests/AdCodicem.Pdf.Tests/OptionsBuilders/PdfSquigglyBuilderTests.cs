using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfSquigglyBuilderTests() : OptionsBuilderTests<PdfSquiggly, PdfSquigglyBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), squiggly => squiggly with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), squiggly => squiggly with { Name = null }),
    new("Saying", builder => builder.Saying("To check"), squiggly => squiggly with { Contents = "To check" }),
    new("WithoutContents", builder => builder.WithoutContents(), squiggly => squiggly with { Contents = null }),
    new("At", builder => builder.At(Noon), squiggly => squiggly with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), squiggly => squiggly with { Date = null }),
    new("Unlocked", builder => builder.Unlocked(), squiggly => squiggly with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), squiggly => squiggly with { IsLocked = true }),
    new("InLayer", builder => builder.InLayer("Review"), squiggly => squiggly with { Layer = (PdfLayerName)"Review" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), squiggly => squiggly with { Layer = null }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), squiggly => squiggly with { Visibility = PdfVisibility.EverywhereAlike }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), squiggly => squiggly with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), squiggly => squiggly with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), squiggly => squiggly with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfRgbColor(1, 0, 0)), squiggly => squiggly with { Color = new PdfRgbColor(1, 0, 0) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), squiggly => squiggly with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("By", builder => builder.By("Me Martin"), squiggly => squiggly with { Author = "Me Martin" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), squiggly => squiggly with { Author = null }),
    new("About", builder => builder.About("Clause 4"), squiggly => squiggly with { Subject = "Clause 4" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), squiggly => squiggly with { Subject = null }),
    new("Faded", builder => builder.Faded(0.5), squiggly => squiggly with { Opacity = PdfOpacity.Create(0.5) }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly PdfQuad[] Quads = [new(new PdfRectangle(10, 20, 110, 32))];

    protected override PdfSquigglyBuilder Create() => PdfSquiggly.CreateBuilder(Quads);

    protected override PdfSquiggly Defaults => PdfSquiggly.Over(Quads);

    protected override PdfSquigglyBuilder ToBuilder(PdfSquiggly options) => options.ToBuilder();

    protected override PdfSquiggly Build(PdfSquigglyBuilder builder) => builder.Build();

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfSquiggly.Opacity), PdfOpacity.Opaque)];
}
