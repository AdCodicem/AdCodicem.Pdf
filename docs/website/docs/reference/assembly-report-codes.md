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

The codes are constants of [`PdfOperationCodes`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md), whose documentation
says each one's meaning.

## Codes a page removal reports

| Code | Raised when |
|---|---|
| `assembly.link-removed` | A link on a page that stays pointed at a page removed, directly or through a named destination removed, and went ([`LinkRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_LinkRemoved)) |
| `assembly.outline-destination-removed` | An outline item pointed at a page removed: it stays, without a destination ([`OutlineDestinationRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_OutlineDestinationRemoved)) |
| `assembly.named-destination-removed` | A named destination pointed at a page removed, and went ([`NamedDestinationRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_NamedDestinationRemoved)) |
| `assembly.open-action-removed` | The document opened at a page removed: it opens at its first page ([`OpenActionRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_OpenActionRemoved)) |
| `assembly.structure-content-removed` | Content of the logical structure lay on a page removed; one entry per page, the message counting the items ([`StructureContentRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_StructureContentRemoved)) |
| `assembly.widget-removed` | A field's widget lay on a page removed ([`WidgetRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_WidgetRemoved)) |
| `assembly.field-removed` | A field went: its widget, merged with it, lay on a page removed, or every one of its widgets did ([`FieldRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_FieldRemoved)) |
| `assembly.thread-shortened` | Beads of an article lay on pages removed: they left the article, which went when none was left ([`ThreadShortened`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_ThreadShortened)) |

## Codes a copy of pages reports

`PdfPageCollection.Extract` reports what the copy left out in its result's `Report`; a page index is then the page's in the
document written.

| Code | Raised when |
|---|---|
| `assembly.catalog-entry-dropped` | A key of the catalog is not carried by a copy of pages; one entry per key ([`CatalogEntryDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_CatalogEntryDropped)) |
| `assembly.page-reference-dropped` | Values copied referred to pages not copied, and now refer to nothing; the message counts the pages ([`PageReferenceDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_PageReferenceDropped)) |
| `assembly.blank-page-written` | A page copied was a kid the file lacks, and was written blank ([`BlankPageWritten`](api/AdCodicem.Pdf.Documents.PdfOperationCodes.md#AdCodicem_Pdf_Documents_PdfOperationCodes_BlankPageWritten)) |
