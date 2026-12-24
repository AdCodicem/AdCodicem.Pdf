namespace AdCodicem.Pdf.Documents;

/// <summary>How <see cref="IPdfUnpacker"/> makes a volume of a portfolio: immutable, and safe to share.</summary>
public sealed record PdfUnpackOptions
{
    /// <summary>Gets the options an unpacker takes when none are given.</summary>
    public static PdfUnpackOptions Default { get; } = new();

    /// <summary>
    /// Gets the key of the portfolio's field (<see cref="PdfPortfolioField.Key"/>) the members' bookmarks are titled from; null —
    /// the default — for the member's description. A member that gives no text there is titled from its description, or else from
    /// its file's name; one that lacks the field named is reported (<see cref="PdfOperationCode.PortfolioTitleMissing"/>).
    /// </summary>
    /// <exception cref="ArgumentException">The value is empty.</exception>
    public string? TitleField
    {
        get;
        init
        {
            if (value is { Length: 0 })
            {
                throw new ArgumentException("The key of a field is empty: give one, or null for the members' descriptions.", nameof(TitleField));
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets what becomes of a signed or certified member; <see cref="PdfSignedMemberPolicy.AttachOriginal"/> by default. It
    /// decides for members in place of <see cref="AssemblyOptions"/>' <see cref="PdfAssemblyOptions.SignedParts"/> and
    /// <see cref="PdfAssemblyOptions.CertifiedParts"/>, which an unpacking does not read, nor
    /// <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> of their save options. The portfolio's own pages, where they are
    /// kept, are carried unsigned, or refused alike.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSignedMemberPolicy"/>'s.</exception>
    public PdfSignedMemberPolicy SignedMembers
    {
        get;
        init => field = Defined(value, nameof(SignedMembers));
    }

    /// <summary>Gets what becomes of a member that is an image; <see cref="PdfImageMemberPolicy.KeepAttached"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfImageMemberPolicy"/>'s.</exception>
    public PdfImageMemberPolicy ImageMembers
    {
        get;
        init => field = Defined(value, nameof(ImageMembers));
    }

    /// <summary>Gets what becomes of the portfolio's own pages; <see cref="PdfCoverPagePolicy.Drop"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfCoverPagePolicy"/>'s.</exception>
    public PdfCoverPagePolicy CoverPages
    {
        get;
        init => field = Defined(value, nameof(CoverPages));
    }

    /// <summary>
    /// Gets how deep portfolios nested in the one unpacked are unpacked in turn: 0 for none, 8 by default. A guard (ADR 34): a
    /// deeper one stays attached, reported as <see cref="PdfOperationCode.LimitPortfolioDepth"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int MaxNestingDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(MaxNestingDepth));
            field = value;
        }
    } = 8;

    /// <summary>
    /// Gets how many members are unpacked in all, those of nested portfolios included, and how many files nested portfolios may
    /// hold in all, unpacked or not: 10,000 by default. A guard (ADR 34), since a small file can name one member any number of
    /// times: the members past it stay attached, a nested portfolio whole, reported once as
    /// <see cref="PdfOperationCode.LimitPortfolioMembers"/>.
    /// </summary>
    /// <remarks>
    /// A file that several members share counts, once it was unpacked for one of them, for each of its pages, or for each 128
    /// entries its objects hold, or each 512 of its objects, where that is more; an image, for each 64 KiB of its
    /// file. An image whose samples, or whose color profile, are decoded to make its page counts for each MiB of them more, each time
    /// it is made one. A TIFF file counts too, each time, for each 32 of its pages and of what is reported of them, and for each
    /// 64 KiB of what draws its strips or tiles, and of the bytes several of them share. An image
    /// refused counts once for each MiB that was read of it again or decoded, a strip for 256 bytes at least. Each 4,096 characters of a bookmark's title, or
    /// of the fields, folders and values of a nested portfolio, count for a member more, as do each of its signature fields and
    /// each 512 of its objects.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxMembers
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxMembers));
            field = value;
        }
    } = 10_000;

    /// <summary>
    /// Gets how many bytes are written to <see cref="ScratchStorage"/> in all: 8 GiB by default. A guard (ADR 34), counted as the
    /// bytes are written, since a member decodes to far more than its file holds: one that would pass it stays attached, reported
    /// as <see cref="PdfOperationCode.LimitPortfolioScratch"/>, and what it had written is removed.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public long MaxScratchLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxScratchLength));
            field = value;
        }
    } = 8L * 1024 * 1024 * 1024;

    /// <summary>
    /// Gets where the compressed members are decoded; a temporary file of the system's by default. A member stored uncompressed is
    /// read in place, and written nowhere.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfScratchStorage ScratchStorage
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(ScratchStorage));
            field = value;
        }
    } = PdfScratchStorage.TemporaryFiles;

    /// <summary>
    /// Gets the options the volume is assembled under, its parts the portfolio's own pages where they are kept, then the members
    /// that give pages, in the volume's order; <see cref="PdfAssemblyOptions.Default"/> by default.
    /// <see cref="PdfAssemblyOptions.ReaderOptions"/> are those each member is opened under.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfAssemblyOptions AssemblyOptions
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(AssemblyOptions));
            field = value;
        }
    } = PdfAssemblyOptions.Default;

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfUnpackOptionsBuilder CreateBuilder() => new(new PdfUnpackOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfUnpackOptionsBuilder ToBuilder() => new(this);

    private static T Defined<T>(T value, string name)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, $"The value is not one of {typeof(T).Name}'s.");
}
