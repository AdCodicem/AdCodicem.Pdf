---
title: Page content and geometry report codes
description: The entries an operation that draws pages, or lays them on sheets, reports, and the code of each.
---

# Page content and geometry report codes

An operation that draws a page reports, in a [`PdfOperationReport`](api/AdCodicem.Pdf.Documents.PdfOperationReport.md), what it did
to the page's content and what it left out. Each [`PdfOperationEntry`](api/AdCodicem.Pdf.Documents.PdfOperationEntry.md) names the page
by its index in the document read. The codes are named values of
[`PdfOperationCode`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md), whose documentation says each one's meaning.

## Codes of a page's content

| Code | Raised when |
|---|---|
| `stamp.content-balanced` | The page's content did not save and restore the graphics state as many times: what was missing was added around it ([`ContentBalanced`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ContentBalanced)) |
| `stamp.content-closed` | The page's content left a text object or a marked-content sequence open: it was closed after it ([`ContentClosed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ContentClosed)) |
| `stamp.content-unverified` | The page's content could not be decoded whole: a single stream is drawn as it is, and of several what does not decode is left out ([`ContentUnverified`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ContentUnverified)) |

## Codes of an imposition

| Code | Raised when |
|---|---|
| `geometry.booklet-padded` | Blank pages were added after the last, for the booklet to fold ([`BookletPadded`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_BookletPadded)) |
| `geometry.contents-joined` | The page's content was several streams: they were joined into one ([`ContentsJoined`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ContentsJoined)) |
| `geometry.annotations-dropped` | Annotations of the page are not on its sheet: all but its links, and a link another page has too or its crop box hides; one entry per page. A second counts the links of more than 10,000 areas, held without them ([`ImposedAnnotationsDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImposedAnnotationsDropped)) |
| `geometry.structure-dropped` | The document's logical structure was left out ([`ImposedStructureDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImposedStructureDropped)) |

The sheets are a copy of the document's pages, so an imposition also reports the
[codes of a copy of pages](assembly-report-codes.md#codes-a-copy-of-pages-reports); an entry that names a page names it, here too, by its index in the document read.
