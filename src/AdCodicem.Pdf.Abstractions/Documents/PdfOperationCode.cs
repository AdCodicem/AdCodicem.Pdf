using AdCodicem.Pdf.Diagnostics;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The code of a <see cref="PdfOperationReport"/>'s entry: its operation's family — <c>assembly.</c>, <c>outline.</c>, <c>split.</c>,
/// <c>link.</c>, <c>stamp.</c>, <c>geometry.</c>, or <c>image.</c> for an image made a page —, or what any change of a document meets —
/// <c>signature.</c>, <c>usage-rights.</c>, <c>xfa.</c> —, and a kebab-case name, such as <c>assembly.link-removed</c>.
/// </summary>
/// <remarks>
/// The codes the library reports are the named values below, public and stable from the first stable release, and
/// disjoint from the reader's diagnostic codes and the validation's rule identifiers.
/// </remarks>
[ValueObject<string>(MaxLength = 64, Unicode = false, Description = "The code of an operation report's entry, such as assembly.link-removed.")]
public readonly partial struct PdfOperationCode : IValueObjectValidator<string>
{
    /// <summary>
    /// A link annotation on a page that stays went to a page removed, or, on a page copied, to a page not copied, to an object
    /// its page tree does not list, or to a named destination its document does not hold: the link means nothing, and is
    /// removed from its page's <c>/Annots</c>. The entry names the page the link was on — in the document written, for a
    /// copy — and the annotation. A copy reports a link its page's <c>/Annots</c> lists twice once, and a link of an
    /// <c>/Annots</c> that pages share once, on the first page copied that holds it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LinkRemoved = Known(PdfOperationCodes.LinkRemoved);

    /// <summary>
    /// An outline item went to a page removed, or, in a copy, to a page not copied, to an object its page tree does not list
    /// or to a named destination its document does not hold, and an item below it stays: it keeps its title, its place and
    /// its children, and loses its destination (<c>/Dest</c>, or a go-to <c>/A</c>). The entry names the item. A copy removes
    /// the item instead when no item below it stays (<see cref="OutlineItemDropped"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode OutlineDestinationRemoved = Known(PdfOperationCodes.OutlineDestinationRemoved);

    /// <summary>
    /// A named destination — a key of the catalog's <c>/Dests</c> or of the <c>/Dests</c> name tree — went to a page
    /// removed, or, in a copy, to a page not copied or to an object its page tree does not list, or is no destination: the
    /// key is removed, and a link or an item naming it then goes nowhere, as a viewer reads a name it lacks. The message
    /// names the key.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode NamedDestinationRemoved = Known(PdfOperationCodes.NamedDestinationRemoved);

    /// <summary>
    /// The document's open action went to a page removed, or, in a copy, to a page not copied, to an object its page tree
    /// does not list or to a named destination its document does not hold: the catalog's <c>/OpenAction</c> is removed, and
    /// the document opens at its first page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode OpenActionRemoved = Known(PdfOperationCodes.OpenActionRemoved);

    /// <summary>
    /// Structure elements lost what they held on a page removed: their <c>/Pg</c> naming it, the marked-content
    /// identifiers and the references to marked content or objects on it. One entry for each page removed, counting the
    /// content items taken out; one more, with no page, counting the references to links removed
    /// (<see cref="LinkRemoved"/>). An element left empty stays in the tree.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StructureContentRemoved = Known(PdfOperationCodes.StructureContentRemoved);

    /// <summary>
    /// A field lost a widget, which was on a page removed, or on a page of its part that pages copied did not take: the widget
    /// is taken out of the field's <c>/Kids</c>. The entry names the widget.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode WidgetRemoved = Known(PdfOperationCodes.WidgetRemoved);

    /// <summary>
    /// A field had all its widgets on pages removed, or on pages of its part that pages copied did not take: it is taken out
    /// of the form, from its parent's <c>/Kids</c> or the interactive form's <c>/Fields</c>, and its value goes with it. The
    /// entry names the field, and the fields below it go with it unnamed. A field whose <c>/Kids</c> names entries none of
    /// which is a kid of its own — kids another field holds, objects the file lacks, values that are no field — goes so as
    /// well, unless a page copied lists it as an annotation of its own, where an empty <c>/Kids</c> is a field with no
    /// widget, kept; the entries of a field tree that are direct values, which no field can be, are named in one entry for
    /// each part, which counts them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FieldRemoved = Known(PdfOperationCodes.FieldRemoved);

    /// <summary>
    /// An article thread had beads on a page removed, or on a page a copy or a merge left out: they are cut out of the
    /// thread's ring of beads, and a thread left with none is removed from the catalog's <c>/Threads</c>. One entry for each
    /// thread.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ThreadShortened = Known(PdfOperationCodes.ThreadShortened);

    /// <summary>
    /// A key of a part's catalog that the pages copied do not carry: it is left out of the document written. Every key but
    /// <c>/Type</c> and <c>/Pages</c> — and every key of a <c>/Names</c> dictionary, named <c>/Names /JavaScript</c> — that
    /// the merge does not carry is named once for each part that has it, the part numbered from 0 in
    /// <see cref="PdfOperationEntry.Part"/>, but a later part's <c>/URI</c> whose base the merge applies to the part's
    /// links, or which is the output's (<see cref="UriBaseResolved"/>); a later version carries more of them. A key of a
    /// part's interactive form that the merge of forms does not know, past the first part's, is named so as well, as
    /// <c>/AcroForm /Key</c>, and so is a part's <c>/AcroForm</c> that is no dictionary. The base's
    /// <c>/ViewerPreferences /PrintPageRange</c>, where none of the pages it names is written, is named so too.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode CatalogEntryDropped = Known(PdfOperationCodes.CatalogEntryDropped);

    /// <summary>
    /// Values of the pages copied referred to a page of their document that was not copied — a link's destination, an
    /// annotation's <c>/P</c> —: each is written as nothing, as a reference to an object the file lacks reads. One entry for
    /// each part, counting the pages referred to.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PageReferenceDropped = Known(PdfOperationCodes.PageReferenceDropped);

    /// <summary>
    /// A page copied was a kid the page tree names that the file lacks, or that is no page: it is written as a blank page
    /// of US Letter size with no resources, the page readers show in its place. The entry names the page in the document
    /// written.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode BlankPageWritten = Known(PdfOperationCodes.BlankPageWritten);

    /// <summary>
    /// A part has no logical structure in a document where another part has one: its content is outside the structure
    /// written, which stays marked (<c>/MarkInfo /Marked true</c>) for the rest, and no claim that needs a tagged document —
    /// PDF/UA, PDF/A level a — holds for the volume. One entry for each such part. Pages inserted into a document
    /// (<see cref="IPdfPageCollection.Insert"/>) are the second part, the document the first: an untagged document that
    /// tagged pages go into is reported so, its content outside the structure they bring.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode UntaggedPart = Known(PdfOperationCodes.UntaggedPart);

    /// <summary>
    /// A part's logical structure was left out, as <see cref="PdfStructurePolicy.Drop"/> asks: its structure tree, its
    /// <c>/MarkInfo</c>, and the keys its pages, annotations and XObjects held into the tree. One entry for each tagged part.
    /// Pages inserted into a document (<see cref="IPdfPageCollection.Insert"/>) lose theirs alone: the document keeps its own.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StructureDropped = Known(PdfOperationCodes.StructureDropped);

    /// <summary>
    /// Structure elements of a part held content only on pages the part does not give: they are left out of the structure
    /// written, as are the marked-content identifiers and the references to marked content or objects on those pages that
    /// elements kept held. One entry for each part, counting both.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StructurePruned = Known(PdfOperationCodes.StructurePruned);

    /// <summary>
    /// A part's structure tree listed, as an element's kid, an element met already — under another parent, or above
    /// itself — or what is neither an element nor content, or gave an element, as its kids, an array that is an object of
    /// its own another element lists already: each is left out, an element written once, under the parent that lists it
    /// first as the walk goes down — each element's kids taken before any of them is entered —, an array's kids under the
    /// element that names it first. An element all of whose kids are left out is kept as one with none. An element that held
    /// an identifier (<c>/ID</c>) an earlier element of the part holds loses it, as an identifier names one element (ISO
    /// 32000-1, 14.7.2). A place of the parent tree that a page or an object copied keys — an entry, or an item of the array
    /// of elements an entry gives, written once where keys share it —, and that names an element of a structure tree the
    /// catalog no longer names — one an earlier save left behind —, reads null. One entry for each part, counting each.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StructureRepaired = Known(PdfOperationCodes.StructureRepaired);

    /// <summary>
    /// A structure type of a part means another thing in an earlier part — the role map maps it to another type, or the
    /// earlier part uses it as it is —, or is a standard type the part's role map maps, which in a document of several parts
    /// would change it for every part: it is renamed with the smallest suffix <c>_2</c>, <c>_3</c>… that names nothing
    /// else, in the role map and in the part's elements' <c>/S</c>. The message names both.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StructureTypeRenamed = Known(PdfOperationCodes.StructureTypeRenamed);

    /// <summary>
    /// An attribute class of a part means another thing in an earlier part: the part's class map gives it other attributes
    /// than the earlier part's — compared as each part writes them, so that table headers one of them renamed or left out
    /// make them differ —, or gives it attributes where the earlier part names it undefined, or the part names it undefined
    /// where the earlier part's class map gives it attributes. It is renamed with the smallest free suffix <c>_2</c>,
    /// <c>_3</c>…, in the class map and in the part's elements' <c>/C</c>. The message names both.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StructureClassRenamed = Known(PdfOperationCodes.StructureClassRenamed);

    /// <summary>
    /// A structure element's identifier (<c>/ID</c>) was held already by an earlier part's element: it is renamed with the
    /// smallest free suffix <c>_2</c>, <c>_3</c>…, in the ID tree and in the <c>/Headers</c> of the part's table cells. One
    /// entry for each identifier; the message names both, a longer one than 64 characters by its first 48 and its last 16.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StructureIdRenamed = Known(PdfOperationCodes.StructureIdRenamed);

    /// <summary>
    /// A field of a later part had a fully qualified name that collides with one of an earlier part — equal, or one the other
    /// plus a <c>.</c> and a tail —, and the fields' collision policy is to rename: the later part's topmost field named on
    /// the path took the smallest suffix <c>_2</c>, <c>_3</c>… that collides with no name of any part, so that the two keep
    /// their own values. A topmost field's own name holds no period in a valid file; one that does collides with every name
    /// of the same first piece, and takes its suffix on that piece. The message gives the old name and the new, each cut to
    /// its last 256 characters; the entry names the field renamed and its part.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FieldRenamed = Known(PdfOperationCodes.FieldRenamed);

    /// <summary>
    /// A field of a later part had the fully qualified name of a field of an earlier part, of the same type, and the fields'
    /// collision policy is to join them: its widgets became the earlier field's, and share its value, the later field's own
    /// value lost, and so are the field triggers of its additional actions (<c>/K</c>, <c>/F</c>, <c>/V</c>, <c>/C</c>), which
    /// the message then names; a widget that was its own field keeps its other actions, and the default appearance and
    /// alignment it resolved. The message names the field; the entry names the later field and its part.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FieldJoined = Known(PdfOperationCodes.FieldJoined);

    /// <summary>
    /// A part's field tree was written to loop or to share: it listed a field or widget met already — under a second parent,
    /// twice under one, or above itself —, gave a second field a <c>/Kids</c> array another field names already, or gave a
    /// field or widget a <c>/Parent</c> that is not the field that lists it — another object, itself, as a widget that is its
    /// own parent, none under a field, or one on a field the form's <c>/Fields</c> lists. Each field and widget is written
    /// once, under the field that lists it first as the walk goes down, its <c>/Parent</c> naming that field, and a walk up
    /// the output's tree ends. One entry for each part, counting the links repaired.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FieldTreeRepaired = Known(PdfOperationCodes.FieldTreeRepaired);

    /// <summary>
    /// A part's interactive form asks viewers to regenerate its fields' appearances (<c>/NeedAppearances</c>), and the
    /// document written holds fields of a part that does not: set on the document, the flag makes viewers regenerate every
    /// field's appearance, those of the other parts too. One entry for each part that asks it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode NeedAppearancesSet = Known(PdfOperationCodes.NeedAppearancesSet);

    /// <summary>
    /// A part's interactive form carried an XFA form (<c>/XFA</c>), which is removed: one template cannot describe the fields of
    /// a volume, and two cannot stand together. The AcroForm fields of a hybrid form are kept; the pages of a dynamic form —
    /// its catalog's <c>/NeedsRendering</c> true — are the placeholder its template would have replaced, copied as they are,
    /// and the message says so. One entry for each part that has one.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode XfaRemoved = Known(PdfOperationCodes.XfaRemoved);

    /// <summary>
    /// Two parts of a merge give an output intent of one subtype — <c>/GTS_PDFA1</c>, <c>/GTS_PDFX</c> — with different
    /// destination profiles, compared on their decoded bytes as far as the reader's guards let them decode
    /// (<see cref="PdfReaderLimits.MaxProfileDecodeLength"/>), or with different condition identifiers where neither names a
    /// profile: the base's intent of that subtype is kept — for a subtype the base gives none of, the one met first —, the
    /// other left out. A conformance claim the output intents conflict on is not kept. One entry for each intent left out,
    /// naming its subtype and its part — of a part before a later base, held until the base's are kept, for each intent told
    /// apart from the part's others, two of a subtype at most.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode OutputIntentConflict = Known(PdfOperationCodes.OutputIntentConflict);

    /// <summary>
    /// A part's catalog grants usage rights (<c>/Perms /UR3</c>, or the older <c>/UR</c>): a signature over the document
    /// as its author wrote it, which no merge keeps valid, so the rights are removed. One entry for each part that has them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode UsageRightsRemoved = Known(PdfOperationCodes.UsageRightsRemoved);

    /// <summary>
    /// A part other than the base has document actions (<c>/AA</c>: before closing, saving or printing): the output keeps
    /// the base's alone, and this part's are left out. One entry for each part that has them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode DocumentActionDropped = Known(PdfOperationCodes.DocumentActionDropped);

    /// <summary>
    /// Two parts of a merge hold an embedded file under one key of their <c>/EmbeddedFiles</c> name trees: the later part's
    /// is held under the key with the first free suffix, <c>~2</c>, <c>~3</c>, that no part holds; its file specification,
    /// and the file's name, are untouched. One entry for each key renamed, naming its part.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AttachmentKeyRenamed = Known(PdfOperationCodes.AttachmentKeyRenamed);

    /// <summary>
    /// More than one part of a merge has document-level associated files, the catalog's <c>/AF</c>: the output's lists them
    /// all, where a consumer such as Factur-X expects exactly one. One entry for the merge.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AssociatedFilesCombined = Known(PdfOperationCodes.AssociatedFilesCombined);

    /// <summary>
    /// The PDF/A or the PDF/UA claim of the base's metadata — or of the packet the caller gives, which stands in for it
    /// (<see cref="PdfAssemblyOptions.Metadata"/>) — does not hold for the output, and was removed from it: a part
    /// claims another part or level of the standard, or none, or its metadata does not parse; the output intents conflict,
    /// or two parts' name two profiles (PDF/A); the merged layers break a rule on optional content that every part kept — a
    /// default configuration with no name (PDF/A-2 and later, PDF/UA), one name for two parts' configurations, or an order
    /// that lists the layers of some parts only (PDF/A-2 and later); a part, or the output, carries no logical structure
    /// where the claim asks for one (PDF/A level <c>a</c>, PDF/UA); the output has no embedded files where the claim asks for
    /// them (PDF/A-4f), or attaches a file the claim does not admit — a signed part's original
    /// (<see cref="PdfSignedPartPolicy.AttachOriginal"/>) but under PDF/A-3, 4e and 4f, a portfolio's member that stays
    /// attached; the version written is not the one the standard's part is based on; the caller's document information takes out the title the packet held (PDF/UA); or a link of another
    /// part of a split leads to a page on which no structure element a destination can name has content (PDF/UA-2). A PDF/UA-2 claim is removed as well where
    /// what the library writes leads to a place of the document without naming a structure element: an item of the caller's outline,
    /// in an assembly (<see cref="PdfAssemblyOptions.Outline"/>) and in a document edited (<see cref="IPdfDocument.SetOutline"/>),
    /// the bookmark of a part's title (<see cref="PdfAssemblyPartOptions.Title"/>), the opening given
    /// (<see cref="PdfAssemblyOptions.OpenAction"/>), or a link to another part made internal (<see cref="LinkMadeInternal"/>). Where the
    /// base's packet does not parse, so that its claim can neither be checked nor taken out, the metadata is left out. A
    /// standard the base claims and the caller's packet claims none of is not carried, reported alike, naming the base. One
    /// entry for each claim removed, naming it, its reason and the part that broke it, if one did.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ConformanceClaimRemoved = Known(PdfOperationCodes.ConformanceClaimRemoved);

    /// <summary>
    /// A key of a part's name tree — <c>/Names</c> <c>/AP</c>, <c>/Templates</c>, <c>/Pages</c>, <c>/Renditions</c>,
    /// <c>/AlternatePresentations</c> or <c>/JavaScript</c> — collided with one the output keeps, the base's or an earlier
    /// part's: its entry is written under the key with the smallest free suffix <c>~2</c>, <c>~3</c>… that no part holds.
    /// Only a script names these entries by their keys, and the merge rewrites none: a script of the part that names the
    /// key finds the earlier part's entry; and since a viewer runs the document's scripts in the order of their keys, a
    /// script renamed may run at another place among its part's. One entry for each key renamed, naming the tree and both
    /// keys.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode NameRenamed = Known(PdfOperationCodes.NameRenamed);

    /// <summary>
    /// Active content of a part was carried into the output as the part wrote it: its document scripts
    /// (<c>/Names /JavaScript</c>), which a viewer may run when the document opens, or the multimedia annotations of its pages
    /// copied — <c>/Screen</c>, <c>/Movie</c>, <c>/Sound</c>, <c>/RichMedia</c>, <c>/3D</c> —, with what they play. The library
    /// never runs a script nor plays a medium (ADR 37). One entry for each part that has scripts, and one for each part whose
    /// pages copied carry such annotations, each counting them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ActiveContentCarried = Known(PdfOperationCodes.ActiveContentCarried);

    /// <summary>
    /// A signature field of a part held a value — an approval signature, a document time stamp, or a certification the caller
    /// insisted on copying —: the value, the signature dictionary, is left out of the copy, since it covered the bytes of a
    /// file the document written is not; a page copied that holds the field's widget carries the field and its appearance
    /// without it. So does a signature widget its pages hold that the form's field tree does not reach — one an earlier tool
    /// split from its form —, whose value is its own or that of the field above it, which makes the part signed as a field
    /// does. So does a field neither reaches that the copy meets otherwise, one an action names, which signs nothing: its part
    /// is not signed for it, whatever the policy for signed parts. One entry for each signature field of the part, for each
    /// value such widgets hold, naming the first widget that holds it, and for each signature met otherwise; the message says what a signature of a field or a widget was for, and where the part's original file was attached under
    /// <see cref="PdfSignedPartPolicy.AttachOriginal"/>.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SignatureNotCarried = Known(PdfOperationCodes.SignatureNotCarried);

    /// <summary>
    /// A part was certified — its catalog's <c>/Perms /DocMDP</c> named a signature that signed bytes — and the caller
    /// insisted on copying it (<see cref="PdfCertifiedPartPolicy.Insist"/>): the certification does not survive into
    /// the document written. One entry for each part.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode CertificationVoided = Known(PdfOperationCodes.CertificationVoided);

    /// <summary>
    /// A part's catalog held signature material — the document security store <c>/DSS</c>, the legal attestation
    /// <c>/Legal</c> —, which belongs to signatures the document written does not carry: it is left out. One entry for each
    /// key, naming it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SignatureMaterialDropped = Known(PdfOperationCodes.SignatureMaterialDropped);

    /// <summary>
    /// A part was a portfolio — its catalog held a <c>/Collection</c> —: its pages, the cover a viewer shows when it cannot
    /// show the portfolio, are carried, and its members, the files of its <c>/EmbeddedFiles</c> name tree, are not unpacked.
    /// One entry for each part, counting the members.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioCoverOnly = Known(PdfOperationCodes.PortfolioCoverOnly);

    /// <summary>
    /// A named destination of a part collides with one a part before it gave the merged name tree — or, in one part, a name
    /// of the catalog's <c>/Dests</c> with a string of the <c>/Dests</c> name tree —: it is written under the key with the
    /// smallest suffix <c>~2</c>, <c>~3</c>… that collides with nothing, and every link, action and outline item of its part
    /// naming it names the new key. The first part in plan order keeps its keys, whatever the base. The message names the key
    /// and the key it is written under.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode DestinationRenamed = Known(PdfOperationCodes.DestinationRenamed);

    /// <summary>
    /// In a copy, an outline item went to a page not copied, to an object its page tree does not list or to a named
    /// destination its document does not hold, or led to no page of its own, and no item below it stays: it is left out of
    /// the outline. The entry names the item. An item that is no dictionary is left out with every item it leads to, in an
    /// entry naming the object; so is one written inside another rather than as an object of its own, which ISO 32000-1 does
    /// not allow, in an entry that names none. A reference to an object the file lacks, or whose chain of references is
    /// cut, reads as null: it ends its list, with no entry. In the plan of a split by bookmark, one entry counts the items above
    /// the level, and those of the level that lead to no page nor hold one that does, which no part's outline has.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode OutlineItemDropped = Known(PdfOperationCodes.OutlineItemDropped);

    /// <summary>
    /// In a copy, go-to actions other than a link's and an outline item's — a widget's, an additional action, the next
    /// action of a chain —, or links reached elsewhere than a page's <c>/Annots</c>, named a destination the document written
    /// does not hold: a named destination left out or its document lacks, a page by an index not copied or past its last
    /// page, or an object its page tree does not list. Their destination is written as null, so that a name cannot land on another part's
    /// destination; each goes nowhere. One entry for each part, counting them. A destination naming a page object not copied
    /// keeps its place, the page written as nothing (<see cref="PageReferenceDropped"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ActionDestinationRemoved = Known(PdfOperationCodes.ActionDestinationRemoved);

    /// <summary>
    /// A part other than the base gave a base URI (<c>/URI /Base</c>), which the output does not keep: each of its URI
    /// actions whose URI is relative — not empty, not text that begins with a byte order mark, and with no scheme — was
    /// made absolute against it as RFC 3986 resolves a reference (5.2), the paths' dot segments removed and nothing else
    /// changed, so that a viewer reads it as it read the reference against the base. One entry for each part that had
    /// some, counting them. A part's resolutions, each counted at the most it may write — the base's length, the
    /// reference's and two —, take no more than one object may (<see cref="PdfReaderLimits.MaxObjectLength"/>): from the
    /// first that would pass it, the part's relative URI actions, in the order the copy reaches them, are carried as written,
    /// the entry says so, and the guard is reported on the part's document. A part whose base is the output's is not
    /// reported: its links read as they did.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode UriBaseResolved = Known(PdfOperationCodes.UriBaseResolved);

    /// <summary>
    /// A part other than the base gave no base URI of its own that resolves a reference, while the output keeps the base's
    /// (<c>/URI /Base</c>, a string, one that resolves a reference or not): its relative URI actions, as
    /// <see cref="UriBaseResolved"/> names them, carried as written, read against the base's base URI now, and no longer
    /// against the part's own location. One entry for each part that had some, counting them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode UriBaseChanged = Known(PdfOperationCodes.UriBaseChanged);

    /// <summary>
    /// Resources a page copied may not use were kept (<see cref="PdfSaveOptions.PruneResources"/>, <see cref="PdfPageInsertOptions.PruneResources"/>), because what its content
    /// names is not known whole: its content is no stream or does not decode whole, and it keeps every resource it was given.
    /// Where the content of a form, a pattern or a Type 3 font the page leads to does not, where finding the names reached
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> or <see cref="PdfReaderLimits.MaxResourceSearchMemory"/>, the page and those
    /// after it from the same part keep every resource they had, in one entry, but for what an earlier page led to, written
    /// already without those left out. The entry names the page, in the document written, and
    /// the object whose content is not known whole, but for a page's.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ResourcesKept = Known(PdfOperationCodes.ResourcesKept);

    /// <summary>
    /// An unpacking left out a portfolio's own pages, which a viewer that opens no portfolio shows in its place, with what its
    /// catalog holds beside its members; the files attached to those pages are attached to the volume, and each signature left out
    /// is reported under <see cref="SignatureNotCarried"/> or <see cref="CertificationVoided"/>: <see cref="PdfUnpackOptions.CoverPages"/> keeps them. One entry
    /// for each portfolio, a nested one included.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioCoverDropped = Known(PdfOperationCodes.PortfolioCoverDropped);

    /// <summary>
    /// No member of a portfolio gives a page: its volume holds the portfolio's own pages, which
    /// <see cref="PdfUnpackOptions.CoverPages"/> would drop, and its members attached.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioCoverKept = Known(PdfOperationCodes.PortfolioCoverKept);

    /// <summary>
    /// A member of a portfolio that is neither a PDF nor an image a page is made of stays attached to the volume, as a file of the
    /// document with the relationship its portfolio gives it, or else <c>Unspecified</c>. One entry a member, naming it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioMemberAttached = Known(PdfOperationCodes.PortfolioMemberAttached);

    /// <summary>
    /// A member of a portfolio is an encrypted PDF, whose pages the library cannot copy yet: it stays attached to the volume. One
    /// entry a member, naming it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioMemberEncrypted = Known(PdfOperationCodes.PortfolioMemberEncrypted);

    /// <summary>
    /// A member of a portfolio gives no page: its bytes are missing, or do not decode whole, or hold no document whose pages can
    /// be copied. It stays attached to the volume, its file specification as it is. One entry a member, naming it and why.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioMemberUnreadable = Known(PdfOperationCodes.PortfolioMemberUnreadable);

    /// <summary>
    /// A portfolio is shown by a navigator, a program for a Flash player, which PDF 2.0 deprecates: the volume carries none, its
    /// members in the order of the collection's fields.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioNavigatorIgnored = Known(PdfOperationCodes.PortfolioNavigatorIgnored);

    /// <summary>
    /// A member of a portfolio gives no text for the field its bookmark is titled from (<see cref="PdfUnpackOptions.TitleField"/>):
    /// its description, its file's name or its number is taken. One entry a member, naming it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioTitleMissing = Known(PdfOperationCodes.PortfolioTitleMissing);

    /// <summary>
    /// The key of a member of a portfolio names a folder the portfolio does not have: the member is taken as one in no folder. One
    /// entry a member, naming it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PortfolioFolderUnresolved = Known(PdfOperationCodes.PortfolioFolderUnresolved);

    /// <summary>
    /// A portfolio is nested deeper than <see cref="PdfUnpackOptions.MaxNestingDepth"/>: it stays attached to the volume, not
    /// unpacked. One entry a portfolio, naming it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LimitPortfolioDepth = Known(PdfOperationCodes.LimitPortfolioDepth);

    /// <summary>
    /// A portfolio and those nested in it hold more members than <see cref="PdfUnpackOptions.MaxMembers"/>: the members past it stay
    /// attached to the volume. One entry, counting them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LimitPortfolioMembers = Known(PdfOperationCodes.LimitPortfolioMembers);

    /// <summary>
    /// Decoding a member of a portfolio passed <see cref="PdfUnpackOptions.MaxScratchLength"/>, counted over every member: it stays
    /// attached to the volume. One entry a member, naming it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LimitPortfolioScratch = Known(PdfOperationCodes.LimitPortfolioScratch);

    /// <summary>
    /// An outline item ran an action (<see cref="PdfOtherTarget"/>) its new place cannot hold: one read from another document, or
    /// that an edit took out since,
    /// given to <see cref="IPdfDocument.SetOutline"/> or to an assembly (<see cref="PdfAssemblyOptions.Outline"/>), or one JSON
    /// names without holding it (<see cref="PdfOutline.FromJson(ReadOnlySpan{byte}, out PdfOperationReport, PdfOutlineJsonOptions?)"/>).
    /// So did one whose destination (<c>/Dest</c>) could not be read, or leads to no page, which its new place is not given.
    /// The item stays, without a target. One entry for each item.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode OutlineActionDropped = Known(PdfOperationCodes.OutlineActionDropped);

    /// <summary>
    /// The action of an outline item held more than where it led — the actions that ran after it (<c>/Next</c>), whether it
    /// opened a window of its own (<c>/NewWindow</c>), the structure element it led to (<c>/SD</c>), or where in a file it opened, which could not be read —, which went: the item was given another target, or was put in another
    /// document, or came through JSON. One entry for each item.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode OutlineActionShortened = Known(PdfOperationCodes.OutlineActionShortened);

    /// <summary>
    /// Outline items named an element of their document's logical structure (<c>/SE</c>), which their new place does not have:
    /// they were put in another document, came through JSON, or the element was taken out since. Each still leads where it did. One entry for an outline,
    /// counting them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode OutlineStructureDropped = Known(PdfOperationCodes.OutlineStructureDropped);

    /// <summary>
    /// The outline given to <see cref="IPdfDocument.SetOutline"/> or to an assembly was made from one whose reading a limit of the reader
    /// stopped, <see cref="PdfReaderLimits.MaxOutlineLength"/> or <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>: the items past it are not in the document written.
    /// In the plan of a split by bookmark, the document's own outline was so cut: the items past it start no part.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode OutlineCut = Known(PdfOperationCodes.OutlineCut);

    /// <summary>
    /// The parts a collation takes in turn (<see cref="PdfPageOrder.Collate"/>, <see cref="PdfPageOrder.Duplex"/>) do not give
    /// the same number of pages: those of the longer ones that had no counterpart follow, in turn, where the shorter ran out.
    /// For a scan, a sheet was missed or fed twice. The message gives each part's count, the first few.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PageCountsUneven = Known(PdfOperationCodes.PageCountsUneven);

    /// <summary>
    /// The page of an image was larger than an A4 sheet at the image's true size, and was scaled down to it, its proportions
    /// kept (<see cref="PdfImagePageSize.TrueSizeUpToA4"/>): no pixel changed. The message gives both sizes.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageScaledDown = Known(PdfOperationCodes.ImageScaledDown);

    /// <summary>
    /// An image file states no resolution, or one that is zero, below 10 or above 20,000 dots per inch: the page was sized with
    /// <see cref="PdfImagePageOptions.FallbackResolution"/>. Where the file states the shape of its pixels alone, that shape
    /// is kept. Not reported where the caller gives the page's size (<see cref="PdfImagePageSize.Fit"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageResolutionAssumed = Known(PdfOperationCodes.ImageResolutionAssumed);

    /// <summary>
    /// The page of an image passed the sizes a page may have. One past 14,400 units on a side was given a <c>/UserUnit</c>, so that
    /// it keeps its size in fewer units, which raises the version written to PDF 1.6; one below 3 units on a side was made 3
    /// units there, the image centered at its own size.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImagePageSizeLimited = Known(PdfOperationCodes.ImagePageSizeLimited);

    /// <summary>
    /// An image file's ICC profile could not be used — a piece of it is missing, it is damaged, or it describes colors of
    /// another kind than the image's —: the image was given the device color space of its components.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageColorProfileIgnored = Known(PdfOperationCodes.ImageColorProfileIgnored);

    /// <summary>
    /// An image file does not say what its components are, as a raw JPEG 2000 codestream does not: they were read as gray, RGB or
    /// CMYK by their count.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageColorAssumed = Known(PdfOperationCodes.ImageColorAssumed);

    /// <summary>
    /// A JPEG 2000 file uses features past the baseline PDF asks its readers to decode — those of JPX files (ISO/IEC 15444-2) or
    /// of high-throughput coding (ISO/IEC 15444-15) —: it was carried unchanged, and a reader may not show it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageExtensionsCarried = Known(PdfOperationCodes.ImageExtensionsCarried);

    /// <summary>
    /// An image file ends before its image does: what it holds was carried, and a reader shows what it can of it. A JPEG 2000
    /// file is told by the length of its codestream's box; a JPEG file or a raw codestream only where its metadata is stripped
    /// (<see cref="PdfImageMetadataPolicy.Strip"/>), its data not being read otherwise; a PNG file by its chunks, and, where its
    /// samples were encoded otherwise, by its data, cut or damaged where it no longer decodes: the samples it lacks are zero, black, or transparent where each pixel
    /// has an opacity, or the first color of the palette. A TIFF file is told by what its
    /// directories say, and, where its samples were decoded to be compressed again, by their data: those it lacks are zero. The page is blank where a strip or a tile is missing or damaged, and the rest of one cut short is
    /// blank, black or gray, by how it is coded and by the viewer; a frame that does not read becomes no page, and a chain of frames that leaves the file, or comes
    /// back to one already read, ends there. Strips or tiles past the size a frame says it has are left out under this code too.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageDataTruncated = Known(PdfOperationCodes.ImageDataTruncated);

    /// <summary>
    /// The metadata of an image file was left out of the image's stream, as <see cref="PdfImageMetadataPolicy.Strip"/> asks: the
    /// stream is no longer the file byte for byte, its pixels are the same. The message counts the bytes left out. An image
    /// that held none is not reported. A PNG file's metadata is left out and reported whatever the policy: a stream holds its
    /// samples alone.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageMetadataStripped = Known(PdfOperationCodes.ImageMetadataStripped);

    /// <summary>
    /// An image PDF cannot hold as its file encodes it was encoded otherwise, without loss, as
    /// <see cref="PdfImagePageOptions.AllowLosslessRewrites"/> lets it: every pixel is the file's. The message says why, or how.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageRewritten = Known(PdfOperationCodes.ImageRewritten);

    /// <summary>
    /// Frames of an image file are on no page: those of an animated PNG file, whose default image is its page, and those of a TIFF
    /// file that say they are a smaller copy of another frame, or its mask.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageFramesSkipped = Known(PdfOperationCodes.ImageFramesSkipped);

    /// <summary>
    /// A PNG file says what its colors are by a gamma, chromaticities or code points (<c>gAMA</c>, <c>cHRM</c>, <c>cICP</c>), which
    /// were not carried: its samples have the color space of its ICC profile, or else the device color space of their components. A
    /// gamma or chromaticities beside such a profile or an sRGB chunk, which stand in their place, are not reported.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImageCalibrationIgnored = Known(PdfOperationCodes.ImageCalibrationIgnored);

    /// <summary>
    /// Pages of the document are in none of the parts a split makes: the ranges given leave them out, or they are the separators
    /// of a split by separator. One entry for the split, counting them, on the first.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SplitPagesLeftOut = Known(PdfOperationCodes.SplitPagesLeftOut);

    /// <summary>
    /// The strategy found nowhere to split a document of several pages — its pages have no labels, or labels whose style and
    /// prefix never change; no bookmark of the level leads to a page of it; no separator lies between two pages of it, or every page is
    /// one —: one part holds them all, but the separators left out (<see cref="SplitPagesLeftOut"/>), unless a page the page tree
    /// lists again starts another (<see cref="PageRepeated"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SplitBoundaryMissing = Known(PdfOperationCodes.SplitBoundaryMissing);

    /// <summary>
    /// A part's file name is not what the pattern gave: characters a file system refuses or hides were removed, the name was a
    /// Windows device's, it was too long, or another part had it. One entry for each such part, the message giving the name.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SplitFileNameChanged = Known(PdfOperationCodes.SplitFileNameChanged);

    /// <summary>
    /// The files attached to the document as a whole are not in this part, as <see cref="PdfSplitOptions.Attachments"/> says.
    /// One entry for each such part, counting them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SplitAttachmentsLeftOut = Known(PdfOperationCodes.SplitAttachmentsLeftOut);

    /// <summary>
    /// A page is longer by itself than a split by size allows a part to be (<see cref="PdfSizeSplitStrategy.MaxPartLength"/>):
    /// it is a part of its own, longer than that, but for a few bytes its links to other parts, counted with the longest name
    /// these may have, take less in the end. One entry for each such page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SplitPageOverSize = Known(PdfOperationCodes.SplitPageOverSize);

    /// <summary>
    /// The page tree lists one page object more than once, which no valid document does, and a document written cannot hold one
    /// twice from the same part. A split starts another part at each page the part before holds already, wherever its strategy
    /// starts the others: one entry for the split, counting them, on the first. An unpacking that keeps a portfolio's own pages
    /// keeps each once, where it comes first: one entry for each such portfolio, counting those left out.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PageRepeated = Known(PdfOperationCodes.PageRepeated);

    /// <summary>
    /// Pages come before the first bookmark a split starts a part at: they are a part of their own, or start the first part, as
    /// <see cref="PdfSplitOptions.FrontMatter"/> says. One entry for the split, on the part that holds them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SplitFrontMatter = Known(PdfOperationCodes.SplitFrontMatter);

    /// <summary>
    /// Several bookmarks a split starts parts at lead to one page: they open one part, which has them all. One entry for each
    /// such part, counting them, on its first page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SplitBoundariesJoined = Known(PdfOperationCodes.SplitBoundariesJoined);

    /// <summary>
    /// Bookmarks a split starts parts at lead to a page before one an earlier bookmark leads to: the parts are in the order of
    /// the pages, not of the bookmarks. One entry for the split, counting them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode SplitBoundariesReordered = Known(PdfOperationCodes.SplitBoundariesReordered);

    /// <summary>
    /// A link, another annotation — a button —, or a bookmark, of a part led to a page of another part: it opens that part's file, at a named destination of it
    /// (<see cref="PdfCrossPartLinks.Remote"/>). The entry names the page of the part the annotation is on, none for a bookmark, and
    /// the object. A link an <c>/Annots</c> that pages share holds is reported on the first page of the part that has it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LinkMadeRemote = Known(PdfOperationCodes.LinkMadeRemote);

    /// <summary>
    /// A link, another annotation — a button —, or a bookmark, of a part opened the file of a part: it leads to it in the
    /// document written (<see cref="PdfInternalPieceLinks"/>). The entry names the page the annotation is on, none for a
    /// bookmark, and the object. An action run after another, or by an event rather than a click, is made internal likewise,
    /// without an entry. Where the link named a destination the part does not hold but whose name tells one of its pages, as
    /// LibreOffice's <c>page3D2</c> tells the second, it leads to that page, and the message says so.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LinkMadeInternal = Known(PdfOperationCodes.LinkMadeInternal);

    /// <summary>
    /// A link made internal, as <see cref="LinkMadeInternal"/> has it, named a page the volume does not hold, or a named
    /// destination its part does not: it leads to the part's first page. An action run after another, or by an event, that does
    /// so has no entry either.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LinkDestinationMissing = Known(PdfOperationCodes.LinkDestinationMissing);

    /// <summary>
    /// A link, another annotation, or a bookmark, opens a file whose name several files have, parts or members of a portfolio left
    /// attached: it is left as it is. An action run after another, or by an event, that does so has no entry.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LinkAmbiguous = Known(PdfOperationCodes.LinkAmbiguous);

    /// <summary>
    /// A link, another annotation, or a bookmark, opens a PDF file that is none of the parts: it is left as it is
    /// (<see cref="PdfUnresolvedPieceLinks.Keep"/>). An action run after another, or by an event, that does so has no entry.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LinkUnresolved = Known(PdfOperationCodes.LinkUnresolved);

    /// <summary>
    /// A page's content restores more graphics states than it saves, or leaves some saved: what was missing was added around it, so that
    /// a mark over the page is drawn in the state the page starts with. The entry names the page. Where the content restores a state it never
    /// saved, after it moved or colored something outside any, viewers differ on the page as it was: poppler and PDFium pass over that
    /// restore, MuPDF takes it. Answered, it is taken by all, so what follows it can move or change color in the first two.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ContentBalanced = Known(PdfOperationCodes.ContentBalanced);

    /// <summary>
    /// A page's content ends inside a text object, or inside marked content: both were closed after it, the last opened first. The entry
    /// names the page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ContentClosed = Known(PdfOperationCodes.ContentClosed);

    /// <summary>
    /// A page's content does not decode whole, so that whether it leaves a graphics state or a text object open is not known. Laid on a
    /// sheet, a single stream is used as the file encodes it; of several joined, what does not decode is left out. A page marked, or
    /// moved by a change of its geometry, has the entry as well where its content ends inside a string, another value or an inline image, leaves more open than any content
    /// does, or is past a limit: a mark over it may not be shown. A mark asked over content that is damaged is drawn under it instead (<see cref="MarkPlacedUnder"/>). The entry names the page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ContentUnverified = Known(PdfOperationCodes.ContentUnverified);

    /// <summary>
    /// Marks asked over a page (<see cref="PdfMarkDepth.Over"/>), or what a caller draws over it (<see cref="IPdfStamper.Draw(IPdfDocument, PdfPageIndex, Action{IPdfCanvas}, PdfMarkDepth)"/>), were drawn under it: a stream of the page's content is damaged. Its
    /// data holds what its filter does not decode, or its checksum disagrees with what it decodes to, whether the library could restore it
    /// or not. Viewers stop at the damage, and would show none of what is drawn after it. Data that only ends early is no such damage: the
    /// marks stay over it (<see cref="ContentUnverified"/>). Look at the page: what it covers whole, as a
    /// scanned image does, hides them. A producer that writes wrong checksums over sound data has the entry as well, the checksum alone
    /// telling nobody which it is. One entry a page, which names it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode MarkPlacedUnder = Known(PdfOperationCodes.MarkPlacedUnder);

    /// <summary>
    /// A mark that holds a drawing — of a <see cref="PdfStamp"/>, a <see cref="PdfExhibitStamp"/> or a <see cref="PdfBatesNumbering"/>, the same on every page
    /// or made for each — was larger than the room its place leaves it, and was scaled down to it, the drawing with the rest: a barcode may be too small for its scanner. One
    /// entry in a save for each <see cref="PdfStamp"/> put, and for each call that put an exhibit stamp or numbered pages: it names the first page concerned, and says how many pages are, and the smallest
    /// scale among them. Counted are the pages where the drawing is, and is a thousandth smaller or more. A mark without a drawing has no
    /// entry, nor has one of pages or images alone (<see cref="PdfStampPage"/>, <see cref="PdfStampImage"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode MarkScaledDown = Known(PdfOperationCodes.MarkScaledDown);

    /// <summary>
    /// A page's content has a stream that says it draws marks of this library, but the page is not as the library leaves one: another program
    /// added to its content since, or changed it, or the file says what is not. Its marks are no mark <see cref="IPdfStamper"/> finds, and
    /// stay where they are, whatever is stamped or removed. The entry names the page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ForeignMark = Known(PdfOperationCodes.ForeignMark);

    /// <summary>
    /// A mark's text has a field the document has nothing to fill with: <c>{title}</c> where it has no title, once for the document,
    /// or <c>{label}</c> on a page whose label is empty, whose entry names the page. Nothing is written in its place.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StampFieldEmpty = Known(PdfOperationCodes.StampFieldEmpty);

    /// <summary>
    /// What a caller drew on a page of a tagged document (<see cref="IPdfStamper.Draw(IPdfDocument, PdfPageIndex, Action{IPdfCanvas}, PdfMarkDepth)"/>)
    /// is an artifact: assistive technology passes over it, and what it says is no part of what the document says. The entry names the page, once
    /// whatever was drawn on it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StampDrawingNotTagged = Known(PdfOperationCodes.StampDrawingNotTagged);

    /// <summary>
    /// A mark broke the PDF/A or PDF/UA claim of the document's metadata, and the claim was taken out of it, as
    /// <see cref="PdfConformancePolicy.RemoveBrokenClaims"/> asks: the entry says what broke it. Where the metadata does not parse, and the
    /// claim cannot be taken out of it, the metadata was left out whole.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode StampConformanceClaimRemoved = Known(PdfOperationCodes.StampConformanceClaimRemoved);

    /// <summary>
    /// An annotation broke the PDF/A or PDF/UA claim of the document's metadata, and the claim was taken out of it, as
    /// <see cref="PdfConformancePolicy.RemoveBrokenClaims"/> asks: the entry says what broke it. Where the metadata does not parse, and the
    /// claim cannot be taken out of it, the metadata was left out whole.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateConformanceClaimRemoved = Known(PdfOperationCodes.AnnotateConformanceClaimRemoved);

    /// <summary>
    /// An annotation was put on a page of a tagged document, and so was its element in the document's structure, at the end of the last element of
    /// the page: a screen reader comes to it after what the page says, not beside what it is about. The entry names the page and the annotation.
    /// </summary>
    /// <remarks>
    /// Where the last element cannot hold it — a figure, a heading, a link —, it comes after it, in the nearest element above that can. A page no
    /// element is on has it at the end of the document.
    /// </remarks>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateTagAppended = Known(PdfOperationCodes.AnnotateTagAppended);

    /// <summary>
    /// An annotation was put on a page of a tagged document that is certified, and has no element in the document's structure: a certification that lets
    /// annotations be added lets nothing else change. The entry names the page and the annotation.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateTagOmitted = Known(PdfOperationCodes.AnnotateTagOmitted);

    /// <summary>
    /// Annotations were taken out of a tagged document that is certified, and the document's structure still has their place, which leads to nothing: a
    /// certification that lets annotations be taken out lets nothing else change. An entry for each call, which gives how many.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateTagKept = Known(PdfOperationCodes.AnnotateTagKept);

    /// <summary>
    /// A free text did not fit in its area (<see cref="Annotations.PdfFreeText"/>): as many whole lines as do were drawn, and the annotation says it
    /// whole. The entry names the page, and says how many characters are not drawn.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateTextCut = Known(PdfOperationCodes.AnnotateTextCut);

    /// <summary>
    /// Annotations that answered one taken out of a page, or were grouped with it, went with it, whoever wrote them: the entry counts those the
    /// caller did not choose, and names the page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateRepliesRemoved = Known(PdfOperationCodes.AnnotateRepliesRemoved);

    /// <summary>
    /// A file a page's annotation pinned, or was associated with, is no more in the document, since the annotation was taken out and nothing else of the document lists the
    /// file; or is not on the sheets of an imposition, which drew the annotation. An entry for each file, which names it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateAttachmentRemoved = Known(PdfOperationCodes.AnnotateAttachmentRemoved);

    /// <summary>
    /// Annotations that stay on a page, their actions, or those of the page, named one taken out of it — the window that shows them, an annotation an action plays
    /// or hides — and name it no more. An entry for each page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateReferenceDropped = Known(PdfOperationCodes.AnnotateReferenceDropped);

    /// <summary>
    /// Annotations without an appearance were left without one: the library draws none of their kind, or the file does not say enough of them. Each
    /// viewer draws them in its own way, or not at all. An entry for each page and each kind, those of kinds PDF does not name together.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateAppearanceNotDrawn = Known(PdfOperationCodes.AnnotateAppearanceNotDrawn);

    /// <summary>
    /// Annotations without an appearance were given one that differs from what their entries ask for: a cloudy, beveled, inset or dashed border drawn as a
    /// plain line, one of a free text of another width than 1 drawn at 1, a caption moved along its line drawn in its middle, the line of a callout drawn
    /// by another way, a free text whose default style asks for a font not registered, for another size, font or alignment than its other entries, or for what the
    /// library does not draw, such as an underline, or whose rich text asks, for any part of it, for another look than the whole is drawn in. An entry for each page,
    /// which names what is not honored of the looks of its texts: the font, the size, the weight, the slant, the color, the alignment, the line height, or another property.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AnnotateAppearanceApproximated = Known(PdfOperationCodes.AnnotateAppearanceApproximated);

    /// <summary>
    /// Annotations to draw into a page stay annotations: they have no appearance, and the library draws none of their kind, or was asked not to. An
    /// entry for each page. Name them to <c>Remove</c> where they are not to stay.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FlattenNoAppearance = Known(PdfOperationCodes.FlattenNoAppearance);

    /// <summary>
    /// Annotations drawn into a page, or taken out with one that was, said what no drawing shows: a note's text, an answer, a review state. So
    /// were redactions, which flattening does not apply: what they mark is still in the document. An entry for each page, and for each of the two.
    /// A description the library wrote by default counts for no text, nor does one the structure of a tagged document keeps. List the annotations first (<c>ToJson</c>) where what they said is to be kept.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FlattenContentsLost = Known(PdfOperationCodes.FlattenContentsLost);

    /// <summary>
    /// Annotations drawn into a page played a sound, a film or a model, or did something when used: the page shows what they looked like, and does
    /// nothing. An entry for each page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FlattenActiveContentRemoved = Known(PdfOperationCodes.FlattenActiveContentRemoved);

    /// <summary>
    /// Annotations stay annotations since they are not seen where the page was to be drawn as: hidden, or not printed, or not shown on a screen. An
    /// entry for each page. Name them to <c>Remove</c> where nobody is to find them.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FlattenHiddenSkipped = Known(PdfOperationCodes.FlattenHiddenSkipped);

    /// <summary>
    /// Annotations in a layer the document's default configuration hides were taken out of their page and drawn nowhere, as the flattening was asked to
    /// (<see cref="Annotations.PdfFlattenOptionsBuilder.ApplyLayers"/>). An entry for each page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode FlattenHiddenLayerDropped = Known(PdfOperationCodes.FlattenHiddenLayerDropped);

    /// <summary>
    /// Several layers of the document have the name asked for (<see cref="PdfMark.Layer"/>): the first the document declares was taken. One entry for each name.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerNameAmbiguous = Known(PdfOperationCodes.LayerNameAmbiguous);

    /// <summary>
    /// A Bates number has more digits than its numbering writes (<see cref="PdfBatesNumbering.Digits"/>), and so have those after it: they
    /// are written with the digits they need, and no longer sort as text with those before. One entry a call, which names the first page concerned
    /// as it stood then; a numbering can refuse it instead (<see cref="PdfBatesOverflow.Refuse"/>).
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode BatesWidened = Known(PdfOperationCodes.BatesWidened);

    /// <summary>
    /// The document had page labels when it was numbered, its own or those an edit gave it, an earlier numbering's included, and a numbering
    /// mirrored in them replaced those of the pages it numbered (<see cref="PdfBatesPageLabels.Mirror"/>). One entry a call.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode PageLabelsReplaced = Known(PdfOperationCodes.PageLabelsReplaced);

    /// <summary>
    /// A page's content lay in several streams: they were decoded, joined and compressed once, as a form XObject has one stream. The
    /// entry names the page.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ContentsJoined = Known(PdfOperationCodes.ContentsJoined);

    /// <summary>
    /// A page laid on a sheet (<see cref="IPdfImposer"/>) had annotations that are no links — form fields, and comments and stamps unless they are drawn (<see cref="PdfImpositionOptions.FlattenAnnotations"/>) —, or links
    /// another page has too, that lie outside what the page shows, or whose place could not be read: the sheet does not hold them, nor what they show. One entry a page.
    /// A page of another document drawn over or under a document's pages leaves every annotation behind, its links included: the entry
    /// names the page in the document it comes from, and part 1.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImposedAnnotationsDropped = Known(PdfOperationCodes.ImposedAnnotationsDropped);

    /// <summary>
    /// The logical structure of a document whose pages were laid on sheets (<see cref="IPdfImposer"/>) was left out: the sheets are
    /// untagged, and claim PDF/UA no more.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ImposedStructureDropped = Known(PdfOperationCodes.ImposedStructureDropped);

    /// <summary>A booklet (<see cref="PdfBookletLayout"/>) was given blank pages after the last, for its pages to be a multiple of four.</summary>
    [KnownValue]
    public static readonly PdfOperationCode BookletPadded = Known(PdfOperationCodes.BookletPadded);

    /// <summary>
    /// A box of a page passed its media box: cut to it, or taken away where nothing was left (<see cref="IPdfPageGeometry"/>). One entry
    /// for each page an operation changes, whose message names the boxes.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode BoxClipped = Known(PdfOperationCodes.BoxClipped);

    /// <summary>
    /// A page moved or was scaled, and something on it keeps coordinates or a size it had: a measure of an annotation or of the page
    /// (<c>/Measure</c>, <c>/VP</c>), the views of a 3D annotation, the text a viewer draws itself, of a field it draws again (<c>/NeedAppearances</c>) or
    /// of a field, a button or a free text without an appearance (<c>/DA</c>) unless it is sized to the field, an annotation another page has too, which moved with that one, or the
    /// bounding box (<c>/BBox</c>) of an artifact, or of other marked content, that the page's content gives in place. The entry names the
    /// page, and the annotation where it is one: the first of those shared.
    /// </summary>
    /// <remarks>
    /// ISO 32000-1, 12.5.2 gives an annotation to one page: one that several have moves once, and each page that moved otherwise, or that did not
    /// move, has one entry, whatever their number and that of the changes made before the save. One entry says it for all the bounding boxes of a page's content: what is drawn is right, and only software that reads those boxes is
    /// misled. A box given in the page's resources moves with the page. The content of the forms a page draws is not looked at, nor what of
    /// the page's own could not be read (<see cref="ContentUnverified"/>).
    /// </remarks>
    [KnownValue]
    public static readonly PdfOperationCode AnnotationNotTransformed = Known(PdfOperationCodes.AnnotationNotTransformed);

    /// <summary>
    /// An annotation that lay wholly outside a page's crop box shows, in part at least, now that the page is fitted to a size
    /// (<see cref="IPdfPageGeometry.FitTo"/>): the page's own content stays hidden there, and an annotation is no content. It is left as it is.
    /// The entry names the page, and the annotation where it is an object of its own.
    /// </summary>
    /// <remarks>
    /// The save says it, by what the page then shows: an annotation that a later crop hides again has no entry. Nor has one no reader sees,
    /// hidden or neither shown nor printed (<c>/F</c>), nor a comment's window. Each has its entry, up to 10,000 in a save, after which one
    /// more, which names no page, counts the others. One that several pages list is told by the first of them alone.
    /// </remarks>
    [KnownValue]
    public static readonly PdfOperationCode AnnotationRevealed = Known(PdfOperationCodes.AnnotationRevealed);

    /// <summary>
    /// An appearance that annotations shared was copied, for some turned with their page and others did not, or turned otherwise
    /// (<see cref="IPdfPageGeometry.FlattenRotation"/>). The entry names the first page turned that shows it, and the appearance.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode AppearanceCopied = Known(PdfOperationCodes.AppearanceCopied);

    /// <summary>
    /// A save wrote changes after the document's signatures, which allow them: each signature still covers the bytes it signed, none covers
    /// what changed since, and a validator shows it as a change made after signing. One entry for each save, whose message says what changed
    /// and names the signatures. A signature the save broke is not among them:
    /// <see cref="Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated"/> reports it. <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>
    /// refuses such a save.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode ChangedAfterSignature = Known(PdfOperationCodes.ChangedAfterSignature);

    /// <summary>
    /// A save changed a document that grants usage rights (<c>/Perms</c> <c>/UR3</c> or <c>/UR</c>), those a form had from its author for
    /// Adobe Reader: the reader checks them against the document it was given, and withdraws what they granted, filling in or saving the form,
    /// with a message to its user. The rights are left in the file. One entry for each save. Where the save broke the signature that grants
    /// them, <see cref="Diagnostics.PdfDiagnosticCode.WriteSignatureInvalidated"/> reports it in its place.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode UsageRightsBroken = Known(PdfOperationCodes.UsageRightsBroken);

    /// <summary>
    /// A save changed the pages of a dynamic XFA form (the catalog's <c>/NeedsRendering</c>), its marks, their geometry or their order: they
    /// are the placeholder a viewer of such forms replaces with pages of its own, which show nothing of the change. One entry for each save.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode XfaPlaceholderChanged = Known(PdfOperationCodes.XfaPlaceholderChanged);

    /// <summary>
    /// Contents waited on layers removed or flattened together with others: they wait on the others alone now. One entry for each call, whose
    /// message counts the conditions.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerExpressionSimplified = Known(PdfOperationCodes.LayerExpressionSimplified);

    /// <summary>
    /// What a layer removed or flattened took out was in the logical structure: the structure tree no longer names it, and the elements it left empty were removed. One
    /// entry for each call, whose message counts the content items and the elements.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerStructureContentRemoved = Known(PdfOperationCodes.LayerStructureContentRemoved);

    /// <summary>
    /// <see cref="Layers.IPdfLayerCollection.RemoveUnused"/> removed a layer nothing is in. One entry for each, which names its object.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerUnusedDropped = Known(PdfOperationCodes.LayerUnusedDropped);

    /// <summary>
    /// A page, or a form XObject it draws, was left as it was, though it holds something of a layer removed or flattened: it has an image written in its content
    /// whose end had to be guessed, its data not saying it, and what the layer holds may start or end there. The layers it waits on stay in the document, hidden or shown as they
    /// were to be for good; what they hold elsewhere is taken out all the same. One entry for each page that is the first to draw one.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerInlineImageGuessed = Known(PdfOperationCodes.LayerInlineImageGuessed);

    /// <summary>
    /// A page, or a form XObject it draws, was left as it was, though it may hold something of a layer removed or flattened: its content is damaged, or a limit cut it,
    /// and what it holds is not known whole; or the form has no resources, and pages that draw it give it other layers under the same name. The layers it waits on stay in the document, as <see cref="LayerInlineImageGuessed"/> says. Where the entry
    /// names no page, a limit cut the search for what waits on the layers, and all of them stay.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerContentUnreadable = Known(PdfOperationCodes.LayerContentUnreadable);

    /// <summary>
    /// Text that stays, on the line of text a layer took out, may have moved along the line: the font of the text taken out does not say how wide it is, or a form has it and takes
    /// the spacing of its text from what draws it. One entry for
    /// each page that is the first to draw one: look at it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerTextPlaceGuessed = Known(PdfOperationCodes.LayerTextPlaceGuessed);

    /// <summary>
    /// Something that stays was clipped to the shape of text a layer took out, and is not any more: more of it shows. One entry for each page that is the first to
    /// draw one: look at it.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerClipWidened = Known(PdfOperationCodes.LayerClipWidened);

    /// <summary>
    /// A form field was shown in a layer that is taken out: it stays in the form, with its value, and is hidden (<c>/F</c>), or given no size where the document
    /// claims PDF/A, which allows no hidden annotation. One entry for each, which names its widget annotation where that is an object.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerFieldHidden = Known(PdfOperationCodes.LayerFieldHidden);

    /// <summary>
    /// A layer taken out holds a part of the marks the library drew on a page: they became part of the page's content, and can no longer be removed or replaced by
    /// what they are known by. One entry for each page that is the first to draw one.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerMarksJoined = Known(PdfOperationCodes.LayerMarksJoined);

    /// <summary>
    /// A layer its own document shows is hidden by the document written, on the screen, on paper or on both: its document does not use its layers for
    /// this one's intents (<c>/Intent</c>), and the one written does, for those of every document brought together, or for viewing where none says any. One entry for each layer, which names its object and
    /// its document's part. What is written is not changed, nor what a condition on several layers comes to say compared: show the layer, or flatten the document's layers before it is brought.
    /// </summary>
    [KnownValue]
    public static readonly PdfOperationCode LayerMergeConflict = Known(PdfOperationCodes.LayerMergeConflict);

    /// <summary>Accepts segments separated by periods, each lowercase letters and digits joined by single hyphens.</summary>
    /// <param name="value">The code as written.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        StableCode.IsWellFormed(value)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat(StableCode.Format);
}
