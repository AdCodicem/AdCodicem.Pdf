using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfDocumentInformationBuilderTests() : OptionsBuilderTests<PdfDocumentInformation, PdfDocumentInformationBuilder>(
    new("Titled", builder => builder.Titled("x"), options => options with { Title = "x" }),
    new("WithoutTitle", builder => builder.WithoutTitle(), options => options with { Title = null }),
    new("WrittenBy", builder => builder.WrittenBy("x"), options => options with { Author = "x" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), options => options with { Author = null }),
    new("About", builder => builder.About("x"), options => options with { Subject = "x" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), options => options with { Subject = null }),
    new("IndexedUnder", builder => builder.IndexedUnder("x"), options => options with { Keywords = "x" }),
    new("WithoutKeywords", builder => builder.WithoutKeywords(), options => options with { Keywords = null }),
    new("CreatedWith", builder => builder.CreatedWith("x"), options => options with { Creator = "x" }),
    new("WithoutCreator", builder => builder.WithoutCreator(), options => options with { Creator = null }),
    new("ProducedBy", builder => builder.ProducedBy("x"), options => options with { Producer = "x" }),
    new("WithoutProducer", builder => builder.WithoutProducer(), options => options with { Producer = null }),
    new("CreatedOn", builder => builder.CreatedOn(DateTimeOffset.UnixEpoch), options => options with { CreationDate = DateTimeOffset.UnixEpoch }),
    new("WithoutCreationDate", builder => builder.WithoutCreationDate(), options => options with { CreationDate = null }),
    new("ModifiedOn", builder => builder.ModifiedOn(DateTimeOffset.UnixEpoch), options => options with { ModificationDate = DateTimeOffset.UnixEpoch }),
    new("WithoutModificationDate", builder => builder.WithoutModificationDate(), options => options with { ModificationDate = null }))
{
    protected override PdfDocumentInformationBuilder Create() => PdfDocumentInformation.CreateBuilder();

    protected override PdfDocumentInformation Defaults => new();

    protected override PdfDocumentInformationBuilder ToBuilder(PdfDocumentInformation options) => options.ToBuilder();

    protected override PdfDocumentInformation Build(PdfDocumentInformationBuilder builder) => builder.Build();
}
