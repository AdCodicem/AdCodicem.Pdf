using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfSplitOptionsBuilderTests() : OptionsBuilderTests<PdfSplitOptions, PdfSplitOptionsBuilder>(
    new("SplitByRanges", builder => builder.SplitByRanges("1-3", "4-z"), options => options with { Strategy = PdfSplitStrategy.ByRanges(PdfPageSelection.Parse("1-3"), PdfPageSelection.Parse("4-z")) }),
    new("SplitByRanges", builder => builder.SplitByRanges(PdfPageSelection.Parse("1-z:even")), options => options with { Strategy = PdfSplitStrategy.ByRanges(PdfPageSelection.Parse("1-z:even")) }),
    new("SplitByPageCount", builder => builder.SplitByPageCount(10), options => options with { Strategy = PdfSplitStrategy.ByPageCount(10) }),
    new("SplitByLabels", builder => builder.SplitByLabels(), options => options with { Strategy = PdfSplitStrategy.ByLabels() }),
    new("SplitByOutline", builder => builder.SplitByOutline(3), options => options with { Strategy = PdfSplitStrategy.ByOutline(3) }),
    new("KeepFrontMatterApart", builder => builder.KeepFrontMatterApart(), options => options with { FrontMatter = PdfSplitFrontMatter.OwnPart }),
    new("JoinFrontMatter", builder => builder.JoinFrontMatter(), options => options with { FrontMatter = PdfSplitFrontMatter.FirstPart }),
    new("LinkAcrossParts", builder => builder.LinkAcrossParts(), options => options with { CrossPartLinks = PdfCrossPartLinks.Remote }),
    new("DropCrossPartLinks", builder => builder.DropCrossPartLinks(), options => options with { CrossPartLinks = PdfCrossPartLinks.Drop }),
    new("SplitBySize", builder => builder.SplitBySize(10_000_000), options => options with { Strategy = PdfSplitStrategy.BySize(10_000_000) }),
    new("SplitBySeparator", builder => builder.SplitBySeparator(), options => options with { Strategy = PdfSplitStrategy.BySeparator() }),
    new("SplitBySeparator", builder => builder.SplitBySeparator(IsFirst), options => options with { Strategy = PdfSplitStrategy.BySeparator(IsFirst) }),
    new("DropSeparators", builder => builder.DropSeparators(), options => options with { Separators = PdfSplitSeparators.Drop }),
    new("KeepSeparators", builder => builder.KeepSeparators(), options => options with { Separators = PdfSplitSeparators.Keep }),
    new("NameFiles", builder => builder.NameFiles("{label}"), options => options with { FileNames = "{label}" }),
    new("AttachFilesToFirstPart", builder => builder.AttachFilesToFirstPart(), options => options with { Attachments = PdfSplitAttachments.FirstPart }),
    new("AttachFilesToEveryPart", builder => builder.AttachFilesToEveryPart(), options => options with { Attachments = PdfSplitAttachments.EveryPart }),
    new("LeaveFilesOut", builder => builder.LeaveFilesOut(), options => options with { Attachments = PdfSplitAttachments.None }),
    new("KeepPageLabels", builder => builder.KeepPageLabels(), options => options with { PageLabels = PdfPageLabelPlan.Keep }),
    new("NumberContinuously", builder => builder.NumberContinuously(), options => options with { PageLabels = PdfPageLabelPlan.Continuous }),
    new("NumberEachPart", builder => builder.NumberEachPart(), options => options with { PageLabels = PdfPageLabelPlan.PerPart }),
    new("LabelPages", builder => builder.LabelPages(PdfPageLabels.None), options => options with { PageLabels = PdfPageLabelPlan.Explicit(PdfPageLabels.None) }),
    new("NestStructure", builder => builder.NestStructure(), options => options with { Structure = PdfStructurePolicy.Nest }),
    new("KeepStructure", builder => builder.KeepStructure(), options => options with { Structure = PdfStructurePolicy.Keep }),
    new("DropStructure", builder => builder.DropStructure(), options => options with { Structure = PdfStructurePolicy.Drop }),
    new("CarryPartsUnsigned", builder => builder.CarryPartsUnsigned(), options => options with { SignedParts = PdfSignedPartPolicy.CarryUnsigned }),
    new("AttachSignedOriginals", builder => builder.AttachSignedOriginals(), options => options with { SignedParts = PdfSignedPartPolicy.AttachOriginal }),
    new("RefuseSignedParts", builder => builder.RefuseSignedParts(), options => options with { SignedParts = PdfSignedPartPolicy.Refuse }),
    new("RefuseCertifiedParts", builder => builder.RefuseCertifiedParts(), options => options with { CertifiedParts = PdfCertifiedPartPolicy.Refuse }),
    new("TakeCertifiedParts", builder => builder.TakeCertifiedParts(), options => options with { CertifiedParts = PdfCertifiedPartPolicy.Insist }),
    new("PruneResources", builder => builder.PruneResources(), options => options with { SaveOptions = options.SaveOptions with { PruneResources = true } }),
    new("KeepUnusedResources", builder => builder.KeepUnusedResources(), options => options with { SaveOptions = options.SaveOptions with { PruneResources = false } }),
    new("SaveWith", builder => builder.SaveWith(save => save.WritePdf20()), options => options with { SaveOptions = options.SaveOptions with { Version = PdfOutputVersion.Pdf20 } }))
{
    private static bool IsFirst(PdfPage page) => page.Index == 0;

    protected override PdfSplitOptionsBuilder Create() => PdfSplitOptions.CreateBuilder();

    protected override PdfSplitOptions Defaults => PdfSplitOptions.Default;

    protected override PdfSplitOptionsBuilder ToBuilder(PdfSplitOptions options) => options.ToBuilder();

    protected override PdfSplitOptions Build(PdfSplitOptionsBuilder builder) => builder.Build();
}
