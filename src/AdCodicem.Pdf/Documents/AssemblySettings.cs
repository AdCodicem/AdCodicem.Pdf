using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a document made of parts is written under beyond the save's options (M06): the policies of the catalog's merges,
/// which the assembly service fills from its options and its plan. Extraction writes under <see cref="For"/>'s.
/// </summary>
internal sealed record AssemblySettings
{
    /// <summary>Gets the settings every policy takes by default under.</summary>
    public static AssemblySettings Default { get; } = new();

    /// <summary>Gets the page-label plan (<see cref="PageLabelsMerge"/>): each page's own label by default.</summary>
    public PdfPageLabelPlan PageLabels { get; init; } = PdfPageLabelPlan.Keep;

    /// <summary>
    /// Gets the prefix of each part's labels under <see cref="PdfPageLabelPlan.PerPart"/>, by the part's place in the plan; a
    /// part past the list has none.
    /// </summary>
    public IReadOnlyList<string> PageLabelPrefixes { get; init; } = [];

    /// <summary>
    /// Gets what becomes of the parts' logical structure (<see cref="StructureMerge"/>): by default, each tagged part's under a
    /// <c>Part</c> element of the <c>Document</c> element.
    /// </summary>
    public PdfStructurePolicy Structure { get; init; }

    /// <summary>Gets what a merge does with form fields of two parts whose names collide: rename, by default.</summary>
    public PdfFieldCollisionPolicy FieldCollision { get; init; }

    /// <summary>
    /// Gets the name of the field each part's fields go under when <see cref="FieldCollision"/> is
    /// <see cref="PdfFieldCollisionPolicy.Nest"/>, by the part's index; <c>part-1</c>, <c>part-2</c>… where it is null, or
    /// where a part has none.
    /// </summary>
    public IReadOnlyList<string?>? FieldGroupNames { get; init; }

    /// <summary>Gets the index of the base part (<see cref="CatalogSource.IsBase"/>): the first, by default.</summary>
    public int BasePart { get; init; }

    /// <summary>
    /// Gets a value indicating whether the copiers share one deduplication index (<see cref="PdfObjectCopier"/>): true by
    /// default; false copies each part's objects as its own.
    /// </summary>
    public bool Deduplicate { get; init; } = true;

    /// <summary>
    /// Gets which parts are copied without the resources their pages do not use (<see cref="PdfResourceUsage"/>): none by
    /// default, <see cref="PdfSaveOptions.PruneResources"/> deciding for an extraction and an assembly.
    /// </summary>
    public ResourcePruning Pruning { get; init; }

    /// <summary>Tells whether <paramref name="taken"/> pages of a document of <paramref name="count"/> are copied without the resources they do not use.</summary>
    public bool Prunes(int taken, int count) =>
        Pruning == ResourcePruning.Every || (Pruning == ResourcePruning.Partial && taken < count);

    /// <summary>
    /// Gets a value indicating whether the parts' document-level files are carried (<see cref="AttachmentsMerge"/>): true by
    /// default; false leaves them out, as a split does of the parts its options say, and a page's own files still follow it.
    /// </summary>
    public bool DocumentAttachments { get; init; } = true;

    /// <summary>
    /// Gets what the copies of one document's pages read of the whole of it, for the next to take, where the write is of one part
    /// and another of the same document, unchanged, follows; null to read it for this write alone.
    /// </summary>
    public DocumentReads? Reads { get; init; }

    /// <summary>
    /// Gets where the destinations of pages other parts of a split hold lead, and those the part is to hold for them; null for
    /// a copy that is no part of a split, or of one that drops them.
    /// </summary>
    public CrossPartTargets.View? CrossPart { get; init; }

    /// <summary>
    /// Gets the outline's items the part of a split by bookmark carries, each with those below it, in order, an item whose
    /// page another part holds kept for <see cref="CrossPart"/> to lead; null to carry what lands on the pages copied.
    /// </summary>
    public OutlineItems? OutlineItems { get; init; }

    /// <summary>
    /// Gets what becomes of the parts' links to one another's files, and the names each part answers to
    /// (<see cref="Documents.PieceLinks"/>); null to leave every link to a file as its part has it.
    /// </summary>
    public (PdfInternalPieceLinks Options, IReadOnlyList<IReadOnlyList<string>> Names)? PieceLinks { get; init; }

