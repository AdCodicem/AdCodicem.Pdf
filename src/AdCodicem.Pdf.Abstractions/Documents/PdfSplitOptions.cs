namespace AdCodicem.Pdf.Documents;

/// <summary>Where <see cref="IPdfSplitter"/> starts each part, and how it names and writes them: immutable, and safe to share.</summary>
public sealed record PdfSplitOptions
{
    /// <summary>Gets the options a splitter takes when none are given: a part for each page.</summary>
    public static PdfSplitOptions Default { get; } = new();

    /// <summary>Gets where each part starts; <see cref="PdfSplitStrategy.ByPageCount"/> of 1 by default, a part for each page.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfSplitStrategy Strategy
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Strategy));
            field = value;
        }
    } = PdfSplitStrategy.ByPageCount(1);

    /// <summary>
    /// Gets the pattern the parts' files are named by, without their extension; <c>{index}-{title}</c> by default. The
    /// placeholders are <c>{index}</c>, the part's number counted from 1, with as many digits as the last part's;
    /// <c>{title}</c>, its <see cref="PdfSplitPart.Title"/>; and <c>{label}</c>, its first page's label, or the page's number
    /// where it has none. A brace written twice stands for itself.
    /// </summary>
    /// <remarks>
    /// The name a part takes is safe on every file system: characters Windows reserves, control characters and those that turn
    /// the direction of text are removed, Unicode is normalized to its composed form (NFC), the names of Windows' devices are
    /// changed, and the length is bounded. A name another part has, in any case, takes <c>-2</c>, <c>-3</c>… The same document
    /// and options give the same names.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The value is blank, longer than 100 characters, holds a character no file name may, or a brace that is no placeholder.
    /// </exception>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public string FileNames
    {
        get;
        init => field = FileNamePattern.Checked(value, nameof(FileNames));
    } = "{index}-{title}";

    /// <summary>
    /// Gets where a split by bookmark (<see cref="PdfSplitStrategy.ByOutline"/>) puts the pages before the first bookmark;
    /// <see cref="PdfSplitFrontMatter.OwnPart"/> by default. The other strategies have none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSplitFrontMatter"/>'s.</exception>
    public PdfSplitFrontMatter FrontMatter
    {
        get;
        init => field = Defined(value, nameof(FrontMatter));
    }

    /// <summary>
    /// Gets what becomes of a link whose page is in another part; <see cref="PdfCrossPartLinks.Remote"/> by default. Either is
    /// reported (<see cref="PdfOperationCode.LinkMadeRemote"/>, <see cref="PdfOperationCode.LinkRemoved"/>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfCrossPartLinks"/>'s.</exception>
    public PdfCrossPartLinks CrossPartLinks
    {
        get;
        init => field = Defined(value, nameof(CrossPartLinks));
    }

    /// <summary>
    /// Gets which parts carry the files attached to the document as a whole; <see cref="PdfSplitAttachments.FirstPart"/> by
    /// default. A part they are left out of says so (<see cref="PdfOperationCode.SplitAttachmentsLeftOut"/>).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSplitAttachments"/>'s.</exception>
    public PdfSplitAttachments Attachments
    {
        get;
        init => field = Defined(value, nameof(Attachments));
    }

    /// <summary>
    /// Gets what a split by separator (<see cref="PdfSeparatorSplitStrategy"/>) does with the separators;
    /// <see cref="PdfSplitSeparators.Drop"/> by default. No other strategy has any.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSplitSeparators"/>'s.</exception>
    public PdfSplitSeparators Separators
    {
        get;
        init => field = Defined(value, nameof(Separators));
    }

    /// <summary>Gets how each part's pages are labeled; <see cref="PdfPageLabelPlan.Keep"/> by default, each page its own label.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfPageLabelPlan PageLabels
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(PageLabels));
            field = value;
        }
    } = PdfPageLabelPlan.Keep;

    /// <summary>
    /// Gets what becomes of the document's logical structure in each part; <see cref="PdfStructurePolicy.Nest"/> by default, as
    /// for an assembly.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfStructurePolicy"/>'s.</exception>
    public PdfStructurePolicy Structure
    {
        get;
        init => field = Defined(value, nameof(Structure));
    }

    /// <summary>
    /// Gets what a split does with a document that holds signatures; <see cref="PdfSignedPartPolicy.CarryUnsigned"/> by
    /// default. Under <see cref="PdfSignedPartPolicy.AttachOriginal"/>, each part that holds a signed field's page carries the
    /// whole original. A <see cref="SaveOptions"/> with <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/> refuses it, as
    /// <see cref="PdfSignedPartPolicy.Refuse"/> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSignedPartPolicy"/>'s.</exception>
    public PdfSignedPartPolicy SignedParts
    {
        get;
        init => field = Defined(value, nameof(SignedParts));
    }

    /// <summary>
    /// Gets what a split does with a certified document; <see cref="PdfCertifiedPartPolicy.Refuse"/> by default. A
    /// <see cref="SaveOptions"/> with <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/> splits it as
    /// <see cref="PdfCertifiedPartPolicy.Insist"/> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfCertifiedPartPolicy"/>'s.</exception>
    public PdfCertifiedPartPolicy CertifiedParts
    {
        get;
        init => field = Defined(value, nameof(CertifiedParts));
    }

    /// <summary>
    /// Gets the options each part is written under — its version, its cross-reference format, its object streams —;
    /// <see cref="PdfSaveOptions.Default"/> by default. A part is a new document: its <see cref="PdfSaveOptions.Mode"/> is
    /// <see cref="PdfSaveMode.FullRewrite"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">
    /// The value asks for <see cref="PdfSaveMode.Incremental"/>; for object streams with a classic table, which cannot locate
    /// them; or gives a <see cref="PdfSaveOptions.DocumentId"/>, which would be every part's.
    /// </exception>
    public PdfSaveOptions SaveOptions
    {
        get;
        init
        {
            field = NewDocumentSave.Checked(value, nameof(SaveOptions)).DocumentId is null
                ? value
                : throw new ArgumentException("PdfSaveOptions.DocumentId is given: an identifier belongs to one document, and every part would have it.", nameof(SaveOptions));
        }
    } = PdfSaveOptions.Default;

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfSplitOptionsBuilder CreateBuilder() => new(new PdfSplitOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfSplitOptionsBuilder ToBuilder() => new(this);

    private static T Defined<T>(T value, string name)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, $"The value is not one of {typeof(T).Name}'s.");
}
