using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfImpositionOptionsBuilderTests() : OptionsBuilderTests<PdfImpositionOptions, PdfImpositionOptionsBuilder>(
    new("AsGrid", builder => builder.AsGrid(2, 3), options => options with { Layout = PdfImpositionLayout.Grid(2, 3) }),
    new("AsGridReadDown", builder => builder.AsGridReadDown(2, 3), options => options with { Layout = PdfImpositionLayout.Grid(2, 3, PdfGridOrder.Down) }),
    new("AsBooklet", builder => builder.AsBooklet(), options => options with { Layout = PdfImpositionLayout.Booklet }),
    new("OnSheetsFromPages", builder => builder.OnSheetsFromPages(), options => options with { Sheet = PdfImpositionSheet.FromPages }),
    new("OnSheets", builder => builder.OnSheets(PdfPageSize.A3), options => options with { Sheet = PdfImpositionSheet.Of(PdfPageSize.A3) }),
    new("KeepMargins", builder => builder.KeepMargins(12), options => options with { Margin = 12 }),
    new("SpaceCells", builder => builder.SpaceCells(6), options => options with { CellSpacing = 6 }),
    new("WithoutBorders", builder => builder.WithoutBorders(), options => options with { Borders = false }),
    new("DrawBorders", builder => builder.DrawBorders(), options => options with { Borders = true }),
    new("TurnPagesToFit", builder => builder.TurnPagesToFit(), options => options with { TurnPages = true }),
    new("KeepPagesUpright", builder => builder.KeepPagesUpright(), options => options with { TurnPages = false }),
    new("DropAnnotations", builder => builder.FlattenAnnotations().DropAnnotations(), options => options with { FlattenAnnotations = false }),
    new("FlattenAnnotations", builder => builder.FlattenAnnotations(), options => options with { FlattenAnnotations = true }),
    new("SaveWith", builder => builder.SaveWith(save => save.WritePdf20()), options => options with { SaveOptions = options.SaveOptions with { Version = PdfOutputVersion.Pdf20 } }))
{
    protected override PdfImpositionOptionsBuilder Create() => PdfImpositionOptions.CreateBuilder();

    protected override PdfImpositionOptions Defaults => PdfImpositionOptions.Default;

    protected override PdfImpositionOptionsBuilder ToBuilder(PdfImpositionOptions options) => options.ToBuilder();

    protected override PdfImpositionOptions Build(PdfImpositionOptionsBuilder builder) => builder.Build();
}
