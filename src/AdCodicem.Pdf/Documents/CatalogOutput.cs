using AdCodicem.Pdf.Diagnostics;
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
    IObjectOutput writer,
    bool objectStreams,
    IOutputPages tree,
    List<PdfOperationEntry> entries,
    AssemblySettings settings,
    int version = 17)
{
    /// <summary>Gets the settings the document is written under: the merges' policies.</summary>
    public AssemblySettings Settings { get; } = settings;

    /// <summary>Gets the writer: a merge reserves numbers on it, and writes the objects it builds itself.</summary>
    public IObjectOutput Writer { get; } = writer;

    /// <summary>Gets the version written, as ten times its number: 17 for PDF 1.7, 20 for PDF 2.0.</summary>
    public int Version { get; } = version;

    /// <summary>Gets a value indicating whether the objects but streams go into object streams.</summary>
    public bool ObjectStreams { get; } = objectStreams;

    /// <summary>Gets the output's pages, their numbers reserved: <see cref="IOutputPages.Page"/> gives each page's.</summary>
    public IOutputPages Tree { get; } = tree;

    /// <summary>Gets the report's entries, in the order they were found.</summary>
    public List<PdfOperationEntry> Entries { get; } = entries;

    /// <summary>
    /// Gets each part's place in the output and the first part of its document, by part: what a merge reading a document
    /// given as several parts once needs of the parts after the first.
    /// </summary>
    public CatalogLayout[] Layout { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the output is the document its first part is, which pages of the second are inserted
    /// into (#1038): <see cref="Tree"/> lists the document's pages, then the pages inserted, and
    /// <see cref="IOutputPages.Position"/> places them.
    /// </summary>
    public bool InPlace { get; init; }

    /// <summary>
    /// Gets a value indicating whether the parts' pages land among one another in the document written: inserted into it
    /// (<see cref="InPlace"/>), or collated (<see cref="PdfPageOrder"/>).
    /// </summary>
    public bool Interleaved { get; init; }

    /// <summary>
    /// Gets the write's own record, where what concerns the document written rather than a part goes: the settling of its
    /// two forms of metadata (<see cref="MetadataMerge"/>).
    /// </summary>
    public PdfDiagnostics Diagnostics { get; init; } = new();

    /// <summary>
    /// Gets or sets the document information dictionary the output is written with, which <see cref="MetadataMerge"/> sets
    /// as the base part is prepared, and the writer copies through the base part's copier once every merge prepared it; null
    /// for none. It may name objects of the base part's.
    /// </summary>
    public PdfDictionary? Information { get; set; }

    /// <summary>
    /// Gets or sets the number of the document information dictionary a merge wrote itself, once every part was written, in
    /// place of <see cref="Information"/>: the one <see cref="MetadataMerge"/> holds until a PDF/A-4 claim is settled;
    /// default for none.
    /// </summary>
    public PdfObjectId InformationId { get; set; }

    /// <summary>Gets the output's catalog, which names its type and its pages; each merge sets the keys it carries.</summary>
    public PdfDictionary Catalog { get; } = new();

    /// <summary>Gets the output's <c>/Names</c>, set on the catalog where a merge gave it an entry.</summary>
    public PdfDictionary Names { get; } = new();

    /// <summary>
    /// Sets the output catalog's <paramref name="key"/> to the value <paramref name="catalog"/> holds under it, as it is: the
    /// catalog of the document pages are inserted into (<see cref="InPlace"/>), whose references name objects that stay where
    /// they are. Nothing where it holds none.
    /// </summary>
    public void Keep(PdfDictionary catalog, PdfName key)
    {
        if (catalog.GetRaw(key) is { } value)
        {
            Catalog.Set(key, value);
        }
    }

    /// <summary>Adds an entry to the report, about <paramref name="part"/>: <see cref="ReportWhole"/> where it is about none.</summary>
    public void Report(PdfOperationCode code, string message, int? part, PdfPageIndex? page = null, PdfObjectId? id = null) =>
        Entries.Add(new PdfOperationEntry(code, message, page, id, part));

    /// <summary>Records what the write reports of the document as a whole, and of no part.</summary>
    public void ReportWhole(PdfOperationCode code, string message) => Entries.Add(new PdfOperationEntry(code, message));
}
