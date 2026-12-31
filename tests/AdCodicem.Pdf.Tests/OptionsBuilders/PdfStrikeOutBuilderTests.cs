using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfStrikeOutBuilderTests() : OptionsBuilderTests<PdfStrikeOut, PdfStrikeOutBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), strikeOut => strikeOut with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), strikeOut => strikeOut with { Name = null }),
    new("Saying", builder => builder.Saying("To check"), strikeOut => strikeOut with { Contents = "To check" }),
    new("WithoutContents", builder => builder.WithoutContents(), strikeOut => strikeOut with { Contents = null }),
    new("At", builder => builder.At(Noon), strikeOut => strikeOut with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), strikeOut => strikeOut with { Date = null }),
    new("Unlocked", builder => builder.Unlocked(), strikeOut => strikeOut with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), strikeOut => strikeOut with { IsLocked = true }),
    new("InLayer", builder => builder.InLayer("Review"), strikeOut => strikeOut with { Layer = (PdfLayerName)"Review" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), strikeOut => strikeOut with { Layer = null }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), strikeOut => strikeOut with { Visibility = PdfVisibility.EverywhereAlike }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), strikeOut => strikeOut with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), strikeOut => strikeOut with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), strikeOut => strikeOut with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfRgbColor(1, 0, 0)), strikeOut => strikeOut with { Color = new PdfRgbColor(1, 0, 0) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), strikeOut => strikeOut with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("By", builder => builder.By("Me Martin"), strikeOut => strikeOut with { Author = "Me Martin" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), strikeOut => strikeOut with { Author = null }),
    new("About", builder => builder.About("Clause 4"), strikeOut => strikeOut with { Subject = "Clause 4" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), strikeOut => strikeOut with { Subject = null }),
    new("Faded", builder => builder.Faded(0.5), strikeOut => strikeOut with { Opacity = PdfOpacity.Create(0.5) }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly PdfQuad[] Quads = [new(new PdfRectangle(10, 20, 110, 32))];

    protected override PdfStrikeOutBuilder Create() => PdfStrikeOut.CreateBuilder(Quads);

    protected override PdfStrikeOut Defaults => PdfStrikeOut.Over(Quads);

    protected override PdfStrikeOutBuilder ToBuilder(PdfStrikeOut options) => options.ToBuilder();

    protected override PdfStrikeOut Build(PdfStrikeOutBuilder builder) => builder.Build();

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfStrikeOut.Opacity), PdfOpacity.Opaque)];
}
