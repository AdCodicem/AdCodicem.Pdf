namespace AdCodicem.Pdf.Documents;

/// <summary>What a change made after a signature is (<see cref="PdfObjectChange.Class"/>).</summary>
/// <remarks>
/// A class comes from the structure that reaches the object in the newest revision — the field tree, the pages' annotations,
/// the document security store, <c>/Perms</c>, <c>/Info</c>, the metadata stream — and, for a dictionary or an array that
/// leads to them, from the keys or the items that changed in it. An object of the signed revision that a later revision
/// defines again is given the class of a structure only where the signed revision held it in the same one.
/// </remarks>
public enum PdfChangeClass
{
    /// <summary>Defined again with the same value: written again identical, or recompressed to the same data.</summary>
    Unchanged,

    /// <summary>
    /// The document security store — its certificates, OCSP responses, CRLs and <c>/VRI</c> — and the catalog's <c>/DSS</c>,
    /// with the <c>/Extensions</c> and <c>/Version</c> that declare it (ISO 32000-2, 12.8.4.3). A catalog change of
    /// <c>/Extensions</c> or <c>/Version</c> alone does not make a <see cref="Metadata"/> change beside it allowed.
    /// </summary>
    SecurityStore,

    /// <summary>
    /// An invisible document time stamp's field, widget and signature dictionary, and the entries of the form and of a page's
    /// <c>/Annots</c> that list it (ISO 32000-2, 12.8.5).
    /// </summary>
    DocumentTimestamp,

    /// <summary>
    /// A form field filled in: its value, a widget's appearance state, a widget's appearance regenerated, the form's
    /// <c>/NeedAppearances</c>, its default resources and appearance.
    /// </summary>
    FormFill,

    /// <summary>
    /// A signature: an empty signature field signed, or one added, with its widget, its appearance, its <c>/Lock</c>, and the
    /// form's <c>/SigFlags</c>; a visible document time stamp; a usage-rights signature added to <c>/Perms</c>.
    /// </summary>
    NewSignature,

    /// <summary>
    /// An annotation other than a widget added, changed or removed, with its appearance and its pop-up, and the page's
    /// <c>/Annots</c> that lists it.
    /// </summary>
    Annotation,

    /// <summary>
    /// The document information dictionary (<c>/Info</c>) and the catalog's metadata stream: a writer touches them on every
    /// save, and a change of them alone is a change of the document.
    /// </summary>
    Metadata,

    /// <summary>An object a later revision defines that nothing in the newest revision refers to, which no viewer shows.</summary>
    Unreferenced,

    /// <summary>
    /// Everything else: a content stream, a resource, a font, the page tree, a catalog key outside the classes above, a field
    /// added or removed, an object of the signed revision put to another use. After an approval signature that declares no
    /// permission, what an incremental saving attack appends.
    /// </summary>
    Other,
}
