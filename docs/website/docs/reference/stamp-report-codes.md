---
title: Page content and geometry report codes
description: The entries a save that puts marks on pages, changes their geometry, or an operation that lays pages on sheets, reports, and the code of each.
---

# Page content and geometry report codes

An operation that draws a page, or draws marks on one, reports, in a [`PdfOperationReport`](api/AdCodicem.Pdf.Documents.PdfOperationReport.md), what it did
to the page's content and what it left out. A save that writes the marks of an
[`IPdfStamper`](api/AdCodicem.Pdf.Documents.IPdfStamper.md) gives it in `PdfSaveResult.Report`, as does one that moves the content of pages whose [geometry changed](../guides/crop-and-fit-pages.md), after the entries of the page edits. Each [`PdfOperationEntry`](api/AdCodicem.Pdf.Documents.PdfOperationEntry.md) names the page
by its index in the document read. The codes are named values of
[`PdfOperationCode`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md), whose documentation says each one's meaning.

## Codes of a mark

| Code | Raised when |
|---|---|
| `stamp.field-empty` | A mark's text has a field the document has nothing for: `{title}`, once for the document, or `{label}`, on each page whose label is empty; a document without labels gives the page's number. Nothing is written in its place ([`StampFieldEmpty`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StampFieldEmpty)) |
| `stamp.conformance-claim-removed` | A mark broke the document's PDF/A or PDF/UA claim, which was taken out of its metadata, as the stamper was asked to ([`StampConformanceClaimRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StampConformanceClaimRemoved)) |
| `stamp.bates-widened` | A Bates number has more digits than its numbering writes; the entry names the first page concerned ([`BatesWidened`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_BatesWidened)) |
| `stamp.scaled-down` | A mark that holds a drawing, a barcode for one, was larger than its room, and was scaled down with it; one entry for each stamp, or call that puts an exhibit stamp or numbers pages, which names the first page concerned and says how many are, and the smallest scale ([`MarkScaledDown`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_MarkScaledDown)) |
| `stamp.page-labels-replaced` | Bates numbers mirrored in the page labels replaced labels the document had ([`PageLabelsReplaced`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_PageLabelsReplaced)) |

`stamp.conformance-claim-removed` comes once for each claim, and says what broke it: the document saved no longer says that it conforms.

