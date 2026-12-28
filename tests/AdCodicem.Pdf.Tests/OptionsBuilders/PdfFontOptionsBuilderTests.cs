using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfFontOptionsBuilderTests() : OptionsBuilderTests<PdfFontOptions, PdfFontOptionsBuilder>(
    new("KnownAs", builder => builder.KnownAs(Family), options => options with { Family = Family }),
    new("OfWeight", builder => builder.OfWeight(PdfFontWeight.Black), options => options with { Weight = PdfFontWeight.Black }),
    new("OfWidth", builder => builder.OfWidth(PdfFontWidth.Condensed), options => options with { Width = PdfFontWidth.Condensed }),
    new("Upright", builder => builder.Upright(), options => options with { Slope = PdfFontSlope.Upright }),
    new("Italic", builder => builder.Italic(), options => options with { Slope = PdfFontSlope.Italic }),
    new("Oblique", builder => builder.Oblique(), options => options with { Slope = PdfFontSlope.Oblique }),
    new("AsDescribed", builder => builder.AsDescribed(), _ => new PdfFontOptions()))
{
    private static readonly PdfFontFamily Family = (PdfFontFamily)"Inter";

    protected override PdfFontOptionsBuilder Create() => PdfFontOptions.CreateBuilder();

    protected override PdfFontOptions Defaults => PdfFontOptions.Default;

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord =>
    [
        .. PdfFontWeight.KnownValues.Select(weight => ("Weight", (object)weight)),
        .. PdfFontWidth.KnownValues.Select(width => ("Width", (object)width)),
        .. PdfFontFamily.KnownValues.Select(family => ("Family", (object)family)),
    ];

    protected override PdfFontOptionsBuilder ToBuilder(PdfFontOptions options) => options.ToBuilder();

    protected override PdfFontOptions Build(PdfFontOptionsBuilder builder) => builder.Build();
}
