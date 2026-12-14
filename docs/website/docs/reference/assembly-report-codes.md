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

`PdfPageCollection.Extract` reports what the copy left out in its result's `Report`; a page index is then the page's in the
document written.

| Code | Raised when |
|---|---|
| `assembly.catalog-entry-dropped` | A key of the catalog is not carried by a copy of pages; one entry per key ([`CatalogEntryDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_CatalogEntryDropped)) |
| `assembly.page-reference-dropped` | Values copied referred to pages not copied, and now refer to nothing; the message counts the pages ([`PageReferenceDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PageReferenceDropped)) |
| `assembly.thread-shortened` | Beads of an article lay on pages not copied: they left the article, which is not written when none was left ([`ThreadShortened`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ThreadShortened)) |
| `assembly.blank-page-written` | A page copied was a kid the file lacks, and was written blank ([`BlankPageWritten`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_BlankPageWritten)) |
| `assembly.conformance-claim-removed` | The PDF/A or PDF/UA claim of the base's metadata does not hold for the output — a part claims otherwise, the output intents conflict or name two profiles, the merged layers break the standard's rules on optional content, a part or the output is not tagged where the claim asks for it, or the version written does not suit it —, and was removed ([`ConformanceClaimRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ConformanceClaimRemoved)) |
| `assembly.active-content-carried` | The document's scripts (`/Names /JavaScript`) were carried as the part wrote them, never run; one entry per part that has some, the message counting them ([`ActiveContentCarried`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ActiveContentCarried)) |

## Codes a merge reports

A merge of several documents reports, besides the codes of a copy of pages, what it could not carry of the parts'
catalogs; an entry's `Part` is then the index of the document it concerns among the parts.

| Code | Raised when |
|---|---|
| `assembly.output-intent-conflict` | Two parts give an output intent of one subtype with different profiles: the base's is kept, the other left out ([`OutputIntentConflict`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_OutputIntentConflict)) |
| `assembly.usage-rights-removed` | A part grants usage rights, which no merge keeps valid ([`UsageRightsRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_UsageRightsRemoved)) |
| `assembly.document-action-dropped` | A part other than the base has document actions: the base's alone are kept ([`DocumentActionDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_DocumentActionDropped)) |
| `assembly.name-renamed` | A key of a part's `/Names` tree — `/AP`, `/Templates`, `/Pages`, `/Renditions`, `/AlternatePresentations` or `/JavaScript` — collided with one kept, and was renamed with the smallest free suffix `~2`, `~3`…; one entry per key ([`NameRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_NameRenamed)) |

## Codes a merge's logical structure reports

A copy of pages, from one document or from several, carries the logical structure of each tagged part, as
[`PdfStructurePolicy`](api/AdCodicem.Pdf.Documents.PdfStructurePolicy.md) says, and reports what it left out or renamed.

| Code | Raised when |
|---|---|
| `assembly.untagged-part` | A part has no logical structure in a document where another part has one; one entry per such part ([`UntaggedPart`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_UntaggedPart)) |
| `assembly.structure-dropped` | A tagged part's structure was left out, as the policy `Drop` asks; one entry per tagged part ([`StructureDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureDropped)) |
| `assembly.structure-pruned` | Elements of a part, and content they marked, lay only on pages the part does not give, and were left out; one entry per part, counting both ([`StructurePruned`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructurePruned)) |
| `assembly.structure-repaired` | A part's structure tree listed an element twice, above itself, a kid that is neither an element nor content, or one array of kids for two elements, or gave two elements one identifier; one entry per part, counting them ([`StructureRepaired`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureRepaired)) |
| `assembly.structure-type-renamed` | A structure type meant another thing in an earlier part, or was a standard type the part remapped, and was renamed ([`StructureTypeRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureTypeRenamed)) |
| `assembly.structure-class-renamed` | An attribute class meant another thing in an earlier part, and was renamed ([`StructureClassRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureClassRenamed)) |
| `assembly.structure-id-renamed` | A structure element's identifier was held already by an earlier part, and was renamed, with the table headers naming it ([`StructureIdRenamed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StructureIdRenamed)) |
