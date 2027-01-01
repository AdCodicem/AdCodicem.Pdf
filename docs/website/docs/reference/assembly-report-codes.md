---
title: Assembly report codes
description: The entries an operation on an existing document reports — what it did beyond what was asked of it — and the code of each.
---

# Assembly report codes

An operation on existing documents reports, in a
[`PdfOperationReport`](api/AdCodicem.Pdf.Documents.PdfOperationReport.md), what it did beyond what it was asked: a
reference dropped, a structure shortened. A save carries the report of the page edits it writes in
`PdfSaveResult.Report`. Each [`PdfOperationEntry`](api/AdCodicem.Pdf.Documents.PdfOperationEntry.md) has a code, a
message for a person to read, and, where they apply, the page by its index before the operation and the object as the
document numbered it.

The codes are the named values of [`PdfOperationCode`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md), whose documentation
says each one's meaning.

## Codes a page removal reports

| Code | Raised when |
|---|---|
| `assembly.link-removed` | A link on a page that stays pointed at a page removed, directly or through a named destination removed, and went ([`LinkRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LinkRemoved)) |
| `assembly.outline-destination-removed` | An outline item pointed at a page removed: it stays, without a destination ([`OutlineDestinationRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutlineDestinationRemoved)) |
| `assembly.named-destination-removed` | A named destination pointed at a page removed, and went ([`NamedDestinationRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_NamedDestinationRemoved)) |
| `assembly.open-action-removed` | The document opened at a page removed: it opens at its first page ([`OpenActionRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OpenActionRemoved)) |
| `assembly.structure-content-removed` | Content of the logical structure lay on a page removed; one entry per page, the message counting the items ([`StructureContentRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureContentRemoved)) |
| `assembly.widget-removed` | A field's widget lay on a page removed ([`WidgetRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_WidgetRemoved)) |
| `assembly.field-removed` | A field went: its widget, merged with it, lay on a page removed, or every one of its widgets did ([`FieldRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FieldRemoved)) |
| `assembly.thread-shortened` | Beads of an article lay on pages removed: they left the article, which went when none was left ([`ThreadShortened`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ThreadShortened)) |

## Codes a copy of pages reports

`PdfPageCollection.Extract`, and a merge of documents, report what the copy left out or changed in its result's `Report`; a
page index is then the page's in the document written, and `Part` names the document a merge took it from, numbered from 0.
A copy carries every bookmark and link whose destination it copied, onto its page in the document written; the entries
below say what it could not carry.

| Code | Raised when |
|---|---|
| `assembly.catalog-entry-dropped` | A key of the catalog is not carried by a copy of pages; one entry per key ([`CatalogEntryDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_CatalogEntryDropped)) |
| `assembly.page-reference-dropped` | Values copied referred to pages not copied, and now refer to nothing; the message counts the pages ([`PageReferenceDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PageReferenceDropped)) |
| `assembly.thread-shortened` | Beads of an article lay on pages not copied: they left the article, which is not written when none was left ([`ThreadShortened`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ThreadShortened)) |
| `assembly.link-removed` | A link on a page copied went to a page not copied, or to a named destination its document does not hold, and went ([`LinkRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LinkRemoved)) |
| `assembly.outline-destination-removed` | An outline item went to a page not copied, and an item below it stays: it stays, without a destination ([`OutlineDestinationRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutlineDestinationRemoved)) |
| `assembly.outline-item-dropped` | An outline item went to a page not copied, or to none, and no item below it stays, or it is no dictionary or is written inside another: it went ([`OutlineItemDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutlineItemDropped)) |
| `assembly.named-destination-removed` | A named destination went to a page not copied, or is no destination, and went ([`NamedDestinationRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_NamedDestinationRemoved)) |
| `assembly.destination-renamed` | A named destination of a merged document collided with one written before — two names that read alike, whatever their encodings —: it was renamed `~2`, `~3`…, and what names it follows ([`DestinationRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_DestinationRenamed)) |
| `assembly.action-destination-removed` | Go-to actions other than links and outline items named a destination the document written does not hold: they go nowhere; one entry per document, counting them ([`ActionDestinationRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ActionDestinationRemoved)) |
| `assembly.open-action-removed` | The base part's document opened at a page not copied: the document written opens at its first page ([`OpenActionRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OpenActionRemoved)) |
| `assembly.blank-page-written` | A page copied was a kid the file lacks, and was written blank ([`BlankPageWritten`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_BlankPageWritten)) |
| `assembly.conformance-claim-removed` | The PDF/A or PDF/UA claim of the base's metadata, or of the packet the options give, does not hold for the output — a part claims otherwise, the output intents conflict or name two profiles, the merged layers break the standard's rules on optional content, a part or the output is not tagged, or the output has no embedded files, where the claim asks for it, the output attaches a file the claim does not admit — a signed part's original, but under PDF/A-3, 4e and 4f —, the version written does not suit it, the document information the options give takes out the packet's title (PDF/UA), or a link of another part of a split leads to a page on which no structure element a destination can name has content, or a bookmark the library writes, the opening given, or a link to another part made internal, leads to a place without naming one (PDF/UA-2) —, and was removed; or a standard the base claims that the packet given claims none of was not carried ([`ConformanceClaimRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ConformanceClaimRemoved)) |
| `assembly.active-content-carried` | The document's scripts (`/Names /JavaScript`), or the multimedia annotations of the pages copied (`/Screen`, `/Movie`, `/Sound`, `/RichMedia`, `/3D`) with what they play, were carried as the part wrote them, never run nor played; one entry per part for its scripts and one for its media, each message counting them ([`ActiveContentCarried`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ActiveContentCarried)) |
| `assembly.resources-kept` | Resources a page may not use were kept, because what its content names is not known whole: the page's content is no stream or does not decode whole; or, from the page named on, that of a form, a pattern or a font it leads to does not, or finding the names reached `PdfReaderLimits.MaxContentCheckLength` or `PdfReaderLimits.MaxResourceSearchMemory` ([`ResourcesKept`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ResourcesKept)) |

## Codes a merge reports

A merge of several documents reports, besides the codes of a copy of pages, what it could not carry of the parts'
catalogs; an entry's `Part` is then the index of the document it concerns among the parts.

| Code | Raised when |
|---|---|
| `assembly.page-counts-uneven` | The parts an assembly collates give different numbers of pages: those left over follow the others; one entry, giving the counts, with no `Part` ([`PageCountsUneven`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PageCountsUneven)) |
| `assembly.page-repeated` | The page tree lists a page object more than once: a split starts another part at each page the part before holds already, one entry counting them, its page the first; an unpacking that keeps a portfolio's own pages keeps each once, one entry for each such portfolio ([`PageRepeated`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PageRepeated)) |
| `assembly.output-intent-conflict` | Two parts give an output intent of one subtype with different profiles: the base's is kept, the other left out ([`OutputIntentConflict`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutputIntentConflict)) |
| `assembly.usage-rights-removed` | A part grants usage rights, which no merge keeps valid ([`UsageRightsRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_UsageRightsRemoved)) |
| `assembly.document-action-dropped` | A part other than the base has document actions: the base's alone are kept ([`DocumentActionDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_DocumentActionDropped)) |
| `assembly.attachment-key-renamed` | A part's embedded file is held under a key a part before it holds: it takes the first free suffix, its file name untouched ([`AttachmentKeyRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AttachmentKeyRenamed)) |
| `assembly.associated-files-combined` | More than one part has document-level associated files, which the output's catalog lists together ([`AssociatedFilesCombined`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AssociatedFilesCombined)) |
| `assembly.name-renamed` | A key of a part's `/Names` tree — `/AP`, `/Templates`, `/Pages`, `/Renditions`, `/AlternatePresentations` or `/JavaScript` — collided with one kept, the two reading alike whatever their encodings, and was renamed with the smallest free suffix `~2`, `~3`…; one entry per key ([`NameRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_NameRenamed)) |
| `assembly.uri-base-resolved` | A part other than the base gave a base URI (`/URI /Base`), which the output does not keep: its relative URI actions were made absolute against it, as RFC 3986 resolves a reference, within `PdfReaderLimits.MaxObjectLength`; one entry per part that had some, the message counting them ([`UriBaseResolved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_UriBaseResolved)) |
| `assembly.uri-base-changed` | A part other than the base gave no base URI of its own that resolves a reference, while the output keeps the base's: its relative URI actions, carried as written, read against the base's; one entry per part that had some, the message counting them ([`UriBaseChanged`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_UriBaseChanged)) |
| `optional-content.merge-conflict` | A layer its document shows is hidden by the document written, whose layers are used for the intents of every part (`/Intent`); one entry per layer, with its object ([`LayerMergeConflict`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerMergeConflict)) |
| `link.made-internal` | A link, a button or a bookmark opened the file of a part: it leads to it in the document written ([`LinkMadeInternal`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LinkMadeInternal)) |
| `link.destination-missing` | The same, at a page not copied or a named destination the part does not hold: it leads to the part's first page ([`LinkDestinationMissing`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LinkDestinationMissing)) |
| `link.ambiguous` | A link, a button or a bookmark opens a file whose name several files have, parts or members of a portfolio left attached: it is left as it is ([`LinkAmbiguous`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LinkAmbiguous)) |
| `link.unresolved` | A link, a button or a bookmark opens a PDF file that is none of the parts: it is left as it is; one removed on request is `assembly.link-removed` ([`LinkUnresolved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LinkUnresolved)) |

