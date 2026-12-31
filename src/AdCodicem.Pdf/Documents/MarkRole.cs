namespace AdCodicem.Pdf.Documents;

/// <summary>What a mark's content is of the document it is put on.</summary>
internal enum MarkRole
{
    /// <summary>A part of a page's content, marked as an artifact: assistive technology passes over it, and the tools that extract or remove marks know it.</summary>
    Artifact,

    /// <summary>The appearance of an annotation, which says itself what it is: nothing in it is marked.</summary>
    Appearance,
}
