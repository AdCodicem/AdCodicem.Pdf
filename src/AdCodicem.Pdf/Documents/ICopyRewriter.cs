using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A rewrite of the values a copier writes (<see cref="PdfObjectCopier.Rewriters"/>): what a merge of the catalog changes in
/// the objects of a part as they are copied — a destination named as the document written names it, a relative URI made
/// whole.
/// </summary>
/// <remarks>
/// The copier gives each rewriter, in the order they were added, every value it writes of the part: a page, an object it
/// reaches, a value carried into the catalog. It never gives an object it shares across the output, which belongs to no
/// part alone, nor a stream's data. Each indirect object is given once, when it is written: a rewriter walks the direct
/// containers of the value only, with no recursion.
/// </remarks>
internal interface ICopyRewriter
{
    /// <summary>
    /// Gives <paramref name="value"/> as it is when nothing in it changes, or a copy of it rewritten: a dictionary for a
    /// dictionary, an array for an array. The value given is never changed in place: the reader may hold it.
    /// </summary>
    PdfObject Rewrite(PdfObject value);
}