## Codes a merge of forms reports

A copy of pages carries the interactive form of each document it copies from: the fields with a widget on a page copied and
those with no widget at all, under the names they had. Where two documents' fields collide — one name equal to another, or one
the other plus a period and more; a topmost field whose own name holds a period, which no valid file writes, collides with every
name of the same first piece —, the later document's field is renamed. Each entry names the part the field came from.

| Code | Raised when |
|---|---|
| `assembly.widget-removed` | A field's widget lay on a page of its document that the copy did not take ([`WidgetRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_WidgetRemoved)) |
| `assembly.field-removed` | A field had no widget on a page copied, and went with its value ([`FieldRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FieldRemoved)) |
| `assembly.field-renamed` | A field's name collided with a field of an earlier document, and the field took the smallest suffix `_2`, `_3`… no document's field has ([`FieldRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FieldRenamed)) |
| `assembly.field-joined` | A field joined an earlier document's field of the same name, sharing its value ([`FieldJoined`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FieldJoined)) |
| `assembly.field-tree-repaired` | A document's field tree looped, listed a field twice, or gave a field or widget a parent other than the field that lists it — a widget that is its own parent —: each is written once, under the field that lists it first; one entry per part, counting the links repaired ([`FieldTreeRepaired`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FieldTreeRepaired)) |
| `assembly.need-appearances-set` | A document asked viewers to regenerate its fields' appearances, which the output asks of every document's fields ([`NeedAppearancesSet`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_NeedAppearancesSet)) |
| `assembly.xfa-removed` | A document's form held an XFA form, which went; its AcroForm fields stay ([`XfaRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_XfaRemoved)) |
| `assembly.catalog-entry-dropped` | A key of a later document's form that the merge does not know, named `/AcroForm /Key`; or a document's `/AcroForm` that is no dictionary ([`CatalogEntryDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_CatalogEntryDropped)) |

## Codes a copy of signed, certified or portfolio pages reports

No signature survives into a document written from copied pages, which is new bytes, and none is claimed to. What a
signed or certified part becomes follows [`PdfSignedPartPolicy`](api/AdCodicem.Pdf.Documents.PdfSignedPartPolicy.md) and
[`PdfCertifiedPartPolicy`](api/AdCodicem.Pdf.Documents.PdfCertifiedPartPolicy.md); an extraction carries signed pages
unsigned, and copies a certified document's only when
[`PdfSaveOptions.Signatures`](api/AdCodicem.Pdf.Documents.PdfSaveOptions.md) is `AllowInvalidatingSignatures`; under
`RefuseSignedDocuments`, no document whose signature fields are signed is copied.

| Code | Raised when |
|---|---|
| `assembly.signature-not-carried` | A signature field of a part, a signature widget its pages hold that the form does not reach, or a field only an action names, held a value, which the copy leaves out; one entry per field or widget ([`SignatureNotCarried`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SignatureNotCarried)) |
| `assembly.certification-voided` | A certified part was copied because the caller insisted: its certification does not survive ([`CertificationVoided`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_CertificationVoided)) |
| `assembly.signature-material-dropped` | The catalog's `/DSS` or `/Legal` belonged to signatures no longer carried, and was left out ([`SignatureMaterialDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SignatureMaterialDropped)) |
| `assembly.portfolio-cover-only` | A part was a portfolio: its cover pages are carried, its members not unpacked ([`PortfolioCoverOnly`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioCoverOnly)) |

