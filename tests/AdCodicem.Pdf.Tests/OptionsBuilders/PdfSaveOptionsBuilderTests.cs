using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfSaveOptionsBuilderTests() : OptionsBuilderTests<PdfSaveOptions, PdfSaveOptionsBuilder>(
    new("WriteIncrementally", builder => builder.WriteIncrementally(), options => options with { Mode = PdfSaveMode.Incremental }),
    new("RewriteFully", builder => builder.RewriteFully(), options => options with { Mode = PdfSaveMode.FullRewrite }),
    new("WritePdf17", builder => builder.WritePdf17(), options => options with { Version = PdfOutputVersion.Pdf17 }),
    new("WritePdf20", builder => builder.WritePdf20(), options => options with { Version = PdfOutputVersion.Pdf20 }),
    new("KeepVersion", builder => builder.KeepVersion(), options => options with { Version = null }),
    new("WriteCrossReferenceTable", builder => builder.WriteCrossReferenceTable(), options => options with { CrossReference = PdfCrossReferenceFormat.Table }),
    new("WriteCrossReferenceStream", builder => builder.WriteCrossReferenceStream(), options => options with { CrossReference = PdfCrossReferenceFormat.Stream }),
    new("ChooseCrossReference", builder => builder.ChooseCrossReference(), options => options with { CrossReference = PdfCrossReferenceFormat.Auto }),
    new("PackObjects", builder => builder.PackObjects(), options => options with { ObjectStreams = PdfObjectStreamMode.Generate }),
    new("UnpackObjects", builder => builder.UnpackObjects(), options => options with { ObjectStreams = PdfObjectStreamMode.Never }),
    new("ChooseObjectPacking", builder => builder.ChooseObjectPacking(), options => options with { ObjectStreams = PdfObjectStreamMode.Auto }),
    new("SetDocumentId", builder => builder.SetDocumentId(new PdfDocumentId([1], [2])), options => options with { DocumentId = new PdfDocumentId([1], [2]) }),
    new("KeepDocumentId", builder => builder.KeepDocumentId(), options => options with { DocumentId = null }),
    new("AllowInvalidatingSignatures", builder => builder.AllowInvalidatingSignatures(), options => options with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }),
    new("ProtectSignatures", builder => builder.ProtectSignatures(), options => options with { Signatures = PdfSignaturePolicy.ProtectSignatures }),
    new("RefuseSignedDocuments", builder => builder.RefuseSignedDocuments(), options => options with { Signatures = PdfSignaturePolicy.RefuseSignedDocuments }),
    new("SpillToDiskAfter", builder => builder.SpillToDiskAfter(64), options => options with { IncrementalMemoryLimit = 64 }),
    new("HoldInMemory", builder => builder.HoldInMemory(), options => options with { IncrementalMemoryLimit = null }),
    new("SpillInto", builder => builder.SpillInto("spill"), options => options with { TemporaryDirectory = "spill" }),
    new("SpillBesideTarget", builder => builder.SpillBesideTarget(), options => options with { TemporaryDirectory = null }),
    new("PruneResources", builder => builder.PruneResources(), options => options with { PruneResources = true }),
    new("KeepUnusedResources", builder => builder.KeepUnusedResources(), options => options with { PruneResources = false }))
{
    [Fact]
    public void What_a_repair_sets_in_the_options_goes_through_the_builder()
    {
        var options = new PdfSaveOptions { RewriteIndex = true, RewriteIndexPrevious = 12, RewriteIndexBase = new object(), LeaveStreamLengths = true };

        AssertSame(options.ToBuilder().WritePdf20().Build(), options with { Version = PdfOutputVersion.Pdf20 }, "WritePdf20");
    }

    protected override PdfSaveOptionsBuilder Create() => PdfSaveOptions.CreateBuilder();

    protected override PdfSaveOptions Defaults => PdfSaveOptions.Default;

    protected override PdfSaveOptionsBuilder ToBuilder(PdfSaveOptions options) => options.ToBuilder();

    protected override PdfSaveOptions Build(PdfSaveOptionsBuilder builder) => builder.Build();
}
