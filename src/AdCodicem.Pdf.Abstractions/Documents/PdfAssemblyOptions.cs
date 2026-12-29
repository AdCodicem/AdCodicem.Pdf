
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
        init => field = NewDocumentSave.Checked(value, nameof(SaveOptions));
    } = PdfSaveOptions.Default;

    /// <summary>
    /// Gets what becomes of a part that holds signatures; <see cref="PdfSignedPartPolicy.CarryUnsigned"/> by default. A
    /// <see cref="SaveOptions"/> with <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/> refuses it, as
    /// <see cref="PdfSignedPartPolicy.Refuse"/> does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSignedPartPolicy"/>'s.</exception>
    public PdfSignedPartPolicy SignedParts
    {
        get;
        init => field = Defined(value, nameof(SignedParts));
    }

    /// <summary>
    /// Gets what becomes of a certified part; <see cref="PdfCertifiedPartPolicy.Refuse"/> by default. A
    /// <see cref="SaveOptions"/> with <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/> copies a certified part as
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
    /// Gets the order the document lists the parts' pages in; <see cref="PdfPageOrder.Sequential"/> by default, one part after
    /// the other.
    /// </summary>
    /// <remarks>
    /// The order is the plan's, settled by <see cref="IPdfAssembler.Analyze"/>, which refuses <see cref="PdfPageOrder.Duplex"/>
    /// for any other number of parts than two.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfPageOrder PageOrder
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(PageOrder));
            field = value;
        }
    } = PdfPageOrder.Sequential;

    /// <summary>
    /// Gets what becomes of the parts' links to one another's files; <see cref="PdfPieceLinks.Internal"/> by default, which
    /// makes them lead into the document written.
    /// </summary>
    /// <remarks>
    /// A link made internal that leads to a page, or to a named destination that names no structure element, breaks a PDF/UA-2
    /// claim, which is then removed (<see cref="PdfOperationCode.ConformanceClaimRemoved"/>); <see cref="PdfPieceLinks.Untouched"/>
    /// leaves both as they are.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfPieceLinks PieceLinks
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(PieceLinks));
            field = value;
        }
    } = PdfPieceLinks.Internal();

    /// <summary>
    /// Gets the viewer preferences set on the document over the base part's (<see cref="BasePart"/>), each one given
    /// replacing its own, or null to keep the base part's as they are. By default the window shows the document's title, as
    /// PDF/UA-1 requires.
    /// </summary>
    public PdfViewerPreferences? ViewerPreferences { get; init; } = new() { DisplayDocTitle = true };

    /// <summary>
    /// Gets the page mode the document opens in, or null to keep the base part's; <see cref="PdfPageMode.UseOutlines"/> by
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

    /// <summary>Gets the page layout the document opens in, or null — the default — to keep the base part's.</summary>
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
    /// Gets where the document opens, or null — the default — to keep the base part's open action, its destination following
    /// its page. The destination given names a page of the document written, by its index there, counted from 0.
    /// </summary>
    /// <remarks>
    /// The value is a <see cref="PdfOpenAction"/>, what <see cref="IPdfDocument.OpenAction"/> reads, so that a document's
    /// destination can be given again; an action it reads is the base part's alone, carried as it is. The page is checked
    /// against the plan given to <see cref="IPdfAssembler.Write"/> or <see cref="IPdfAssembler.WriteAsync"/>, which refuse a
    /// page past the last before anything is read or written. It names no structure element, which breaks a PDF/UA-2 claim: the
    /// claim is then removed (<see cref="PdfOperationCode.ConformanceClaimRemoved"/>).
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The value runs an action, which is the base part's to carry, not one a caller sets; or it opens at a
    /// <see cref="PdfDestinationFit.FitR"/> that lacks one of its four numbers.
    /// </exception>
    public PdfOpenAction? OpenAction
    {
        get;
        init
        {
            if (value is { Action: not null })
            {
                throw new ArgumentException("The open action runs an action read from a document: an action is the base part's, carried as it is; give a destination.", nameof(OpenAction));
            }

            if (value?.Destination is { } destination && destination.Fit == PdfDestinationFit.FitR
                && (destination.Left is null || destination.Bottom is null || destination.Right is null || destination.Top is null))
            {
                throw new ArgumentException("The open action's destination is a FitR that lacks one of Left, Bottom, Right and Top: the rectangle needs its four.", nameof(OpenAction));
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets the outline the document is written with, or null — the default — to carry the parts', each where its part's
    /// <see cref="PdfAssemblyPartOptions.Outline"/> puts it. Given, it takes the place of every part's, none of which is carried
    /// or reported.
    /// </summary>
    /// <remarks>
    /// A page is one of the document written, by its index there, checked against the plan given to
    /// <see cref="IPdfAssembler.Write"/> or <see cref="IPdfAssembler.WriteAsync"/>, which refuse one past the last before
    /// anything is read or written. A named destination is the document written's, under the name it has there. An action
    /// <see cref="PdfOtherTarget"/> holds is the document's it was read from: its item is written without a target, reported
    /// (<see cref="PdfOperationCode.OutlineActionDropped"/>). An item that leads to a page, or to a named destination that names
    /// no structure element, breaks a PDF/UA-2 claim, which is then removed (<see cref="PdfOperationCode.ConformanceClaimRemoved"/>).
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// An item shows a page in a <see cref="PdfDestinationFit.FitR"/> that lacks one of its four numbers.
    /// </exception>
    public PdfOutline? Outline
    {
        get;
        init => field = value?.Fault(long.MaxValue) is { } fault ? throw new ArgumentException(fault, nameof(Outline)) : value;
    }

    /// <summary>
    /// Gets the part whose catalog is the base, by its index among the parts, counted from 0; 0, the first part, by default.
    /// Where only one part's entry can stand — the metadata and its conformance claims, the document information, the
    /// output intent of a subtype, the open action, the viewer preferences, the language, the base URI, the document
    /// actions —, it is the base's, where no option gives its own (<see cref="Metadata"/>, <see cref="Information"/>,
    /// <see cref="OpenAction"/>, <see cref="ViewerPreferences"/>); the version and the cross-reference format a save would
    /// keep are the base's too.
    /// </summary>
    /// <remarks>
    /// The pages stay where <see cref="PageOrder"/> puts them: the base decides what the catalog carries, not where its pages go.
    /// The index is checked against the plan given to <see cref="IPdfAssembler.Write"/> or
    /// <see cref="IPdfAssembler.WriteAsync"/>, which refuse one past the last part before anything is read or written. A
    /// base other than the first part is opened once more, as the write begins, for what its file decides.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int BasePart
    {
        get;
        init => field = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(BasePart), value, "A part's index is counted from 0.");
    }

    /// <summary>
    /// Gets a value indicating whether a resource equal to one written already — a font, an image, a color profile two parts
    /// share — is written once; true by default. False copies each part's objects as its own, two parts of one document
    /// included: the document written is larger where parts share anything, and the resources copied are not keyed — the
    /// profiles of output intents, which are compared, and the structure's values aside.
    /// </summary>
    /// <remarks>
    /// PDF/A asks that the output intents that name a profile name one object: where two parts' intents of two subtypes named
    /// one profile, the document written without deduplication names two, and its PDF/A claim is taken out, reported.
    /// </remarks>
    public bool Deduplicate { get; init; } = true;

    /// <summary>
    /// Gets the document information the document is written with, or null — the default — to carry the base part's
    /// (<see cref="BasePart"/>). Given, it replaces the base part's <c>/Info</c> whole: an entry it leaves null is not
    /// written unless <see cref="Metadata"/> changes it, or holds it where the base part held it in neither form, and neither
    /// is the base part's <c>/Trapped</c> nor any entry of its own.
    /// </summary>
    /// <remarks>
    /// The document's metadata — <see cref="Metadata"/>, or else the base part's packet — is brought in step with it as a save
    /// brings the two forms in step where the caller changed the dictionary
    /// (<see cref="Diagnostics.PdfDiagnosticCode.WriteMetadataSynchronized"/>), what the base part's packet holds counting as
    /// the base part's: the packet takes each entry the value gives, whatever the base part held, its translations of it left
    /// out, and loses each one it leaves out that the base part held, in either form and in any language. Where <see cref="Metadata"/> changed the same
    /// property — any text of it, in any language —, its value is kept, reported as
    /// <see cref="Diagnostics.PdfDiagnosticCode.WriteMetadataConflict"/> but for an entry left out that PDF 2.0 takes out of
    /// the dictionary anyway; one only <see cref="Metadata"/> holds is kept, and given to the dictionary in PDF 1.7 where
    /// it can hold it. An empty default value <see cref="Metadata"/> gives leads nothing: the dictionary's value takes its place,
    /// the other languages <see cref="Metadata"/> gives kept. PDF 2.0 and a
    /// PDF/A-4 claim keep fewer entries in the dictionary
    /// (<see cref="Diagnostics.PdfDiagnosticCode.WriteMetadataMovedToXmp"/>). What the document written does with the two
    /// forms is reported among the report's diagnostics. No date is the clock's: a document written with no value given for
    /// one has none, the base part's left out as well.
    /// </remarks>
    public PdfDocumentInformation? Information { get; init; }

    /// <summary>
    /// Gets the XMP packet (ISO 16684-1) the document's metadata is written from, or empty — the default — to carry the base
    /// part's (<see cref="BasePart"/>). The bytes are copied when the value is set, and written as they are, uncompressed, as
    /// PDF/A asks, where neither the document information nor a conformance claim changes them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The packet stands in for the base part's: the PDF/A and PDF/UA claims it makes are kept only while they hold for the
    /// document written — every part, the base part included, claiming the same —, each one removed otherwise and reported
    /// (<see cref="PdfOperationCode.ConformanceClaimRemoved"/>); a standard the base part claims and the packet claims none of
    /// is not carried, reported alike.
    /// </para>
    /// <para>
    /// The document information — <see cref="Information"/>, or else the base part's <c>/Info</c> — is brought in step with it
    /// as a save brings the two forms in step where the caller replaced the packet: what it changes of the base part's packet
    /// leads the dictionary, but for an empty default value, whose place the dictionary's value takes, the packet's other
    /// languages kept; where <see cref="Information"/> changes the same entry to another value, the packet's is kept,
    /// reported as <see cref="Diagnostics.PdfDiagnosticCode.WriteMetadataConflict"/>; an entry the dictionary holds that the
    /// packet lacks is given to the packet.
    /// </para>
    /// <para>
    /// An assembler reads the packet as it is built, and refuses one the library cannot edit: not well-formed XML, a document
    /// type declared, not text in the encoding it announces, or no <c>rdf:RDF</c> element to add to.
    /// </para>
    /// </remarks>
    public ReadOnlyMemory<byte> Metadata
    {
        get;
        init => field = value.IsEmpty ? default : value.ToArray();
    }

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfAssemblyOptionsBuilder CreateBuilder() => new(new PdfAssemblyOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfAssemblyOptionsBuilder ToBuilder() => new(this);

    private static T Defined<T>(T value, string name)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, $"The value is not one of {typeof(T).Name}'s.");
}
