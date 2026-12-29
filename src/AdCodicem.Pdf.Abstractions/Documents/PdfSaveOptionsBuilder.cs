namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfSaveOptions"/> a call at a time, from its defaults (<see cref="PdfSaveOptions.CreateBuilder"/>) or
/// from an instance (<see cref="PdfSaveOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfSaveOptionsBuilder
{
    private PdfSaveOptions _options;

    internal PdfSaveOptionsBuilder(PdfSaveOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfSaveOptions.Mode"/> to <see cref="PdfSaveMode.Incremental"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder WriteIncrementally()
    {
        _options = _options with { Mode = PdfSaveMode.Incremental };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.Mode"/> to <see cref="PdfSaveMode.FullRewrite"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder RewriteFully()
    {
        _options = _options with { Mode = PdfSaveMode.FullRewrite };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.Version"/> to <see cref="PdfOutputVersion.Pdf17"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder WritePdf17()
    {
        _options = _options with { Version = PdfOutputVersion.Pdf17 };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.Version"/> to <see cref="PdfOutputVersion.Pdf20"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder WritePdf20()
    {
        _options = _options with { Version = PdfOutputVersion.Pdf20 };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.Version"/> back to null: the version the document declares.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder KeepVersion()
    {
        _options = _options with { Version = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.CrossReference"/> to <see cref="PdfCrossReferenceFormat.Table"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder WriteCrossReferenceTable()
    {
        _options = _options with { CrossReference = PdfCrossReferenceFormat.Table };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.CrossReference"/> to <see cref="PdfCrossReferenceFormat.Stream"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder WriteCrossReferenceStream()
    {
        _options = _options with { CrossReference = PdfCrossReferenceFormat.Stream };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.CrossReference"/> to <see cref="PdfCrossReferenceFormat.Auto"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder ChooseCrossReference()
    {
        _options = _options with { CrossReference = PdfCrossReferenceFormat.Auto };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.ObjectStreams"/> to <see cref="PdfObjectStreamMode.Generate"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder PackObjects()
    {
        _options = _options with { ObjectStreams = PdfObjectStreamMode.Generate };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.ObjectStreams"/> to <see cref="PdfObjectStreamMode.Never"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder UnpackObjects()
    {
        _options = _options with { ObjectStreams = PdfObjectStreamMode.Never };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.ObjectStreams"/> to <see cref="PdfObjectStreamMode.Auto"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder ChooseObjectPacking()
    {
        _options = _options with { ObjectStreams = PdfObjectStreamMode.Auto };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.DocumentId"/>.</summary>
    /// <param name="documentId">The identifier to write.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="documentId"/> is null.</exception>
    public PdfSaveOptionsBuilder SetDocumentId(PdfDocumentId documentId)
    {
        ArgumentNullException.ThrowIfNull(documentId);
        _options = _options with { DocumentId = documentId };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.DocumentId"/> to null: the permanent identifier is kept, the changing one derived.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder KeepDocumentId()
    {
        _options = _options with { DocumentId = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.Signatures"/> to <see cref="PdfSignaturePolicy.ProtectSignatures"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder ProtectSignatures()
    {
        _options = _options with { Signatures = PdfSignaturePolicy.ProtectSignatures };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.Signatures"/> to <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder AllowInvalidatingSignatures()
    {
        _options = _options with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.Signatures"/> to <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder RefuseSignedDocuments()
    {
        _options = _options with { Signatures = PdfSignaturePolicy.RefuseSignedDocuments };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.IncrementalMemoryLimit"/>.</summary>
    /// <param name="bytes">How many bytes memory holds, zero or more.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfSaveOptions.IncrementalMemoryLimit"/> refuses the value.
    /// </exception>
    public PdfSaveOptionsBuilder SpillToDiskAfter(long bytes)
    {
        _options = _options with { IncrementalMemoryLimit = bytes };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.IncrementalMemoryLimit"/> to null: the whole revision is held in memory.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder HoldInMemory()
    {
        _options = _options with { IncrementalMemoryLimit = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.TemporaryDirectory"/>.</summary>
    /// <param name="directory">The directory.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="directory"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfSaveOptions.TemporaryDirectory"/> refuses the value.</exception>
    public PdfSaveOptionsBuilder SpillInto(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        _options = _options with { TemporaryDirectory = directory };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.TemporaryDirectory"/> to null: beside the file saved to, and nowhere for a stream.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder SpillBesideTarget()
    {
        _options = _options with { TemporaryDirectory = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.PruneResources"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder PruneResources()
    {
        _options = _options with { PruneResources = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfSaveOptions.PruneResources"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfSaveOptionsBuilder KeepUnusedResources()
    {
        _options = _options with { PruneResources = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfSaveOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfSaveOptions Apply(PdfSaveOptions options, Action<PdfSaveOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfSaveOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
