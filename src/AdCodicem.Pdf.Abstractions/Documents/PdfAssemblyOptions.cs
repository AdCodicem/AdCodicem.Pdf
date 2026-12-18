
namespace AdCodicem.Pdf.Documents;

/// <summary>How <see cref="IPdfAssembler"/> reads its parts and writes the document they make: immutable, and safe to share.</summary>
public sealed record PdfAssemblyOptions
{
    /// <summary>Gets the options an assembler takes when none are given.</summary>
    public static PdfAssemblyOptions Default { get; } = new();

    /// <summary>Gets the options a part given as a file or a stream is opened under; <see cref="PdfReaderOptions.Default"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfReaderOptions ReaderOptions
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(ReaderOptions));
            field = value;
        }
    } = PdfReaderOptions.Default;

    /// <summary>
    /// Gets the options the document made of parts is written under — its version, its cross-reference format, its object
    /// streams, its identifier —; <see cref="PdfSaveOptions.Default"/> by default. A document made of parts is a new one: its
    /// <see cref="PdfSaveOptions.Mode"/> is <see cref="PdfSaveMode.FullRewrite"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">
    /// The value asks for <see cref="PdfSaveMode.Incremental"/>, or for object streams with a classic table, which cannot locate
    /// them.
    /// </exception>
    public PdfSaveOptions SaveOptions
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(SaveOptions));

            if (value.Mode == PdfSaveMode.Incremental)
            {
                throw new ArgumentException("PdfSaveOptions.Mode is Incremental: a document made of parts is a new one, which has no file to update.", nameof(SaveOptions));
            }

            if (value.ObjectStreams == PdfObjectStreamMode.Generate && value.CrossReference == PdfCrossReferenceFormat.Table)
            {
                throw new ArgumentException("PdfSaveOptions.ObjectStreams is Generate and PdfSaveOptions.CrossReference is Table: a classic table cannot say where in an object stream an object is.", nameof(SaveOptions));
            }

            field = value;
        }
    } = PdfSaveOptions.Default;

    /// <summary>Gets what becomes of a part that holds signatures; <see cref="PdfSignedPartPolicy.CarryUnsigned"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSignedPartPolicy"/>'s.</exception>
    public PdfSignedPartPolicy SignedParts
    {
        get;
        init => field = Defined(value, nameof(SignedParts));
    }

    /// <summary>
    /// Gets what becomes of a certified part; <see cref="PdfCertifiedPartPolicy.Refuse"/> by default. A
    /// <see cref="SaveOptions"/> with <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> set copies a certified part as
    /// <see cref="PdfCertifiedPartPolicy.Insist"/> does, as a page edit saved on it would be.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfCertifiedPartPolicy"/>'s.</exception>
    public PdfCertifiedPartPolicy CertifiedParts
    {
        get;
        init => field = Defined(value, nameof(CertifiedParts));
    }

    /// <summary>
    /// Gets what is done with form fields of two parts whose names collide; <see cref="PdfFieldCollisionPolicy.Rename"/> by
    /// default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfFieldCollisionPolicy"/>'s.</exception>
    public PdfFieldCollisionPolicy FieldCollisions
    {
        get;
        init => field = Defined(value, nameof(FieldCollisions));
    }

    /// <summary>
    /// Gets what becomes of the parts' logical structure; <see cref="PdfStructurePolicy.Nest"/> by default, each tagged part's
    /// under a <c>Part</c> element.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfStructurePolicy"/>'s.</exception>
    public PdfStructurePolicy Structure
    {
        get;
        init => field = Defined(value, nameof(Structure));
    }

    /// <summary>Gets how the document's pages are labeled; <see cref="PdfPageLabelPlan.Keep"/> by default, each page its own label.</summary>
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
    /// Gets the viewer preferences set on the document over the first part's, each one given replacing its own, or null to keep
    /// the first part's as they are. By default the window shows the document's title, as PDF/UA-1 requires.
    /// </summary>
    public PdfViewerPreferences? ViewerPreferences { get; init; } = new() { DisplayDocTitle = true };

    /// <summary>
    /// Gets the page mode the document opens in, or null to keep the first part's; <see cref="PdfPageMode.UseOutlines"/> by
    /// default, as a case file opens on its bookmarks — the bookmarks pane then shows empty where no part brings an outline
    /// nor a title: give <see cref="PdfPageMode.UseNone"/> for such a document.
    /// </summary>
    /// <exception cref="ArgumentException">The value is the default of <see cref="PdfPageMode"/>, which names no mode.</exception>
    public PdfPageMode? PageMode
    {
        get;
        init
        {
            if (value is { Value.Length: 0 })
            {
                throw new ArgumentException("The page mode is the type's default, which names no mode: give one of PdfPageMode's, or null.", nameof(PageMode));
            }

            field = value;
        }
    } = PdfPageMode.UseOutlines;

    /// <summary>Gets the page layout the document opens in, or null — the default — to keep the first part's.</summary>
    /// <exception cref="ArgumentException">The value is the default of <see cref="PdfPageLayout"/>, which names no layout.</exception>
    public PdfPageLayout? PageLayout
    {
        get;
        init
        {
            if (value is { Value.Length: 0 })
            {
                throw new ArgumentException("The page layout is the type's default, which names no layout: give one of PdfPageLayout's, or null.", nameof(PageLayout));
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets where the document opens, or null — the default — to keep the first part's open action, its destination following
    /// its page. The destination given names a page of the document written, by its index there, counted from 0.
    /// </summary>
    /// <remarks>
    /// The value is a <see cref="PdfOpenAction"/>, what <see cref="IPdfDocument.OpenAction"/> reads, so that a document's
    /// destination can be given again; an action it reads is the first part's alone, carried as it is. The page is checked
    /// against the plan given to <see cref="IPdfAssembler.Write"/> or <see cref="IPdfAssembler.WriteAsync"/>, which refuse a
    /// page past the last before anything is read or written.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The value runs an action, which is the first part's to carry, not one a caller sets; or it opens at a
    /// <see cref="PdfDestinationFit.FitR"/> that lacks one of its four numbers.
    /// </exception>
    public PdfOpenAction? OpenAction
    {
        get;
        init
        {
            if (value is { Action: not null })
            {
                throw new ArgumentException("The open action runs an action read from a document: an action is the first part's, carried as it is; give a destination.", nameof(OpenAction));
            }

            if (value?.Destination is { } destination && destination.Fit == PdfDestinationFit.FitR
                && (destination.Left is null || destination.Bottom is null || destination.Right is null || destination.Top is null))
            {
                throw new ArgumentException("The open action's destination is a FitR that lacks one of Left, Bottom, Right and Top: the rectangle needs its four.", nameof(OpenAction));
            }

            field = value;
        }
    }

    private static T Defined<T>(T value, string name)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, $"The value is not one of {typeof(T).Name}'s.");
}
