using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfCalloutFreeTextBuilderTests() : OptionsBuilderTests<PdfCalloutFreeText, PdfCalloutFreeTextBuilder>([
    .. PdfLineEnding.KnownValues.Select(ending => new Verb("EndedBy", builder => builder.EndedBy(ending), callout => callout with { Ending = ending })),
    new Verb("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), callout => callout with { Color = new PdfGrayColor(0.5) }),
    new Verb("Colored", builder => builder.Colored(new PdfRgbColor(0, 0, 1)), callout => callout with { Color = new PdfRgbColor(0, 0, 1) }),
    new Verb("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), callout => callout with { Color = new PdfCmykColor(1, 0, 0, 0) })])
{
    private static readonly PdfPoint Tip = new(150, 150);

    protected override PdfCalloutFreeTextBuilder Create() => PdfCalloutFreeText.CreateBuilder(Tip);

    protected override PdfCalloutFreeText Defaults => new(Tip);

    protected override PdfCalloutFreeTextBuilder ToBuilder(PdfCalloutFreeText options) => options.ToBuilder();

    protected override PdfCalloutFreeText Build(PdfCalloutFreeTextBuilder builder) => builder.Build();
}
