using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfPageInsertOptionsBuilderTests() : OptionsBuilderTests<PdfPageInsertOptions, PdfPageInsertOptionsBuilder>(
    new("CarryPartsUnsigned", builder => builder.CarryPartsUnsigned(), options => options with { SignedParts = PdfSignedPartPolicy.CarryUnsigned }),
    new("AttachSignedOriginals", builder => builder.AttachSignedOriginals(), options => options with { SignedParts = PdfSignedPartPolicy.AttachOriginal }),
    new("RefuseSignedParts", builder => builder.RefuseSignedParts(), options => options with { SignedParts = PdfSignedPartPolicy.Refuse }),
    new("RefuseCertifiedParts", builder => builder.RefuseCertifiedParts(), options => options with { CertifiedParts = PdfCertifiedPartPolicy.Refuse }),
    new("TakeCertifiedParts", builder => builder.TakeCertifiedParts(), options => options with { CertifiedParts = PdfCertifiedPartPolicy.Insist }),
    new("RenameCollidingFields", builder => builder.RenameCollidingFields(), options => options with { FieldCollisions = PdfFieldCollisionPolicy.Rename }),
    new("JoinCollidingFields", builder => builder.JoinCollidingFields(), options => options with { FieldCollisions = PdfFieldCollisionPolicy.Join }),
    new("RefuseCollidingFields", builder => builder.RefuseCollidingFields(), options => options with { FieldCollisions = PdfFieldCollisionPolicy.Refuse }),
    new("NestFields", builder => builder.NestFields(), options => options with { FieldCollisions = PdfFieldCollisionPolicy.Nest }),
    new("NestStructure", builder => builder.NestStructure(), options => options with { Structure = PdfStructurePolicy.Nest }),
    new("KeepStructure", builder => builder.KeepStructure(), options => options with { Structure = PdfStructurePolicy.Keep }),
    new("DropStructure", builder => builder.DropStructure(), options => options with { Structure = PdfStructurePolicy.Drop }),
    new("KeepPageLabels", builder => builder.KeepPageLabels(), options => options with { PageLabels = PdfPageLabelPlan.Keep }),
    new("NumberContinuously", builder => builder.NumberContinuously(), options => options with { PageLabels = PdfPageLabelPlan.Continuous }),
    new("LabelPages", builder => builder.LabelPages(PdfPageLabels.None), options => options with { PageLabels = PdfPageLabelPlan.Explicit(PdfPageLabels.None) }),
    new("PruneResources", builder => builder.PruneResources(), options => options with { PruneResources = true }),
    new("KeepUnusedResources", builder => builder.KeepUnusedResources(), options => options with { PruneResources = false }))
{
    /// <summary>The record refuses it.</summary>
    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord =>
        [(nameof(PdfPageInsertOptions.PageLabels), PdfPageLabelPlan.PerPart)];

    protected override PdfPageInsertOptionsBuilder Create() => PdfPageInsertOptions.CreateBuilder();

    protected override PdfPageInsertOptions Defaults => PdfPageInsertOptions.Default;

    protected override PdfPageInsertOptionsBuilder ToBuilder(PdfPageInsertOptions options) => options.ToBuilder();

    protected override PdfPageInsertOptions Build(PdfPageInsertOptionsBuilder builder) => builder.Build();
}
