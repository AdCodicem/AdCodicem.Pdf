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
/// <param name="FirstPage">The page of the output the part's first page is written as, counted from 0.</param>
/// <param name="Title">The part's title, which groups what it gives under one heading — its layers, its bookmarks —; null where the caller gave none.</param>
/// <param name="Outline">Where the part's outline goes.</param>
internal readonly record struct CatalogSource(
    int Index,
    int? Reported,
    bool IsBase,
    PdfDocument Document,
    PdfDictionary Catalog,
    int[] Pages,
    int FirstPage,
    string? Title = null,
    PdfOutlinePlacement Outline = PdfOutlinePlacement.Keep);
