namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The policies under which <see cref="IPdfPageCollection.Insert"/> carries pages of another document into a document,
/// as an assembler carries a part (<see cref="PdfAssemblyOptions"/>): immutable, and safe to share.
/// </summary>
/// <remarks>
/// The document the pages are inserted into is the base: its catalog, its signatures, its viewer preferences and what only
/// one part keeps stay its own, and the policies say what becomes of what the pages bring.
/// </remarks>
public sealed record PdfPageInsertOptions
{
    /// <summary>Gets the options an insertion takes when none are given.</summary>
    public static PdfPageInsertOptions Default { get; } = new();

    /// <summary>
    /// Gets what becomes of pages that hold signatures; <see cref="PdfSignedPartPolicy.CarryUnsigned"/> by default. The
    /// document's own signatures stay where they are: an incremental save keeps them.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfSignedPartPolicy"/>'s.</exception>
    public PdfSignedPartPolicy SignedParts
    {
        get;
        init => field = Defined(value, nameof(SignedParts));
    }

    /// <summary>
    /// Gets what is done with a form field of the pages inserted whose name collides with one of the document's;
    /// <see cref="PdfFieldCollisionPolicy.Rename"/> by default. The document's own fields keep their names: a field of the pages
    /// inserted is renamed, joined to the document's, or refused, and under <see cref="PdfFieldCollisionPolicy.Nest"/> only the
    /// fields of the pages inserted go under a field of their own (<see cref="PdfAssemblyPartOptions.FieldGroupName"/>,
    /// <c>part-2</c> by default, the document being the first part).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfFieldCollisionPolicy"/>'s.</exception>
    public PdfFieldCollisionPolicy FieldCollisions
    {
        get;
        init => field = Defined(value, nameof(FieldCollisions));
    }

    /// <summary>
    /// Gets what becomes of the logical structure of the pages inserted; <see cref="PdfStructurePolicy.Nest"/> by default, their
    /// elements going under a <c>Part</c> element of their own. The document's own structure stays where it is, whatever the
    /// policy: <see cref="PdfStructurePolicy.Drop"/> leaves out the pages' alone, which then count as untagged against the
    /// document's conformance claims. Otherwise the pages' elements go where their pages lie in the document's reading
    /// order: under the grouping element that holds the content of the last page before them that holds any and of the first
    /// page after them that holds any — the root's one <c>Document</c> element, a section, an article —, or under the root,
    /// between the elements that hold those two pages' content; first where no page before them holds any, and after the
    /// elements that hold the content of the pages before them where no page after them does. A paragraph, a list or a
    /// table that runs on past them stays whole, and they go after it, as they do after an element that wraps the whole
    /// document as another type than these.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfStructurePolicy"/>'s.</exception>
    public PdfStructurePolicy Structure
    {
        get;
        init => field = Defined(value, nameof(Structure));
    }

    /// <summary>Gets what becomes of pages of a certified document; <see cref="PdfCertifiedPartPolicy.Refuse"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfCertifiedPartPolicy"/>'s.</exception>
    public PdfCertifiedPartPolicy CertifiedParts
    {
        get;
        init => field = Defined(value, nameof(CertifiedParts));
    }

    /// <summary>
    /// Gets the labels the document's pages show once the pages are inserted; <see cref="PdfPageLabelPlan.Keep"/> by
    /// default, each page keeping its document's. <see cref="PdfPageLabelPlan.PerPart"/>, which numbers each part apart,
    /// is refused: the document's own pages are no part of their own.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="PdfPageLabelPlan.PerPart"/>.</exception>
    public PdfPageLabelPlan PageLabels
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(PageLabels));

            if (value is PdfPerPartPageLabels)
            {
                throw new ArgumentException(
                    "PdfPageLabelPlan.PerPart numbers each part apart: the pages of the document an insertion goes into are no part of their own. Keep the labels, number the pages continuously, or give them explicitly.",
                    nameof(PageLabels));
            }

            field = value;
        }
    } = PdfPageLabelPlan.Keep;

    /// <summary>
    /// Gets a value indicating whether the pages inserted leave behind the resources — fonts, images, color spaces — their
    /// content does not use, where an insertion takes some of its document's pages. Defaults to true. An insertion that takes
    /// them all copies them as they are.
    /// </summary>
    /// <remarks>
    /// It means what <see cref="PdfSaveOptions.PruneResources"/> does for an extraction or an assembly, and reads, reports and
    /// bounds the same, under the limits the document inserted was opened with. The document's own pages keep their resources.
    /// </remarks>
    public bool PruneResources { get; init; } = true;

    /// <summary>Gives a builder that starts from the defaults.</summary>
    /// <returns>The builder.</returns>
    public static PdfPageInsertOptionsBuilder CreateBuilder() => new(new PdfPageInsertOptions());

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfPageInsertOptionsBuilder ToBuilder() => new(this);

    private static T Defined<T>(T value, string name)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(name, value, $"The value is not one of {typeof(T).Name}'s.");
}