`stamp.scaled-down` asks for a look where the drawing's size matters: a code may be too small for its scanner. Shorten the line that is wider than the page, choose a place
with more room, or [give the code a size that stays readable](../guides/barcodes.md#choose-a-size-a-scanner-reads).

## Codes of an annotation

What an [`IPdfAnnotator`](api/AdCodicem.Pdf.Annotations.IPdfAnnotator.md) adds is reported in `PdfSaveResult.Report` too.

| Code | Raised when |
|---|---|
| `annotate.text-cut` | A free text does not fit in its area: the lines that do are drawn, and the annotation says it whole ([`AnnotateTextCut`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateTextCut)) |
| `annotate.conformance-claim-removed` | An annotation broke the document's PDF/A or PDF/UA claim, which was taken out of its metadata, as the annotator was asked to ([`AnnotateConformanceClaimRemoved`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotateConformanceClaimRemoved)) |

A stamp put as an annotation is also reported by `stamp.field-empty` and `stamp.scaled-down`, as a mark is.

After `annotate.text-cut`, give the text a larger area or a smaller size.

## Codes of a page's content

| Code | Raised when |
|---|---|
| `stamp.content-balanced` | The page's content does not save and restore the graphics state as many times: what was missing was added around it ([`ContentBalanced`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ContentBalanced)) |
| `stamp.content-closed` | The page's content leaves a text object or a marked-content sequence open: it was closed after it ([`ContentClosed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ContentClosed)) |
| `stamp.content-unverified` | The page's content could not be read whole, so that what it leaves open is not known for certain ([`ContentUnverified`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ContentUnverified)) |
| `stamp.placed-under` | A stream of the page's content is damaged: the marks asked over the page were drawn under it ([`MarkPlacedUnder`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_MarkPlacedUnder)) |
| `stamp.foreign-mark` | The page says this library marked it, but is not as the library leaves one: what is there was left, and is not found nor removed ([`ForeignMark`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ForeignMark)) |
| `stamp.drawing-not-tagged` | What a caller drew on a page of a tagged document is an artifact, which assistive technology passes over ([`StampDrawingNotTagged`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_StampDrawingNotTagged)) |

A page whose content leaves nothing open has none of the first four. [Content on existing pages](../concepts/content-on-existing-pages.md) says
why the library looks.

The first two say what was done. `stamp.content-closed` asks nothing of you. `stamp.content-balanced` asks nothing either where the content left states
saved; where it restores more than it saves, a viewer can [show the page otherwise than before](../concepts/content-on-existing-pages.md#what-a-page-leaves-behind): look at it. The next two ask for a look at a page marked. Under `stamp.content-unverified`, a viewer that stops
before the end of the content may not show a mark over it. Where the marks matter, put them under the page's content, which every viewer draws first, or
replace the damaged file. Where `result.Diagnostics` has a `limit.*` code as well, the file may be sound: raise the limit its
message names, and stamp it again. Under `stamp.placed-under`, what the page paints whole, as a scan does, hides the marks: replace the damaged file.

`stamp.foreign-mark` means that another program changed the content of a page this library had marked. A mark put again stands beside the old one, not in its
place: to have one only, stamp the file as it was before the first mark.

## Codes of a page or an image a stamp draws

A save whose marks draw pages of other documents, or images, also reports what bringing them left out, once for each page brought. Their `Part`
is 1, for a document other than the one stamped, and the index, where there is one, is the page's in that document. They are the first three codes above, for a page whose
content leaves something open or could not be read whole, `geometry.contents-joined` and `geometry.annotations-dropped` below, the
[codes of a copy of pages](assembly-report-codes.md#codes-a-copy-of-pages-reports), and the [`image.*` codes](assembly-report-codes.md#codes-an-image-made-a-page-reports) of a page made of an image, but
`image.scaled-down` and `image.page-size-limited`: an image drawn on a page is as large as its stamp says.

## Codes of an imposition

| Code | Raised when |
|---|---|
| `geometry.booklet-padded` | Blank pages were added after the last, for the booklet to fold ([`BookletPadded`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_BookletPadded)) |
| `geometry.contents-joined` | The page's content was several streams: they were joined into one ([`ContentsJoined`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ContentsJoined)) |
| `geometry.annotations-dropped` | Annotations of the page are not on its sheet: all but its links, and a link another page has too or its crop box hides; one entry per page ([`ImposedAnnotationsDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImposedAnnotationsDropped)) |
| `geometry.structure-dropped` | The document's logical structure was left out ([`ImposedStructureDropped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ImposedStructureDropped)) |

The sheets are a copy of the document's pages, so an imposition also reports the
[codes of a copy of pages](assembly-report-codes.md#codes-a-copy-of-pages-reports); an entry that names a page names it, here too, by its index in the document read.

## Codes of a change of the pages' geometry

A change of geometry ([`IPdfPageGeometry`](api/AdCodicem.Pdf.Documents.IPdfPageGeometry.md)) reports what it did beyond what was asked. The
entries come with those of the page edits, in the report of the save.

| Code | Raised when |
|---|---|
| `geometry.box-clipped` | A box of the page passed its media box: it was cut to it, or taken away where nothing was left ([`BoxClipped`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_BoxClipped)) |
| `geometry.annotation-not-transformed` | Something on the page keeps coordinates or a size it had: a measure, the views of a 3D annotation, the text of a field a viewer draws again or of an annotation without an appearance, an annotation another page has too, the bounding box the page's content gives an artifact ([`AnnotationNotTransformed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotationNotTransformed)) |
| `geometry.annotation-revealed` | An annotation the page's crop box hid shows, now that the page is fitted to a size; past 10,000 in a save, one entry counts the others ([`AnnotationRevealed`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AnnotationRevealed)) |
| `geometry.appearance-copied` | An appearance annotations shared was copied, since they do not turn alike ([`AppearanceCopied`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_AppearanceCopied)) |

`geometry.annotation-revealed` asks for a look at the page. So does `geometry.annotation-not-transformed`, except for a bounding
box, which nothing draws. The others ask nothing of you.

## Codes of a signed document, an extended form or an XFA form

Any change of a document can meet these, marks, geometry, pages moved, turned or removed, or another edit. The save reports each
once, and its message says what of the pages changed.

| Code | Raised when |
|---|---|
| `signature.changed-after` | The change was written after signatures that allow it; the message names them by the objects that hold them ([`ChangedAfterSignature`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_ChangedAfterSignature)) |
| `usage-rights.broken` | The document grants usage rights, which Adobe Reader withdraws from a file that changed ([`UsageRightsBroken`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_UsageRightsBroken)) |
| `xfa.placeholder-changed` | The pages changed are the placeholder of a dynamic XFA form, which its viewers replace ([`XfaPlaceholderChanged`](api/AdCodicem.Pdf.Documents.PdfOperationCode.md#AdCodicem_Pdf_Documents_PdfOperationCode_XfaPlaceholderChanged)) |

The first asks nothing of you: every signature it names still holds, and a validator shows the change as made after signing. Where that is
not acceptable, refuse signed documents ([Save a document](../guides/save-a-document.md#save-a-signed-document)). After the
second, whoever fills the form in Adobe Reader may no longer save it: change the form before its author extends it. After the third, check
the document in the viewer its readers use.
