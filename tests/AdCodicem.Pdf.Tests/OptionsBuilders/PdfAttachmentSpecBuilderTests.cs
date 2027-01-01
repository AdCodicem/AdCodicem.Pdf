using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfAttachmentSpecBuilderTests() : OptionsBuilderTests<PdfAttachmentSpec, PdfAttachmentSpecBuilder>(
    new("OfType", builder => builder.OfType((PdfMediaType)"text/xml"), options => options with { MimeType = (PdfMediaType)"text/xml" }),
    new("WithoutType", builder => builder.WithoutType(), options => options with { MimeType = null }),
    new("DescribedAs", builder => builder.DescribedAs("d"), options => options with { Description = "d" }),
    new("WithoutDescription", builder => builder.WithoutDescription(), options => options with { Description = null }),
    new("FiledUnder", builder => builder.FiledUnder("k"), options => options with { Key = "k" }),
    new("FiledUnderFileName", builder => builder.FiledUnderFileName(), options => options with { Key = null }),
    new("AsSource", builder => builder.AsSource(), options => options with { Relationship = PdfAssociatedFileRelationship.Source }),
    new("AsData", builder => builder.AsData(), options => options with { Relationship = PdfAssociatedFileRelationship.Data }),
    new("AsAlternative", builder => builder.AsAlternative(), options => options with { Relationship = PdfAssociatedFileRelationship.Alternative }),
    new("AsSupplement", builder => builder.AsSupplement(), options => options with { Relationship = PdfAssociatedFileRelationship.Supplement }),
    new("AsEncryptedPayload", builder => builder.AsEncryptedPayload(), options => options with { Relationship = PdfAssociatedFileRelationship.EncryptedPayload }),
    new("AsFormData", builder => builder.AsFormData(), options => options with { Relationship = PdfAssociatedFileRelationship.FormData }),
    new("AsSchema", builder => builder.AsSchema(), options => options with { Relationship = PdfAssociatedFileRelationship.SchemaFile }),
    new("AsUnspecified", builder => builder.AsUnspecified(), options => options with { Relationship = PdfAssociatedFileRelationship.Unspecified }),
    new("WithoutRelationship", builder => builder.WithoutRelationship(), options => options with { Relationship = null }),
    new("CreatedOn", builder => builder.CreatedOn(DateTimeOffset.UnixEpoch), options => options with { CreationDate = DateTimeOffset.UnixEpoch }),
    new("WithoutCreationDate", builder => builder.WithoutCreationDate(), options => options with { CreationDate = null }),
    new("ModifiedOn", builder => builder.ModifiedOn(DateTimeOffset.UnixEpoch), options => options with { ModificationDate = DateTimeOffset.UnixEpoch }),
    new("WithoutModificationDate", builder => builder.WithoutModificationDate(), options => options with { ModificationDate = null }),
    new("AsPdfA", builder => builder.AsPdfA(), options => options with { IsPdfA = true }),
    new("NotPdfA", builder => builder.NotPdfA(), options => options with { IsPdfA = false }),
    new("RenameOnCollision", builder => builder.RenameOnCollision(), options => options with { Collision = PdfAttachmentCollision.Rename }),
    new("RefuseCollision", builder => builder.RefuseCollision(), options => options with { Collision = PdfAttachmentCollision.Refuse }),
    new("Compress", builder => builder.Compress(), options => options with { Compress = true }),
    new("StoreUncompressed", builder => builder.StoreUncompressed(), options => options with { Compress = false }))
{
    protected override PdfAttachmentSpecBuilder Create() => PdfAttachmentSpec.CreateBuilder("a.txt", static () => Stream.Null);

    protected override PdfAttachmentSpec Defaults => new("a.txt", static () => Stream.Null);

    protected override PdfAttachmentSpecBuilder ToBuilder(PdfAttachmentSpec options) => options.ToBuilder();

    protected override PdfAttachmentSpec Build(PdfAttachmentSpecBuilder builder) => builder.Build();
}
