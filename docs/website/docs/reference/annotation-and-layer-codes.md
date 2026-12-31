---
title: Annotation and layer report codes
description: The entries a save reports for the layers removed or flattened, and the code of each.
---

# Annotation and layer report codes

A save that writes the removal or the flattening of [layers](../guides/layers.md) says in `PdfSaveResult.Report`, a
[`PdfOperationReport`](api/AdCodicem.Pdf.Documents.PdfOperationReport.md), what it did besides what it was asked, and what it could not do. Each
[`PdfOperationEntry`](api/AdCodicem.Pdf.Documents.PdfOperationEntry.md) names the page by its index in the document read. The codes are named values of
[`PdfOperationCode`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md), whose documentation says each one's meaning.

## Codes of a layer removed or flattened

| Code | Raised when |
|---|---|
| `optional-content.content-unreadable` | A page, or a drawing it uses, was left as it was: its content is damaged or cut by a limit, or it has no resources and pages give it different layers. The layers it waits on stay ([`LayerContentUnreadable`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerContentUnreadable)) |
| `optional-content.inline-image-guessed` | A page, or a drawing it uses, was left as it was: where an image written in its content ends had to be guessed. The layers it waits on stay ([`LayerInlineImageGuessed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerInlineImageGuessed)) |
| `optional-content.text-place-guessed` | Text that stays may have moved along its line: the font of the text taken out does not say how wide it is ([`LayerTextPlaceGuessed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerTextPlaceGuessed)) |
| `optional-content.clip-widened` | What was clipped to the shape of a text taken out shows more than it did ([`LayerClipWidened`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerClipWidened)) |
| `optional-content.field-hidden` | A form field of a layer taken out stays in the form, hidden ([`LayerFieldHidden`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerFieldHidden)) |
| `optional-content.marks-joined` | A mark of this library, of which a layer held a part, became content of the page as any other ([`LayerMarksJoined`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerMarksJoined)) |
| `optional-content.expression-simplified` | A content waits on what is left of an expression, once the layer removed is fixed in it ([`LayerExpressionSimplified`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerExpressionSimplified)) |
| `optional-content.structure-content-removed` | What went was in the logical structure, which no longer names it ([`LayerStructureContentRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerStructureContentRemoved)) |
| `optional-content.unused-group-dropped` | `RemoveUnused` removed a layer nothing is in ([`LayerUnusedDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerUnusedDropped)) |

The first two are the ones to act on: **something was not removed**. The layer is still in the document, set to be hidden: a
reader can show it again. Repair or replace the file, or, where
`result.Diagnostics` has a `limit.*` code as well, raise the limit its message names; then remove the layer again.

`text-place-guessed` and `clip-widened` ask for a look at the page. The others say what was done, and ask nothing.
