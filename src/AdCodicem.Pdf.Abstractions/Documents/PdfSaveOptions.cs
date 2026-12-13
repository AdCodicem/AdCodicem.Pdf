namespace AdCodicem.Pdf.Documents;

/// <summary>Controls how a document is saved.</summary>
public sealed record PdfSaveOptions
{
    /// <summary>The options used when none are supplied.</summary>
    public static PdfSaveOptions Default { get; } = new();

    /// <summary>Gets how the document is written. Defaults to <see cref="PdfSaveMode.FullRewrite"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one <see cref="PdfSaveMode"/> defines.</exception>
    public PdfSaveMode Mode
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(Mode), value, "The value is not a save mode.");
            }

            field = value;
        }
    } = PdfSaveMode.FullRewrite;

    /// <summary>
    /// Gets the version of PDF to write, or null — the default — for the version the document declares: the later of its
    /// header's and its catalog's <c>/Version</c>, and 1.7 for a document that declares none.
    /// </summary>
    /// <remarks>
    /// The version written is the later of this one and the minimum the document needs — the version it declares, the base
    /// version of each developer extension its catalog's <c>/Extensions</c> names, and each feature the minimum versions
    /// list —: a document is never written below the version it declares, and each raise is reported as
    /// <see cref="Diagnostics.PdfDiagnosticCodes.WriteVersionRaised"/>. <see cref="PdfSaveResult.Version"/> gives the
    /// version written. An incremental update cannot change the header, which is among the bytes it copies: it raises the
    /// version through the catalog's <c>/Version</c>, the catalog written in its revision, reported as well; and, with an empty
    /// change set and this left null, it writes the file as it is, whatever its features need.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not null nor one <see cref="PdfOutputVersion"/> defines.</exception>
    public PdfOutputVersion? Version
    {
        get;
        init
        {
            if (value is { } version && !Enum.IsDefined(version))
            {
                throw new ArgumentOutOfRangeException(nameof(Version), value, "The value is not an output version.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets which kind of cross-reference section the save writes. Defaults to <see cref="PdfCrossReferenceFormat.Auto"/>:
    /// the kind of the document's newest section, a classic table for a document claiming PDF/A-1.
    /// </summary>
    /// <remarks>
    /// A document claiming PDF/A-1, whose part predates cross-reference streams and object streams, saved with either all
    /// the same, loses its claim, reported as <see cref="Diagnostics.PdfDiagnosticCodes.WriteConformanceLost"/>. An
    /// incremental update writes a section of the kind the file's newest is — a stream where the reader rebuilt its index
    /// and found streams —, whatever its claim: naming the other kind refuses the save with <see cref="ArgumentException"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one <see cref="PdfCrossReferenceFormat"/> defines.</exception>
    public PdfCrossReferenceFormat CrossReference
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(CrossReference), value, "The value is not a cross-reference format.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets whether the save gathers objects into object streams. Defaults to <see cref="PdfObjectStreamMode.Auto"/>: when
    /// it writes a cross-reference stream, and the document does not claim PDF/A-1.
    /// </summary>
    /// <remarks>
    /// Object streams need a cross-reference stream: <see cref="PdfObjectStreamMode.Generate"/> makes
    /// <see cref="PdfCrossReferenceFormat.Auto"/> write one, and a save asked for it with
    /// <see cref="PdfCrossReferenceFormat.Table"/> is refused. An incremental update writes no object stream, so that its
    /// revision stays small and a signature dictionary it holds stays where a <c>/ByteRange</c> can exclude it: one asked for
    /// it is refused too.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one <see cref="PdfObjectStreamMode"/> defines.</exception>
    public PdfObjectStreamMode ObjectStreams
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(ObjectStreams), value, "The value is not an object stream mode.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets the file identifier to write, or null — the default — to keep the input's permanent identifier and compute the
    /// changing one from the bytes written, as <see cref="PdfDocumentId"/> says.
    /// </summary>
    public PdfDocumentId? DocumentId { get; init; }

    /// <summary>
    /// Gets a value indicating whether a save that would invalidate the document's signatures goes on, each loss reported as
    /// <see cref="Diagnostics.PdfDiagnosticCodes.WriteSignatureInvalidated"/>, rather than throwing
    /// <see cref="Diagnostics.PdfSignatureInvalidationException"/>: a full rewrite of a signed document, or an incremental
    /// update whose changes a signature's DocMDP permission or field lock forbids. Defaults to false.
    /// </summary>
    public bool AllowInvalidatingSignatures { get; init; }

    /// <summary>
    /// Whether an incremental update writes the index again, as a repair's index remedies ask (ADR 62): a revision is
    /// appended even with no edit, and its section lists every object where the reader found it, so that the file written
    /// opens without the repair the input needed. It names as <c>/Prev</c> the section <see cref="RewriteIndexPrevious"/>
    /// gives, or none; where <see cref="RewriteIndexBase"/> reads the index that section's chain gives, the section lists
    /// only what differs from it. Not public: a repair sets it.
    /// </summary>
    internal bool RewriteIndex { get; init; }

    /// <summary>
    /// Where the section that a <see cref="RewriteIndex"/> update's <c>/Prev</c> names starts, counted from the header, or −1
    /// — the default — for none: the newest revision a signature covers, which the chain must still reach for the signature
    /// to cover a whole revision of the file written. Ignored without <see cref="RewriteIndex"/>.
    /// </summary>
    internal long RewriteIndexPrevious { get; init; } = -1;

    /// <summary>
    /// The reader of the signed revision's view, its chain read from the section <see cref="RewriteIndexPrevious"/> names and
    /// not rebuilt, or null — the default —: a <see cref="RewriteIndex"/> update's section then lists only the objects whose
    /// place differs from the one that chain gives, and lists free, its generation raised, each object the chain has in use
    /// that the index lacks or frees. A validator places a signature in the newest revision whose section lists its
    /// dictionary (#801): a row that restates where the signed revision put an object would move the signature past it.
    /// The caller owns and disposes of the view, and sets it only with a <see cref="RewriteIndexPrevious"/>. Ignored without
    /// <see cref="RewriteIndex"/>. Typed as an object here, the reader being <c>AdCodicem.Pdf</c>'s: the update writer, which
    /// alone reads it, takes it back as the reader it is.
    /// </summary>
    internal object? RewriteIndexBase { get; init; }
}
