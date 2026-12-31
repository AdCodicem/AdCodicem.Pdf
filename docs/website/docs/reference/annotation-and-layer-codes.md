---
title: Annotation and layer report codes
description: The entries a save reports for the annotations and the layers it writes, and the code of each.
---

# Annotation and layer report codes

A save that writes the annotations of an [`IPdfAnnotator`](api/AdCodicem.Pdf.Annotations.IPdfAnnotator.md) gives, in `PdfSaveResult.Report`, a
[`PdfOperationReport`](api/AdCodicem.Pdf.Documents.PdfOperationReport.md) of what they did beyond what was asked. The codes are named values of
[`PdfOperationCode`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md), whose documentation says each one's meaning.

## Codes of an annotation

| Code | Raised when |
|---|---|
| `annotate.conformance-claim-removed` | An annotation broke the document's PDF/A or PDF/UA claim, which was taken out of its metadata, as the annotator was asked to ([`AnnotateConformanceClaimRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateConformanceClaimRemoved)) |

It comes once for each claim, and says what broke it: the document saved no longer says that it conforms.