## Codes the unpacking of a portfolio reports

Making one volume of a portfolio ([`IPdfUnpacker`](api/AdCodicem.Pdf.Documents.IPdfUnpacker.md)) reports these before the codes
of the assembly that writes the volume, whose parts are counted in the order of the volume. The last three are guards of
[`PdfUnpackOptions`](api/AdCodicem.Pdf.Documents.PdfUnpackOptions.md), on by default; each message names the property that lifts it.

| Code | Raised when |
|---|---|
| `portfolio.cover-dropped` | A portfolio's own pages were left out, with what its catalog holds beside its members; a file attached to one of those pages is attached to the volume, and each signature is reported under `assembly.signature-not-carried` or `assembly.certification-voided`. One entry per portfolio, a nested one included ([`PortfolioCoverDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioCoverDropped)) |
| `portfolio.cover-kept` | No member of a portfolio gives a page: its own pages are kept ([`PortfolioCoverKept`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioCoverKept)) |
| `portfolio.member-attached` | A member that is neither a PDF nor an image a page is made of stays attached; one entry per member ([`PortfolioMemberAttached`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioMemberAttached)) |
| `portfolio.member-encrypted` | A member is an encrypted PDF: it stays attached; one entry per member ([`PortfolioMemberEncrypted`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioMemberEncrypted)) |
| `portfolio.member-unreadable` | A member's bytes are missing, do not decode whole, or hold no document whose pages can be copied: it stays attached. Bytes that decode past the portfolio's own `PdfReaderLimits.MaxDecodedStreamLength` are among these; one entry per member ([`PortfolioMemberUnreadable`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioMemberUnreadable)) |
| `portfolio.navigator-ignored` | A portfolio is shown by a navigator, which the volume does not carry ([`PortfolioNavigatorIgnored`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioNavigatorIgnored)) |
| `portfolio.title-missing` | A member gives no text for the field bookmarks are titled from; one entry per member ([`PortfolioTitleMissing`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioTitleMissing)) |
| `portfolio.folder-unresolved` | A member's key names a folder the portfolio does not have: it is in none; one entry per member ([`PortfolioFolderUnresolved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PortfolioFolderUnresolved)) |
| `limit.portfolio-depth` | A portfolio is nested deeper than `MaxNestingDepth`: it stays attached ([`LimitPortfolioDepth`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LimitPortfolioDepth)) |
| `limit.portfolio-members` | More members than `MaxMembers` are to be unpacked, or nested portfolios list more files: those past it stay attached; one entry, counting them ([`LimitPortfolioMembers`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LimitPortfolioMembers)) |
| `limit.portfolio-scratch` | Decoding a member passed `MaxScratchLength`: it stays attached; one entry per member ([`LimitPortfolioScratch`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LimitPortfolioScratch)) |

