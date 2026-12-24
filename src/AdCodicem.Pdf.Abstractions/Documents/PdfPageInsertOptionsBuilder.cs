namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfPageInsertOptions"/> a call at a time, from its defaults
/// (<see cref="PdfPageInsertOptions.CreateBuilder"/>) or from an instance (<see cref="PdfPageInsertOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfPageInsertOptionsBuilder
{
    private PdfPageInsertOptions _options;

    internal PdfPageInsertOptionsBuilder(PdfPageInsertOptions options) => _options = options;

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.CarryUnsigned"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder CarryPartsUnsigned()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.CarryUnsigned };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.AttachOriginal"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder AttachSignedOriginals()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.AttachOriginal };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageInsertOptions.SignedParts"/> to <see cref="PdfSignedPartPolicy.Refuse"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder RefuseSignedParts()
    {
        _options = _options with { SignedParts = PdfSignedPartPolicy.Refuse };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.CertifiedParts"/> to <see cref="PdfCertifiedPartPolicy.Refuse"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder RefuseCertifiedParts()
    {
        _options = _options with { CertifiedParts = PdfCertifiedPartPolicy.Refuse };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.CertifiedParts"/> to <see cref="PdfCertifiedPartPolicy.Insist"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder TakeCertifiedParts()
    {
        _options = _options with { CertifiedParts = PdfCertifiedPartPolicy.Insist };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.FieldCollisions"/> to <see cref="PdfFieldCollisionPolicy.Rename"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder RenameCollidingFields()
    {
        _options = _options with { FieldCollisions = PdfFieldCollisionPolicy.Rename };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.FieldCollisions"/> to <see cref="PdfFieldCollisionPolicy.Join"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder JoinCollidingFields()
    {
        _options = _options with { FieldCollisions = PdfFieldCollisionPolicy.Join };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.FieldCollisions"/> to <see cref="PdfFieldCollisionPolicy.Refuse"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder RefuseCollidingFields()
    {
        _options = _options with { FieldCollisions = PdfFieldCollisionPolicy.Refuse };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.FieldCollisions"/> to <see cref="PdfFieldCollisionPolicy.Nest"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder NestFields()
    {
        _options = _options with { FieldCollisions = PdfFieldCollisionPolicy.Nest };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageInsertOptions.Structure"/> to <see cref="PdfStructurePolicy.Nest"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder NestStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Nest };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageInsertOptions.Structure"/> to <see cref="PdfStructurePolicy.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder KeepStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageInsertOptions.Structure"/> to <see cref="PdfStructurePolicy.Drop"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder DropStructure()
    {
        _options = _options with { Structure = PdfStructurePolicy.Drop };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageInsertOptions.PageLabels"/> to <see cref="PdfPageLabelPlan.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder KeepPageLabels()
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageInsertOptions.PageLabels"/> to <see cref="PdfPageLabelPlan.Continuous"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder NumberContinuously()
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Continuous };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfPageInsertOptions.PageLabels"/> to an <see cref="PdfPageLabelPlan.Explicit"/> plan.
    /// </summary>
    /// <param name="labels">The labels, by the pages of the document written.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="labels"/> is null.</exception>
    public PdfPageInsertOptionsBuilder LabelPages(PdfPageLabels labels)
    {
        _options = _options with { PageLabels = PdfPageLabelPlan.Explicit(labels) };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageInsertOptions.PruneResources"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder PruneResources()
    {
        _options = _options with { PruneResources = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfPageInsertOptions.PruneResources"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfPageInsertOptionsBuilder KeepUnusedResources()
    {
        _options = _options with { PruneResources = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfPageInsertOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfPageInsertOptions Apply(PdfPageInsertOptions options, Action<PdfPageInsertOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfPageInsertOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
