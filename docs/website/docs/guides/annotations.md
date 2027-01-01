---
title: Read and add annotations
description: List a document's comments and other annotations, export them as JSON, mark text, draw shapes, write on a page and put a stamp a reviewer can move.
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
[diagnostics](../reference/diagnostics.md) (`annotation.entry-ignored`). So is a comment's rich text that is not well-formed
XML, which some producers write: the comment is listed, and its `RichText` is null.

## Export them as JSON

`ToJson` gives the annotations as [`annotations-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/annotations-1.json)
describes them, the replies to a comment below it and where a link leads under its `target`:

```csharp
File.WriteAllText("comments.json", document.Annotations.ToJson());
```

`WriteJson` writes the same to a `Utf8JsonWriter`, without holding it whole: use it for a document with many annotations.

Where one of the reader's [limits](../reference/reader-limits.md) may have kept annotations out of the list, the JSON ends
with `"isComplete": false`. The member is absent otherwise.

## Mark text

An `IPdfAnnotator` puts an annotation on a page. Give it the area of the text, in points from the page's lower left corner:

```csharp
IPdfAnnotator annotator = new PdfAnnotator();
var line = new PdfRectangle(72, 700, 310, 714);

annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(line, highlight => highlight
    .By("Me Martin")
    .Saying("To be checked against the lease")));
annotator.Add(document, (PdfPageIndex)0, PdfStrikeOut.Over(line));

document.Save("annotated.pdf");
```

`PdfUnderline` and `PdfSquiggly` underline text, the second in a zigzag. `Colored` and `Faded` change the color, yellow for a
highlight and red for the others, and the opacity. Text over several lines, or text that is turned, takes a list of `PdfQuad`, one
for each piece of a line, its four corners named as the text reads.

The annotation is drawn in the file, so that every viewer shows the same. `Add` returns it as it will be read, and
`document.Annotations` lists it at once.

`InLayer("Review")` puts it in a layer that readers can hide, made where the document has none of that name.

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

The caption stands in the line, or above it and its endings where the line is too short; under it where its leaders come from above. It reads upright whichever way
the line goes and the page is turned. It is also what the annotation says, the
text a viewer shows as its comment: give a line `Captioned` or `Saying`, not both, the last one replacing the other's text. The leaders put the line to the left of the way from
its start to its end; a negative length puts it to the right.

## Write on a page

A free text shows its words on the page, without a click. It is wrapped to its area, and stands upright as the page is shown:

```csharp
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("contract.pdf");
var annotator = new PdfAnnotator();
var page = (PdfPageIndex)0;

annotator.Add(document, page, PdfFreeText.In(new PdfRectangle(72, 700, 252, 750), "To check before signing", text => text
    .Framed(frame => frame.Filled(new PdfRgbColor(1, 1, 0.6)))
    .AlignedCenter()
    .By("Me Martin")));

// With a line to what it is about.
annotator.Add(document, page, PdfFreeText.In(new PdfRectangle(72, 600, 172, 640), "Which amount?", text => text
    .PointingAt(new PdfPoint(300, 560), callout => callout.Colored(new PdfRgbColor(0, 0, 1)))));

// As on a form filled with a typewriter.
annotator.Add(document, page, PdfFreeText.In(new PdfRectangle(200, 100, 400, 120), "Paris, 3 March", text => text.Typewritten()));

document.Save("commented.pdf");
```

`StyledAs(style => style.Colored(…))` colors the letters, and `Framed(frame => frame.Filled(…))` the box. The
line of a callout is red and ends in an open arrow, unless its own `Colored` and `EndedBy` say otherwise.

A text longer than its area is drawn as far as it fits: the save's report says so
([`annotate.text-cut`](../reference/annotation-and-layer-codes.md#codes-of-an-annotation)).

## Put a stamp a reviewer can move

`Stamp` puts a [mark](stamps-and-watermarks.md) over the pages as an annotation, which a viewer lists among the comments, and
lets a reviewer move or delete:

```csharp
var approved = PdfStamp.CreateBuilder().Line("APPROVED").Framed(PdfLineFrame.Default).OnPages(0).Build();
annotator.Stamp(document, approved, stamp => stamp.Meaning(PdfStampName.Approved).By("Me Martin").At(DateTimeOffset.Now));
```

A mark that is part of the page, which no reviewer removes, is put by the
[stamper](stamps-and-watermarks.md) instead.

## On a document that claims PDF/A or PDF/UA

An annotation that would break the claim is refused with a `PdfConformanceException`, and nothing changes. PDF/A-1 allows no
transparency: underline or strike out text there rather than highlight it. To annotate all the same and drop the claim:

```csharp
IPdfAnnotator annotator = new PdfAnnotator(options => options.RemoveBrokenClaims());
```

The save's report then says what broke the claim
([`annotate.conformance-claim-removed`](../reference/annotation-and-layer-codes.md#codes-of-an-annotation)).

## On a signed document

Save with `PdfSaveMode.Incremental`, which keeps what the signatures cover. A certification that forbids annotations makes the save
throw a `PdfSignatureInvalidationException`: see [Save a document](save-a-document.md).

## Find comments whose links are broken

[Validating the document](validate-a-received-document.md) reports replies that answer one another in a circle and windows
attached to another comment than their own: see `annotation.reply-cycle` and `annotation.popup-parent-mismatch` among the
[validation rules](../reference/validation-rules.md).
