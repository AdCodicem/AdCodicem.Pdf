namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfAssemblyOptions"/> a call at a time, from its defaults
/// (<see cref="PdfAssemblyOptions.CreateBuilder"/>) or from an instance (<see cref="PdfAssemblyOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfAssemblyOptionsBuilder
{
    private PdfAssemblyOptions _options;

    internal PdfAssemblyOptionsBuilder(PdfAssemblyOptions options) => _options = options;

    /// <summary>Changes <see cref="PdfAssemblyOptions.ReaderOptions"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the reader's options to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfAssemblyOptionsBuilder ReadWith(Action<PdfReaderOptionsBuilder> configure)
    {
        var readerOptions = PdfReaderOptionsBuilder.Apply(_options.ReaderOptions, configure);
        _options = _options with { ReaderOptions = readerOptions };
        return this;
    }

    /// <summary>Changes <see cref="PdfAssemblyOptions.SaveOptions"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the save options to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfAssemblyOptions.SaveOptions"/> refuses the options set.</exception>
    public PdfAssemblyOptionsBuilder SaveWith(Action<PdfSaveOptionsBuilder> configure)
    {
        var saveOptions = PdfSaveOptionsBuilder.Apply(_options.SaveOptions, configure);
        _options = _options with { SaveOptions = saveOptions };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.CarryUnsigned"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder CarryPartsUnsigned()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.CarryUnsigned };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.AttachOriginal"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder AttachSignedOriginals()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.AttachOriginal };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.Refuse"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder RefuseSignedParts()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.Refuse };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.CertifiedParts"/> to <see cref="PdfCertifiedPartPolicy.Refuse"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder RefuseCertifiedParts()
    {
        _options = _options with { CertifiedParts = PdfCertifiedPartPolicy.Refuse };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.CertifiedParts"/> to <see cref="PdfCertifiedPartPolicy.Insist"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder TakeCertifiedParts()
    {
        _options = _options with { CertifiedParts = PdfCertifiedPartPolicy.Insist };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.FieldCollisions"/> to <see cref="PdfFieldCollisionPolicy.Rename"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder RenameCollidingFields()
    {
        _options = _options with { FieldCollisions = PdfFieldCollisionPolicy.Rename };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.FieldCollisions"/> to <see cref="PdfFieldCollisionPolicy.Join"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder JoinCollidingFields()
    {
        _options = _options with { FieldCollisions = PdfFieldCollisionPolicy.Join };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.FieldCollisions"/> to <see cref="PdfFieldCollisionPolicy.Refuse"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder RefuseCollidingFields()
    {
        _options = _options with { FieldCollisions = PdfFieldCollisionPolicy.Refuse };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.FieldCollisions"/> to <see cref="PdfFieldCollisionPolicy.Nest"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder NestFields()
    {
        _options = _options with { FieldCollisions = PdfFieldCollisionPolicy.Nest };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Structure"/> to <see cref="PdfStructurePolicy.Nest"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder NestStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Nest };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Structure"/> to <see cref="PdfStructurePolicy.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Structure"/> to <see cref="PdfStructurePolicy.Drop"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder DropStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Drop };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLabels"/> to <see cref="PdfPageLabelPlan.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepPageLabels()
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLabels"/> to <see cref="PdfPageLabelPlan.Continuous"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder NumberContinuously()
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Continuous };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLabels"/> to <see cref="PdfPageLabelPlan.PerPart"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder NumberEachPart()
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.PerPart };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.PageLabels"/> to an <see cref="PdfPageLabelPlan.Explicit"/> plan.
    /// </summary>
    /// <param name="labels">The labels, by the pages of the document written.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="labels"/> is null.</exception>
    public PdfAssemblyOptionsBuilder LabelPages(PdfPageLabels labels)
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Explicit(labels) };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.PageOrder"/> to <see cref="PdfPageOrder.Sequential"/>: one part after the other.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder FollowParts()
    {
        _options = _options with { PageOrder = PdfPageOrder.Sequential };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.PageOrder"/> to a <see cref="PdfCollatedPageOrder"/>: pages of each part in turn.
    /// </summary>
    /// <param name="groupSize">How many pages of a part come before the next part's turn.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="groupSize"/> is less than 1.</exception>
    public PdfAssemblyOptionsBuilder CollateParts(int groupSize = 1)
    {
        _options = _options with { PageOrder = PdfPageOrder.Collate(groupSize) };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.PageOrder"/> to a <see cref="PdfDuplexPageOrder"/>: each back behind its front, the
    /// first part the fronts and the second the backs. <see cref="IPdfAssembler.Analyze"/> refuses any other number of parts.
    /// </summary>
    /// <param name="reversed">Whether the backs were scanned from the last sheet to the first: the default.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder InterleaveBacks(bool reversed = true)
    {
        _options = _options with { PageOrder = PdfPageOrder.Duplex(reversed) };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAssemblyOptions.PieceLinks"/> to a <see cref="PdfInternalPieceLinks"/>: a link to a part's file leads
    /// into the document written.
    /// </summary>
    /// <param name="matching">How the file a link opens is compared with the parts' names: by its file name, by default.</param>
    /// <param name="unresolved">What becomes of a link to a PDF file that is none of the parts: kept, by default.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A value is not one its type defines.</exception>
    public PdfAssemblyOptionsBuilder LinkPieces(
        PdfPieceLinkMatching matching = PdfPieceLinkMatching.FileName,
        PdfUnresolvedPieceLinks unresolved = PdfUnresolvedPieceLinks.Keep)
    {
        _options = _options with { PieceLinks = PdfPieceLinks.Internal(matching, unresolved) };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PieceLinks"/> to <see cref="PdfPieceLinks.Untouched"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder LeavePieceLinks()
    {
        _options = _options with { PieceLinks = PdfPieceLinks.Untouched };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageMode"/> to <see cref="PdfPageMode.UseOutlines"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder OpenWithOutlines()
    {
        _options = _options with { PageMode = PdfPageMode.UseOutlines };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageMode"/> to <see cref="PdfPageMode.UseThumbs"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder OpenWithThumbnails()
    {
        _options = _options with { PageMode = PdfPageMode.UseThumbs };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageMode"/> to <see cref="PdfPageMode.UseOC"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder OpenWithLayers()
    {
        _options = _options with { PageMode = PdfPageMode.UseOC };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageMode"/> to <see cref="PdfPageMode.UseAttachments"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder OpenWithAttachments()
    {
        _options = _options with { PageMode = PdfPageMode.UseAttachments };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageMode"/> to <see cref="PdfPageMode.UseNone"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder OpenWithoutPanel()
    {
        _options = _options with { PageMode = PdfPageMode.UseNone };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageMode"/> to <see cref="PdfPageMode.FullScreen"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder OpenFullScreen()
    {
        _options = _options with { PageMode = PdfPageMode.FullScreen };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageMode"/> to null: the base part's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepPageMode()
    {
        _options = _options with { PageMode = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLayout"/> to <see cref="PdfPageLayout.SinglePage"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder ShowSinglePage()
    {
        _options = _options with { PageLayout = PdfPageLayout.SinglePage };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLayout"/> to <see cref="PdfPageLayout.OneColumn"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder ShowOneColumn()
    {
        _options = _options with { PageLayout = PdfPageLayout.OneColumn };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLayout"/> to <see cref="PdfPageLayout.TwoColumnLeft"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder ShowTwoColumnLeft()
    {
        _options = _options with { PageLayout = PdfPageLayout.TwoColumnLeft };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLayout"/> to <see cref="PdfPageLayout.TwoColumnRight"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder ShowTwoColumnRight()
    {
        _options = _options with { PageLayout = PdfPageLayout.TwoColumnRight };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLayout"/> to <see cref="PdfPageLayout.TwoPageLeft"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder ShowTwoPageLeft()
    {
        _options = _options with { PageLayout = PdfPageLayout.TwoPageLeft };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLayout"/> to <see cref="PdfPageLayout.TwoPageRight"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder ShowTwoPageRight()
    {
        _options = _options with { PageLayout = PdfPageLayout.TwoPageRight };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.PageLayout"/> back to null: the base part's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepPageLayout()
    {
        _options = _options with { PageLayout = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.OpenAction"/> to open at a destination.</summary>
    /// <param name="destination">A page of the document written.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfAssemblyOptions.OpenAction"/> refuses the destination.</exception>
    public PdfAssemblyOptionsBuilder OpenAt(PdfDestination destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        _options = _options with { OpenAction = new PdfOpenAction(destination) };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.OpenAction"/> to null: the base part's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepOpenAction()
    {
        _options = _options with { OpenAction = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Outline"/>, in place of every part's.</summary>
    /// <param name="outline">The outline, by the pages of the document written.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="outline"/> is null.</exception>
    public PdfAssemblyOptionsBuilder ReplaceOutline(PdfOutline outline)
    {
        ArgumentNullException.ThrowIfNull(outline);
        _options = _options with { Outline = outline };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Outline"/> back to null: each part's outline, where its <see cref="PdfAssemblyPartOptions.Outline"/> puts it.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder CarryPartOutlines()
    {
        _options = _options with { Outline = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.BasePart"/>.</summary>
    /// <param name="part">The part's index, counted from 0.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfAssemblyOptions.BasePart"/> refuses the value.
    /// </exception>
    public PdfAssemblyOptionsBuilder BaseOn(int part)
    {
        _options = _options with { BasePart = part };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Deduplicate"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder ShareDuplicates()
    {
        _options = _options with { Deduplicate = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Deduplicate"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepDuplicates()
    {
        _options = _options with { Deduplicate = false };
        return this;
    }

    /// <summary>Changes <see cref="PdfAssemblyOptions.Information"/>, from what this builder holds, or from none.</summary>
    /// <param name="configure">Sets the entries to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfAssemblyOptionsBuilder DescribedBy(Action<PdfDocumentInformationBuilder> configure)
    {
        var information = PdfDocumentInformationBuilder.Apply(_options.Information ?? new PdfDocumentInformation(), configure);
        _options = _options with { Information = information };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Information"/> back to null: the base part's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepInformation()
    {
        _options = _options with { Information = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Metadata"/>.</summary>
    /// <param name="packet">The packet, copied.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="packet"/> is empty.</exception>
    public PdfAssemblyOptionsBuilder CarryXmp(ReadOnlyMemory<byte> packet)
    {
        if (packet.IsEmpty)
        {
            throw new ArgumentException("The XMP packet is empty.", nameof(packet));
        }

        _options = _options with { Metadata = packet };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.Metadata"/> to empty: the base part's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepXmp()
    {
        _options = _options with { Metadata = default };
        return this;
    }

    /// <summary>
    /// Changes <see cref="PdfAssemblyOptions.ViewerPreferences"/>, from those this builder holds, or from none.
    /// </summary>
    /// <param name="configure">Sets the preferences to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfAssemblyOptionsBuilder ViewedWith(Action<PdfViewerPreferencesBuilder> configure)
    {
        var viewerPreferences = PdfViewerPreferencesBuilder.Apply(_options.ViewerPreferences ?? PdfViewerPreferences.None, configure);
        _options = _options with { ViewerPreferences = viewerPreferences };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyOptions.ViewerPreferences"/> to null: the base part's.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyOptionsBuilder KeepViewerPreferences()
    {
        _options = _options with { ViewerPreferences = null };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfAssemblyOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfAssemblyOptions Apply(PdfAssemblyOptions options, Action<PdfAssemblyOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfAssemblyOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