    /// <summary>Gets the viewer preferences that replace the base's, each one set; null to keep the base's as they are.</summary>
    public PdfViewerPreferences? ViewerPreferences { get; init; }

    /// <summary>Gets the page mode that replaces the base's; null to keep the base's.</summary>
    public PdfPageMode? PageMode { get; init; }

    /// <summary>Gets the page layout that replaces the base's; null to keep the base's.</summary>
    public PdfPageLayout? PageLayout { get; init; }

    /// <summary>
    /// Gets where the document written opens, a page of it by its index there; null to carry the base's open action
    /// (<see cref="DestinationsMerge"/>).
    /// </summary>
    public PdfOpenAction? OpenAction { get; init; }

    /// <summary>Gets the outline the output is written with, which replaces every part's; null to carry the parts'.</summary>
    public PdfOutline? Outline { get; init; }

    /// <summary>
    /// Gets the document information the output is written with, which replaces the base's; null to carry the base's
    /// (<see cref="MetadataMerge"/>).
    /// </summary>
    public PdfDocumentInformation? Information { get; init; }

    /// <summary>
    /// Gets the packet the output's metadata is written from, as it reads and as its bytes are, which stands in for the
    /// base's; null to carry the base's (<see cref="MetadataMerge"/>).
    /// </summary>
    public (XmpPacket Packet, ReadOnlyMemory<byte> Bytes)? Metadata { get; init; }

    /// <summary>Gets what a part whose signature fields hold signatures becomes: carried unsigned by default.</summary>
    public PdfSignedPartPolicy SignedParts { get; init; }

    /// <summary>Gets what a certified part becomes: refused by default.</summary>
    public PdfCertifiedPartPolicy CertifiedParts { get; init; }

    /// <summary>Gets what an unpacking asks beside its options; null for any other document made of parts.</summary>
    public UnpackSettings? Unpacking { get; init; }

    /// <summary>Gets the sheets the pages are laid on, where the document written is an imposition of its one part; null for pages copied each as a page.</summary>
    public ImposedPages? Sheets { get; init; }

    /// <summary>
    /// Gets what a signed part <paramref name="index"/> becomes: <see cref="SignedParts"/>, but for a portfolio's own pages,
    /// which are carried unsigned rather than with the portfolio attached whole, its members being in the volume already.
    /// </summary>
    public PdfSignedPartPolicy SignedPart(int index) =>
        SignedParts == PdfSignedPartPolicy.AttachOriginal && Unpacking?.Covers.Contains(index) == true ? PdfSignedPartPolicy.CarryUnsigned : SignedParts;

    /// <summary>
    /// Gives the settings of a copy of pages under <paramref name="options"/>: the defaults, a certified part copied under
    /// <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/>, as a page edit saved on it would be, a signed one refused under
    /// <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>, and the resources
    /// the pages do not use left out unless <see cref="PdfSaveOptions.PruneResources"/> is not.
    /// </summary>
    public static AssemblySettings For(PdfSaveOptions? options) => Default with
    {
        CertifiedParts = CertifiedPart(options, PdfCertifiedPartPolicy.Refuse),
        SignedParts = SignedPart(options, PdfSignedPartPolicy.CarryUnsigned),
        Pruning = options is { PruneResources: false } ? ResourcePruning.None : ResourcePruning.Every,
    };

    /// <summary>Gives the policy for certified parts of a save under <paramref name="options"/>: <paramref name="chosen"/>, unless the save may break signatures.</summary>
    public static PdfCertifiedPartPolicy CertifiedPart(PdfSaveOptions? options, PdfCertifiedPartPolicy chosen) =>
        options is { Signatures: PdfSignaturePolicy.AllowInvalidatingSignatures } ? PdfCertifiedPartPolicy.Insist : chosen;

    /// <summary>Gives the policy for signed parts of a save under <paramref name="options"/>: <paramref name="chosen"/>, unless the save refuses signed documents.</summary>
    public static PdfSignedPartPolicy SignedPart(PdfSaveOptions? options, PdfSignedPartPolicy chosen) =>
        options is { Signatures: PdfSignaturePolicy.RefuseSignedDocuments } ? PdfSignedPartPolicy.Refuse : chosen;
}
