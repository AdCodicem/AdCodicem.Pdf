using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The output of a document made of parts, as the merges of its catalog write into it: the writer, the page tree reserved
/// ahead, the catalog and its <c>/Names</c> being built, and the report.
/// </summary>
/// <remarks>
/// The catalog is written last, through a map that takes every reference as a number of the output: a value set on
/// <see cref="Catalog"/> or <see cref="Names"/> holds no reference to an object of a part, only what
/// <see cref="PdfObjectCopier.Carry"/> gave back, or references to objects the merge wrote itself.
/// </remarks>
internal sealed class CatalogOutput(
    PdfWriter writer,
    bool objectStreams,
    BalancedPageTree tree,
    List<PdfOperationEntry> entries,
    AssemblySettings settings,
    int version = 17)
{
    /// <summary>Gets the settings the document is written under: the merges' policies.</summary>
    public AssemblySettings Settings { get; } = settings;

    /// <summary>Gets the writer: a merge reserves numbers on it, and writes the objects it builds itself.</summary>
    public PdfWriter Writer { get; } = writer;

    /// <summary>Gets the version written, as ten times its number: 17 for PDF 1.7, 20 for PDF 2.0.</summary>
    public int Version { get; } = version;

    /// <summary>Gets a value indicating whether the objects but streams go into object streams.</summary>
    public bool ObjectStreams { get; } = objectStreams;

    /// <summary>Gets the output's page tree, its numbers reserved: <see cref="BalancedPageTree.Page"/> gives each page's.</summary>
    public BalancedPageTree Tree { get; } = tree;

    /// <summary>Gets the report's entries, in the order they were found.</summary>
    public List<PdfOperationEntry> Entries { get; } = entries;

    /// <summary>
    /// Gets each part's place in the output and the first part of its document, by part: what a merge reading a document
    /// given as several parts once needs of the parts after the first.
    /// </summary>
    public CatalogLayout[] Layout { get; init; } = [];

    /// <summary>Gets the output's catalog, which names its type and its pages; each merge sets the keys it carries.</summary>
    public PdfDictionary Catalog { get; } = new();

    /// <summary>Gets the output's <c>/Names</c>, set on the catalog where a merge gave it an entry.</summary>
    public PdfDictionary Names { get; } = new();

    /// <summary>Adds an entry to the report.</summary>
    public void Report(PdfOperationCode code, string message, int? part, PdfPageIndex? page = null, PdfObjectId? id = null) =>
        Entries.Add(new PdfOperationEntry(code, message, page, id, part));
}
