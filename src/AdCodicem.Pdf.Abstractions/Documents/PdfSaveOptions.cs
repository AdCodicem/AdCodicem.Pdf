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
    /// <see cref="Diagnostics.PdfDiagnosticCode.WriteVersionRaised"/>. <see cref="PdfSaveResult.Version"/> gives the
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
    /// the same, loses its claim, reported as <see cref="Diagnostics.PdfDiagnosticCode.WriteConformanceLost"/>. An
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
    /// Gets what the save does with a document that holds signatures. Defaults to <see cref="PdfSignaturePolicy.ProtectSignatures"/>: what
    /// would break one is refused, what they allow is written after them and reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSignaturePolicy"/>'s.</exception>
    public PdfSignaturePolicy Signatures
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(Signatures), value, "The value is not a signature policy.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether pages copied into a new document leave behind the resources — fonts, images, color
    /// spaces — their content does not use. Defaults to true. An extraction (<see cref="IPdfPageCollection.Extract"/>), each
    /// part of a split (<see cref="IPdfSplitter"/>) and each part of an assembly that takes some of its document's pages
    /// (<see cref="PdfAssemblyPartOptions.Pages"/>) are written so. A part that takes them all is copied as it is, and a save of
    /// a document writes its resources whatever this says.
    /// </summary>
    /// <remarks>
    /// A resource whose name the content writes anywhere is kept, in every category: what a page shows does not change. What is
    /// left behind is not reported. Content that cannot be read whole keeps the resources it may use, reported as
    /// <see cref="PdfOperationCode.ResourcesKept"/>; a page whose content is cut into streams within a name keeps every one.
    /// What is read, decoded and listed to find the names is bounded, for each part of an assembly and for a split as a whole, by
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/>. Finding them decodes the pages' content, which a copy that keeps every
    /// resource never does: a small stream that decodes to hundreds of megabytes then takes that memory, up to
    /// <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>, held about twice, beside what is kept to find the names, up to
    /// <see cref="PdfReaderLimits.MaxResourceSearchMemory"/>.
    /// </remarks>
    public bool PruneResources { get; init; } = true;

    /// <summary>
    /// Gets how many bytes of an incremental update's revision are held in memory, the rest going to a temporary file: 4 MB,
    /// the default, or null to hold the whole revision in memory.
    /// </summary>
    /// <remarks>
    /// An incremental update builds its revision whole before a byte reaches the output, so that a failure or a cancellation
    /// leaves it untouched, and so that the revision can be judged against the document's signatures first: a file attached,
    /// whose bytes are read as the save writes them (<see cref="PdfAttachmentSpec.Content"/>), is part of it. Past this limit,
    /// what the revision holds goes to a temporary file in <see cref="TemporaryDirectory"/>, as its remarks say, then is copied
    /// to the output once the revision is whole. A save to a path makes it beside the target unless
    /// <see cref="TemporaryDirectory"/> names a directory; a save to a stream holds the revision in memory unless it does. A
    /// file that cannot be made or written there fails the save, the output untouched. What memory holds grows by doubling: a
    /// limit leaves the first power of two at or past it, 64 KB at least — the writer's own buffer, held whatever the limit —,
    /// and a piece larger than that is held whole.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public long? IncrementalMemoryLimit
    {
        get;
        init
        {
            if (value is < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(IncrementalMemoryLimit), value, "The limit is a count of bytes, zero or more.");
            }

            field = value;
        }
    } = 4 * 1024 * 1024;

    /// <summary>
    /// Gets the directory an incremental update makes the temporary file in that holds its revision past
    /// <see cref="IncrementalMemoryLimit"/>, or null — the default — for the target's directory when it saves to a path, and
    /// none when it saves to a stream. A save to a path writes its own output beside the target whatever this names.
    /// </summary>
    /// <remarks>
    /// The library makes no file but where the caller says: in the directory named here, or beside the target of a save to a
    /// path, where that save writes its output first anyway. The revision's file is made under a random name that must not
    /// exist yet. On Windows it is shared with no other process and deleted by the system once the save closes it, whatever
    /// its end; elsewhere it is made readable and writable by its owner alone and unlinked as soon as it is open, so that no
    /// other user opens it, and a crash leaves nothing behind on a local file system.
    /// </remarks>
    /// <exception cref="ArgumentException">The value is empty or white space, or holds a NUL character.</exception>
    public string? TemporaryDirectory
    {
        get;
        init
        {
            if (value is not null && string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("The directory is empty: name one, or leave it null.", nameof(TemporaryDirectory));
            }

            if (value is not null && value.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException("The directory's name holds a NUL character, which no path holds.", nameof(TemporaryDirectory));
            }

            field = value;
        }
    }

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfSaveOptionsBuilder CreateBuilder() => new(new PdfSaveOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfSaveOptionsBuilder ToBuilder() => new(this);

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

    /// <summary>
    /// Whether an incremental update leaves as the file has them the streams whose <c>/Length</c> the reader corrected, where
    /// it lists every object of a rebuilt index: a repair corrects the lengths its plan says, and no other, and reports each it
    /// left alone. Not public: a repair sets it.
    /// </summary>
    internal bool LeaveStreamLengths { get; init; }
}
