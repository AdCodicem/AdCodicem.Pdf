namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The codes of a <see cref="PdfOperationReport"/>'s entries: <c>assembly.</c> and a kebab-case name, public and stable from
/// the first stable release, disjoint from the reader's diagnostic codes and the validation's rule identifiers.
/// </summary>
public static class PdfOperationCodes
{
    /// <summary>
    /// A link annotation on a page that stays went to a page removed: the link means nothing, and is removed from its page's
    /// <c>/Annots</c>. The entry names the page the link was on and the annotation.
    /// </summary>
    public const string LinkRemoved = "assembly.link-removed";

    /// <summary>
    /// An outline item went to a page removed: it keeps its title, its place and its children, and loses its destination
    /// (<c>/Dest</c>, or a go-to <c>/A</c>). The entry names the item.
    /// </summary>
    public const string OutlineDestinationRemoved = "assembly.outline-destination-removed";

    /// <summary>
    /// A named destination — a key of the catalog's <c>/Dests</c> or of the <c>/Dests</c> name tree — went to a page
    /// removed: the key is removed, and a link or an item naming it then goes nowhere, as a viewer reads a name it lacks. The
    /// message names the key.
    /// </summary>
    public const string NamedDestinationRemoved = "assembly.named-destination-removed";

    /// <summary>The document's open action went to a page removed: the catalog's <c>/OpenAction</c> is removed.</summary>
    public const string OpenActionRemoved = "assembly.open-action-removed";

    /// <summary>
    /// Structure elements lost what they held on a page removed: their <c>/Pg</c> naming it, the marked-content
    /// identifiers and the references to marked content or objects on it. One entry for each page removed, counting the
    /// content items taken out; one more, with no page, counting the references to links removed
    /// (<see cref="LinkRemoved"/>). An element left empty stays in the tree.
    /// </summary>
    public const string StructureContentRemoved = "assembly.structure-content-removed";

    /// <summary>
    /// A field lost a widget, which was on a page removed: the widget is taken out of the field's <c>/Kids</c>. The entry
    /// names the widget.
    /// </summary>
    public const string WidgetRemoved = "assembly.widget-removed";

    /// <summary>
    /// A field had all its widgets on pages removed: it is taken out of the form, from its parent's <c>/Kids</c> or the
    /// interactive form's <c>/Fields</c>, and its value goes with it. The entry names the field.
    /// </summary>
    public const string FieldRemoved = "assembly.field-removed";

    /// <summary>
    /// An article thread had beads on a page removed: they are cut out of the thread's ring of beads, and a thread left with
    /// none is removed from the catalog's <c>/Threads</c>. One entry for each thread.
    /// </summary>
    public const string ThreadShortened = "assembly.thread-shortened";

    /// <summary>
    /// A key of a part's catalog that the pages copied do not carry: it is left out of the document written. Every key but
    /// <c>/Type</c> and <c>/Pages</c> is named once for each part that has it, the part numbered from 0 in
    /// <see cref="PdfOperationEntry.Part"/>; a later version carries more of them.
    /// </summary>
    public const string CatalogEntryDropped = "assembly.catalog-entry-dropped";

    /// <summary>
    /// Values of the pages copied referred to a page of their document that was not copied — a link's destination, an
    /// annotation's <c>/P</c> —: each is written as nothing, as a reference to an object the file lacks reads. One entry for
    /// each part, counting the pages referred to.
    /// </summary>
    public const string PageReferenceDropped = "assembly.page-reference-dropped";

    /// <summary>
    /// A page copied was a kid the page tree names that the file lacks, or that is no page: it is written as a blank page
    /// of US Letter size with no resources, the page readers show in its place. The entry names the page in the document
    /// written.
    /// </summary>
    public const string BlankPageWritten = "assembly.blank-page-written";
}
