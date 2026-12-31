---
title: Annotation codes
description: The entries an operation on the annotations of a document reports, and the code of each.
---

# Annotation codes

An operation of an [`IPdfAnnotator`](api/AdCodicem.Pdf.Annotations.IPdfAnnotator.md) reports what it did beyond what it was asked, and what it could not do. The next save
gives it in `PdfSaveResult.Report`. Each [`PdfOperationEntry`](api/AdCodicem.Pdf.Documents.PdfOperationEntry.md) names the page by its index in the document as it was when the
operation ran. The codes are named values of [`PdfOperationCode`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md), whose documentation says each one's meaning.

| Code | Raised when |
|---|---|
| `annotate.conformance-claim-removed` | An annotation broke the document's PDF/A or PDF/UA claim, which was taken out of its metadata, as the annotator was asked to ([`AnnotateConformanceClaimRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateConformanceClaimRemoved)) |
| `annotate.replies-removed` | Annotations that answered one taken out went with it ([`AnnotationRepliesRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotationRepliesRemoved)) |
| `annotate.attachment-removed` | A file left the document with the annotation that pinned it ([`AnnotationAttachmentRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotationAttachmentRemoved)) |
| `annotate.reference-dropped` | What stays on a page named an annotation taken out, and names it no more ([`AnnotationReferenceDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotationReferenceDropped)) |
| `annotate.appearance-not-drawn` | Annotations without an appearance were left without one ([`AnnotationNotDrawn`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotationNotDrawn)) |
| `flatten.no-appearance` | Annotations had nothing to draw, and stay annotations ([`FlattenNoAppearance`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenNoAppearance)) |
| `flatten.hidden-skipped` | Annotations are hidden, or not seen where the pages were asked to look like, and stay annotations ([`FlattenHiddenSkipped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenHiddenSkipped)) |
| `flatten.contents-lost` | Annotations drawn into a page had a text, or answers, no drawing shows ([`FlattenContentsLost`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenContentsLost)) |
| `flatten.active-content-removed` | Annotations drawn into a page played something, or acted when used ([`FlattenActiveContentRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_FlattenActiveContentRemoved)) |

[Remove annotations](../guides/remove-annotations.md) and [Flatten annotations](../guides/flattening.md) show the operations that report them. An imposition
that draws the annotations of its pages reports the `flatten.` codes too.
