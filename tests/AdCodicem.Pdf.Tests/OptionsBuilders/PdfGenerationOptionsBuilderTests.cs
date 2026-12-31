using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfGenerationOptionsBuilderTests() : OptionsBuilderTests<PdfGenerationOptions, PdfGenerationOptionsBuilder>(
    new("WritePdf17", builder => builder.WritePdf17(), options => options with { Version = PdfOutputVersion.Pdf17 }),
    new("WritePdf20", builder => builder.WritePdf20(), options => options with { Version = PdfOutputVersion.Pdf20 }),
    new(
        "DescribedBy",
        builder => builder.DescribedBy(information => information.Titled("Report")),
        options => options with { Information = (options.Information ?? new PdfDocumentInformation()) with { Title = "Report" } }),
    new("WithoutInformation", builder => builder.WithoutInformation(), options => options with { Information = null }),
    new("InLanguage", builder => builder.InLanguage((PdfLanguage)"fr-FR"), options => options with { Language = (PdfLanguage)"fr-FR" }),
    new("WithoutLanguage", builder => builder.WithoutLanguage(), options => options with { Language = null }),
    new("ViewedWith", builder => builder.ViewedWith(viewer => viewer.PrintUnscaled()), options => options with { ViewerPreferences = options.ViewerPreferences with { PrintScaling = PdfPrintScaling.None } }),
    new("WithoutViewerPreferences", builder => builder.WithoutViewerPreferences(), options => options with { ViewerPreferences = PdfViewerPreferences.None }),
    new("SetDocumentId", builder => builder.SetDocumentId(Id), options => options with { DocumentId = Id }),
    new("DeriveDocumentId", builder => builder.DeriveDocumentId(), options => options with { DocumentId = null }),
    new("Compress", builder => builder.Compress(), options => options with { Compress = true }),
    new("StoreUncompressed", builder => builder.StoreUncompressed(), options => options with { Compress = false }),
    new("DrawMissingCharacters", builder => builder.DrawMissingCharacters(), options => options with { MissingCharacters = PdfMissingCharacterPolicy.Draw }),
    new("RefuseMissingCharacters", builder => builder.RefuseMissingCharacters(), options => options with { MissingCharacters = PdfMissingCharacterPolicy.Refuse }))
{
    private static readonly PdfDocumentId Id = new("0123456789abcdef"u8, "fedcba9876543210"u8);

    protected override PdfGenerationOptionsBuilder Create() => PdfGenerationOptions.CreateBuilder();

    protected override PdfGenerationOptions Defaults => PdfGenerationOptions.Default;

    protected override PdfGenerationOptionsBuilder ToBuilder(PdfGenerationOptions options) => options.ToBuilder();

    protected override PdfGenerationOptions Build(PdfGenerationOptionsBuilder builder) => builder.Build();
}
