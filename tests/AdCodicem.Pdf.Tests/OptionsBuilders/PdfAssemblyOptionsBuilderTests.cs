using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfAssemblyOptionsBuilderTests() : OptionsBuilderTests<PdfAssemblyOptions, PdfAssemblyOptionsBuilder>(
    new("ReadWith", builder => builder.ReadWith(reader => reader.ThrowOnLimit()), options => options with { ReaderOptions = options.ReaderOptions with { ThrowOnLimit = true } }),
    new("SaveWith", builder => builder.SaveWith(save => save.WritePdf20()), options => options with { SaveOptions = options.SaveOptions with { Version = PdfOutputVersion.Pdf20 } }),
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
    new("FollowParts", builder => builder.FollowParts(), options => options with { PageOrder = PdfPageOrder.Sequential }),
    new("CollateParts", builder => builder.CollateParts(2), options => options with { PageOrder = PdfPageOrder.Collate(2) }),
    new("InterleaveBacks", builder => builder.InterleaveBacks(reversed: false), options => options with { PageOrder = PdfPageOrder.Duplex(reverseBacks: false) }),
    new("LinkPieces", builder => builder.LinkPieces(PdfPieceLinkMatching.RelativePath, PdfUnresolvedPieceLinks.Remove), options => options with { PieceLinks = PdfPieceLinks.Internal(PdfPieceLinkMatching.RelativePath, PdfUnresolvedPieceLinks.Remove) }),
    new("LeavePieceLinks", builder => builder.LeavePieceLinks(), options => options with { PieceLinks = PdfPieceLinks.Untouched }),
    new("NumberEachPart", builder => builder.NumberEachPart(), options => options with { PageLabels = PdfPageLabelPlan.PerPart }),
    new("OpenWithOutlines", builder => builder.OpenWithOutlines(), options => options with { PageMode = PdfPageMode.UseOutlines }),
    new("OpenWithThumbnails", builder => builder.OpenWithThumbnails(), options => options with { PageMode = PdfPageMode.UseThumbs }),
    new("OpenWithLayers", builder => builder.OpenWithLayers(), options => options with { PageMode = PdfPageMode.UseOC }),
    new("OpenWithAttachments", builder => builder.OpenWithAttachments(), options => options with { PageMode = PdfPageMode.UseAttachments }),
    new("OpenWithoutPanel", builder => builder.OpenWithoutPanel(), options => options with { PageMode = PdfPageMode.UseNone }),
    new("OpenFullScreen", builder => builder.OpenFullScreen(), options => options with { PageMode = PdfPageMode.FullScreen }),
    new("KeepPageMode", builder => builder.KeepPageMode(), options => options with { PageMode = null }),
    new("ShowSinglePage", builder => builder.ShowSinglePage(), options => options with { PageLayout = PdfPageLayout.SinglePage }),
    new("ShowOneColumn", builder => builder.ShowOneColumn(), options => options with { PageLayout = PdfPageLayout.OneColumn }),
    new("ShowTwoColumnLeft", builder => builder.ShowTwoColumnLeft(), options => options with { PageLayout = PdfPageLayout.TwoColumnLeft }),
    new("ShowTwoColumnRight", builder => builder.ShowTwoColumnRight(), options => options with { PageLayout = PdfPageLayout.TwoColumnRight }),
    new("ShowTwoPageLeft", builder => builder.ShowTwoPageLeft(), options => options with { PageLayout = PdfPageLayout.TwoPageLeft }),
    new("ShowTwoPageRight", builder => builder.ShowTwoPageRight(), options => options with { PageLayout = PdfPageLayout.TwoPageRight }),
    new("KeepPageLayout", builder => builder.KeepPageLayout(), options => options with { PageLayout = null }),
    new("OpenAt", builder => builder.OpenAt(new PdfDestination((PdfPageIndex)2)), options => options with { OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)2)) }),
    new("KeepOpenAction", builder => builder.KeepOpenAction(), options => options with { OpenAction = null }),
    new("ReplaceOutline", builder => builder.ReplaceOutline(PdfOutline.Empty), options => options with { Outline = PdfOutline.Empty }),
    new("CarryPartOutlines", builder => builder.ReplaceOutline(PdfOutline.Empty).CarryPartOutlines(), options => options with { Outline = null }),
    new("BaseOn", builder => builder.BaseOn(1), options => options with { BasePart = 1 }),
    new("ShareDuplicates", builder => builder.ShareDuplicates(), options => options with { Deduplicate = true }),
    new("KeepDuplicates", builder => builder.KeepDuplicates(), options => options with { Deduplicate = false }),
    new("DescribedBy", builder => builder.DescribedBy(information => information.Titled("T")), options => options with { Information = (options.Information ?? new()) with { Title = "T" } }),
    new("KeepInformation", builder => builder.KeepInformation(), options => options with { Information = null }),
    new("CarryXmp", builder => builder.CarryXmp(new byte[] { 1, 2 }), options => options with { Metadata = new byte[] { 1, 2 } }),
    new("KeepXmp", builder => builder.KeepXmp(), options => options with { Metadata = default }),
    new("ViewedWith", builder => builder.ViewedWith(viewer => viewer.HideToolbar()), options => options with { ViewerPreferences = (options.ViewerPreferences ?? new()) with { HideToolbar = true } }),
    new("KeepViewerPreferences", builder => builder.KeepViewerPreferences(), options => options with { ViewerPreferences = null }))
{
    [Fact]
    public void The_backs_are_interleaved_from_the_last_and_the_parts_collated_a_page_at_a_time_by_default()
    {
        PdfAssemblyOptions.CreateBuilder().InterleaveBacks().Build().PageOrder.Should().Be(PdfPageOrder.Duplex());
        PdfAssemblyOptions.CreateBuilder().CollateParts().Build().PageOrder.Should().Be(PdfPageOrder.Collate());
    }

    [Fact]
    public void Pieces_are_linked_by_file_name_and_what_leads_elsewhere_kept_by_default()
    {
        PdfAssemblyOptions.Default.PieceLinks.Should().Be(PdfPieceLinks.Internal(PdfPieceLinkMatching.FileName, PdfUnresolvedPieceLinks.Keep));
        PdfAssemblyOptions.CreateBuilder().LeavePieceLinks().LinkPieces().Build().Should().Be(PdfAssemblyOptions.Default);
    }

    protected override PdfAssemblyOptionsBuilder Create() => PdfAssemblyOptions.CreateBuilder();

    protected override PdfAssemblyOptions Defaults => PdfAssemblyOptions.Default;

    protected override PdfAssemblyOptionsBuilder ToBuilder(PdfAssemblyOptions options) => options.ToBuilder();

    protected override PdfAssemblyOptions Build(PdfAssemblyOptionsBuilder builder) => builder.Build();
}
