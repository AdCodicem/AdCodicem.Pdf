namespace AdCodicem.Pdf.Repair;

/// <summary>What a remedy does: one kind for each remedy of the repair model (ADR 62).</summary>
public enum PdfRepairRemedyKind
{
    /// <summary>
    /// The header is written again at the file's first byte, naming a version ISO 32000 defines: bytes before it are
    /// dropped. It moves every byte, so only <see cref="PdfRepairMode.Rebuild"/> applies it.
    /// </summary>
    RewriteHeader,

    /// <summary>
    /// The cross-reference index is written again from the objects actually present, where the reader found them, with a
    /// trailer of its own: a missing or wrong <c>startxref</c>, a section that cannot be read or found, an entry that
    /// misplaces its object or names the white space before it. Each object listed is listed at its header's first byte, but
    /// a header past what the reading of the file's headers may consume, listed where its row names it; a row a signed
    /// revision keeps is not listed again. Where two definitions of an object were found, the one the reader kept — the
    /// last — is written, and, by a rebuild, the other is recorded as lost; a conservative repair keeps it in the bytes it
    /// copies.
    /// </summary>
    RebuildIndex,

    /// <summary>A stream's <c>/Length</c> is written again from where its data really ends.</summary>
    RecomputeStreamLength,

    /// <summary>
    /// An object the reader recovered — a dictionary that lost its <c>&gt;&gt;</c>, an object without <c>endobj</c> — is
    /// written again as the reader read it.
    /// </summary>
    ReconstructObject,

    /// <summary>
    /// A reference to an object the file lacks, or that could not be read, is written <c>null</c>, as ISO 32000 already
    /// requires readers to take it; an entry of a dictionary that held it is left out, and so is an item of the array of
    /// content streams a page's <c>/Contents</c> holds, which lists streams only — in the page's dictionary, or stored as an
    /// object of its own the page names.
    /// </summary>
    NullReference,

    /// <summary>
    /// The page tree is derived again from the pages that exist: each node's <c>/Kids</c>, <c>/Count</c> and <c>/Parent</c>,
    /// the root's none, and what a parent the root named gave its pages through inheritance written into the root.
    /// </summary>
    RederivePageTree,

    /// <summary>A page nothing in the page tree reaches is attached again at its end, in the order of the file.</summary>
    ReattachPage,

    /// <summary>The trailer's <c>/Root</c> names the catalog the reader found by scanning the file.</summary>
    AdoptCatalog,

    /// <summary>The trailer's <c>/Size</c> is computed again from the index.</summary>
    RecomputeSize,

    /// <summary>
    /// The trailer's <c>/ID</c> is written, derived deterministically from the bytes written, unless
    /// <see cref="PdfRepairOptions.DocumentId"/> gives one.
    /// </summary>
    DeriveId,
}