## Codes an outline reports

An outline put in a document ([`SetOutline`](api/AdCodicem.Pdf.Documents.IPdfDocument.md#AdCodicem_Pdf_Documents_IPdfDocument_SetOutline_AdCodicem_Pdf_Documents_PdfOutline_)),
given to an assembly ([`PdfAssemblyOptions.Outline`](api/AdCodicem.Pdf.Documents.PdfAssemblyOptions.md#AdCodicem_Pdf_Documents_PdfAssemblyOptions_Outline))
or read from JSON ([`PdfOutline.FromJson`](api/AdCodicem.Pdf.Documents.PdfOutline.md)) reports what of it could not be kept.
An entry gives the object where the item was read from the document it is put back in. Each `SetOutline` adds its own entries.
A PDF/UA-2 claim that an item breaks, leading to a place of the document without naming a structure element, is removed under
`assembly.conformance-claim-removed`, by an assembly and by `SetOutline`. The
bookmark made of a part's title, or of the title pages are inserted under, and the opening given to an assembly break it alike.

| Code | Raised when |
|---|---|
| `outline.action-dropped` | An item ran an action its new place cannot hold, or had a destination that could not be read: the item stays, without a target; one entry per item ([`OutlineActionDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutlineActionDropped)) |
| `outline.action-shortened` | An item's action held more than where it led, which went: the actions after it, its window, the structure element it named; one entry per item ([`OutlineActionShortened`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutlineActionShortened)) |
| `outline.structure-dropped` | Items named an element of the logical structure of the document they came from, which their new place does not have, or no longer has; one entry per outline, counting them ([`OutlineStructureDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutlineStructureDropped)) |
| `outline.cut` | The outline was made from one whose reading stopped at a limit of the reader, `MaxOutlineLength` or `MaxObjectStreamDecodePasses`: the items past it are not written ([`OutlineCut`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutlineCut)) |

## Codes a merge's logical structure reports

A copy of pages, from one document or from several, carries the logical structure of each tagged part, as
[`PdfStructurePolicy`](api/AdCodicem.Pdf.Documents.PdfStructurePolicy.md) says, and reports what it left out or renamed.

| Code | Raised when |
|---|---|
| `assembly.untagged-part` | A part has no logical structure in a document where another part has one; one entry per such part ([`UntaggedPart`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_UntaggedPart)) |
| `assembly.structure-dropped` | A tagged part's structure was left out, as the policy `Drop` asks; one entry per tagged part ([`StructureDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureDropped)) |
| `assembly.structure-pruned` | Elements of a part, and content they marked, lay only on pages the part does not give, and were left out; one entry per part, counting both ([`StructurePruned`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructurePruned)) |
| `assembly.structure-repaired` | A part's structure tree listed an element twice, above itself, a kid that is neither an element nor content, or one array of kids for two elements, gave two elements one identifier, or its parent tree named elements of an old tree a save left behind; one entry per part, counting them ([`StructureRepaired`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureRepaired)) |
| `assembly.structure-type-renamed` | A structure type meant another thing in an earlier part, or was a standard type the part remapped, and was renamed ([`StructureTypeRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureTypeRenamed)) |
| `assembly.structure-class-renamed` | An attribute class meant another thing in an earlier part, and was renamed ([`StructureClassRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureClassRenamed)) |
| `assembly.structure-id-renamed` | A structure element's identifier was held already by an earlier part, and was renamed, with the table headers naming it ([`StructureIdRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureIdRenamed)) |

## Codes an image made a page reports

A part made of an image (`PdfAssemblyPart.FromImage`) and an image inserted in a document (`InsertImage`) report what the page
could not take from the file, or took otherwise. The page index is the page's in the document an assembly writes, or the one
`InsertImage` gave it, which later edits do not move. What is said of the whole file is at the first page taken of it. In an assembly's report these entries come first. [Make pages of images](../guides/images-to-pdf.md) says how to choose.

| Code | Raised when |
|---|---|
| `image.scaled-down` | The image's true size was larger than an A4 sheet, and the page was scaled down to it, its proportions kept; the message gives both sizes ([`ImageScaledDown`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageScaledDown)) |
| `image.resolution-assumed` | The file states no resolution, or one that is zero, below 10 or above 20,000 dots an inch: the page was sized with `PdfImagePageOptions.FallbackResolution` ([`ImageResolutionAssumed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageResolutionAssumed)) |
| `image.page-size-limited` | The page was past 14,400 units on a side, and was given a `/UserUnit`, which raises the version to PDF 1.6; or it was below 3 units on a side, and was widened to them ([`ImagePageSizeLimited`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImagePageSizeLimited)) |
| `image.color-profile-ignored` | The file's ICC profile lacks a piece, is damaged or describes colors of another kind: the image has the device color space of its components ([`ImageColorProfileIgnored`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageColorProfileIgnored)) |
| `image.color-assumed` | The file does not say what its colors are, as a raw JPEG 2000 codestream does not: they were read as gray, RGB or CMYK by their count ([`ImageColorAssumed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageColorAssumed)) |
| `image.extensions-carried` | A JPEG 2000 file uses features past the baseline: it was carried unchanged, and a reader may not show it ([`ImageExtensionsCarried`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageExtensionsCarried)) |
| `image.data-truncated` | The file ends before its image does: what it holds was carried. A JPEG file or a raw codestream is told only where its metadata is stripped, its data not being read otherwise. A PNG file is told by its chunks, and by its data where the image was encoded otherwise: the samples missing from data that is cut, or that no longer decodes, are then zero: black, transparent where each pixel has an opacity, or the first color of the palette. In a TIFF file, the page is blank where a strip or a tile is missing or damaged, and the rest of one cut short is blank, black or gray, by how it is coded and by the viewer, or zeros where its samples were compressed again; those past the size a frame says it has are left out, a frame that does not read becomes no page, and a chain of frames that breaks ends there ([`ImageDataTruncated`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageDataTruncated)) |
| `image.metadata-stripped` | Metadata was left out of the image's stream, as `PdfImageMetadataPolicy.Strip` asks, or, for a PNG file, whatever the policy; the message counts the bytes ([`ImageMetadataStripped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageMetadataStripped)) |
| `image.rewritten` | PDF cannot hold the image as its file encodes it: it was encoded otherwise, without loss, as `PdfImagePageOptions.AllowLosslessRewrites` lets it; the message says why, or how ([`ImageRewritten`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageRewritten)) |
| `image.frames-skipped` | Frames of the file are on no page, those of an animated PNG file, whose default image is its page, and those of a TIFF file that say they are a smaller copy of another, or its mask ([`ImageFramesSkipped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageFramesSkipped)) |
| `image.calibration-ignored` | A PNG file says what its colors are by a gamma, chromaticities or code points, which were not carried: the image has the color space of its ICC profile, or else the device color space of its components ([`ImageCalibrationIgnored`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImageCalibrationIgnored)) |

## Codes a split reports

The plan of a split says what its strategy met, an entry's `Part` the part's index; the report of each part written has the
codes of a copy of pages above, and says what the part does not carry. Of the bookmarks, named destinations and form fields a
part leaves to the others, its report lists ten and counts the rest in one entry. The reports of all the parts list 100,000
of those together, and 100,000 of the others: past them, each has one entry a code, which counts its own.

| Code | Raised when |
|---|---|
| `split.pages-left-out` | Pages of the document are in no part: the ranges leave them out, or they are the separators of a split by separator; one entry, counting them, its page the first ([`SplitPagesLeftOut`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SplitPagesLeftOut)) |
| `split.boundary-missing` | The strategy found nowhere to split the document, which makes one part, unless its page tree lists a page again ([`SplitBoundaryMissing`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SplitBoundaryMissing)) |
| `split.front-matter` | Pages come before the first bookmark that opens a part: they are a part of their own, or start the first ([`SplitFrontMatter`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SplitFrontMatter)) |
| `split.boundaries-joined` | Several bookmarks lead to one page, and open one part together; one entry a part ([`SplitBoundariesJoined`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SplitBoundariesJoined)) |
| `split.boundaries-reordered` | Bookmarks are out of page order: their parts are in the order of the pages; one entry, counting them ([`SplitBoundariesReordered`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SplitBoundariesReordered)) |
| `link.made-remote` | A link or a bookmark led to a page of another part, and opens that part's file ([`LinkMadeRemote`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LinkMadeRemote)) |
| `split.file-name-changed` | A part's file is not named what the pattern gave: it was no file's name, or another part's ([`SplitFileNameChanged`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SplitFileNameChanged)) |
| `split.page-over-size` | A page alone is longer than the parts of a split by size may be, and makes a part of its own; one entry for each such page ([`SplitPageOverSize`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SplitPageOverSize)) |
| `split.attachments-left-out` | A part does not carry the files attached to the document as a whole; one entry, counting them ([`SplitAttachmentsLeftOut`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_SplitAttachmentsLeftOut)) |
