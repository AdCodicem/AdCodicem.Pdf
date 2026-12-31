using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfCaretBuilderTests() : OptionsBuilderTests<PdfCaret, PdfCaretBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), caret => caret with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), caret => caret with { Name = null }),
    new("Saying", builder => builder.Saying("To check"), caret => caret with { Contents = "To check" }),
    new("WithoutContents", builder => builder.WithoutContents(), caret => caret with { Contents = null }),
    new("At", builder => builder.At(Noon), caret => caret with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), caret => caret with { Date = null }),
    new("Unlocked", builder => builder.Unlocked(), caret => caret with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), caret => caret with { IsLocked = true }),
    new("InLayer", builder => builder.InLayer("Review"), caret => caret with { Layer = (PdfLayerName)"Review" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), caret => caret with { Layer = null }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), caret => caret with { Visibility = PdfVisibility.EverywhereAlike }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), caret => caret with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), caret => caret with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), caret => caret with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfRgbColor(1, 0, 0)), caret => caret with { Color = new PdfRgbColor(1, 0, 0) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), caret => caret with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("By", builder => builder.By("Me Martin"), caret => caret with { Author = "Me Martin" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), caret => caret with { Author = null }),
    new("About", builder => builder.About("Clause 4"), caret => caret with { Subject = "Clause 4" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), caret => caret with { Subject = null }),
    new("Faded", builder => builder.Faded(0.5), caret => caret with { Opacity = PdfOpacity.Create(0.5) }),
    new("OfHeight", builder => builder.OfHeight(12), caret => caret with { Height = (PdfLength)12 }),
    new("WithoutSymbol", builder => builder.WithoutSymbol(), caret => caret with { IsParagraph = false }),
    new("NewParagraph", builder => builder.NewParagraph(), caret => caret with { IsParagraph = true }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));

    protected override PdfCaretBuilder Create() => PdfCaret.CreateBuilder(10, 20);

    protected override PdfCaret Defaults => PdfCaret.At(10, 20);

    protected override PdfCaretBuilder ToBuilder(PdfCaret options) => options.ToBuilder();

    protected override PdfCaret Build(PdfCaretBuilder builder) => builder.Build();

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfCaret.Opacity), PdfOpacity.Opaque)];
}
