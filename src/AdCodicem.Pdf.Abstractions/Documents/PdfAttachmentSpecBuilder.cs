namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfAttachmentSpec"/> a call at a time, from a file's name and bytes
/// (<see cref="PdfAttachmentSpec.CreateBuilder(string, Func{Stream})"/>) or from an instance
/// (<see cref="PdfAttachmentSpec.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfAttachmentSpecBuilder
{
    private PdfAttachmentSpec _options;

    internal PdfAttachmentSpecBuilder(PdfAttachmentSpec options) => _options = options;

    /// <summary>Sets <see cref="PdfAttachmentSpec.MimeType"/>.</summary>
    /// <param name="mimeType">The media type.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mimeType"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec.MimeType"/> refuses the value.</exception>
    public PdfAttachmentSpecBuilder OfType(string mimeType)
    {
        ArgumentNullException.ThrowIfNull(mimeType);
        _options = _options with { MimeType = mimeType };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.MimeType"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder WithoutType()
    {
        _options = _options with { MimeType = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Description"/>.</summary>
    /// <param name="description">The description.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="description"/> is null.</exception>
    public PdfAttachmentSpecBuilder DescribedAs(string description)
    {
        ArgumentNullException.ThrowIfNull(description);
        _options = _options with { Description = description };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Description"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder WithoutDescription()
    {
        _options = _options with { Description = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Key"/>.</summary>
    /// <param name="key">The key.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfAttachmentSpec.Key"/> refuses the value.</exception>
    public PdfAttachmentSpecBuilder FiledUnder(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        _options = _options with { Key = key };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Key"/> to null: the file's name is the key.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder FiledUnderFileName()
    {
        _options = _options with { Key = null };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAttachmentSpec.Relationship"/> to <see cref="PdfAssociatedFileRelationship.Source"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsSource()
    {
        _options = _options with { Relationship = PdfAssociatedFileRelationship.Source };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAttachmentSpec.Relationship"/> to <see cref="PdfAssociatedFileRelationship.Data"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsData()
    {
        _options = _options with { Relationship = PdfAssociatedFileRelationship.Data };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAttachmentSpec.Relationship"/> to <see cref="PdfAssociatedFileRelationship.Alternative"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsAlternative()
    {
        _options = _options with { Relationship = PdfAssociatedFileRelationship.Alternative };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAttachmentSpec.Relationship"/> to <see cref="PdfAssociatedFileRelationship.Supplement"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsSupplement()
    {
        _options = _options with { Relationship = PdfAssociatedFileRelationship.Supplement };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAttachmentSpec.Relationship"/> to <see cref="PdfAssociatedFileRelationship.EncryptedPayload"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsEncryptedPayload()
    {
        _options = _options with { Relationship = PdfAssociatedFileRelationship.EncryptedPayload };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAttachmentSpec.Relationship"/> to <see cref="PdfAssociatedFileRelationship.FormData"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsFormData()
    {
        _options = _options with { Relationship = PdfAssociatedFileRelationship.FormData };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAttachmentSpec.Relationship"/> to <see cref="PdfAssociatedFileRelationship.SchemaFile"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsSchema()
    {
        _options = _options with { Relationship = PdfAssociatedFileRelationship.SchemaFile };
        return this;
    }

    /// <summary>
    /// Sets <see cref="PdfAttachmentSpec.Relationship"/> to <see cref="PdfAssociatedFileRelationship.Unspecified"/>.
    /// </summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsUnspecified()
    {
        _options = _options with { Relationship = PdfAssociatedFileRelationship.Unspecified };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Relationship"/> back to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder WithoutRelationship()
    {
        _options = _options with { Relationship = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.CreationDate"/>.</summary>
    /// <param name="date">The date.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder CreatedOn(DateTimeOffset date)
    {
        _options = _options with { CreationDate = date };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.CreationDate"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder WithoutCreationDate()
    {
        _options = _options with { CreationDate = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.ModificationDate"/>.</summary>
    /// <param name="date">The date.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder ModifiedOn(DateTimeOffset date)
    {
        _options = _options with { ModificationDate = date };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.ModificationDate"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder WithoutModificationDate()
    {
        _options = _options with { ModificationDate = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.IsPdfA"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder AsPdfA()
    {
        _options = _options with { IsPdfA = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.IsPdfA"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder NotPdfA()
    {
        _options = _options with { IsPdfA = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Collision"/> to <see cref="PdfAttachmentCollision.Rename"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder RenameOnCollision()
    {
        _options = _options with { Collision = PdfAttachmentCollision.Rename };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Collision"/> to <see cref="PdfAttachmentCollision.Refuse"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder RefuseCollision()
    {
        _options = _options with { Collision = PdfAttachmentCollision.Refuse };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Compress"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder Compress()
    {
        _options = _options with { Compress = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfAttachmentSpec.Compress"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAttachmentSpecBuilder StoreUncompressed()
    {
        _options = _options with { Compress = false };
        return this;
    }

    /// <summary>Gives the attachment as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfAttachmentSpec Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfAttachmentSpec Apply(PdfAttachmentSpec options, Action<PdfAttachmentSpecBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfAttachmentSpecBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
