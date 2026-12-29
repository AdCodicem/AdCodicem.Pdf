namespace AdCodicem.Pdf.IO;

/// <summary>
/// The reader's guards a valid document can reach, one for each property of
/// <see cref="Documents.PdfReaderLimits"/>.
/// </summary>
internal enum PdfLimit
{
    /// <summary>What one stream may decode to.</summary>
    DecodedStream,

    /// <summary>How much of one stream's encoded data may be read at once.</summary>
    StreamLength,

    /// <summary>How long an object may be, the data of a stream aside.</summary>
    Object,

    /// <summary>How long a classic cross-reference section may be.</summary>
    XRefSectionLength,

    /// <summary>How many cross-reference sections a chain may hold.</summary>
    XRefSectionCount,

    /// <summary>How many object numbers the index may hold.</summary>
    IndexEntries,

    /// <summary>How many filters a stream's data may pass through.</summary>
    FilterChain,

    /// <summary>How many times the length of the file a rebuild's scan may read past streams' direct lengths.</summary>
    RebuildReads,

    /// <summary>
    /// How many times what one of the library's walks decoded of the object streams it may decode again of those the reader
    /// let go.
    /// </summary>
    ObjectStreamDecodes,

    /// <summary>How deeply one object may nest its arrays and dictionaries.</summary>
    NestingDepth,

    /// <summary>How many objects may be loaded while loading another.</summary>
    NestedLoads,

    /// <summary>How many bytes a validation's content rules, or a copy of pages that finds the resources they use, may read and decode across one document.</summary>
    ContentCheck,

    /// <summary>How many signed revisions a validation may classify the changes after.</summary>
    SignatureClassifications,

    /// <summary>How many characters a page label may be given.</summary>
    PageLabelLength,

    /// <summary>How many characters an outline read as a value may hold.</summary>
    OutlineLength,

    /// <summary>How many characters a portfolio's schema, folders and values may hold.</summary>
    PortfolioLength,

    /// <summary>How many bytes the color profiles of one document may decode to while an operation compares them.</summary>
    ProfileDecode,

    /// <summary>How many pieces of an image file its pages may be put together from.</summary>
    ImagePieces,

    /// <summary>How many entries of the document's catalog the parts of a split may read, all together.</summary>
    SplitCatalog,

    /// <summary>How many values the document holds once a change of the pages' geometry may write again.</summary>
    GeometryCopies,

    /// <summary>How many bytes of memory a copy of pages may hold to find the resources they use.</summary>
    ResourceSearch,

    /// <summary>How many bytes of one font program may be read.</summary>
    FontLength,

    /// <summary>How many operators one glyph's charstring may execute.</summary>
    CharstringOperations,

    /// <summary>
    /// How long a trailer, or a cross-reference stream's dictionary, may be: the last, which every switch over the guards
    /// takes as its default arm.
    /// </summary>
    Trailer,
}
