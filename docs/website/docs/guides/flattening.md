---
title: Flatten annotations
description: Draw the comments and stamps of a document into its pages, as printed, as shown or all of them, know what a drawing does not keep, and impose the pages with them.
---

# Flatten annotations

Flattening draws an annotation into the page it is on, where viewers show it, and takes the annotation out. What was seen of it stays, and nobody can move,
open or delete the comment or the stamp any more.

## Flatten a document

```csharp
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

var annotator = new PdfAnnotator();

using var document = new PdfReader().Open("reviewed.pdf");
var drawn = annotator.Flatten(document);
document.Save("final.pdf");
```

`Flatten` gives how many annotations it drew. Links go on working, and form fields can still be filled: neither is flattened.

From a shell, [`adpdf flatten`](command-line/flatten-annotations.md) does the same.

## Choose what is drawn

An annotation says whether it is printed and whether a screen shows it. Choose which of the two the pages must look like:

| To draw | Call |
|---|---|
| Those a printer or a screen shows, the default | `Everything()` |
| Those a printer shows | `AsPrinted()` |
| Those a screen shows | `AsShown()` |

The others stay annotations. To flatten some annotations alone, give the filter that [takes annotations out](remove-annotations.md#choose-which-ones):

```csharp
annotator.Flatten(document, options => options
    .AsPrinted()
    .Only(filter => filter.OfSubtype(PdfAnnotationSubtype.Stamp).By("Me Durand")));
```

An annotation in a layer is drawn in that layer, which goes on showing or hiding it. With `ApplyLayers()`, the layers decide now: what they show is
drawn for good, and what they hide leaves the document, whether the annotation or its drawing is in the layer. They decide as for a print with `AsPrinted()`, and as for a screen otherwise.

A mark [printed without being shown](add-layers.md#print-a-mark-without-showing-it), where it is an annotation, becomes part of the page: the stamper no longer finds, replaces or removes it.

An annotation whose file does not say what it looks like is given a drawing first, but for a stamp, which stays an annotation. With `LeaveMissingAppearances()`, it stays an annotation.

## Know what a drawing does not keep

A note is an icon: its text lives in a window the page does not show. Flattening keeps the icon and loses the text, along with the answers to the note. Read them first
if you need them. A film or a sound leaves its still picture. The save's report counts all of it for each page.

Flattening does not apply a redaction. One that only marks what must go becomes an outline on the page, and the text under it is still there, for anyone to select and copy.
The report says so as `flatten.contents-lost`. Apply the redactions first, in the program that made them, or leave them out with a filter.

To read the report:

```csharp
var result = document.Save("final.pdf");

foreach (var entry in result.Report.Entries)
{
    Console.WriteLine($"{entry.Code}: {entry.Message}");
}
```

[Annotation codes](../reference/annotation-and-layer-codes.md) lists what is reported: what was lost, and what stayed an annotation.

An incremental update leaves the annotations, and their text, in the bytes before it. Save a full rewrite, which is the default, to send the document without them.

A redaction that was marked and not applied is drawn as any other annotation: its outline becomes part of the page, and what is under it stays in the document.

## Flatten a signed document

Flattening changes what the pages hold, as [a stamp](stamps-and-watermarks.md) does. A certification refuses it, even one that lets comments be added; after an approval signature,
save it as an incremental update, and the report says the signature does not cover it.

What becomes of the logical structure of a tagged document is in [Annotations in tagged documents](../concepts/annotations-in-tagged-documents.md#annotations-drawn-into-the-page).

## Lay pages on sheets with their comments

An [imposition](page-geometry.md) leaves comments and stamps out. To print them, have them drawn on the sheets:

```csharp
var imposer = new PdfImposer(options => options.AsGrid(2, 1).FlattenAnnotations());
```

The sheets show what a printer shows of each page. The document stays as it is.
