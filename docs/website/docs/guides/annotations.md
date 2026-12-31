---
title: Read and add annotations
description: List a document's comments, highlights and other annotations, export them as JSON, and draw shapes and lines on its pages.
---

# Read and add annotations

What a reviewer leaves on a page, such as a highlight, a note or a stamp, is an *annotation*: it lies over the page's content
without changing it. Links and form fields are annotations too: to add a link, see
[Put links on existing pages](links-on-existing-pages.md).

## List the annotations

`Annotations` reads them page after page as you go through it, so a long document costs no more memory than its heaviest page.
Each is a record of its own kind:

```csharp
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("reviewed.pdf");

foreach (var annotation in document.Annotations)
{
    if (annotation is PdfMarkupAnnotation comment)
    {
        Console.WriteLine($"Page {(int)comment.Page + 1}, {comment.Author}: {comment.Contents}");
    }
}
```

`PdfMarkupAnnotation` is what comments share: an author, a subject, a date, what it answers. A kind the library has no
record for is a `PdfOtherAnnotation`, whose `Subtype` says what the file calls it. `OnPage` lists one page's:

```csharp
var highlights = document.Annotations.OnPage((PdfPageIndex)0).OfType<PdfTextMarkupAnnotation>();
```

An entry of a page that is no annotation is left out and reported in the document's
[diagnostics](../reference/diagnostics.md) (`annotation.entry-ignored`).

## Export them as JSON

`ToJson` gives the annotations as [`annotations-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/annotations-1.json)
describes them, the replies to a comment below it:

```csharp
File.WriteAllText("comments.json", document.Annotations.ToJson());
```

`WriteJson` writes the same to a `Utf8JsonWriter`, without holding it whole: use it for a document with many annotations.

## Draw shapes and lines

`PdfAnnotator` puts rectangles, ellipses, polygons, lines and freehand strokes on a page. Each is made from its geometry, in
the page's own coordinates, and is red with a line one point wide unless you say otherwise:

```csharp
var annotator = new PdfAnnotator();
var page = (PdfPageIndex)0;

annotator.Add(document, page, PdfSquare.In(new PdfRectangle(72, 600, 272, 680), square => square
    .Outlined(2)
    .Dashed(6, 3)
    .Filled(new PdfRgbColor(1, 1, 0.8))
    .By("Me Martin")
    .Saying("Check this amount")));

annotator.Add(document, page, PdfCircle.In(new PdfRectangle(300, 600, 400, 680)));
annotator.Add(document, page, PdfPolygon.Through([new(72, 500), new(172, 500), new(122, 560)]));
annotator.Add(document, page, PdfInk.Along([[new(200, 500), new(230, 540), new(260, 510)]], ink => ink.Outlined(3)));

document.Save("drawn.pdf");
```

`PdfPolyline` is a polygon left open. An inside filled hides the page under it: `Faded` lets the page show through.

A line and a polyline end in what `StartingIn` and `EndingIn` name, and `Filled` fills an ending that is closed. For a
dimension, write the measure along the line, and draw the line apart from what it measures:

```csharp
annotator.Add(document, page, PdfLine.Between(new(72, 400), new(272, 400), line => line
    .StartingIn(PdfLineEnding.ClosedArrow)
    .EndingIn(PdfLineEnding.ClosedArrow)
    .Captioned("12.50 m")
    .WithLeaders(20)));
```

The caption stands in the line, or above it and its endings where the line is too short. It is also what the annotation says, the
text a viewer shows as its comment: give a line `Captioned` or `Saying`, not both, the last one replacing the other's text. The leaders put the line to the left of the way from
its start to its end; a negative length puts it to the right.

## Find comments whose links are broken

[Validating the document](validate-a-received-document.md) reports replies that answer one another in a circle and windows
attached to another comment than their own: see `annotation.reply-cycle` and `annotation.popup-parent-mismatch` among the
[validation rules](../reference/validation-rules.md).
