---
title: Annotation and layer report codes
description: The entries a save reports for the annotations and the layers it writes, and the code of each.
---

# Annotation and layer report codes

A save that writes what an [`IPdfAnnotator`](api/AdCodicem.Pdf.Annotations.IPdfAnnotator.md) changed, or the removal or the flattening of
[layers](../guides/layers.md), says in `PdfSaveResult.Report`, a [`PdfOperationReport`](api/AdCodicem.Pdf.Documents.PdfOperationReport.md), what it did
besides what it was asked, and what it could not do. Each [`PdfOperationEntry`](api/AdCodicem.Pdf.Documents.PdfOperationEntry.md) names the page by its
index in the document read. The codes are named values of [`PdfOperationCode`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md), whose documentation says
each one's meaning.

## Codes of an annotation

| Code | Raised when |
|---|---|
| `annotate.tag-appended` | An annotation put in a tagged document has its element in the structure, after what the page says ([`AnnotateTagAppended`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateTagAppended)) |
| `annotate.tag-omitted` | An annotation put in a certified document has no element in the structure, which the certification keeps as it is ([`AnnotateTagOmitted`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateTagOmitted)) |
| `annotate.tag-kept` | Annotations taken out of a certified document keep their place in the structure, which the certification keeps as it is; it leads to nothing ([`AnnotateTagKept`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateTagKept)) |
| `annotate.text-cut` | A free text does not fit in its area: the lines that do are drawn, and the annotation says it whole ([`AnnotateTextCut`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateTextCut)) |
| `annotate.replies-removed` | Annotations that answered one taken out went with it ([`AnnotateRepliesRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateRepliesRemoved)) |
| `annotate.attachment-removed` | A file left the document with the annotation that held it ([`AnnotateAttachmentRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateAttachmentRemoved)) |
| `annotate.reference-dropped` | What stays on a page, or an action of the page, named an annotation taken out, and names it no more ([`AnnotateReferenceDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateReferenceDropped)) |
| `annotate.appearance-not-drawn` | Annotations without an appearance were left without one ([`AnnotateAppearanceNotDrawn`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateAppearanceNotDrawn)) |
| `annotate.appearance-approximated` | Annotations without an appearance were given one near to what the file asks for ([`AnnotateAppearanceApproximated`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateAppearanceApproximated)) |
| `annotate.conformance-claim-removed` | An annotation broke the document's PDF/A or PDF/UA claim, which was taken out of its metadata, as the annotator was asked to ([`AnnotateConformanceClaimRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateConformanceClaimRemoved)) |

`annotate.conformance-claim-removed` comes once for each claim, and says what broke it: the document saved no longer says that it conforms. After
`annotate.text-cut`, give the text a larger area or a smaller size.

A stamp put as an annotation is also reported by [`stamp.field-empty` and `stamp.scaled-down`](stamp-report-codes.md), as a mark is, and an annotation
put in a layer by `optional-content.name-ambiguous`.

## Codes of annotations flattened

| Code | Raised when |
|---|---|
| `flatten.no-appearance` | Annotations had nothing to draw, and stay annotations ([`FlattenNoAppearance`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenNoAppearance)) |
| `flatten.hidden-skipped` | Annotations are hidden, or not seen where the pages were asked to look like, and stay annotations ([`FlattenHiddenSkipped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenHiddenSkipped)) |
| `flatten.hidden-layer-dropped` | Annotations in a layer that is not shown left the document, as asked by `ApplyLayers()` ([`FlattenHiddenLayerDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenHiddenLayerDropped)) |
| `flatten.contents-lost` | Annotations drawn into a page had a text, or answers, no drawing shows, or were redactions never applied ([`FlattenContentsLost`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenContentsLost)) |
| `flatten.active-content-removed` | Annotations drawn into a page played something, or acted when used ([`FlattenActiveContentRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenActiveContentRemoved)) |

[Remove annotations](../guides/remove-annotations.md) and [Flatten annotations](../guides/flattening.md) show the operations that report these, and what
to do. An imposition that draws the annotations of its pages reports the `flatten.` codes too.

## Codes of a layer removed or flattened

| Code | Raised when |
|---|---|
| `optional-content.content-unreadable` | A page, or a drawing it uses, was left as it was: its content is damaged or cut by a limit, or it has no resources and pages give it different layers. The layers it waits on stay ([`LayerContentUnreadable`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerContentUnreadable)) |
| `optional-content.inline-image-guessed` | A page, or a drawing it uses, was left as it was: where an image written in its content ends had to be guessed, its data not saying it. The layers it waits on stay ([`LayerInlineImageGuessed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerInlineImageGuessed)) |
| `optional-content.text-place-guessed` | Text that stays may have moved along its line: the font of the text taken out, or the form that has it, does not say how wide it is ([`LayerTextPlaceGuessed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_LayerTextPlaceGuessed)) |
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
