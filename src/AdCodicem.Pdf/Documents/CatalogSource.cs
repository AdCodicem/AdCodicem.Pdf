using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One part of a document made of parts, as the merges of its catalog see it (M06, *Catalog structures*): its document, its
/// catalog and the pages it gives.
/// </summary>
/// <param name="Index">The part's place in the plan, counted from 0.</param>
/// <param name="Reported">The part a report entry names: <see cref="Index"/> where the document has several parts, null where it has one.</param>
/// <param name="IsBase">
/// Whether the part is the base, whose catalog the output's starts from where a key is taken from one part only: the first
/// part, until the assembly's options name another.
/// </param>
/// <param name="Document">The part's document, open.</param>
/// <param name="Catalog">The part's catalog, empty where the document has none.</param>
/// <param name="Pages">The pages of the document the part gives, counted from 0, in the order they are written.</param>
/// <param name="FirstPage">The rank of the part's first page among those the parts give, from 0: its page of the output where they follow one another.</param>
/// <param name="Title">The part's title, which groups what it gives under one heading — its layers, its bookmarks —; null where the caller gave none.</param>
/// <param name="Outline">Where the part's outline goes.</param>
/// <param name="Reopened">
/// Whether the part's document is closed once every merge analyzed it, and opened again, as another instance, for its copy:
/// a merge then keeps from <see cref="CatalogMerge.Analyze"/> to the later phases values, never an object read from it,
/// which leads into a document closed.
/// </param>
/// <param name="Origin">
/// The first part whose document is this part's — the same file, stream or instance —, counted from 0: <see cref="Index"/>
/// for a document given once. A merge reads what a document holds once, through that part, for all of its parts
/// (<see cref="CatalogOutput.Layout"/>).
/// </param>
/// <param name="InPlace">
/// Whether the part is the document pages are inserted into (#1038), whose objects stay where they are: a merge leaves what
/// it holds as it is, where a document written whole would have it copied, renumbered or left out.
/// </param>
internal readonly record struct CatalogSource(
    int Index,
    int? Reported,
    bool IsBase,
    PdfDocument Document,
    PdfDictionary Catalog,
    int[] Pages,
    int FirstPage,
    string? Title = null,
    PdfOutlinePlacement Outline = PdfOutlinePlacement.Keep,
    bool Reopened = false,
    int Origin = 0,
    bool InPlace = false)
{
    /// <summary>Gets whether the part is the first of its document: the one whose merges read what its document holds.</summary>
    public bool IsOrigin => Origin == Index;
}
