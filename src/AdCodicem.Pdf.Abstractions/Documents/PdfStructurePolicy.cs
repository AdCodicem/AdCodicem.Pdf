namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What becomes of the logical structure of the parts of a document made of several (M06, ADR 17): where each tagged part's
/// structure goes in the structure tree written, or whether the structure is written at all.
/// </summary>
/// <remarks>
/// Under <see cref="Nest"/> and <see cref="Keep"/> alike, a document of one part — pages extracted from one document — keeps
/// its structure's shape: its top-level elements under the structure root, as its source has them, pruned of what lay only
/// on pages left out. The elements added to a document in PDF 2.0 name that version's standard structure namespace, as
/// PDF/UA-2 asks of the root's <c>Document</c> element.
/// </remarks>
public enum PdfStructurePolicy
{
    /// <summary>
    /// The structure root holds a <c>Document</c> element, and each tagged part's top-level elements go under a <c>Part</c>
    /// element of their own, which carries, where the part's language differs from the document's, its <c>/Lang</c>.
    /// </summary>
    Nest,

    /// <summary>
    /// The structure root holds a <c>Document</c> element, and each tagged part's top-level elements go directly under it;
    /// where a part's language differs from the document's, each of its top-level elements that names none carries the
    /// part's <c>/Lang</c>.
    /// </summary>
    Keep,

    /// <summary>
    /// No structure is written: the parts' structure trees, their marks (<c>/MarkInfo</c>) and the keys that point into them
    /// (<c>/StructParent</c>, <c>/StructParents</c>) are left out, and each tagged part is reported so.
    /// </summary>
    Drop,
}
